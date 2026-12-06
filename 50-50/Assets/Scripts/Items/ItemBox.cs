using FiftyFifty.Match;
using FiftyFifty.Scoring;
using UnityEngine;

namespace FiftyFifty.Items
{
    /// <summary>
    /// An item box: a spinning, glowing cube. Ride through it with an empty hand and you get a
    /// random item; it then disappears and comes back after a while. A player who already holds
    /// an item passes straight through and leaves it for someone else.
    ///
    /// The player who is behind on score rolls on the Trailing weights (gentle catch-up); the
    /// homing ball is only in that set by default. Placed by 50-50 > Add Power-Ups To Open Scene;
    /// drag the boxes anywhere afterwards.
    /// </summary>
    [RequireComponent(typeof(SphereCollider))]
    public class ItemBox : MonoBehaviour
    {
        [Tooltip("Seconds before a taken box comes back.")]
        public float RespawnSeconds = 12f;

        [Tooltip("Odds for a player who is level or ahead, in order: freeze gun, landmine, " +
                 "helmet, homing ball. Relative, so 2 is twice as likely as 1.")]
        public float[] NormalWeights = { 45f, 35f, 20f, 0f };

        [Tooltip("Odds for the player who is behind, same order. The homing ball lives here.")]
        public float[] TrailingWeights = { 30f, 25f, 30f, 15f };

        [Tooltip("How close a player must ride to take it, metres.")]
        public float PickupRadius = 1.4f;

        [Header("Look")]
        [Tooltip("The Portal Swirl material.")]
        public Material BoxMaterial;

        public Color BoxColour = new(1f, 0.85f, 0.42f);

        [Tooltip("Size of the cube, metres.")]
        public float BoxSize = 0.9f;

        [Header("Debug (read-only)")]
        [SerializeField] private bool _available = true;
        [SerializeField] private float _respawnRemaining;
        [SerializeField] private ItemKind _lastGiven;

        private MeshRenderer _look;
        private MatchDirector _director;
        private float _popIn = 1f;

        private void Reset()
        {
            var sphere = GetComponent<SphereCollider>();
            sphere.isTrigger = true;
            sphere.radius = PickupRadius;
        }

        private void Awake()
        {
            var sphere = GetComponent<SphereCollider>();
            sphere.isTrigger = true;
            sphere.radius = PickupRadius;

            _look = ItemLook.Glow("Box", PrimitiveType.Cube, transform, BoxMaterial, BoxColour, 2f, 0.9f);

            if (_look != null)
            {
                _look.transform.localScale = Vector3.one * BoxSize;
            }
        }

        private void Start() => _director = FindFirstObjectByType<MatchDirector>();

        private void OnTriggerEnter(Collider other)
        {
            if (!_available)
            {
                return;
            }

            var player = other.GetComponentInParent<PlayerItems>();

            if (player == null || player.Held != ItemKind.None)
            {
                return;
            }

            ItemKind kind = ItemOdds.Pick(Trailing(player.Side) ? TrailingWeights : NormalWeights, Random.value);

            if (!player.Give(kind))
            {
                return;
            }

            _lastGiven = kind;
            _available = false;
            _respawnRemaining = RespawnSeconds;
            GetComponent<SphereCollider>().enabled = false;
            ItemLook.Burst(transform.position, BoxColour, 40, 7f, player.SparkMaterial);

            if (_look != null)
            {
                _look.gameObject.SetActive(false);
            }
        }

        private bool Trailing(Side side)
        {
            if (_director == null)
            {
                return false;
            }

            return ItemOdds.IsTrailing(_director.ScoreFor(side), _director.ScoreFor(GoalRule.Opponent(side)));
        }

        private void FixedUpdate()
        {
            if (_available)
            {
                return;
            }

            _respawnRemaining -= Time.fixedDeltaTime;

            if (_respawnRemaining > 0f)
            {
                return;
            }

            _available = true;
            _popIn = 0f;
            GetComponent<SphereCollider>().enabled = true;

            if (_look != null)
            {
                _look.gameObject.SetActive(true);
            }
        }

        private void Update()
        {
            if (_look == null || !_available)
            {
                return;
            }

            _popIn = Mathf.MoveTowards(_popIn, 1f, Time.deltaTime * 3f);
            Transform t = _look.transform;
            t.localRotation = Quaternion.Euler(25f, Time.time * 90f, 25f);
            t.localPosition = new Vector3(0f, Mathf.Sin(Time.time * 2.2f) * 0.15f, 0f);
            t.localScale = Vector3.one * (BoxSize * Mathf.SmoothStep(0f, 1f, _popIn));
        }

        private void OnDrawGizmos()
        {
            Gizmos.color = BoxColour;
            Gizmos.DrawWireCube(transform.position, Vector3.one * BoxSize);
        }
    }
}
