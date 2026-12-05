using FiftyFifty.Ball;
using FiftyFifty.Board;
using FiftyFifty.Board.Grinds;
using FiftyFifty.Board.Tricks;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.Serialization;

namespace FiftyFifty.Audio
{
    /// <summary>
    /// What a board sounds like. Sits on the board, next to the controller, and is cloned with
    /// it for player two, clips and all.
    ///
    /// Listens and never touches: the jump, the touchdown, a landed trick and a bail arrive as
    /// events; the hover (idle and moving), a slide and a grind are loops whose volume follows the board's state,
    /// read in Update. A crash into a wall or a bump with the other board comes from the board's
    /// own collisions. Every sound goes through SplitScreenAudio, so both players hear both boards
    /// from their own view.
    ///
    /// Every clip may be left empty: that sound is simply not made. Clips can be dropped in
    /// while playing.
    /// </summary>
    [RequireComponent(typeof(BoardController))]
    public class BoardAudio : MonoBehaviour
    {
        [Header("Mixer")]
        [Tooltip("Mixer group these sounds play through. Empty uses Split Screen Audio's Output.")]
        public AudioMixerGroup Output;

        [Header("Hover")]
        [Tooltip("The board hovering in place, not moving. Loops; fades out as the board picks up " +
                 "speed, handing over to the moving hover.")]
        public AudioClip HoverIdleLoop;

        [Range(0f, 1f)] public float HoverIdleVolume = 0.5f;

        [Tooltip("The board hovering on the move. Loops; volume and pitch rise with speed. Keeps " +
                 "playing in the air.")]
        [FormerlySerializedAs("RollLoop")] public AudioClip HoverMoveLoop;

        [FormerlySerializedAs("RollVolume")]
        [Range(0f, 1f)] public float HoverMoveVolume = 0.6f;

        [Tooltip("Speed, m/s, at which the moving hover is at full volume and top pitch, and the " +
                 "idle hover has faded out. Around the board's top speed.")]
        [FormerlySerializedAs("RollFullSpeed")] public float HoverFullSpeed = 12f;

        [Tooltip("Played once as the board starts moving from a standstill, as the moving hover " +
                 "comes in. One picked at random.")]
        public AudioClip[] HoverStartClips;

        [Range(0f, 1f)] public float HoverStartVolume = 0.8f;

        [Tooltip("Speed, m/s, the board must pass for the start sound to play.")]
        public float HoverStartSpeed = 1.5f;

        [Tooltip("Speed, m/s, the board must drop back under before the start sound can play " +
                 "again. Keep it below Hover Start Speed, or hovering around that speed repeats it.")]
        public float HoverStopSpeed = 0.5f;

        [Tooltip("Pitch multiplier of the moving hover when barely moving. 1 is the clip as recorded.")]
        [FormerlySerializedAs("RollPitchSlow")] public float HoverPitchSlow = 0.8f;

        [Tooltip("Pitch multiplier of the moving hover at Hover Full Speed.")]
        [FormerlySerializedAs("RollPitchFast")] public float HoverPitchFast = 1.25f;

        [Tooltip("Both hover loops are scaled by this while airborne. 1: no change in the air. " +
                 "0: silent in the air.")]
        [Range(0f, 1f)] public float HoverAirVolume = 0.5f;

        [Header("Slide")]
        [Tooltip("Wheels scrubbing sideways: a powerslide or a crooked landing. Loops.")]
        public AudioClip SlideLoop;

        [Range(0f, 1f)] public float SlideVolume = 0.7f;

        [Tooltip("Speed, m/s, at which a slide is at full volume. Slower slides are quieter.")]
        public float SlideFullSpeed = 8f;

        [Header("Grind")]
        [Tooltip("On a rail or ledge, from lock-on until the grind ends. Loops; the hover goes " +
                 "quiet under it.")]
        public AudioClip GrindLoop;

        [Range(0f, 1f)] public float GrindVolume = 0.7f;

        [Tooltip("The clank of locking onto a rail or ledge, as the grind loop starts. One picked " +
                 "at random.")]
        public AudioClip[] GrindStartClips;

        [Range(0f, 1f)] public float GrindStartVolume = 0.8f;

        [Header("Crash and bump")]
        [Tooltip("Running into a wall, a rail end or anything else that does not move. One picked " +
                 "at random; louder the harder the hit.")]
        public AudioClip[] CrashClips;

        [Range(0f, 1f)] public float CrashVolume = 1f;

        [Tooltip("Running into the other player's board. One picked at random; louder the harder " +
                 "the hit.")]
        public AudioClip[] BumpClips;

        [Range(0f, 1f)] public float BumpVolume = 0.9f;

