using FiftyFifty.Board;
using FiftyFifty.Scoring;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace FiftyFifty.Ball
{
    /// <summary>
    /// A practice tool for the dive, like a tennis ball machine: it throws the ball through the
    /// air at one goal, again and again, so the player can stand in goal and practise blocking.
    ///
    /// Each shot starts somewhere out in front of the goal, at a random angle, and flies in an
    /// arc to a random point inside the goal mouth. It reaches the goal in a set flight time.
    /// The arc is worked out with the ball's own gravity and damping, so it lands where aimed if
    /// nothing gets in the way.
    ///
    /// Finds the goal, the ball and player one by itself. Built into Assets/Scenes/DiveTest.unity
    /// by 50-50 > Build Dive Test Scene. Not part of a real match.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public class ShotMachine : MonoBehaviour
    {
        [Header("Goal")]
        [Tooltip("The goal the shots go at: the one this side defends. Player one is side A.")]
        public Side DefendSide = Side.A;

        [Tooltip("Stand player one in front of that goal, facing out, when the scene starts. " +
                 "R (respawn) then puts them back there.")]
        public bool PlacePlayerInGoal = true;

        [Tooltip("How far in front of the goal mouth player one starts, metres.")]
        public float KeeperDistance = 3f;

        [Header("Shots")]
        [Tooltip("How far out from the goal mouth each shot starts, metres.")]
        public float ShotDistance = 16f;

        [Tooltip("Shots start up to this many degrees either side of straight out from the goal.")]
        [Range(0f, 80f)] public float ShotAngleSpread = 35f;

        [Tooltip("Height above the goal's floor each shot starts at, metres.")]
        public float LaunchHeight = 1f;

        [Tooltip("Shortest time from launch to the goal mouth, seconds. Shorter is a flatter, " +
                 "faster shot.")]
        public float MinFlightSeconds = 0.9f;

        [Tooltip("Longest time from launch to the goal mouth, seconds. Longer is a higher, " +
                 "loopier shot.")]
        public float MaxFlightSeconds = 1.5f;

        [Tooltip("How far inside the posts and crossbar the aim point stays, metres.")]
        public float AimMargin = 0.75f;

        [Tooltip("Lowest the aim point can be above the goal's floor, metres. Raise it to " +
                 "practise only high balls.")]
        public float MinAimHeight = 0.5f;

        [Header("Firing")]
        [Tooltip("Fire on a timer. Off: only the fire button or key shoots.")]
        public bool AutoFire = true;

        [Tooltip("Seconds between shots when Auto Fire is on.")]
        public float IntervalSeconds = 4f;

        [Tooltip("Gamepad button that fires a shot now (and restarts the timer).")]
        public GamepadButton FireButton = GamepadButton.DpadRight;

        [Tooltip("Keyboard key that fires a shot now (and restarts the timer).")]
        public Key FireKey = Key.G;

        [Tooltip("Show the shot count and goals let in at the top of the screen.")]
        public bool ShowReadout = true;

        [Header("Debug (read-only)")]
        [SerializeField] private int _shots;
        [SerializeField] private int _goalsLetIn;

        private BallController _ball;
        private GoalTargetVolume _goal;
        private Vector3 _mouthCentre;
        private Vector3 _outward;
        private Vector3 _across;
        private float _mouthWidth;
        private float _mouthHeight;
        private float _floorY;
        private float _timer;
        private bool _fireRequested;

        private void OnEnable() => GoalTargetVolume.Scored += OnScored;

        private void OnDisable() => GoalTargetVolume.Scored -= OnScored;

        private void Start()
        {
            _ball = FindFirstObjectByType<BallController>();

            foreach (GoalTargetVolume goal in FindObjectsByType<GoalTargetVolume>(FindObjectsSortMode.None))
            {
                if (goal.DefendedBy == DefendSide)
                {
                    _goal = goal;
                    break;
                }
            }

            if (_ball == null || _goal == null)
            {
                Debug.LogWarning("[50-50] ShotMachine: needs a ball and a goal defended by side " +
                                 $"{DefendSide} in the scene.");
                enabled = false;
                return;
            }

            MeasureGoal();
            _timer = IntervalSeconds;

            if (PlacePlayerInGoal)
            {
                PlaceKeeper();
            }
        }

        /// <summary>
        /// The goal's trigger box gives the mouth. Out is from the goal toward the ball's spawn,
        /// which is the middle of the pitch, so no goal needs to be authored facing a set way.
        /// </summary>
        private void MeasureGoal()
        {
            Bounds box = _goal.GetComponent<BoxCollider>().bounds;
            Vector3 toPitch = _ball.transform.position - box.center;
            toPitch.y = 0f;

            // Goals sit along a world axis, so snap out to the nearer one: the mouth is then a
            // face of the box rather than a slice through it at an angle.
            _outward = Mathf.Abs(toPitch.x) > Mathf.Abs(toPitch.z)
                ? new Vector3(Mathf.Sign(toPitch.x), 0f, 0f)
                : new Vector3(0f, 0f, Mathf.Sign(toPitch.z));

            _across = Vector3.Cross(Vector3.up, _outward);

            float depth = Mathf.Abs(Vector3.Dot(box.size, _outward));
            _mouthWidth = Mathf.Abs(Vector3.Dot(box.size, _across));
            _mouthHeight = box.size.y;
            _floorY = box.min.y;
            _mouthCentre = box.center + _outward * (depth * 0.5f);
            _mouthCentre.y = _floorY;
        }

        private void PlaceKeeper()
        {
            BoardController board = FindFirstObjectByType<BoardController>();

            if (board == null)
            {
                return;
            }

            Vector3 spot = _mouthCentre + _outward * KeeperDistance;
            spot.y = FloorUnder(spot) + 0.5f;
            float heading = Mathf.Atan2(_outward.x, _outward.z) * Mathf.Rad2Deg;
            board.RespawnAt(spot, heading);
        }

        private float FloorUnder(Vector3 point)
        {
            Vector3 from = new(point.x, _floorY + 10f, point.z);

            return Physics.Raycast(from, Vector3.down, out RaycastHit hit, 30f, ~0, QueryTriggerInteraction.Ignore)
                ? hit.point.y
                : _floorY;
        }

        private void Update()
        {
            Gamepad pad = Gamepad.current;
            Keyboard keys = Keyboard.current;

            if ((pad != null && pad[FireButton].wasPressedThisFrame)
                || (keys != null && FireKey != Key.None && keys[FireKey].wasPressedThisFrame))
            {
                _fireRequested = true;
            }
        }

        private void FixedUpdate()
        {
            _timer -= Time.fixedDeltaTime;

            if (_fireRequested || (AutoFire && _timer <= 0f))
            {
                _fireRequested = false;
                _timer = IntervalSeconds;
                Fire();
            }
        }

        private void Fire()
        {
            // Someone is carrying it: taking it off them would leave their ball handler
            // thinking it still has it. Wait for the next shot.
            if (_ball.Holder != null)
            {
                return;
            }

            float angle = Random.Range(-ShotAngleSpread, ShotAngleSpread);
            Vector3 outFromGoal = Quaternion.Euler(0f, angle, 0f) * _outward;
            Vector3 start = _mouthCentre + outFromGoal * ShotDistance;
            start.y = _floorY + LaunchHeight;

            float halfWidth = Mathf.Max(0f, _mouthWidth * 0.5f - AimMargin);
            float top = Mathf.Max(MinAimHeight, _mouthHeight - AimMargin);
            Vector3 target = _mouthCentre
                             + _across * Random.Range(-halfWidth, halfWidth)
                             + Vector3.up * Random.Range(MinAimHeight, top);

            float flight = Random.Range(MinFlightSeconds, Mathf.Max(MinFlightSeconds, MaxFlightSeconds));

            _ball.ResetTo(start);
            _ball.Push(Aim(start, target, flight));
            _shots++;
        }

        /// <summary>
        /// The launch velocity that carries the ball from start to target in the given time.
        /// Starts from the plain no-drag answer, then steps the ball's real flight (its gravity
        /// scale and damping, one physics step at a time) and corrects for the miss a few times.
        /// </summary>
        private Vector3 Aim(Vector3 start, Vector3 target, float seconds)
        {
            Vector3 gravity = Physics.gravity * _ball.GravityScale;
            Vector3 velocity = (target - start) / seconds - 0.5f * seconds * gravity;
            float dt = Time.fixedDeltaTime;
            int steps = Mathf.Max(1, Mathf.RoundToInt(seconds / dt));

            for (int pass = 0; pass < 4; pass++)
            {
                Vector3 p = start;
                Vector3 v = velocity;

                for (int i = 0; i < steps; i++)
                {
                    v += gravity * dt;
                    v *= 1f / (1f + _ball.LinearDamping * dt);
                    p += v * dt;
                }

                velocity += (target - p) / seconds;
            }

            return velocity;
        }

        private void OnScored(GoalTargetVolume goal)
        {
            if (goal == _goal)
            {
                _goalsLetIn++;
            }
        }

        private void OnGUI()
        {
            if (!ShowReadout || !enabled)
            {
                return;
            }

            int saved = Mathf.Max(0, _shots - _goalsLetIn);
            string line = $"SHOTS {_shots}   SAVED {saved}   LET IN {_goalsLetIn}   " +
                          $"({FireKey} or {FireButton} to shoot now)";
            GUI.Label(new Rect(12f, 8f, 900f, 24f), line);
        }
    }
}
