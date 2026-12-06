using System.Collections.Generic;
using FiftyFifty.Audio;
using FiftyFifty.Ball;
using FiftyFifty.Board;
using FiftyFifty.Board.Grinds;
using FiftyFifty.CameraRig;
using FiftyFifty.Scoring;
using UnityEngine;
using UnityEngine.Audio;

namespace FiftyFifty.Match
{
    /// <summary>
    /// Turns a goal into a portal. A player who skates into it comes out of the paired goal at
    /// the other end, at the same speed, pointing straight out into the pitch. A player carrying
    /// the ball takes the ball with them, so riding it in never scores: the ball still has to be
    /// punched in, and the ball itself never goes through (GoalTargetVolume scores it as before).
    ///
    /// The look is a swirl filling the goal mouth in the defending side's colour, a soft light
    /// on the floor, and a bright flare with a shake when a goal goes in.
    ///
    /// Sits on the goal's trigger volume, next to its GoalTargetVolume. Added to both goals and
    /// paired by 50-50 > Make Goals Into Portals.
    /// </summary>
    [RequireComponent(typeof(BoxCollider))]
    public class GoalPortal : MonoBehaviour
    {
        [Header("Teleport")]
        [Tooltip("The goal a player comes out of. Each goal's Exit is the other goal.")]
        public GoalPortal Exit;

        [Tooltip("Off: players bounce off the goal as before. Goals still score either way.")]
        public bool TeleportPlayers = true;

        [Tooltip("How far in front of this goal's mouth a player comes out when this is the " +
                 "exit, metres. Too small and they clip the posts.")]
        public float ExitDistance = 1.5f;

        [Tooltip("Slowest a player comes out, m/s, so a player who crawls in still clears the " +
                 "mouth. Faster than this, they keep their own speed.")]
        public float MinExitSpeed = 3f;

        [Tooltip("How far from either post the exit point is kept, metres, so a player who went in " +
                 "at the very edge does not come out inside a post.")]
        public float EdgeMargin = 0.6f;

        [Tooltip("Keep the player's up or down speed through the portal. Off: they come out level.")]
        public bool KeepVerticalSpeed = true;

        [Tooltip("Seconds after going through during which neither goal sends that player again.")]
        public float CooldownSeconds = 0.5f;

        [Tooltip("Tick this if players are sent when they ride OUT of the goal instead of in: " +
                 "the goal faces the other way from the usual build. The yellow gizmo arrow " +
                 "points into the goal.")]
        public bool IntoGoalIsBackward;

        [Header("Teleport sound")]
        public AudioClip[] TeleportClips;
        [Range(0f, 1f)] public float TeleportVolume = 0.8f;
        public AudioMixerGroup Output;

        [Header("Look")]
        [Tooltip("Draw the swirl and light. Off: the goal looks like a plain goal but still teleports.")]
        public bool ShowPortal = true;

        [Tooltip("The swirl material (FiftyFifty/Portal Swirl shader).")]
        public Material SwirlMaterial;

        [Tooltip("Colour the portal in the defending side's colour, from the MatchDirector. " +
                 "Off: use Portal Colour below.")]
        public bool UseDefendingSideColour = true;

        public Color PortalColour = new(0.3f, 0.55f, 1f);

        [Tooltip("How bright the swirl glows.")]
        public float Glow = 2.2f;

        [Tooltip("How fast the swirl turns.")]
        public float SpinSpeed = 1.5f;

        [Tooltip("How see-through the swirl is, 0 to 1. Lower shows more of the wall behind.")]
        [Range(0f, 1f)] public float Opacity = 0.9f;

        [Tooltip("Brightness of the coloured light the portal casts on the floor. 0 turns it off.")]
        public float LightIntensity = 3f;

        [Tooltip("How far that light reaches, metres.")]
        public float LightRange = 9f;

