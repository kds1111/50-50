using FiftyFifty.Ball;
using FiftyFifty.Board.Grinds;
using FiftyFifty.Board.Tricks;
using UnityEngine;

namespace FiftyFifty.Board
{
    /// <summary>
    /// The dive: grab and punch together (Q on the keyboard) launches the rider straight at the
    /// ball, to block a shot or strip a carrier. Sits on the board next to BoardController and
    /// BallHandler.
    ///
    /// Reworked 2026-12-10 (the dev, after the dive test scene):
    /// - It takes you right to the ball. The ball's flight is stepped forward and the dive picks
    ///   the EARLIEST moment it can meet it within Max Dive Speed, which gives the flattest, most
    ///   direct line rather than the same height every time. In the air it re-aims every step,
    ///   so it connects even if the ball's path changes.
    /// - Range: no meeting point within Max Range and Max Flight Seconds means no dive at all,
    ///   and the charge is not spent. The HUD says when the ball is in range.
    /// - Charge: one stored dive, refilled over Charge Seconds. Replaces the old cooldown.
    ///
    /// Against a loose ball the dive only puts the body in the way; punch still works mid-dive.
    /// Against a carrier it is a second strip: touching them knocks the ball loose along the
    /// dive (a helmet blocks it; no bail, no bank change; the diver never catches it).
    ///
    /// From the ground or the air (2026-12-10: jump, then dive), never while carrying or
    /// grinding. The rider keeps the dive's speed whether it reaches the ball or not: the board
    /// turns to face along the dive so the landing rolls on instead of scrubbing sideways, and
    /// the recovery only stops driving and steering, it does not brake.
    ///
    /// Runs after the board, the ball handler and the tricks, so its writes to the board are
    /// the last word each step.
    /// </summary>
    [DefaultExecutionOrder(120)]
    [RequireComponent(typeof(BoardController))]
    public class BoardDive : MonoBehaviour
    {
        public enum Refusal
        {
            None,
            NoCharge,
            OutOfRange,
        }

        [Tooltip("Off: LB+RB do nothing special and punch and grab fire instantly, as before.")]
        public bool DiveEnabled;

        [Header("Charge")]
        [Tooltip("Seconds to refill one dive.")]
        public float ChargeSeconds = 60f;

        [Tooltip("Most dives that can be stored up.")]
        [Min(1)] public int MaxCharges = 1;

        [Tooltip("Start the scene with the charges full. Kickoffs leave the charge alone.")]
        public bool StartCharged = true;

        [Header("Range")]
        [Tooltip("Furthest the dive can carry the rider to meet the ball, metres, in a straight " +
                 "line from where they take off. No meeting point inside this: no dive.")]
        public float MaxRange = 10f;

        [Tooltip("Longest the dive can be in the air before it meets the ball, seconds. Also how " +
                 "far ahead the ball's flight is looked at.")]
        public float LookAheadSeconds = 1f;

        [Tooltip("Fastest the dive can launch, m/s. Higher meets the ball sooner, on a flatter line.")]
        public float MaxDiveSpeed = 22f;

        [Tooltip("Shortest flight, seconds. Stops a ball right next to you from being a teleport.")]
        public float MinFlightSeconds = 0.12f;

        [Tooltip("Height of the rider's chest above the board, metres. The dive aims the chest at the ball.")]
        public float ChestHeight = 1f;

        [Header("Flight")]
        [Tooltip("Gravity during the dive, as a share of the board's own. Lower is a straighter, " +
                 "punchier line; 1 is a normal jump arc.")]
        [Range(0f, 1f)] public float DiveGravityScale = 0.35f;

        [Tooltip("How hard the dive re-aims at the ball in the air, m/s². High always connects; " +
                 "low feels more like a plain jump. 0: no re-aiming.")]
        public float SteerStrength = 80f;

        [Tooltip("The dive stops steering once the chest is this close to the ball, metres.")]
        public float ArriveDistance = 0.9f;

