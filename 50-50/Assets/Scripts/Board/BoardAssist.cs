using FiftyFifty.Board.Tricks;
using UnityEngine;

namespace FiftyFifty.Board
{
    /// <summary>
    /// Assist (training wheels): when you run into something and get stuck, the board turns
    /// you toward the nearest open direction. On by default; each player toggles it with
    /// D-pad up / T (PlayerBoardInput.AssistOn). Sits on the board next to BoardController.
    ///
    /// It kicks in when you are stuck (throttle held, barely moving, something right ahead,
    /// for a moment) or hit something head-on. A glancing scrape does nothing: you slide along
    /// as before. The turn goes to the open direction closest to where you were going, so you
    /// end up roughly where you meant to, just around the obstacle. Ground only. Only the map
    /// counts: boards, riders and the ball never trigger it.
    /// </summary>
    [DefaultExecutionOrder(115)]
    [RequireComponent(typeof(BoardController))]
    public class BoardAssist : MonoBehaviour
    {
        [Header("When it kicks in")]
        [Tooltip("Stuck: throttle above this, 0 to 1. Steering counts too (Stuck Steer), because " +
                 "a stopped board cannot turn on its own and the stick is what players reach for.")]
        [Range(0f, 1f)] public float StuckThrottle = 0.3f;

        [Tooltip("Stuck: left stick pushed sideways past this, 0 to 1, also counts as trying to get out.")]
        [Range(0f, 1f)] public float StuckSteer = 0.3f;

        [Tooltip("Stuck: slower than this along the ground, m/s.")]
        public float StuckSpeed = 1.5f;

        [Tooltip("Stuck: for this many seconds, with something within Probe Distance ahead.")]
        public float StuckSeconds = 0.3f;

        [Tooltip("Head-on: hitting something at least this fast, m/s, toward it.")]
        public float HeadOnMinSpeed = 3f;

        [Tooltip("Head-on: within this many degrees of straight at it. Wider than this is a glance and is left alone.")]
        [Range(0f, 90f)] public float HeadOnAngle = 40f;

        [Tooltip("How far ahead, metres, counts as something right in front of you.")]
        public float ProbeDistance = 1.5f;

        [Tooltip("Only surfaces at least this steep, degrees from flat, count as walls. Ramps you " +
                 "can ride up are shallower and never trigger Assist.")]
        [Range(0f, 90f)] public float WallSteepness = 60f;

        [Tooltip("Never assist while riding a quarter pipe or bowl, and never treat one (or the " +
                 "invisible lip walls and ball ramps) as a wall. Off: they count like any wall.")]
        public bool IgnoreQuarterPipes = true;

        [Header("How it turns you")]
        [Tooltip("How far, metres, a direction must be clear to be picked.")]
        public float ClearDistance = 4f;

        [Tooltip("Degrees between the directions tried, working outward from where you were going.")]
        [Range(5f, 45f)] public float SearchStep = 15f;

        [Tooltip("Seconds the turn takes.")]
        public float TurnSeconds = 0.3f;

        [Tooltip("Seconds after a turn before Assist can kick in again.")]
        public float Cooldown = 0.6f;

        [Tooltip("Height above the board, metres, the clear-path probes run at.")]
        public float ProbeHeight = 0.5f;

        [Tooltip("Radius of the probes, metres: about the board's half-width.")]
        public float ProbeRadius = 0.3f;

        [Header("Debug (read-only, live in Play mode)")]
        [SerializeField] private string _lastEvent = "-";
        [SerializeField] private bool _assistOn;
        [SerializeField] private bool _canAssist;
        [SerializeField] private bool _tryingToMove;
        [SerializeField] private bool _wallAhead;
        [SerializeField] private float _groundSpeed;
        [SerializeField] private float _stuckFor;

        private BoardController _board;
        private PlayerBoardInput _input;
        private BoardTrickController _tricks;
        private Grinds.BoardGrindController _grinds;
        private float _stuckTime;
        private float _cooldown;
        private float _turnLeft;
        private float _turnRemaining;
        private Vector3 _lastVelocity;

        public string LastEvent => _lastEvent;

        /// <summary>One line of live state for the F1 debug overlay.</summary>
        public string DebugLine =>
            $"ASSIST {(_assistOn ? "on" : "OFF")}  can:{Yes(_canAssist)}  trying:{Yes(_tryingToMove)}  " +
            $"wall ahead:{Yes(_wallAhead)}  speed {_groundSpeed:0.0}/{StuckSpeed:0.0}  stuck {_stuckFor:0.00}/{StuckSeconds:0.00}s\n" +
            $"  last: {_lastEvent}";

        private static string Yes(bool b) => b ? "YES" : "no";

        private bool Active => _input == null || _input.AssistOn;

        private void Awake()
        {
            _board = GetComponent<BoardController>();
            _input = GetComponent<PlayerBoardInput>();
            _tricks = GetComponent<BoardTrickController>();
            _grinds = GetComponent<Grinds.BoardGrindController>();
        }

