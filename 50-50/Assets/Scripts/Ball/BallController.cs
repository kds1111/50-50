using FiftyFifty.Audio;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.Serialization;

namespace FiftyFifty.Ball
{
    /// <summary>
    /// The ball. Big, light and floaty on purpose (#7): it has to be readable at the board's
    /// 12 m/s, and it hangs while the board falls — the board runs at gravity x1.6 and the ball
    /// at x1.0 — which is what makes an aerial contest possible on 0.5 to 1.2 seconds of
    /// skateboard airtime.
    ///
    /// Possession is a held grab, not a magnet (#7). While carried the ball leaves the physics
    /// world entirely: kinematic, world collider off, parked at the carrier's carry point. It
    /// can still be taken, but only by a rule — the hold timer expiring, or a punch — never by
    /// an accidental collision. A punch finds it with an overlap query rather than a trigger,
    /// so there is no second collider to keep in sync with the shrink.
    ///
    /// Written like the board: a public dt-explicit SimulateTick, no gameplay state touched in
    /// Update. That is what lets the probe drive it headlessly, and it is the shape FishNet's
    /// non-controlled predicted object wants later (see docs/research, rule C5 — the ball must
    /// be a predicted NetworkObject, never an OfflineRigidbody).
    /// </summary>
    [DefaultExecutionOrder(200)]
    [RequireComponent(typeof(Rigidbody))]
    [RequireComponent(typeof(SphereCollider))]
    public class BallController : MonoBehaviour
    {
        [Header("Body")]
        [Tooltip("Ball diameter in metres. Roughly waist-high on the rider, and about 1.25x the " +
                 "length of the board — big enough to read at speed. The carry point clears " +
                 "itself as this grows, so it is safe to crank.")]
        public float Diameter = 0.9f;

        [Tooltip("Mass in kg. Light: the board is 10kg, and the ball should move when hit.")]
        public float Mass = 0.6f;

        [Tooltip("Gravity multiplier. The board uses 1.6 to keep airs snappy; the ball stays at " +
                 "1.0 so it hangs in the air long enough to be played.")]
        public float GravityScale = 1f;

        [Tooltip("How much energy a bounce keeps.")]
        [Range(0f, 1f)] public float Bounciness = 0.6f;

        [Tooltip("Surface friction. Low, so the ball rolls and skids rather than gripping.")]
        [Range(0f, 1f)] public float Friction = 0.25f;

        [Tooltip("Air resistance on the ball's travel. Low: a pass should carry.")]
        public float LinearDamping = 0.05f;

        [Tooltip("How quickly spin bleeds off. Low, so spin stays visible.")]
        public float AngularDamping = 0.05f;

        [Tooltip("Speed the ball will never exceed, m/s. Stops a punch in a corner from " +
                 "launching it out of the county.")]
        public float MaxSpeed = 30f;

        [Header("Carrying")]
        [Tooltip("Visual mesh. Scaled down while carried — the ball shrinks in your hands and " +
                 "grows back when you let go. Visual only: the collider is off while carried.")]
        public Transform Visual;

        [Tooltip("How small the ball goes while carried, as a fraction of its size.")]
        [Range(0.2f, 1f)] public float CarriedScale = 0.6f;

        [Tooltip("Seconds the shrink and re-grow take.")]
        public float ScaleSpeed = 0.12f;

        [Header("Mixer")]
        [Tooltip("Mixer group these sounds play through. Empty uses Split Screen Audio's Output.")]
        public AudioMixerGroup Output;

        [Header("Audio (each a set of variations, one picked at random per play)")]
        public AudioClip[] GrabClips;
        public AudioClip[] ReleaseClips;
        public AudioClip[] PunchClips;
        public AudioClip[] FumbleClips;

        [Tooltip("Hitting anything: floor, wall, rail or a player.")]
        public AudioClip[] BounceClips;

        [Tooltip("Impact speed, m/s, below which a bounce is silent, so a ball settling or " +
                 "rolling over a seam does not chatter.")]
        public float BounceMinSpeed = 1.5f;

        [Tooltip("Impact speed, m/s, at which a bounce is at full volume.")]
        public float BounceFullSpeed = 15f;

        [Range(0f, 1f)] public float Volume = 1f;

        // The single clips these sounds had before they became sets. Read once on load and moved
        // into the set, so a scene saved before the change keeps its sounds. Safe to delete once
        // every scene has been opened and saved since.
        [SerializeField, HideInInspector, FormerlySerializedAs("GrabClip")] private AudioClip _oldGrabClip;
        [SerializeField, HideInInspector, FormerlySerializedAs("ReleaseClip")] private AudioClip _oldReleaseClip;
        [SerializeField, HideInInspector, FormerlySerializedAs("PunchClip")] private AudioClip _oldPunchClip;
        [SerializeField, HideInInspector, FormerlySerializedAs("FumbleClip")] private AudioClip _oldFumbleClip;
        [SerializeField, HideInInspector, FormerlySerializedAs("BounceClip")] private AudioClip _oldBounceClip;