        [Header("Flare (on a goal)")]
        [Tooltip("Seconds the flare takes to fade after a goal.")]
        public float FlareSeconds = 1.2f;

        [Tooltip("How far the swirl shakes at the start of the flare, metres.")]
        public float FlareShake = 0.12f;

        [Tooltip("How much brighter the light gets at the peak of a flare. 3 = four times as bright.")]
        public float FlareLightBoost = 3f;

        [Tooltip("How strongly the portal pulses when a player goes through it, 0 to 1. 0 = no pulse.")]
        [Range(0f, 1f)] public float TeleportPulse = 0.35f;

        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int GlowId = Shader.PropertyToID("_Glow");
        private static readonly int SpeedId = Shader.PropertyToID("_Speed");
        private static readonly int AspectId = Shader.PropertyToID("_Aspect");
        private static readonly int FlareId = Shader.PropertyToID("_Flare");
        private static readonly int OpacityId = Shader.PropertyToID("_Opacity");

        private readonly Dictionary<BoardController, float> _cooldowns = new();
        private readonly List<BoardController> _expired = new();
        private BoxCollider _box;
        private GoalTargetVolume _goal;
        private MeshRenderer _swirl;
        private Vector3 _swirlHome;
        private Light _light;
        private MaterialPropertyBlock _block;
        private Color _colour;
        private float _flare;

        /// <summary>The goal mouth in world space, measured from this goal's trigger box.</summary>
        public Mouth Measure() => Mouth.Of(Box, IntoGoalIsBackward);

        private BoxCollider Box => _box != null ? _box : _box = GetComponent<BoxCollider>();

        /// <summary>The colour the portal is drawn in.</summary>
        public Color Colour => _colour;

        /// <summary>A flash and shake, 0 to 1. A goal is 1; a player going through is TeleportPulse.</summary>
        public void Flare(float strength = 1f)
        {
            _flare = Mathf.Max(_flare, Mathf.Clamp01(strength));
        }

        private void Awake()
        {
            _goal = GetComponent<GoalTargetVolume>();
            _block = new MaterialPropertyBlock();

            if (ShowPortal && SwirlMaterial != null)
            {
                BuildLook();
            }
        }

        private void OnEnable() => GoalTargetVolume.Scored += OnScored;

        private void OnDisable() => GoalTargetVolume.Scored -= OnScored;

        private void Start()
        {
            _colour = PortalColour;
            var director = FindFirstObjectByType<MatchDirector>();

            if (UseDefendingSideColour && director != null && _goal != null)
            {
                _colour = _goal.DefendedBy == Side.A ? director.SideAColor : director.SideBColor;
            }

            if (_light != null)
            {
                _light.color = _colour;
            }

            ApplyLook();
        }

        private void OnScored(GoalTargetVolume goal)
        {
            if (goal == _goal)
            {
                Flare(1f);
            }
        }

        private void OnTriggerEnter(Collider other)
        {
            if (!TeleportPlayers || Exit == null || Exit == this)
            {
                return;
            }

            var board = other.GetComponentInParent<BoardController>();

            if (board == null || board.Body == null || _cooldowns.ContainsKey(board))
            {
                return;
            }

            Mouth entry = Measure();
            Vector3 velocity = board.Body.linearVelocity;
            Vector3 flat = Vector3.ProjectOnPlane(velocity, Vector3.up);

            // Only a player heading in. One drifting backwards out of the net is left alone.
            if (Vector3.Dot(flat, entry.Into) <= 0f)
            {
                return;
            }

            Send(board, entry, velocity, flat);
        }