        [Tooltip("Share of the dive's speed kept on arrival. 1 (default): the rider carries on " +
                 "through, hit or miss. Lower: they stop at the ball.")]
        [Range(0f, 1f)] public float ArrivalSpeedKeep = 1f;

        [Tooltip("Turn the board to face along the dive, so it lands rolling forward and keeps " +
                 "its speed. Off: the board keeps its own heading and the landing scrubs off " +
                 "any sideways speed.")]
        public bool FaceDiveDirection = true;

        [Header("Strip")]
        [Tooltip("Strip a carrier when the rider's chest comes this close to the ball, metres.")]
        public float StripReach = 1.2f;

        [Tooltip("Speed the stripped ball flies off along the dive, m/s.")]
        public float StripSpeed = 8f;

        [Tooltip("Upward share of the stripped ball's flight, 0 flat to 1 straight up.")]
        [Range(0f, 1f)] public float StripLift = 0.2f;

        [Header("Cost")]
        [Tooltip("Seconds on landing the rider cannot drive, steer or ollie. The board still rolls on.")]
        public float RecoverySeconds = 0.8f;

        [Tooltip("How quickly the board slows during recovery. 0 (default): no braking, the " +
                 "dive's speed carries on. Higher stops sooner.")]
        public float RecoverySlowdown = 0f;

        [Header("Debug (read-only)")]
        [SerializeField] private bool _diving;
        [SerializeField] private bool _steering;
        [SerializeField] private bool _inRange;
        [SerializeField] private float _charge;
        [SerializeField] private float _recoveryRemaining;
        [SerializeField] private string _lastEvent = "-";

        private BoardController _board;
        private BallHandler _handler;
        private BoardTrickController _tricks;
        private BoardGrindController _grinds;
        private float _rideOffset = 0.5f;
        private PlayerBoardInput _input;
        private Vector3 _diveDirection;
        private float _airTime;
        private float _steerTimeLeft;
        private float _savedGravityScale;
        private bool _stripped;
        private Refusal _lastRefusal;
        private float _refusedAt = -100f;

        /// <summary>In the air from a dive.</summary>
        public bool Diving => _diving;

        /// <summary>Landed from a dive and not yet able to move.</summary>
        public bool Recovering => _recoveryRemaining > 0f;

        /// <summary>Whole dives stored.</summary>
        public int Charges => Mathf.FloorToInt(_charge);

        /// <summary>Progress toward the next dive, 0 to 1. 1 when full.</summary>
        public float ChargeProgress => Charges >= MaxCharges ? 1f : _charge - Mathf.Floor(_charge);

        /// <summary>Seconds until the next dive is stored. 0 with one ready.</summary>
        public float CooldownRemaining => Charges > 0 ? 0f : (1f - ChargeProgress) * ChargeSeconds;

        /// <summary>A dive could start now and meet the ball: charged, on the ground, in range.</summary>
        public bool ReadyAndInRange => _inRange;

        /// <summary>Why the last press did nothing, and when (unscaled time), for the HUD.</summary>
        public Refusal LastRefusal => _lastRefusal;
        public float RefusedAt => _refusedAt;

        public string LastEvent => _lastEvent;

        /// <summary>Raised on take-off.</summary>
        public event System.Action Dived;

        /// <summary>Raised when a press is turned down, with the reason.</summary>
        public event System.Action<Refusal> Refused;

        private Vector3 Gravity => Physics.gravity * (_savedGravityScale * DiveGravityScale);

        private void Awake()
        {
            _board = GetComponent<BoardController>();
            _handler = GetComponent<BallHandler>();
            _tricks = GetComponent<BoardTrickController>();
            _grinds = GetComponent<BoardGrindController>();
            _input = GetComponent<PlayerBoardInput>();
            _savedGravityScale = _board.GravityScale;
            _charge = StartCharged ? MaxCharges : 0f;
        }

        private void OnDisable()
        {
            if (_diving)
            {
                EndSteering();
            }
        }

        private void Update()
        {
            // The input reads its chord on Update, so tell it on Update too.
            if (_input != null)
            {
                _input.DiveChord = DiveEnabled;
            }
        }

