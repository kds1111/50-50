using FiftyFifty.Audio;
using FiftyFifty.Items;
using FiftyFifty.Match;
using FiftyFifty.Scoring;
using UnityEngine;
using UnityEngine.Audio;

namespace FiftyFifty.Ball
{
    /// <summary>
    /// Shows a player what their punch is doing. Sits on the board next to its BallHandler.
    ///
    ///   - Reach ring: a thin ring on the floor under the ball, in this player's side colour,
    ///     whenever pressing punch right now would hit the ball or strip it. Both players can
    ///     have a ring at once, so each looks for their own colour.
    ///   - Hit burst: a small spark burst at the ball, in the side colour, when a punch connects.
    ///   - Swing sound: plays on every swing, hit or miss. Empty until a clip is given.
    ///
    /// The swing animation is RiderSwing, on the character model. Looks and sound only; nothing
    /// here changes what a punch does.
    /// </summary>
    [RequireComponent(typeof(BallHandler))]
    public class PunchFeedback : MonoBehaviour
    {
        [Header("Colour")]
        [Tooltip("Use the side colour from the MatchDirector (blue for A, orange for B). Off: use Colour below.")]
        public bool UseSideColour = true;

        [Tooltip("The colour when Use Side Colour is off, or when the scene has no MatchDirector.")]
        public Color Colour = new(0.3f, 0.55f, 1f);

        [Header("Reach ring")]
        public bool ShowRing = true;

        [Tooltip("Ring radius in metres, measured from the ball's centre. Give the two players " +
                 "different sizes so both rings can be seen when both are in reach.")]
        public float RingRadius = 0.75f;

        [Tooltip("Ring line thickness in metres.")]
        public float RingWidth = 0.06f;

        [Tooltip("Brightness of the ring: 1 is the plain side colour, higher is brighter.")]
        [Range(0.2f, 3f)] public float RingBrightness = 1.3f;

        [Tooltip("Height above the floor the ring floats at, so it never flickers into the ground.")]
        public float RingLift = 0.03f;

        [Tooltip("Furthest below the ball, in metres, the floor is looked for. The ring hides when the ball is higher than this.")]
        public float RingMaxDrop = 6f;

        [Tooltip("Vertex-coloured material for the ring and the burst. Confetti.mat; set by the menu.")]
        public Material Material;

        [Header("Hit burst")]
        public bool ShowBurst = true;

        [Tooltip("Sparks per hit. Small is the point.")]
        public int BurstCount = 10;

        [Tooltip("How fast the sparks fly out, m/s.")]
        public float BurstSpeed = 3f;

        [Header("Swing sound")]
        [Tooltip("Played on every swing, hit or miss. Leave empty for silence; one is picked at random.")]
        public AudioClip[] SwingClips;

        [Range(0f, 1f)] public float SwingVolume = 0.8f;

        [Tooltip("Mixer group for the swing sound.")]
        public AudioMixerGroup Output;

        private const int RingSegments = 48;

        private static readonly int BrightnessId = Shader.PropertyToID("_Brightness");

        private BallHandler _handler;
        private LineRenderer _ring;
        private MaterialPropertyBlock _block;
        private Color _side;
        private float _builtRadius = -1f;

        private void Awake()
        {
            _handler = GetComponent<BallHandler>();
        }

        private void Start()
        {
            _side = Colour;

            var bank = GetComponent<PlayerBank>();
            var director = FindFirstObjectByType<MatchDirector>();

            if (UseSideColour && director != null)
            {
                _side = bank != null && bank.Side == Side.B ? director.SideBColor : director.SideAColor;
            }

            BuildRing();
        }

        private void OnEnable()
        {
            if (_handler == null)
            {
                _handler = GetComponent<BallHandler>();
            }

            _handler.Swung += OnSwung;
            _handler.Struck += OnStruck;
        }

        private void OnDisable()
        {
            _handler.Swung -= OnSwung;
            _handler.Struck -= OnStruck;

            if (_ring != null)
            {
                _ring.enabled = false;
            }
        }

        private void OnDestroy()
        {
            if (_ring != null)
            {
                Destroy(_ring.gameObject);
            }
        }

        private void OnSwung()
        {
            SplitScreenAudio.PlayAt(SwingClips, transform.position, SwingVolume, group: Output);
        }

        private void OnStruck(Vector3 at)
        {
            if (ShowBurst)
            {
                ItemLook.Burst(at, _side, BurstCount, BurstSpeed, Material);
            }
        }

        private void LateUpdate()
        {
            if (_ring == null)
            {
                return;
            }

            BallController ball = _handler.Ball;
            float floorY = 0f;
            bool show = ShowRing && ball != null && _handler.PunchWouldConnect && FloorUnder(ball, out floorY);

            _ring.enabled = show;

            if (!show)
            {
                return;
            }

            if (!Mathf.Approximately(_builtRadius, RingRadius))
            {
                Shape(RingRadius);
            }

            _ring.transform.position = new Vector3(ball.Position.x, floorY + RingLift, ball.Position.z);
            _ring.widthMultiplier = RingWidth;
            _ring.startColor = _side;
            _ring.endColor = _side;

            _block ??= new MaterialPropertyBlock();
            _block.SetFloat(BrightnessId, RingBrightness);
            _ring.SetPropertyBlock(_block);
        }

        private void Shape(float radius)
        {
            for (int i = 0; i < RingSegments; i++)
            {
                float a = i * Mathf.PI * 2f / RingSegments;
                _ring.SetPosition(i, new Vector3(Mathf.Cos(a) * radius, Mathf.Sin(a) * radius, 0f));
            }

            _builtRadius = radius;
        }

        /// <summary>The floor height under the ball, ignoring the ball itself and trigger volumes.</summary>
        private bool FloorUnder(BallController ball, out float y)
        {
            Vector3 from = ball.Position;
            RaycastHit[] hits = Physics.RaycastAll(from, Vector3.down, RingMaxDrop + ball.Radius, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            y = 0f;
            float best = float.MaxValue;

            foreach (RaycastHit hit in hits)
            {
                if (hit.collider.attachedRigidbody != null)
                {
                    // The ball, a board, a rider: moving bodies, not the floor.
                    continue;
                }

                if (hit.distance < best)
                {
                    best = hit.distance;
                    y = hit.point.y;
                }
            }

            return best < float.MaxValue;
        }

        private void BuildRing()
        {
            var go = new GameObject($"{name} Reach Ring");
            _ring = go.AddComponent<LineRenderer>();
            _ring.useWorldSpace = false;
            _ring.loop = true;
            _ring.positionCount = RingSegments;
            _ring.alignment = LineAlignment.TransformZ;
            _ring.sharedMaterial = Material;
            _ring.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _ring.receiveShadows = false;
            _ring.enabled = false;

            // Flat on the floor: the line faces up.
            go.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            Shape(RingRadius);
        }
    }
}
