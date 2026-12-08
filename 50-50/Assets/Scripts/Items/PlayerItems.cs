using System.Collections.Generic;
using FiftyFifty.Audio;
using FiftyFifty.Ball;
using FiftyFifty.Board;
using FiftyFifty.Board.Tricks;
using FiftyFifty.Match;
using FiftyFifty.Scoring;
using UnityEngine;
using UnityEngine.Audio;

namespace FiftyFifty.Items
{
    /// <summary>
    /// A player's power-up: the one item they hold, using it, and being hit by other players'.
    ///
    /// Rules the dev set: one item at a time, picked up from item boxes. It fires on the punch
    /// button, and only while NOT carrying the ball: holding an item, punch uses the item instead
    /// of punching; carrying, punch is the normal punch and the item waits. A hit from a freeze
    /// shot or a landmine is a full bail (knocked down, ball loose, unbanked bank lost). The
    /// Helmet makes you faster and immune to items and to having the ball stripped.
    ///
    /// Sits on each board, next to its BallHandler. Added by 50-50 > Add Power-Ups To Open Scene.
    /// </summary>
    [DefaultExecutionOrder(110)]
    [RequireComponent(typeof(BoardController))]
    public class PlayerItems : MonoBehaviour
    {
        [Header("Freeze gun")]
        [Tooltip("Speed of the freeze shot, m/s.")]
        public float FreezeShotSpeed = 24f;

        [Tooltip("How sharply the shot curves toward its target, degrees per second.")]
        public float FreezeTurnRate = 220f;

        [Tooltip("Seconds before a shot that has not hit anything fizzles out.")]
        public float FreezeShotLifetime = 3f;

        [Tooltip("How close the shot must get to a player to hit them, metres.")]
        public float FreezeHitRadius = 1.3f;

        [Tooltip("Seconds the frozen player stays in their block of ice.")]
        public float FreezeIceSeconds = 1.2f;

        public Color FreezeColour = new(0.55f, 0.9f, 1f);

        [Header("Landmine")]
        [Tooltip("How far behind the player the mine drops, metres.")]
        public float MineDropDistance = 1.6f;

        [Tooltip("Seconds after dropping before the mine can go off.")]
        public float MineArmSeconds = 1f;

        [Tooltip("How close a player must ride to set it off, metres.")]
        public float MineTriggerRadius = 1.2f;

        [Tooltip("Seconds before an untouched mine disappears.")]
        public float MineLifetime = 30f;

        [Tooltip("Upward kick a blast gives the player it hits, m/s.")]
        public float MineBlastLift = 6f;

        public Color MineColour = new(1f, 0.25f, 0.2f);

        [Header("Helmet")]
        [Tooltip("Seconds the Helmet lasts.")]
        public float HelmetSeconds = 6f;

        [Tooltip("Top speed multiplier while wearing it. 1.35 = 35% faster.")]
        public float HelmetTopSpeedScale = 1.35f;

        [Tooltip("Size of the helmet, metres across.")]
        public float HelmetSize = 0.45f;

        [Tooltip("Height of the helmet above the board, metres, used only when the rider model " +
                 "has no bone named 'head' to sit it on.")]
        public float HelmetFallbackHeight = 1.7f;

        public Color HelmetColour = new(1f, 0.82f, 0.3f);

        [Header("Homing ball (the ultimate)")]
        [Tooltip("Seconds the homing ball takes to reach the goal.")]
        public float HomingFlightSeconds = 3f;

        [Tooltip("Slowest the homing ball flies, m/s.")]
        public float HomingMinSpeed = 10f;

        [Tooltip("How high it climbs on its way, metres above the goal's middle, so it clears " +
                 "ramps and rails.")]
        public float HomingArcHeight = 6f;

        [Tooltip("How close a defender must be to punch it away, metres.")]
        public float HomingPunchRange = 3f;

        [Tooltip("How hard a defender's punch knocks it away: forward and upward speed, m/s.")]
        public Vector2 HomingDeflect = new(14f, 6f);

        [Tooltip("Size of the homing ball, metres across.")]
        public float HomingBallSize = 0.7f;

        public Color HomingColour = new(1f, 0.55f, 1f);

        [Header("Look")]
        [Tooltip("Glow material for shots, mines, the helmet and the ice (the Portal Swirl material).")]
        public Material EffectMaterial;

        [Tooltip("Spark material for hits and blasts (the Confetti material).")]
        public Material SparkMaterial;

        [Header("Sounds")]
        public AudioClip[] PickupClips;
        public AudioClip[] FreezeFireClips;
        public AudioClip[] FreezeHitClips;
        public AudioClip[] MineDropClips;
        public AudioClip[] MineBlastClips;
        public AudioClip[] HelmetClips;
        public AudioClip[] HomingLaunchClips;
        [Tooltip("A hit that the Helmet blocked.")]
        public AudioClip[] BlockedClips;
        [Range(0f, 1f)] public float Volume = 0.9f;
        public AudioMixerGroup Output;