        private void FixedUpdate()
        {
            float dt = Time.fixedDeltaTime;

            if (ChargeSeconds > 0f)
            {
                _charge = Mathf.Min(MaxCharges, _charge + (dt / ChargeSeconds));
            }
            else
            {
                _charge = MaxCharges;
            }

            if (_diving)
            {
                TickDive(dt);
                _inRange = false;
                return;
            }

            if (Recovering)
            {
                TickRecovery(dt);
            }

            // How high the board rides above the ground, learned while on it, so a dive from
            // the air knows how low it can aim without going into the floor.
            if (_board.Grounded && FloorBelow(_board.Body.position, out float floorY))
            {
                _rideOffset = _board.Body.position.y - floorY;
            }

            _inRange = DiveEnabled && CanStart() && Charges > 0 && Solve(out _, out _);

            if (DiveEnabled && !Recovering && _board.LastInput.DivePressed)
            {
                TryDive();
            }
        }

        /// <summary>Back to normal at a kickoff: no dive, no recovery. The charge carries on.</summary>
        public void CancelForKickoff()
        {
            bool wasRecovering = Recovering;

            if (_diving)
            {
                EndSteering();
            }

            _diving = false;
            _recoveryRemaining = 0f;

            if (wasRecovering)
            {
                _board.ExternalTopSpeedScale = 1f;
                _board.ExternalTurnScale = 1f;
                _board.OllieBlocked = false;
            }
        }

        private bool CanStart()
        {
            if (_board.Frozen || (_tricks != null && _tricks.KnockedDown) || (_grinds != null && _grinds.Grinding))
            {
                return false;
            }

            return _handler != null && !_handler.Carrying && _handler.Ball != null;
        }

        private void TryDive()
        {
            if (!CanStart())
            {
                _lastEvent = "dive: not now (carrying, grinding or knocked down)";
                return;
            }

            if (Charges <= 0)
            {
                Refuse(Refusal.NoCharge, "dive: no charge");
                return;
            }

            if (!Solve(out Vector3 launch, out float flight))
            {
                Refuse(Refusal.OutOfRange, "dive: ball out of range");
                return;
            }

            _charge -= 1f;
            _savedGravityScale = _board.GravityScale;
            _board.GravityScale = _savedGravityScale * DiveGravityScale;
            _board.Body.linearVelocity = launch;
            _board.SuppressGroundFor(0.15f);

            _diveDirection = new Vector3(launch.x, 0f, launch.z);
            _diveDirection = _diveDirection.sqrMagnitude > 0.0001f ? _diveDirection.normalized : Quaternion.Euler(0f, _board.FacingHeading, 0f) * Vector3.forward;
            FaceAlongVelocity();

            _diving = true;
            _steering = true;
            _stripped = false;
            _airTime = 0f;
            _steerTimeLeft = flight + 0.1f;
            _lastEvent = $"DIVE {launch.magnitude:0.0} m/s, meets in {flight:0.00}s";
            Dived?.Invoke();
        }

        private void Refuse(Refusal why, string text)
        {
            _lastRefusal = why;
            _refusedAt = Time.unscaledTime;
            _lastEvent = text;
            Refused?.Invoke(why);
        }

        private void TickDive(float dt)
        {
            _airTime += dt;
            TryStrip();

            if (_steering)
            {
                Steer(dt);
                FaceAlongVelocity();
                return;
            }

            // Landed: the board is back on the ground after the steering ended.
            if (_board.Grounded)
            {
                _diving = false;
                _recoveryRemaining = RecoverySeconds;
                _lastEvent = "dive: recovering";
                TickRecovery(0f);
            }
        }