        [Tooltip("Speed, m/s, straight into the surface, below which a hit is silent. Only the part " +
                 "of the board's speed aimed into the wall counts, so scraping along a wall at full " +
                 "speed is quiet and riding into it head-on is loud.")]
        public float CrashMinSpeed = 4f;

        [Tooltip("Speed, m/s, straight into the surface at which a hit is at full volume.")]
        public float CrashFullSpeed = 14f;

        [Tooltip("Volume of the softest hit that makes a sound, as a fraction of a full one.")]
        [Range(0f, 1f)] public float CrashQuietest = 0.3f;

        [Tooltip("How steep a surface must be to count as a wall, from 0 (any slope, floors " +
                 "included) to 1 (only sheer vertical). Floors and ramps are left to the landing " +
                 "sound.")]
        [Range(0f, 1f)] public float CrashWallSteepness = 0.6f;

        [Tooltip("Seconds after a crash or bump before another can sound, so one hit rattling " +
                 "through several contacts is heard once.")]
        public float CrashCooldown = 0.25f;

        [Header("Jump and land")]
        [Tooltip("The jump (ollie), as the board leaves the ground. One picked at random.")]
        public AudioClip[] PopClips;

        [Range(0f, 1f)] public float PopVolume = 0.8f;

        [Tooltip("Any touchdown, trick or not, louder the longer the air. One picked at random.")]
        public AudioClip[] LandClips;

        [Range(0f, 1f)] public float LandVolume = 0.9f;

        [Tooltip("Seconds in the air below which a touchdown is silent, so bumps and the " +
                 "suspension settling do not clack.")]
        public float LandMinAirTime = 0.15f;

        [Tooltip("Seconds in the air at which a landing is at full volume. Shorter hops are quieter.")]
        public float LandFullAirTime = 0.8f;

        [Tooltip("Volume of the shortest landing that makes a sound, as a fraction of a full one.")]
        [Range(0f, 1f)] public float LandQuietest = 0.35f;

        [Header("Tricks")]
        [Tooltip("A named trick or a spin landed clean, on touchdown. Plain jumps are silent " +
                 "here. One picked at random.")]
        public AudioClip[] TrickLandedClips;

        [Range(0f, 1f)] public float TrickLandedVolume = 0.7f;

        [Tooltip("Bailed: a trick unfinished at touchdown, or a fall from a grind. One picked at " +
                 "random.")]
        public AudioClip[] BailClips;

        [Range(0f, 1f)] public float BailVolume = 0.9f;

        [Header("Loops")]
        [Tooltip("Seconds a loop takes to fade in or out, so starting and stopping never clicks.")]
        public float LoopFade = 0.08f;

        private BoardController _board;
        private BoardGrindController _grind;
        private BoardTrickController _tricks;

        private SplitScreenAudio.Voice _hoverIdle;
        private SplitScreenAudio.Voice _hoverMove;
        private bool _hoverMoving;
        private SplitScreenAudio.Voice _slide;
        private SplitScreenAudio.Voice _grindVoice;
        private bool _wasGrinding;
        private float _lastCrashTime = float.NegativeInfinity;

        private void Awake()
        {
            _board = GetComponent<BoardController>();
            _grind = GetComponent<BoardGrindController>();
            _tricks = GetComponent<BoardTrickController>();
        }

        private void OnEnable()
        {
            _board.Popped += OnPopped;
            _board.TouchedDown += OnTouchedDown;

            if (_tricks != null)
            {
                _tricks.Landed += OnTrickLanded;
                _tricks.Bailed += OnBailed;
            }
        }

        private void OnDisable()
        {
            _board.Popped -= OnPopped;
            _board.TouchedDown -= OnTouchedDown;

            if (_tricks != null)
            {
                _tricks.Landed -= OnTrickLanded;
                _tricks.Bailed -= OnBailed;
            }

            Stop(ref _hoverIdle);
            Stop(ref _hoverMove);
            Stop(ref _slide);
            Stop(ref _grindVoice);
        }

