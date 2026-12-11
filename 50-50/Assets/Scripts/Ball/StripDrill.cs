using FiftyFifty.Board;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace FiftyFifty.Ball
{
    /// <summary>
    /// A practice tool for stripping: a dummy that stands in the middle of the pitch holding the
    /// ball. Punch it (or dive at it) to knock the ball loose. A few seconds after the ball gets
    /// away, or on the return button, it goes back into the dummy's hands.
    ///
    /// Sits on the dummy, next to its BallHandler (AutoGrab on, no board). Built into
    /// Assets/Scenes/StripTest.unity by 50-50 > Build Strip Test Scene. Not part of a real match.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    [RequireComponent(typeof(BallHandler))]
    public class StripDrill : MonoBehaviour
    {
        [Tooltip("Put the dummy where the ball spawns (the middle of the pitch) when the scene starts.")]
        public bool PlaceAtBallSpawn = true;

        [Tooltip("Stand player one this far from the dummy, behind it, facing it. 0: leave them be.")]
        public float PlayerDistance = 6f;

        [Tooltip("Seconds the ball can be loose before it goes back to the dummy.")]
        public float ReturnSeconds = 3f;

        [Tooltip("Gamepad button that gives the ball back to the dummy now.")]
        public GamepadButton ReturnButton = GamepadButton.DpadRight;

        [Tooltip("Keyboard key that gives the ball back to the dummy now.")]
        public Key ReturnKey = Key.G;

        [Tooltip("Show the strip count at the top of the screen.")]
        public bool ShowReadout = true;

        [Header("Debug (read-only)")]
        [SerializeField] private int _strips;
        [SerializeField] private float _looseFor;

        private BallHandler _handler;
        private bool _wasHolding;
        private bool _returnRequested;

        private void Awake()
        {
            _handler = GetComponent<BallHandler>();
        }

        private void Start()
        {
            BallController ball = _handler.Ball != null ? _handler.Ball : FindFirstObjectByType<BallController>();
            _handler.Ball = ball;

            if (ball == null)
            {
                enabled = false;
                return;
            }

            if (PlaceAtBallSpawn)
            {
                Vector3 spawn = ball.transform.position;
                float floor = Physics.Raycast(spawn + (Vector3.up * 5f), Vector3.down, out RaycastHit hit, 30f, ~0, QueryTriggerInteraction.Ignore)
                    ? hit.point.y
                    : spawn.y;

                // The capsule's middle is a metre up; it never moves after this.
                transform.position = new Vector3(spawn.x, floor + 1f, spawn.z);
            }

            if (PlayerDistance > 0f)
            {
                BoardController board = FindFirstObjectByType<BoardController>();

                if (board != null)
                {
                    // Behind the dummy, so the first approach is the hard one: the ball is on
                    // the far side of its body.
                    Vector3 spot = transform.position - (transform.forward * PlayerDistance);
                    spot.y = transform.position.y - 0.5f;
                    float heading = Mathf.Atan2(transform.forward.x, transform.forward.z) * Mathf.Rad2Deg;
                    board.RespawnAt(spot, heading);
                }
            }

            GiveBack();
        }

        private void Update()
        {
            Gamepad pad = Gamepad.current;
            Keyboard keys = Keyboard.current;

            if ((pad != null && pad[ReturnButton].wasPressedThisFrame)
                || (keys != null && ReturnKey != Key.None && keys[ReturnKey].wasPressedThisFrame))
            {
                _returnRequested = true;
            }
        }

        private void FixedUpdate()
        {
            BallController ball = _handler.Ball;
            bool holding = ball.Holder == _handler;

            if (_wasHolding && !holding)
            {
                _strips++;
            }

            _wasHolding = holding;
            _looseFor = ball.Holder == null ? _looseFor + Time.fixedDeltaTime : 0f;

            if (_returnRequested || _looseFor >= ReturnSeconds)
            {
                _returnRequested = false;
                GiveBack();
            }
        }

        /// <summary>
        /// The ball back at the dummy's hands, loose; its AutoGrab takes it next step. Not while
        /// player one carries it: they keep it until they let go.
        /// </summary>
        private void GiveBack()
        {
            BallController ball = _handler.Ball;

            if (ball.Holder != null && ball.Holder != _handler)
            {
                return;
            }

            _handler.ResetPossession();
            ball.ResetTo(_handler.CarryWorldPoint);
            _looseFor = 0f;
            _wasHolding = false;
        }

        private void OnGUI()
        {
            if (!ShowReadout || !enabled)
            {
                return;
            }

            GUI.Label(new Rect(12f, 8f, 900f, 24f),
                $"STRIPS {_strips}   ({ReturnKey} or {ReturnButton} gives the dummy the ball back)");
        }
    }
}