        [Header("Debug (read-only)")]
        [SerializeField] private bool _carried;
        [SerializeField] private float _speed;

        /// <summary>
        /// Held still by the match (#29), the way the board is: after the final whistle and
        /// during a kickoff countdown the ball stops where it is. Without this a ball still
        /// rolling at 0:00 reaches a goal after the match has ended.
        /// </summary>
        [System.NonSerialized] public bool Frozen;

        public bool Carried => _carried;
        public Vector3 Position => _rb != null ? _rb.position : transform.position;
        public Vector3 Velocity => _rb != null ? _rb.linearVelocity : Vector3.zero;
        public float Radius => Diameter * 0.5f;

        /// <summary>Radius while carried, i.e. after the shrink. What a carry point must clear.</summary>
        public float CarriedRadius => Diameter * CarriedScale * 0.5f;

        /// <summary>Who is holding it, or null. Compared by reference, never by tag.</summary>
        public Component Holder { get; private set; }

        /// <summary>
        /// Seconds left in which nobody may catch it: after a strip or a clash, so the ball
        /// actually travels instead of landing straight back in someone's hands (2026-12-10).
        /// </summary>
        public float CatchLockRemaining { get; private set; }
        public bool CatchLocked => CatchLockRemaining > 0f;

        /// <summary>Who punched it last, and how many seconds ago. For the clash.</summary>
        public Component LastStriker { get; private set; }
        public float SinceStrike { get; private set; } = 100f;

        public void LockCatch(float seconds) => CatchLockRemaining = Mathf.Max(CatchLockRemaining, seconds);

        public void NoteStrike(Component striker)
        {
            LastStriker = striker;
            SinceStrike = 0f;
        }

        private Rigidbody _rb;
        private SphereCollider _collider;
        private Vector3 _carryPoint;
        private Vector3 _carrierVelocity;
        private float _visualScale = 1f;
        private Vector3 _spawnPosition;

        private void Awake()
        {
            _rb = GetComponent<Rigidbody>();
            _collider = GetComponent<SphereCollider>();

            ApplyBodySettings();

            if (Visual == null)
            {
                Visual = transform.childCount > 0 ? transform.GetChild(0) : null;
            }

            _spawnPosition = transform.position;
            _visualScale = 1f;

            MoveOldClips();
        }

        private void MoveOldClips()
        {
            MoveOldClip(ref _oldGrabClip, ref GrabClips);
            MoveOldClip(ref _oldReleaseClip, ref ReleaseClips);
            MoveOldClip(ref _oldPunchClip, ref PunchClips);
            MoveOldClip(ref _oldFumbleClip, ref FumbleClips);
            MoveOldClip(ref _oldBounceClip, ref BounceClips);
        }

        private static void MoveOldClip(ref AudioClip old, ref AudioClip[] clips)
        {
            if (old != null && (clips == null || clips.Length == 0))
            {
                clips = new[] { old };
            }

            old = null;
        }

        /// <summary>
        /// Pushes the Inspector numbers into PhysX. Also runs from OnValidate so changing the
        /// diameter in play mode does what you expect instead of nothing.
        /// </summary>
        public void ApplyBodySettings()
        {
            if (_rb == null)
            {
                _rb = GetComponent<Rigidbody>();
            }

            if (_collider == null)
            {
                _collider = GetComponent<SphereCollider>();
            }

            _rb.mass = Mass;
            _rb.useGravity = false;
            _rb.linearDamping = LinearDamping;
            _rb.angularDamping = AngularDamping;
            _rb.interpolation = RigidbodyInterpolation.Interpolate;
            _rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;

            _collider.radius = Radius;

            if (_collider.sharedMaterial == null)
            {
                _collider.sharedMaterial = new PhysicsMaterial("Ball");
            }

            _collider.sharedMaterial.bounciness = Bounciness;
            _collider.sharedMaterial.dynamicFriction = Friction;
            _collider.sharedMaterial.staticFriction = Friction;
            _collider.sharedMaterial.bounceCombine = PhysicsMaterialCombine.Maximum;
        }