        [Header("Debug (read-only)")]
        [SerializeField] private ItemKind _held;
        [SerializeField] private float _helmetRemaining;
        [SerializeField] private string _lastEvent = "-";

        /// <summary>Every player with items, for shots and mines to find their targets.</summary>
        public static readonly List<PlayerItems> All = new();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => All.Clear();

        private BoardController _board;
        private BallHandler _handler;
        private BoardTrickController _tricks;
        private PlayerBank _bank;
        private MeshRenderer _helmet;
        private MeshRenderer _ice;
        private float _iceRemaining;

        public ItemKind Held => _held;
        public bool Protected => _helmetRemaining > 0f;
        public BoardController Board => _board;
        public BallHandler Handler => _handler;
        public Side Side => _bank != null ? _bank.Side : Side.A;
        public string LastEvent => _lastEvent;

        /// <summary>Where a shot aims at this player: the middle of the rider, not the board.</summary>
        public Vector3 Centre => _board.Body != null ? _board.Body.position + (Vector3.up * 1f) : transform.position;

        /// <summary>Seconds of Helmet left, for the HUD.</summary>
        public float HelmetRemaining => _helmetRemaining;

        private void Awake()
        {
            _board = GetComponent<BoardController>();
            _handler = GetComponent<BallHandler>();
            _tricks = GetComponent<BoardTrickController>();
            _bank = GetComponent<PlayerBank>();
        }

        private void OnEnable() => All.Add(this);

        private void OnDisable()
        {
            All.Remove(this);
            _board.ItemTopSpeedScale = 1f;
        }

        /// <summary>Hand this player an item. False, and nothing changes, if their hand is full.</summary>
        public bool Give(ItemKind kind)
        {
            if (kind == ItemKind.None || _held != ItemKind.None)
            {
                return false;
            }

            _held = kind;
            _lastEvent = $"got {kind}";

            // Now, not next step: the handler runs before this component, so a punch on the very
            // next step would otherwise still be a punch.
            if (_handler != null)
            {
                _handler.PunchSuppressed = true;
            }

            Play(PickupClips);
            return true;
        }

        /// <summary>
        /// Hit by another player's item. A full bail unless the Helmet is on. True when it landed.
        /// </summary>
        public bool TakeHit(string what, Color colour)
        {
            if (Protected)
            {
                _lastEvent = $"{what} blocked by helmet";
                ItemLook.Burst(Centre, HelmetColour, 30, 6f, SparkMaterial);
                Play(BlockedClips);
                return false;
            }

            _lastEvent = $"hit by {what}";
            ItemLook.Burst(Centre, colour, 60, 9f, SparkMaterial);

            bool bailed = _tricks != null && _tricks.Bail();

            if (!bailed && _handler != null && _handler.Carrying)
            {
                // Bails are switched off (or the player is already down): still lose the ball.
                _handler.ForceRelease();
            }

            return true;
        }

        /// <summary>A freeze shot hit: stopped dead in a block of ice, then the bail.</summary>
        public void TakeFreeze(Color colour)
        {
            if (!TakeHit("freeze", colour))
            {
                return;
            }

            if (_board.Body != null)
            {
                _board.Body.linearVelocity = Vector3.zero;
            }

            _iceRemaining = FreezeIceSeconds;

            if (_ice == null)
            {
                _ice = ItemLook.Glow("Ice", PrimitiveType.Cube, transform, EffectMaterial, FreezeColour, 1.6f, 0.55f);

                if (_ice != null)
                {
                    _ice.transform.localPosition = new Vector3(0f, 0.95f, 0f);
                    _ice.transform.localScale = new Vector3(1.2f, 2f, 1.2f);
                }
            }

            if (_ice != null)
            {
                _ice.gameObject.SetActive(true);
            }

            Play(FreezeHitClips);
        }

        /// <summary>A landmine went off under this player.</summary>
        public void TakeBlast(Color colour, float lift)
        {
            if (TakeHit("landmine", colour) && _board.Body != null)
            {
                _board.Body.linearVelocity += Vector3.up * lift;
            }
        }