        private void FixedUpdate()
        {
            float dt = Time.fixedDeltaTime;
            _cooldown = Mathf.Max(0f, _cooldown - dt);

            // Kept from before the physics step: by the time a collision is reported the
            // solver has already taken the speed away.
            _lastVelocity = _board.Body.linearVelocity;

            if (_turnRemaining > 0f)
            {
                Turn(dt);
                return;
            }

            _assistOn = Active;
            _canAssist = CanAssist();

            BoardInputState input = _board.LastInput;
            Vector3 v = _board.Body.linearVelocity;
            _groundSpeed = new Vector3(v.x, 0f, v.z).magnitude;
            _tryingToMove = input.Throttle > StuckThrottle || Mathf.Abs(input.Steer) > StuckSteer;
            _wallAhead = Blocked(DriveForward, ProbeDistance);

            if (!_assistOn || !_canAssist)
            {
                _stuckTime = 0f;
                _stuckFor = 0f;
                return;
            }

            if (_tryingToMove && _groundSpeed < StuckSpeed && _wallAhead)
            {
                _stuckTime += dt;

                if (_stuckTime >= StuckSeconds)
                {
                    Begin("stuck");
                }
            }
            else
            {
                _stuckTime = 0f;
            }

            _stuckFor = _stuckTime;
        }

        private void OnCollisionEnter(Collision collision)
        {
            if (!Active || _turnRemaining > 0f || !CanAssist() || collision.rigidbody != null || collision.collider.isTrigger)
            {
                return;
            }

            if (IgnoreQuarterPipes && (collision.collider.GetComponent<InvisibleBlocker>() != null
                                       || collision.collider.GetComponentInParent<QuarterPipe>() != null))
            {
                return;
            }

            Vector3 forward = DriveForward;
            Vector3 normal = Vector3.zero;

            for (int i = 0; i < collision.contactCount; i++)
            {
                normal += collision.GetContact(i).normal;
            }

            if (normal.sqrMagnitude < 0.0001f || Vector3.Angle(normal, Vector3.up) < WallSteepness)
            {
                return; // floor or a rideable ramp, not a wall
            }

            normal = Vector3.ProjectOnPlane(normal, Vector3.up);

            if (normal.sqrMagnitude < 0.0001f)
            {
                return;
            }

            normal.Normalize();
            float into = Vector3.Dot(_lastVelocity, -normal);

            if (into < HeadOnMinSpeed || Vector3.Angle(forward, -normal) > HeadOnAngle)
            {
                return;
            }

            Begin("head-on");
        }

        private bool CanAssist()
        {
            return _cooldown <= 0f
                   && _board.Grounded
                   && !_board.Frozen
                   && !(_grinds != null && _grinds.Grinding)
                   && !(IgnoreQuarterPipes && _board.OnQuarterPipe)
                   && !(_tricks != null && _tricks.KnockedDown);
        }

        /// <summary>The way the board is being driven, flat.</summary>
        private Vector3 DriveForward => Quaternion.Euler(0f, _board.DriveHeading, 0f) * Vector3.forward;

        /// <summary>Find the nearest open direction and start turning to it.</summary>
        private void Begin(string why)
        {
            _stuckTime = 0f;
            float drive = _board.DriveHeading;

            // Try the side the player is steering toward first; otherwise right, then left.
            float first = _board.LastInput.Steer < -0.1f ? -1f : 1f;
            float[] sides = { first, -first };

            for (float offset = SearchStep; offset <= 180f; offset += SearchStep)
            {
                foreach (float sign in sides)
                {
                    float heading = drive + (sign * offset);
                    Vector3 direction = Quaternion.Euler(0f, heading, 0f) * Vector3.forward;

                    if (!Blocked(direction, ClearDistance))
                    {
                        _turnLeft = sign * offset;
                        _turnRemaining = Mathf.Max(0.01f, TurnSeconds);
                        _lastEvent = $"assist ({why}): turning {_turnLeft:0}°";
                        return;
                    }
                }
            }

            _lastEvent = $"assist ({why}): no open direction";
            _cooldown = Cooldown;
        }

        /// <summary>Turn a share of the way each step, so the whole turn takes TurnSeconds.</summary>
        private void Turn(float dt)
        {
            float share = Mathf.Min(1f, dt / _turnRemaining);
            float step = _turnLeft * share;

            _board.SetHeading(_board.Heading + step);
            _turnLeft -= step;
            _turnRemaining -= dt;

            if (_turnRemaining <= 0f)
            {
                _turnRemaining = 0f;
                _cooldown = Cooldown;
            }
        }

        /// <summary>Something of the map within this distance along a flat direction.</summary>
        private bool Blocked(Vector3 direction, float distance)
        {
            // The board's real shape (deck and rider) swept along the direction, then a sphere
            // at Probe Height as a backup for anything the sweep starts touching.
            if (AnyWall(_board.Body.SweepTestAll(direction, distance, QueryTriggerInteraction.Ignore)))
            {
                return true;
            }

            Vector3 origin = _board.Body.position + (Vector3.up * ProbeHeight);
            return AnyWall(Physics.SphereCastAll(origin, ProbeRadius, direction, distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore));
        }

        private bool AnyWall(RaycastHit[] hits)
        {
            foreach (RaycastHit hit in hits)
            {
                if (hit.collider.attachedRigidbody != null || hit.distance <= 0f)
                {
                    continue;
                }

                // The invisible ball-only ramps are not in a board's way.
                if (hit.collider.TryGetComponent(out InvisibleBlocker blocker) && blocker.Only == InvisibleBlocker.Blocks.BallOnly)
                {
                    continue;
                }

                // Quarter pipes are for riding up, and their lip walls only matter in the air.
                if (IgnoreQuarterPipes && (blocker != null || hit.collider.GetComponentInParent<QuarterPipe>() != null))
                {
                    continue;
                }

                // A ramp to ride up is not a wall: only steep things block.
                if (Vector3.Angle(hit.normal, Vector3.up) < WallSteepness)
                {
                    continue;
                }

                return true;
            }

            return false;
        }
    }
}