        /// <summary>One simulation step. Public and dt-explicit so the probe can drive it.</summary>
        public void SimulateTick(float dt)
        {
            CatchLockRemaining = Mathf.Max(0f, CatchLockRemaining - dt);
            SinceStrike += dt;

            // Carried is asked FIRST, because a carried ball is already out of the physics
            // world and the freeze has nothing to do to it. Asking Frozen first stopped the ball
            // tracking its carry point, so a whistle during a carry left it behind and it
            // snapped back to a pre-whistle point when play resumed — and the two velocity
            // writes it ran instead were discarded anyway, since Attach() below makes the body
            // kinematic and a kinematic body refuses them.
            if (_carried)
            {
                // Parked, not simulated. MovePosition rather than transform so interpolation
                // still smooths it and the physics pose stays the truth. A frozen carrier keeps
                // its vertical velocity and keeps falling, so this follows them down rather than
                // pinning the ball in the air — the carry point is wherever the carrier is.
                _rb.MovePosition(_carryPoint);
                _speed = _carrierVelocity.magnitude;
                return;
            }

            if (Frozen)
            {
                _rb.linearVelocity = Vector3.zero;
                _rb.angularVelocity = Vector3.zero;
                _speed = 0f;
                return;
            }

            _rb.AddForce(Physics.gravity * GravityScale, ForceMode.Acceleration);

            if (_rb.linearVelocity.magnitude > MaxSpeed)
            {
                _rb.linearVelocity = _rb.linearVelocity.normalized * MaxSpeed;
            }

            _speed = _rb.linearVelocity.magnitude;
        }

        private void FixedUpdate()
        {
            SimulateTick(Time.fixedDeltaTime);
        }

        /// <summary>Where the carrier wants the ball this tick. Called by the holder.</summary>
        public void SetCarryPoint(Vector3 worldPoint, Vector3 carrierVelocity)
        {
            _carryPoint = worldPoint;
            _carrierVelocity = carrierVelocity;
        }

        public void Attach(Component holder, Vector3 worldPoint, Vector3 carrierVelocity)
        {
            Holder = holder;
            _carried = true;
            _carryPoint = worldPoint;
            _carrierVelocity = carrierVelocity;

            // Order matters: a kinematic body refuses velocity writes, so stop it first.
            _rb.linearVelocity = Vector3.zero;
            _rb.angularVelocity = Vector3.zero;
            _rb.isKinematic = true;
            _collider.enabled = false;

            Play(GrabClips);
        }

        /// <summary>
        /// Let go. Velocity is whatever the releaser says it is — a drop inherits their motion,
        /// a punch adds its impulse on top, a fumble gets a nudge forward.
        /// </summary>
        public void Release(Vector3 velocity, AudioClip[] clips = null)
        {
            Holder = null;
            _carried = false;

            _rb.isKinematic = false;
            _collider.enabled = true;
            _rb.linearVelocity = Vector3.ClampMagnitude(velocity, MaxSpeed);

            Play(clips != null && clips.Length > 0 ? clips : ReleaseClips);
        }

        /// <summary>Add speed to a loose ball (the kickoff roll). Does nothing while it is carried.</summary>
        public void Push(Vector3 velocity)
        {
            if (_carried)
            {
                return;
            }

            _rb.linearVelocity += velocity;
        }

        public void ResetTo(Vector3 position)
        {
            CatchLockRemaining = 0f;
            LastStriker = null;
            SinceStrike = 100f;

            if (_carried)
            {
                Release(Vector3.zero);
            }

            _rb.linearVelocity = Vector3.zero;
            _rb.angularVelocity = Vector3.zero;
            _rb.position = position;
            transform.position = position;
        }

        /// <summary>
        /// A carried ball jumps with its carrier through a portal goal. Without this it would
        /// glide across the whole map behind them, because a carried ball follows by MovePosition.
        /// </summary>
        public void TeleportCarried(Vector3 worldPoint)
        {
            if (!_carried)
            {
                return;
            }

            _carryPoint = worldPoint;
            _rb.position = worldPoint;
            transform.position = worldPoint;
        }

        public void ResetToSpawn()
        {
            ResetTo(_spawnPosition);
        }

        /// <summary>Heard from every player's view (split screen), from where the ball is.</summary>
        public void Play(AudioClip[] clips, float volume = 1f)
        {
            SplitScreenAudio.PlayAt(clips, Position, Volume * volume, group: Output);
        }

        private void OnCollisionEnter(Collision collision)
        {
            float speed = collision.relativeVelocity.magnitude;

            if (speed < BounceMinSpeed)
            {
                return;
            }

            Play(BounceClips, Mathf.InverseLerp(BounceMinSpeed, Mathf.Max(BounceMinSpeed + 0.01f, BounceFullSpeed), speed));
        }

        /// <summary>Shrink and re-grow. Visual only, so it lives outside the physics step.</summary>
        private void Update()
        {
            if (Visual == null)
            {
                return;
            }

            float wanted = _carried ? CarriedScale : 1f;
            float rate = ScaleSpeed <= 0f ? 1f : Time.deltaTime / ScaleSpeed;
            _visualScale = Mathf.MoveTowards(_visualScale, wanted, rate);
            Visual.localScale = Vector3.one * (Diameter * _visualScale);
        }

        private void OnValidate()
        {
            MoveOldClips();

            if (Application.isPlaying)
            {
                ApplyBodySettings();
            }
        }
    }
}