        private void FixedUpdate()
        {
            float dt = Time.fixedDeltaTime;

            if (_helmetRemaining > 0f)
            {
                _helmetRemaining = Mathf.Max(0f, _helmetRemaining - dt);
            }

            _board.ItemTopSpeedScale = Protected ? HelmetTopSpeedScale : 1f;

            if (_handler != null)
            {
                _handler.PunchSuppressed = _held != ItemKind.None;
                _handler.StripImmune = Protected;
            }

            if (_iceRemaining > 0f)
            {
                _iceRemaining -= dt;

                if (_board.Body != null)
                {
                    Vector3 v = _board.Body.linearVelocity;
                    _board.Body.linearVelocity = new Vector3(0f, Mathf.Min(0f, v.y), 0f);
                }
            }

            if (_held == ItemKind.None || _board.Frozen || !_board.LastInput.PunchPressed)
            {
                return;
            }

            if ((_handler != null && _handler.Carrying) || (_tricks != null && _tricks.KnockedDown))
            {
                return;
            }

            Use(_held);
        }

        private void Update()
        {
            if (_helmet != null && _helmet.gameObject.activeSelf != Protected)
            {
                _helmet.gameObject.SetActive(Protected);
            }

            if (Protected && _helmet == null)
            {
                BuildHelmet();
            }

            if (_helmet != null && Protected)
            {
                // Blink in the last second and a half, so the player knows it is running out.
                bool ending = _helmetRemaining < 1.5f;
                bool shown = !ending || Mathf.Repeat(Time.time * 8f, 1f) > 0.35f;
                _helmet.enabled = shown;
            }

            if (_ice != null && _iceRemaining <= 0f && _ice.gameObject.activeSelf)
            {
                _ice.gameObject.SetActive(false);
            }
        }

        private void Use(ItemKind kind)
        {
            _held = ItemKind.None;

            if (_handler != null)
            {
                _handler.PunchSuppressed = false;
                _handler.AnnounceSwing();
            }

            Vector3 position = _board.Body.position;
            Vector3 facing = Quaternion.Euler(0f, _board.FacingHeading, 0f) * Vector3.forward;

            switch (kind)
            {
                case ItemKind.FreezeGun:
                    FreezeShot.Fire(this, Centre + (facing * 1f), facing * FreezeShotSpeed, NearestOpponent());
                    _lastEvent = "fired freeze";
                    Play(FreezeFireClips);
                    break;

                case ItemKind.Landmine:
                    Landmine.Drop(this, position - (facing * MineDropDistance));
                    _lastEvent = "dropped mine";
                    Play(MineDropClips);
                    break;

                case ItemKind.Helmet:
                    _helmetRemaining = HelmetSeconds;
                    _lastEvent = "helmet on";
                    Play(HelmetClips);
                    break;

                case ItemKind.HomingBall:
                    if (HomingBall.Launch(this, Centre + (facing * 1.2f) + (Vector3.up * 0.5f)))
                    {
                        _lastEvent = "homing ball!";
                        Play(HomingLaunchClips);
                    }
                    else
                    {
                        _lastEvent = "homing ball: no goal to fly at";
                    }

                    break;
            }
        }

        /// <summary>The nearest player on the other side, or null when there is none.</summary>
        public PlayerItems NearestOpponent()
        {
            PlayerItems best = null;
            float bestDistance = float.MaxValue;

            foreach (PlayerItems other in All)
            {
                if (other == this || other.Side == Side)
                {
                    continue;
                }

                float d = (other.Centre - Centre).sqrMagnitude;

                if (d < bestDistance)
                {
                    bestDistance = d;
                    best = other;
                }
            }

            return best;
        }

        private void BuildHelmet()
        {
            Transform head = FindHead();
            _helmet = ItemLook.Glow("Helmet", PrimitiveType.Sphere, head != null ? head : transform, EffectMaterial, HelmetColour, 2.4f, 0.95f);

            if (_helmet == null)
            {
                return;
            }

            Transform t = _helmet.transform;

            if (head != null)
            {
                // World size and place, whatever scale the rider's bones carry.
                Vector3 parentScale = head.lossyScale;
                Vector3 want = new(HelmetSize, HelmetSize * 0.85f, HelmetSize * 1.05f);
                t.localScale = new Vector3(want.x / Mathf.Max(parentScale.x, 0.0001f), want.y / Mathf.Max(parentScale.y, 0.0001f), want.z / Mathf.Max(parentScale.z, 0.0001f));
                t.position = head.position + (Vector3.up * (HelmetSize * 0.3f));
            }
            else
            {
                t.localScale = Vector3.one * HelmetSize;
                t.localPosition = new Vector3(0f, HelmetFallbackHeight, 0f);
            }
        }

        /// <summary>The active rider's head bone, by name. Null if the model has none.</summary>
        private Transform FindHead()
        {
            foreach (Transform t in GetComponentsInChildren<Transform>(false))
            {
                if (t.name.ToLowerInvariant().Contains("head"))
                {
                    return t;
                }
            }

            return null;
        }

        internal void Play(AudioClip[] clips)
        {
            SplitScreenAudio.PlayAt(clips, Centre, Volume, 1f, Output);
        }
    }
}
