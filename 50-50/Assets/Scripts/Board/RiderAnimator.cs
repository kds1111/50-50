using FiftyFifty.Board.Grinds;
using FiftyFifty.Board.Tricks;
using UnityEngine;

namespace FiftyFifty.Board
{
    /// <summary>
    /// Plays the rider's animation to match what the board is doing: standing, riding, in the
    /// air, in a trick, grinding, knocked down. Sits on a character model under the board, next
    /// to its Animator.
    ///
    /// Reads the board and never touches it. Each field names an Animator state; leave one empty
    /// and that situation keeps whatever was playing.
    /// </summary>
    [RequireComponent(typeof(Animator))]
    public class RiderAnimator : MonoBehaviour
    {
        [Tooltip("Barely moving on the ground.")]
        public string StandState = "skate-stand";

        [Tooltip("Moving on the ground and pushing: the throttle is held.")]
        public string RideState = "skate";

        [Tooltip("Moving on the ground without the throttle: rolling along, no pushing.")]
        public string CoastState = "skate-stand";

        [Tooltip("How far the throttle must be pressed, 0 to 1, to count as pushing.")]
        [Range(0f, 1f)] public float ThrottleDeadzone = 0.1f;

        [Tooltip("In the air, no trick running.")]
        public string AirState = "skate-air";

        [Tooltip("In the air with a named trick running.")]
        public string TrickState = "skate-grab";

        [Tooltip("On a rail or ledge.")]
        public string GrindState = "skate-stand";

        [Tooltip("Knocked down after a bail.")]
        public string KnockedDownState = "fall";

        [Tooltip("In the air from a dive (BoardDive).")]
        public string DiveState = "jump";

        [Tooltip("Landed from a dive, waiting to move again.")]
        public string DiveRecoverState = "crouch";

        [Tooltip("Speed, m/s, above which a board on the ground counts as riding rather than standing.")]
        public float RideSpeed = 1.5f;

        [Tooltip("Seconds one animation takes to blend into the next.")]
        public float BlendSeconds = 0.15f;

        [Header("Facing")]
        [Tooltip("Turn the model to face the way the board is travelling (the board's Facing " +
                 "settings decide how quickly). Off: the model faces the board's nose.")]
        public bool FaceTravel = true;

        [Tooltip("Degrees added to the model's facing, if the model itself is built facing another way.")]
        public float ModelYawOffset;

        [Tooltip("Extra smoothing on screen, per second, so the turn looks smooth between physics " +
                 "steps. Higher = tighter to the physics.")]
        public float VisualSmoothing = 20f;

        private Animator _animator;
        private BoardController _board;
        private BoardGrindController _grind;
        private BoardTrickController _tricks;
        private BoardDive _dive;
        private string _playing;
        private float _yaw;

        private void Awake()
        {
            _animator = GetComponent<Animator>();
            _animator.applyRootMotion = false;
            _board = GetComponentInParent<BoardController>();
            _grind = GetComponentInParent<BoardGrindController>();
            _tricks = GetComponentInParent<BoardTrickController>();
            _dive = GetComponentInParent<BoardDive>();
        }

        private void OnEnable() => _playing = null;

        /// <summary>
        /// The model's turn on the board: the gap between the way the rider faces and the board's
        /// nose. After the board has moved this frame, so it never lags a frame behind.
        /// </summary>
        private void LateUpdate()
        {
            if (_board == null)
            {
                return;
            }

            float target = (FaceTravel ? Mathf.DeltaAngle(_board.Heading, _board.FacingHeading) : 0f) + ModelYawOffset;
            _yaw = Mathf.LerpAngle(_yaw, target, 1f - Mathf.Exp(-VisualSmoothing * Time.deltaTime));
            transform.localRotation = Quaternion.Euler(0f, _yaw, 0f);
        }

        private void Update()
        {
            if (_board == null)
            {
                return;
            }

            string wanted;

            if (_tricks != null && _tricks.KnockedDown)
            {
                wanted = KnockedDownState;
            }
            else if (_dive != null && _dive.Diving)
            {
                wanted = DiveState;
            }
            else if (_dive != null && _dive.Recovering)
            {
                wanted = DiveRecoverState;
            }
            else if (_grind != null && _grind.Grinding)
            {
                wanted = GrindState;
            }
            else if (!_board.Grounded)
            {
                wanted = _tricks != null && _tricks.InNamedTrick ? TrickState : AirState;
            }
            else if (_board.Speed <= RideSpeed)
            {
                wanted = StandState;
            }
            else
            {
                wanted = _board.LastInput.Throttle > ThrottleDeadzone ? RideState : CoastState;
            }

            if (string.IsNullOrEmpty(wanted) || wanted == _playing)
            {
                return;
            }

            int hash = Animator.StringToHash(wanted);

            if (!_animator.HasState(0, hash))
            {
                return;
            }

            _animator.CrossFadeInFixedTime(hash, _playing == null ? 0f : BlendSeconds);
            _playing = wanted;
        }
    }
}