        /// <summary>
        /// Re-aims at where the ball will be when the time left runs out, and nudges the velocity
        /// toward that, by at most Steer Strength. Ends on arrival or when the time runs out.
        /// </summary>
        private void Steer(float dt)
        {
            Rigidbody body = _board.Body;
            BallController ball = _handler != null ? _handler.Ball : null;
            _steerTimeLeft -= dt;

            // Keeps the wheels from counting the ground as a landing while the dive skims it.
            _board.SuppressGroundFor(dt * 2f);

            if (ball == null || _steerTimeLeft <= 0f)
            {
                EndSteering();
                return;
            }

            Vector3 chest = body.position + (Vector3.up * ChestHeight);

            if ((ball.Position - chest).magnitude <= ArriveDistance + ball.Radius)
            {
                body.linearVelocity *= ArrivalSpeedKeep;
                EndSteering();
                _lastEvent = "dive: reached the ball";
                return;
            }

            if (SteerStrength <= 0f)
            {
                return;
            }

            int steps = Mathf.Max(1, Mathf.RoundToInt(_steerTimeLeft / dt));
            Vector3 target = PredictBall(ball, steps, dt) - (Vector3.up * ChestHeight);
            Vector3 wanted = VelocityToReach(body.position, target, steps, dt, Gravity);
            Vector3 change = Vector3.ClampMagnitude(wanted - body.linearVelocity, SteerStrength * dt);
            body.AddForce(change, ForceMode.VelocityChange);
        }

        private void EndSteering()
        {
            _steering = false;
            _board.GravityScale = _savedGravityScale;
            FaceAlongVelocity();
        }

        /// <summary>
        /// Points the board along its flat velocity, so it lands rolling forward and keeps the
        /// dive's speed. Through SetHeading, the way a grind turns the board: the controller
        /// still builds the rotation from the heading.
        /// </summary>
        private void FaceAlongVelocity()
        {
            Vector3 v = _board.Body.linearVelocity;
            v.y = 0f;

            if (!FaceDiveDirection || v.sqrMagnitude < 1f)
            {
                return;
            }

            float yaw = Mathf.Atan2(v.x, v.z) * Mathf.Rad2Deg;

            // Riding fakie, the tail leads: turn the board so the tail points along the dive.
            _board.SetHeading(_board.LeadEnd < 0f ? yaw + 180f : yaw);
        }

        private static bool FloorBelow(Vector3 from, out float floorY)
        {
            bool hit = Physics.Raycast(from + (Vector3.up * 0.1f), Vector3.down, out RaycastHit info, 60f, ~0, QueryTriggerInteraction.Ignore);
            floorY = hit ? info.point.y : from.y;
            return hit;
        }

        private void TickRecovery(float dt)
        {
            _recoveryRemaining -= dt;

            // Re-asserted every step: BallHandler rewrites these from its own state each tick.
            _board.ExternalTopSpeedScale = 0f;
            _board.ExternalTurnScale = 0f;
            _board.OllieBlocked = true;

            Rigidbody body = _board.Body;
            Vector3 v = body.linearVelocity;
            float keep = Mathf.Exp(-RecoverySlowdown * dt);
            body.linearVelocity = new Vector3(v.x * keep, v.y, v.z * keep);

            if (_recoveryRemaining <= 0f)
            {
                _recoveryRemaining = 0f;
                _board.ExternalTopSpeedScale = 1f;
                _board.ExternalTurnScale = 1f;
                _board.OllieBlocked = false;
                _lastEvent = "-";
            }
        }

        /// <summary>A carrier within reach of the diving chest loses the ball, along the dive.</summary>
        private void TryStrip()
        {
            BallController ball = _handler != null ? _handler.Ball : null;

            if (_stripped || ball == null || !ball.Carried || !(ball.Holder is BallHandler victim) || victim == _handler)
            {
                return;
            }

            Vector3 chest = _board.Body.position + (Vector3.up * ChestHeight);

            if ((ball.Position - chest).magnitude > StripReach + ball.Radius)
            {
                return;
            }

            _stripped = true;

            if (victim.StripBlocked)
            {
                _lastEvent = victim.StripImmune ? "dive strip: blocked (helmet)" : "dive strip: blocked (just grabbed)";
                return;
            }

            victim.ForceRelease(_diveDirection);
            HitStop.Freeze(_handler.HitStopSeconds);
            Vector3 direction = Vector3.Slerp(_diveDirection, Vector3.up, StripLift).normalized;
            ball.Release(direction * StripSpeed, ball.PunchClips);
            ball.LockCatch(_handler.StripNoCatchSeconds);
            _handler.AnnounceStrike(ball.Position);
            _lastEvent = "DIVE STRIP";
        }