        private void Send(BoardController board, Mouth entry, Vector3 velocity, Vector3 flat)
        {
            Mouth exit = Exit.Measure();
            Vector3 position = board.Body.position;

            // Where across the mouth and how high: kept, so the player comes out where they went
            // in, as they see it (their left stays their left).
            Vector3 fromMouth = position - entry.Centre;
            float across = Vector3.Dot(fromMouth, entry.Right);
            float height = Mathf.Max(0f, position.y - entry.BottomY);
            float halfWidth = Mathf.Max(0f, (exit.Width * 0.5f) - EdgeMargin);
            across = Mathf.Clamp(across, -halfWidth, halfWidth);
            height = Mathf.Min(height, Mathf.Max(0f, exit.Height - 0.5f));

            Vector3 outward = -exit.Into;
            Vector3 travellerRight = Vector3.Cross(Vector3.up, outward).normalized;
            Vector3 landing = exit.Centre + (travellerRight * across) + (outward * Exit.ExitDistance);
            landing.y = exit.BottomY + height;

            // Turn the board by however far its travel has to turn to point out of the exit, so
            // a player riding fakie or spinning comes out still fakie or spinning.
            Vector3 travel = flat.sqrMagnitude > 0.0001f ? flat : entry.Into;
            float yawDelta = Vector3.SignedAngle(travel, outward, Vector3.up);
            float speed = Mathf.Max(flat.magnitude, MinExitSpeed);
            Vector3 exitVelocity = (outward * speed) + (KeepVerticalSpeed ? Vector3.up * velocity.y : Vector3.zero);

            var grinds = board.GetComponent<BoardGrindController>();

            if (grinds != null && grinds.Grinding)
            {
                grinds.CancelForKickoff();
            }

            board.Teleport(landing, yawDelta, exitVelocity);

            var handler = board.GetComponent<BallHandler>();

            if (handler != null && handler.Carrying && handler.Ball != null)
            {
                handler.Ball.TeleportCarried(handler.CarryWorldPoint);
            }

            foreach (BoardChaseCamera cam in FindObjectsByType<BoardChaseCamera>(FindObjectsSortMode.None))
            {
                if (cam.Target != null && (cam.Target == board.transform || cam.Target.IsChildOf(board.transform)))
                {
                    cam.SnapToTarget();
                }
            }

            _cooldowns[board] = CooldownSeconds;
            Exit._cooldowns[board] = CooldownSeconds;
            Flare(TeleportPulse);
            Exit.Flare(TeleportPulse);
            SplitScreenAudio.PlayAt(TeleportClips, landing, TeleportVolume, 1f, Output);
        }

        // Counted down on the simulation step, like the goal's own lockout (#26).
        private void FixedUpdate()
        {
            if (_cooldowns.Count == 0)
            {
                return;
            }

            _expired.Clear();

            foreach (BoardController board in new List<BoardController>(_cooldowns.Keys))
            {
                float left = _cooldowns[board] - Time.fixedDeltaTime;

                if (left <= 0f || board == null)
                {
                    _expired.Add(board);
                }
                else
                {
                    _cooldowns[board] = left;
                }
            }

            foreach (BoardController board in _expired)
            {
                _cooldowns.Remove(board);
            }
        }

        private void Update()
        {
            if (_flare <= 0f)
            {
                return;
            }

            _flare = FlareSeconds > 0f ? Mathf.Max(0f, _flare - (Time.deltaTime / FlareSeconds)) : 0f;
            ApplyLook();
        }

        private void BuildLook()
        {
            Vector3 size = Box.size;
            Vector3 localInto = new(0f, 0f, IntoGoalIsBackward ? -1f : 1f);

            var swirl = new GameObject("Portal Swirl");
            swirl.transform.SetParent(transform, false);
            // A little inside the mouth, so the posts frame it.
            _swirlHome = Box.center - (localInto * ((size.z * 0.5f) - 0.05f));
            swirl.transform.localPosition = _swirlHome;
            swirl.AddComponent<MeshFilter>().sharedMesh = Quad(size.x, size.y);
            _swirl = swirl.AddComponent<MeshRenderer>();
            _swirl.sharedMaterial = SwirlMaterial;
            _swirl.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _swirl.receiveShadows = false;

            if (LightIntensity > 0f)
            {
                var glow = new GameObject("Portal Light");
                glow.transform.SetParent(transform, false);
                glow.transform.localPosition = _swirlHome - (localInto * 1.2f);
                _light = glow.AddComponent<Light>();
                _light.type = LightType.Point;
                _light.range = LightRange;
                _light.shadows = LightShadows.None;
            }
        }

