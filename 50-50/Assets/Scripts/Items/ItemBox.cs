using FiftyFifty.Match;
using FiftyFifty.UI;
using TMPro;
using FiftyFifty.Scoring;
using UnityEngine;

namespace FiftyFifty.Items
{
    /// <summary>
    /// An item box: a spinning plain yellow cube with a white question mark on every face
    /// (2026-12-10; it was a swirl-textured glow before). Ride through it with an empty hand and you get a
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
        [Tooltip("Seconds a taken box stays gone before it comes back.")]
        public float RespawnSeconds = 25f;

        [Tooltip("Odds for a player who is level or ahead, in order: freeze gun, landmine, " +
                 "helmet, homing ball, goalie, shockwave, magnet, rocket, wall dash. Relative, so 2 is twice " +
                 "as likely as 1. 0 never hands that one out.")]
        public float[] NormalWeights = { 45f, 35f, 20f, 0f, 25f, 25f, 25f, 25f, 25f };

        [Tooltip("Odds for the player who is behind, same order. The homing ball lives here.")]
        public float[] TrailingWeights = { 30f, 25f, 30f, 15f, 30f, 25f, 25f, 20f, 25f };

        [Tooltip("How close a player must ride to take it, metres.")]
        public float PickupRadius = 1.4f;

        [Header("Look")]
        [Tooltip("The box's material (Item Box shader). Empty uses VFX/Resources/Item Box.")]
        public Material LookMaterial;

        public Color BoxColour = new(1f, 0.84f, 0.1f);

        [Tooltip("A question mark on every face.")]
        public bool ShowQuestionMark = true;

        public Color QuestionColour = Color.white;

        [Tooltip("Size of the question mark. About 7 fills most of a face.")]
        [Range(1f, 12f)] public float QuestionSize = 6f;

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
            // Ignore Raycast, like InvisibleBlocker: the board's wheel probes hit triggers, so
            // on the default layer the pickup sphere was something to land on. Triggers on this
            // layer still fire, so the pickup works the same.
            gameObject.layer = 2;

            var sphere = GetComponent<SphereCollider>();
            sphere.isTrigger = true;
            sphere.radius = PickupRadius;

            _look = BuildLook();
        }

        private static readonly int ColorId = Shader.PropertyToID("_Color");

        /// <summary>A plain cube in the box colour, with a question mark on each face.</summary>
        private MeshRenderer BuildLook()
        {
            GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube.name = "Box";

            // Now, not at the end of the frame: a solid collider would be something to ride into.
            DestroyImmediate(cube.GetComponent<Collider>());
            cube.transform.SetParent(transform, false);
            cube.transform.localScale = Vector3.one * BoxSize;

            var renderer = cube.GetComponent<MeshRenderer>();
            Material material = LookMaterial != null ? LookMaterial : Resources.Load<Material>("Item Box");

            if (material != null)
            {
                renderer.sharedMaterial = material;
            }

            var block = new MaterialPropertyBlock();
            block.SetColor(ColorId, BoxColour);
            renderer.SetPropertyBlock(block);

            if (ShowQuestionMark)
            {
                AddQuestionMarks(cube.transform);
            }

            return renderer;
        }

        private void AddQuestionMarks(Transform cube)
        {
            GameUIStyle style = GameUIStyle.Load();
            Vector3[] faces = { Vector3.forward, Vector3.back, Vector3.left, Vector3.right, Vector3.up, Vector3.down };

            foreach (Vector3 face in faces)
            {
                var go = new GameObject("?");
                go.transform.SetParent(cube, false);

                // Just off the face, looking out of it (text reads toward its back, -Z).
                go.transform.localPosition = face * 0.51f;
                go.transform.localRotation = Quaternion.LookRotation(-face, face == Vector3.up || face == Vector3.down ? Vector3.forward : Vector3.up);

                var text = go.AddComponent<TextMeshPro>();

                if (style != null && style.Font != null)
                {
                    text.font = style.Font;
                }

                text.text = "?";
                text.fontSize = QuestionSize;
                text.color = QuestionColour;
                text.alignment = TextAlignmentOptions.Center;
                text.textWrappingMode = TextWrappingModes.NoWrap;
                text.rectTransform.sizeDelta = Vector2.one;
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

            // Full hand, or an item still working (a Helmet on, a Wall Dash laying wall...):
            // ride straight through and leave the box for someone else.
            if (player == null || player.Held != ItemKind.None || player.ItemActive)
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