        private void Update()
        {
            bool grinding = _grind != null && _grind.Grinding;
            bool rolling = _board.Grounded && !grinding;
            float speed = _board.Speed;
            float pace = Mathf.Clamp01(speed / Mathf.Max(0.01f, HoverFullSpeed));

            // The hover hums on the ground and in the air alike, quieter in the air. Only a grind
            // takes it over: the rail is what the board is riding then.
            float hover = grinding ? 0f : _board.Grounded ? 1f : HoverAirVolume;
            Drive(ref _hoverIdle, HoverIdleLoop, hover * HoverIdleVolume * (1f - pace), 1f);
            Drive(ref _hoverMove, HoverMoveLoop, hover * HoverMoveVolume * pace, Mathf.Lerp(HoverPitchSlow, HoverPitchFast, pace));

            // Two thresholds, so a board idling near one speed does not fire it over and over.
            if (!_hoverMoving && speed > HoverStartSpeed && !grinding)
            {
                _hoverMoving = true;
                SplitScreenAudio.PlayAt(HoverStartClips, transform.position, HoverStartVolume * hover, group: Output);
            }
            else if (_hoverMoving && speed < HoverStopSpeed)
            {
                _hoverMoving = false;
            }

            float slide = rolling && _board.Sliding ? SlideVolume * Mathf.Clamp01(speed / Mathf.Max(0.01f, SlideFullSpeed)) : 0f;
            Drive(ref _slide, SlideLoop, slide, 1f);

            Drive(ref _grindVoice, GrindLoop, grinding ? GrindVolume : 0f, 1f);

            if (grinding && !_wasGrinding)
            {
                SplitScreenAudio.PlayAt(GrindStartClips, transform.position, GrindStartVolume, group: Output);
            }

            _wasGrinding = grinding;
        }

        /// <summary>
        /// A hit on the board's body. Walls and the other board sound; the ball has its own bounce,
        /// and floors are left to the landing. Raised inside the physics step, like the events
        /// below.
        /// </summary>
        private void OnCollisionEnter(Collision collision)
        {
            if (Time.time - _lastCrashTime < CrashCooldown || collision.contactCount == 0)
            {
                return;
            }

            Rigidbody other = collision.rigidbody;

            if (other != null && other.TryGetComponent(out BallController _))
            {
                return;
            }

            ContactPoint contact = collision.GetContact(0);
            Vector3 normal = contact.normal;
            bool board = other != null && other.TryGetComponent(out BoardController _);

            // Both boards hear the same bump. Only one of them plays it.
            if (board && other.gameObject.GetInstanceID() < gameObject.GetInstanceID())
            {
                return;
            }

            // A floor or ramp pushes up; a wall pushes sideways. Boards are bumped from any angle.
            if (!board && Mathf.Abs(normal.y) > 1f - CrashWallSteepness)
            {
                return;
            }

            float into = Mathf.Abs(Vector3.Dot(collision.relativeVelocity, normal));

            if (into < CrashMinSpeed)
            {
                return;
            }

            _lastCrashTime = Time.time;
            float weight = Mathf.InverseLerp(CrashMinSpeed, Mathf.Max(CrashMinSpeed + 0.01f, CrashFullSpeed), into);
            float volume = Mathf.Lerp(CrashQuietest, 1f, weight);

            if (board)
            {
                SplitScreenAudio.PlayAt(BumpClips, contact.point, BumpVolume * volume, group: Output);
            }
            else
            {
                SplitScreenAudio.PlayAt(CrashClips, contact.point, CrashVolume * volume, group: Output);
            }
        }

        /// <summary>
        /// Keeps a loop playing the current clip and eases it toward the wanted volume. Swapping
        /// the clip in the Inspector restarts it with the new one.
        /// </summary>
        private void Drive(ref SplitScreenAudio.Voice voice, AudioClip clip, float volume, float pitch)
        {
            if (voice != null && voice.PlayingClip != clip)
            {
                Stop(ref voice);
            }

            if (voice == null)
            {
                voice = SplitScreenAudio.StartLoop(clip, transform, group: Output);

                if (voice == null)
                {
                    return;
                }
            }

            voice.Group = Output;

            float rate = LoopFade <= 0f ? 1f : Time.deltaTime / LoopFade;
            voice.Volume = Mathf.MoveTowards(voice.Volume, volume, rate);
            voice.Pitch = pitch;
        }

        private static void Stop(ref SplitScreenAudio.Voice voice)
        {
            voice?.Stop();
            voice = null;
        }

        // The events below are raised inside the physics step, so they place the sound at the
        // physics pose: the transform there is the rendered one.

        private void OnPopped()
        {
            SplitScreenAudio.PlayAt(PopClips, _board.Body.position, PopVolume, group: Output);
        }

        private void OnTouchedDown(float airTime)
        {
            if (airTime < LandMinAirTime)
            {
                return;
            }

            float weight = Mathf.InverseLerp(LandMinAirTime, Mathf.Max(LandMinAirTime + 0.01f, LandFullAirTime), airTime);
            SplitScreenAudio.PlayAt(LandClips, _board.Body.position, LandVolume * Mathf.Lerp(LandQuietest, 1f, weight), group: Output);
        }

        private void OnTrickLanded(TrickLanding landing)
        {
            if (landing.Trick == null && landing.SpinHalfTurns == 0)
            {
                return;
            }

            SplitScreenAudio.PlayAt(TrickLandedClips, _board.Body.position, TrickLandedVolume, group: Output);
        }

        private void OnBailed()
        {
            SplitScreenAudio.PlayAt(BailClips, _board.Body.position, BailVolume, group: Output);
        }
    }
}
