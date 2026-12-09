using System.Collections.Generic;
using FiftyFifty.Ball;
using UnityEngine;

namespace FiftyFifty.Board
{
    /// <summary>
    /// An invisible collider that only one kind of thing bumps into:
    ///   - Ball Only: the ramp on top of a quarter pipe's deck that rolls the ball back into play.
    ///     Boards pass through it.
    ///   - Boards Only: a wall above a quarter pipe's lip. The ball passes through it.
    ///
    /// Done with Physics.IgnoreCollision against everything else, re-checked every second so a
    /// player two made at start-up is caught too. These sit on the Ignore Raycast layer, so the
    /// boards' wheel probes, the camera and the reach ring never treat them as ground or wall.
    /// No renderer: nothing is drawn.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class InvisibleBlocker : MonoBehaviour
    {
        public enum Blocks
        {
            BallOnly,
            BoardsOnly,
        }

        [Tooltip("Who bumps into this. Everything else passes through.")]
        public Blocks Only = Blocks.BallOnly;

        private static readonly List<InvisibleBlocker> All = new();
        private static float _nextScan;

        private Collider _collider;
        private readonly HashSet<int> _ignored = new();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            All.Clear();
            _nextScan = 0f;
        }

        private void Awake() => _collider = GetComponent<Collider>();

        private void OnEnable()
        {
            All.Add(this);
            _nextScan = 0f;
        }

        private void OnDisable() => All.Remove(this);

        private void FixedUpdate()
        {
            // One scan per second for all blockers together, run by whichever ticks first.
            if (Time.time < _nextScan)
            {
                return;
            }

            _nextScan = Time.time + 1f;

            var boards = new List<Collider>();
            foreach (BoardController board in FindObjectsByType<BoardController>(FindObjectsSortMode.None))
            {
                boards.AddRange(board.GetComponentsInChildren<Collider>(true));
            }

            var balls = new List<Collider>();
            foreach (BallController ball in FindObjectsByType<BallController>(FindObjectsSortMode.None))
            {
                balls.AddRange(ball.GetComponentsInChildren<Collider>(true));
            }

            foreach (InvisibleBlocker blocker in All)
            {
                blocker.IgnoreAll(blocker.Only == Blocks.BallOnly ? boards : balls);
            }
        }

        private void IgnoreAll(List<Collider> others)
        {
            foreach (Collider other in others)
            {
                if (other != null && _ignored.Add(other.GetInstanceID()))
                {
                    Physics.IgnoreCollision(_collider, other, true);
                }
            }
        }
    }
}