        /// <summary>
        /// The take-off. Steps the ball forward one physics step at a time and takes the
        /// earliest step the chest can meet it: launch speed within Max Dive Speed, meeting
        /// point within Max Range. Earliest is the most direct line. False: out of range.
        /// </summary>
        private bool Solve(out Vector3 launch, out float flight)
        {
            launch = Vector3.zero;
            flight = 0f;

            BallController ball = _handler.Ball;
            float dt = Time.fixedDeltaTime;
            Vector3 start = _board.Body.position;
            Vector3 gravity = Physics.gravity * (_board.GravityScale * DiveGravityScale);

            // Lowest the board may aim: riding height above the floor. On the ground that is
            // where it already is; in the air, the floor below plus the learned ride height.
            float lowest = _board.Grounded || !FloorBelow(start, out float floorY)
                ? start.y
                : floorY + _rideOffset;
            int maxSteps = Mathf.Max(1, Mathf.RoundToInt(LookAheadSeconds / dt));
            int minSteps = Mathf.Max(1, Mathf.RoundToInt(MinFlightSeconds / dt));

            BallStepper path = new(ball, lowest - _rideOffset, dt);

            for (int n = 1; n <= maxSteps; n++)
            {
                Vector3 ballAt = path.Next();

                if (n < minSteps)
                {
                    continue;
                }

                Vector3 target = ballAt - (Vector3.up * ChestHeight);
                target.y = Mathf.Max(target.y, lowest);

                if ((target - start).magnitude > MaxRange)
                {
                    continue;
                }

                Vector3 v = VelocityToReach(start, target, n, dt, gravity);

                if (v.magnitude <= MaxDiveSpeed)
                {
                    launch = v;
                    flight = n * dt;
                    return true;
                }
            }

            return false;
        }

        private Vector3 PredictBall(BallController ball, int steps, float dt)
        {
            FloorBelow(_board.Body.position, out float floorY);
            BallStepper path = new(ball, floorY, dt);
            Vector3 at = ball.Position;

            for (int i = 0; i < steps; i++)
            {
                at = path.Next();
            }

            return at;
        }

        /// <summary>
        /// The velocity that lands a body on target after exactly n physics steps under a
        /// constant gravity, for the way Unity steps (velocity first, then position).
        /// </summary>
        private static Vector3 VelocityToReach(Vector3 from, Vector3 target, int n, float dt, Vector3 gravity)
        {
            Vector3 fall = gravity * (dt * dt * n * (n + 1) * 0.5f);
            return (target - from - fall) / (n * dt);
        }

        /// <summary>
        /// The ball's flight, one physics step at a time, with its own gravity and damping. A
        /// carried ball moves with its carrier, in a straight line. A ball reaching the floor
        /// rolls along it.
        /// </summary>
        private struct BallStepper
        {
            private Vector3 _position;
            private Vector3 _velocity;
            private readonly float _gravity;
            private readonly float _damping;
            private readonly float _floor;
            private readonly float _dt;

            public BallStepper(BallController ball, float floorY, float dt)
            {
                _position = ball.Position;
                _velocity = ball.Carried && ball.Holder is BallHandler carrier && carrier.Board != null && carrier.Board.Body != null
                    ? carrier.Board.Body.linearVelocity
                    : (ball.Carried ? Vector3.zero : ball.Velocity);
                _gravity = ball.Carried ? 0f : Physics.gravity.magnitude * ball.GravityScale;
                _damping = ball.LinearDamping;
                _floor = floorY + ball.Radius;
                _dt = dt;
            }

            public Vector3 Next()
            {
                _velocity += Vector3.down * (_gravity * _dt);
                _velocity *= 1f / (1f + (_damping * _dt));
                _position += _velocity * _dt;

                if (_position.y < _floor)
                {
                    _position.y = _floor;
                    _velocity.y = 0f;
                }

                return _position;
            }
        }
    }
}
