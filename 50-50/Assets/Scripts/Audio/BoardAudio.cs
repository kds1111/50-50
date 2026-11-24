using FiftyFifty.Board;
using FiftyFifty.Board.Grinds;
using FiftyFifty.Board.Tricks;
using UnityEngine;
using UnityEngine.Serialization;

namespace FiftyFifty.Audio
{
    /// <summary>
    /// What a board sounds like. Sits on the board, next to the controller, and is cloned with
    /// it for player two, clips and all.
    ///
    /// Listens and never touches: the pop, the touchdown, a landed trick and a bail arrive as
    /// events; the hover (idle and moving), a slide and a grind are loops whose volume follows the board's state,
    /// read in Update. Every sound goes through SplitScreenAudio, so both players hear both boards
    /// from their own view.
    ///
    /// Every clip may be left empty: that sound is simply not made. Clips can be dropped in
    /// while playing.
    /// </summary>
    [RequireComponent(typeof(BoardController))]
    public class BoardAudio : MonoBehaviour
    {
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
                 "comes in.")]
        public AudioClip HoverStartClip;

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
        [Tooltip("On a rail or ledge. Loops.")]
        public AudioClip GrindLoop;

        [Range(0f, 1f)] public float GrindVolume = 0.7f;

        [Header("Pop and land")]
        public AudioClip PopClip;

        [Range(0f, 1f)] public float PopVolume = 0.8f;

        public AudioClip LandClip;

        [Range(0f, 1f)] public float LandVolume = 0.9f;

        [Tooltip("Seconds in the air below which a touchdown is silent, so bumps and the " +
                 "suspension settling do not clack.")]
        public float LandMinAirTime = 0.15f;

        [Tooltip("Seconds in the air at which a landing is at full volume. Shorter hops are quieter.")]
        public float LandFullAirTime = 0.8f;

        [Tooltip("Volume of the shortest landing that makes a sound, as a fraction of a full one.")]
        [Range(0f, 1f)] public float LandQuietest = 0.35f;

        [Header("Tricks")]
        [Tooltip("A named trick or a spin landed clean. Plain ollies are silent here.")]
        public AudioClip TrickLandedClip;

        [Range(0f, 1f)] public float TrickLandedVolume = 0.7f;

        [Tooltip("Bailed: the board went down.")]
        public AudioClip BailClip;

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
                SplitScreenAudio.PlayAt(HoverStartClip, transform.position, HoverStartVolume * hover);
            }
            else if (_hoverMoving && speed < HoverStopSpeed)
            {
                _hoverMoving = false;
            }

            float slide = rolling && _board.Sliding ? SlideVolume * Mathf.Clamp01(speed / Mathf.Max(0.01f, SlideFullSpeed)) : 0f;
            Drive(ref _slide, SlideLoop, slide, 1f);

            Drive(ref _grindVoice, GrindLoop, grinding ? GrindVolume : 0f, 1f);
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
                voice = SplitScreenAudio.StartLoop(clip, transform);

                if (voice == null)
                {
                    return;
                }
            }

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
            SplitScreenAudio.PlayAt(PopClip, _board.Body.position, PopVolume);
        }

        private void OnTouchedDown(float airTime)
        {
            if (airTime < LandMinAirTime)
            {
                return;
            }

            float weight = Mathf.InverseLerp(LandMinAirTime, Mathf.Max(LandMinAirTime + 0.01f, LandFullAirTime), airTime);
            SplitScreenAudio.PlayAt(LandClip, _board.Body.position, LandVolume * Mathf.Lerp(LandQuietest, 1f, weight));
        }

        private void OnTrickLanded(TrickLanding landing)
        {
            if (landing.Trick == null && landing.SpinHalfTurns == 0)
            {
                return;
            }

            SplitScreenAudio.PlayAt(TrickLandedClip, _board.Body.position, TrickLandedVolume);
        }

        private void OnBailed()
        {
            SplitScreenAudio.PlayAt(BailClip, _board.Body.position, BailVolume);
        }
    }
}
