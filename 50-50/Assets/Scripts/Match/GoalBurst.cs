using FiftyFifty.Audio;
using FiftyFifty.Ball;
using FiftyFifty.Scoring;
using UnityEngine;
using UnityEngine.Audio;

namespace FiftyFifty.Match
{
    /// <summary>
    /// A confetti burst out of the goal when a goal is scored, in the scoring side's colour with
    /// white and gold mixed in. The portal's flare is GoalPortal's; this is only the confetti and
    /// its pop.
    ///
    /// Sits on the goal's trigger volume, next to its GoalTargetVolume. Added by
    /// 50-50 > Make Goals Into Portals.
    /// </summary>
    [RequireComponent(typeof(GoalTargetVolume))]
    public class GoalBurst : MonoBehaviour
    {
        [Tooltip("Confetti material (FiftyFifty/Confetti shader). Empty: no confetti.")]
        public Material ConfettiMaterial;

        [Tooltip("How many pieces in one burst.")]
        public int Count = 220;

        [Tooltip("Slowest and fastest a piece leaves the goal, m/s.")]
        public Vector2 Speed = new(8f, 16f);

        [Tooltip("How wide the burst spreads, degrees from its centre line.")]
        [Range(0f, 90f)] public float SpreadAngle = 35f;

        [Tooltip("How steeply the burst aims upward, degrees above level. 0 shoots straight out " +
                 "along the floor, 90 straight up.")]
        [Range(0f, 90f)] public float UpAngle = 40f;

        [Tooltip("How high up the goal mouth the burst starts, 0 = floor, 1 = crossbar.")]
        [Range(0f, 1f)] public float StartHeight = 0.4f;

        [Tooltip("Smallest and largest piece, metres.")]
        public Vector2 Size = new(0.12f, 0.26f);

        [Tooltip("Seconds a piece lasts.")]
        public Vector2 Lifetime = new(2.5f, 3.5f);

        [Tooltip("How strongly gravity pulls the pieces down. 1 = normal gravity.")]
        public float Gravity = 0.6f;

        [Tooltip("How much the pieces flutter as they fall.")]
        public float Flutter = 1.5f;

        [Tooltip("How quickly the pieces lose their launch speed and start floating down. 0 = never.")]
        [Range(0f, 1f)] public float AirDrag = 0.08f;

        [Tooltip("The speed, m/s, Air Drag slows the pieces down to.")]
        public float FloatSpeed = 2.5f;

        [Tooltip("Colours mixed in with the scoring side's colour.")]
        public Color[] ExtraColours = { new(1f, 0.95f, 0.86f), new(1f, 0.85f, 0.42f) };

        [Header("Sound")]
        public AudioClip[] PopClips;
        [Range(0f, 1f)] public float PopVolume = 0.8f;
        public AudioMixerGroup Output;

        private GoalTargetVolume _goal;
        private MatchDirector _director;
        private ParticleSystem _confetti;

        private void Awake()
        {
            _goal = GetComponent<GoalTargetVolume>();

            if (ConfettiMaterial != null)
            {
                Build();
            }
        }

        private void Start() => _director = FindFirstObjectByType<MatchDirector>();

        private void OnEnable() => GoalTargetVolume.Scored += OnScored;

        private void OnDisable() => GoalTargetVolume.Scored -= OnScored;

        private void OnScored(GoalTargetVolume goal)
        {
            if (goal != _goal)
            {
                return;
            }

            Vector3 at = _confetti != null ? _confetti.transform.position : transform.position;
            SplitScreenAudio.PlayAt(PopClips, at, PopVolume, 1f, Output);

            if (_confetti == null)
            {
                return;
            }

            Side scorer = GoalRule.Opponent(_goal.DefendedBy);
            Color side = _director == null ? Color.white : scorer == Side.A ? _director.SideAColor : _director.SideBColor;

            ParticleSystem.MainModule main = _confetti.main;
            main.startColor = new ParticleSystem.MinMaxGradient(Palette(side)) { mode = ParticleSystemGradientMode.RandomColor };
            // Play emits nothing by itself (no rate, no bursts); it keeps the pieces simulating.
            _confetti.Play();
            _confetti.Emit(Mathf.Max(0, Count));
        }

        /// <summary>Discrete colours, so each piece is one of them and never a blend between two.</summary>
        private Gradient Palette(Color side)
        {
            int extras = ExtraColours != null ? Mathf.Min(ExtraColours.Length, 6) : 0;
            // The side colour twice, so it is most of the confetti.
            int total = 2 + extras;
            var keys = new GradientColorKey[total];

            for (int i = 0; i < total; i++)
            {
                Color c = i < 2 ? side : ExtraColours[i - 2];
                keys[i] = new GradientColorKey(c, (i + 1f) / total);
            }

            var gradient = new Gradient { mode = GradientMode.Fixed };
            gradient.SetKeys(keys, new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) });
            return gradient;
        }

        private void Build()
        {
            var portal = GetComponent<GoalPortal>();
            GoalPortal.Mouth mouth = portal != null
                ? portal.Measure()
                : GoalPortal.Mouth.Of(GetComponent<BoxCollider>(), false);

            var go = new GameObject("Goal Confetti");
            go.transform.SetParent(transform, false);
            Vector3 outward = -mouth.Into;
            go.transform.position = mouth.Centre + (Vector3.up * (mouth.Height * StartHeight)) + (outward * 0.5f);
            // Slerp by angle: UpAngle degrees of the 90 between level and straight up.
            go.transform.rotation = Quaternion.LookRotation(Vector3.Slerp(outward, Vector3.up, UpAngle / 90f));

            _confetti = go.AddComponent<ParticleSystem>();
            // A new system starts playing its defaults; stop it before changing anything, or
            // setting the duration throws.
            _confetti.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            ParticleSystem.MainModule main = _confetti.main;
            main.duration = 1f;
            main.loop = false;
            main.playOnAwake = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(Lifetime.x, Lifetime.y);
            main.startSpeed = new ParticleSystem.MinMaxCurve(Speed.x, Speed.y);
            main.startSize = new ParticleSystem.MinMaxCurve(Size.x, Size.y);
            main.startRotation3D = true;
            main.startRotationX = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startRotationY = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startRotationZ = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.gravityModifier = Gravity;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = Mathf.Max(Count * 3, 100);

            ParticleSystem.EmissionModule emission = _confetti.emission;
            emission.rateOverTime = 0f;

            ParticleSystem.ShapeModule shape = _confetti.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = SpreadAngle;
            shape.radius = Mathf.Max(0.1f, mouth.Width * 0.25f);

            ParticleSystem.RotationOverLifetimeModule spin = _confetti.rotationOverLifetime;
            spin.enabled = true;
            spin.separateAxes = true;
            spin.x = new ParticleSystem.MinMaxCurve(-8f, 8f);
            spin.y = new ParticleSystem.MinMaxCurve(-8f, 8f);
            spin.z = new ParticleSystem.MinMaxCurve(-8f, 8f);

            ParticleSystem.NoiseModule noise = _confetti.noise;
            noise.enabled = Flutter > 0f;
            noise.strength = Flutter;
            noise.frequency = 0.6f;

            ParticleSystem.LimitVelocityOverLifetimeModule drag = _confetti.limitVelocityOverLifetime;
            drag.enabled = AirDrag > 0f;
            drag.limit = FloatSpeed;
            drag.dampen = AirDrag;

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Mesh;
            renderer.mesh = GoalPortal.Quad(1f, 0.6f);
            renderer.alignment = ParticleSystemRenderSpace.World;
            renderer.sharedMaterial = ConfettiMaterial;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }
    }
}