        private void ApplyLook()
        {
            if (_swirl != null)
            {
                _block.SetColor(ColorId, _colour);
                _block.SetFloat(GlowId, Glow);
                _block.SetFloat(SpeedId, SpinSpeed);
                _block.SetFloat(AspectId, Box.size.y > 0f ? Box.size.x / Box.size.y : 1f);
                _block.SetFloat(FlareId, _flare);
                _block.SetFloat(OpacityId, Opacity);
                _swirl.SetPropertyBlock(_block);

                Vector2 shake = Random.insideUnitCircle * (FlareShake * _flare * _flare);
                _swirl.transform.localPosition = _swirlHome + new Vector3(shake.x, shake.y, 0f);
            }

            if (_light != null)
            {
                _light.intensity = LightIntensity * (1f + (FlareLightBoost * _flare));
            }
        }

        /// <summary>A width-by-height quad in the local XY plane, centred. Seen from both sides by the shader.</summary>
        internal static Mesh Quad(float width, float height)
        {
            float w = width * 0.5f;
            float h = height * 0.5f;
            var mesh = new Mesh { name = "Portal Quad" };
            mesh.vertices = new[] { new Vector3(-w, -h, 0f), new Vector3(w, -h, 0f), new Vector3(-w, h, 0f), new Vector3(w, h, 0f) };
            mesh.uv = new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f) };
            mesh.triangles = new[] { 0, 2, 1, 2, 3, 1 };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private void OnDrawGizmosSelected()
        {
            Mouth mouth = Measure();
            Gizmos.color = Color.yellow;
            Vector3 middle = mouth.Centre + (Vector3.up * (mouth.Height * 0.5f));
            Gizmos.DrawLine(middle, middle + (mouth.Into * 2f));
            Gizmos.DrawSphere(middle + (mouth.Into * 2f), 0.15f);

            if (Exit != null)
            {
                Gizmos.color = Color.magenta;
                Gizmos.DrawLine(middle, Exit.Measure().Centre + (Vector3.up * (mouth.Height * 0.5f)));
            }
        }

        /// <summary>
        /// A goal mouth in world space: the front face of the goal's trigger box. Centre is the
        /// middle of its bottom edge; Into points into the net; Right is across, seen from the pitch.
        /// </summary>
        public readonly struct Mouth
        {
            public readonly Vector3 Centre;
            public readonly Vector3 Into;
            public readonly Vector3 Right;
            public readonly float Width;
            public readonly float Height;
            public float BottomY => Centre.y;

            private Mouth(Vector3 centre, Vector3 into, Vector3 right, float width, float height)
            {
                Centre = centre;
                Into = into;
                Right = right;
                Width = width;
                Height = height;
            }

            public static Mouth Of(BoxCollider box, bool backward)
            {
                Transform t = box.transform;
                Vector3 scale = t.lossyScale;
                Vector3 localInto = new(0f, 0f, backward ? -1f : 1f);
                Vector3 localCentre = box.center - (localInto * (box.size.z * 0.5f)) - new Vector3(0f, box.size.y * 0.5f, 0f);

                Vector3 into = Vector3.ProjectOnPlane(t.TransformDirection(localInto), Vector3.up).normalized;
                Vector3 right = Vector3.Cross(Vector3.up, into).normalized;

                return new Mouth(
                    t.TransformPoint(localCentre),
                    into,
                    right,
                    Mathf.Abs(box.size.x * scale.x),
                    Mathf.Abs(box.size.y * scale.y));
            }
        }
    }
}
