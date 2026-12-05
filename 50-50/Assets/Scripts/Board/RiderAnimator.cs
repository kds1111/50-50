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

        [Tooltip("Moving on the ground.")]
        public string RideState = "skate";

        [Tooltip("In the air, no trick running.")]
        public string AirState = "skate-air";

        [Tooltip("In the air with a named trick running.")]
        public string TrickState = "skate-grab";

        [Tooltip("On a rail or ledge.")]
        public string GrindState = "skate-stand";

        [Tooltip("Knocked down after a bail.")]
        public string KnockedDownState = "fall";

        [Tooltip("Speed, m/s, above which a board on the ground counts as riding rather than standing.")]
        public float RideSpeed = 1.5f;

        [Tooltip("Seconds one animation takes to blend into the next.")]
        public float BlendSeconds = 0.15f;

        private Animator _animator;
        private BoardController _board;
        private BoardGrindController _grind;
        private BoardTrickController _tricks;
        private string _playing;

        private void Awake()
        {
            _animator = GetComponent<Animator>();
            _animator.applyRootMotion = false;
            _board = GetComponentInParent<BoardController>();
            _grind = GetComponentInParent<BoardGrindController>();
            _tricks = GetComponentInParent<BoardTrickController>();
        }

        private void OnEnable() => _playing = null;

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
            else if (_grind != null && _grind.Grinding)
            {
                wanted = GrindState;
            }
            else if (!_board.Grounded)
            {
                wanted = _tricks != null && _tricks.InNamedTrick ? TrickState : AirState;
            }
            else
            {
                wanted = _board.Speed > RideSpeed ? RideState : StandState;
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
