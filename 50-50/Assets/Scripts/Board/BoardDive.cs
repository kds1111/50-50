using FiftyFifty.Ball;
using FiftyFifty.Board.Tricks;
using UnityEngine;

namespace FiftyFifty.Board
{
    /// <summary>
    /// The dive: grab and punch together (Q on the keyboard) launches the rider at the ball, to
    /// block a shot or strip a carrier. Sits on the board next to BoardController and BallHandler.
    ///
    /// Aim assist: the dive aims where the ball WILL be. The ball's flight is stepped forward
    /// and the earliest moment the dive can meet it is chosen; the left stick nudges the
    /// result by (1 - Assist Strength). If nothing is in reach it dives toward the ball at full
    /// power anyway, because a button that sometimes does nothing reads as broken.
    ///
    /// Against a loose ball the dive only puts the body in the way; punch still works mid-dive.
    /// Against a carrier it is a second strip: touching them knocks the ball loose along the
    /// dive (a helmet blocks it; no bail, no bank change; the diver never catches it).
    ///
    /// Every dive costs a recovery on landing (no moving) and a cooldown. Ground only, never
    /// while carrying. Decided on the 2026-12-06 grill.
    ///
    /// Runs after the board, the ball handler and the tricks, so its writes to the board's
    /// scales during recovery are the last word each step.
    /// </summary>
    [DefaultExecutionOrder(120)]
    [RequireComponent(typeof(BoardController))]
    public class BoardDive : MonoBehaviour
    {
        [Tooltip("Off: LB+RB do nothing special and punch and grab fire instantly, as before.")]
        public bool DiveEnabled;

        [Header("Reach")]
        [Tooltip("Highest the dive can lift the board, metres above where it took off.")]
        public float MaxHeight = 3f;

        [Tooltip("Furthest the dive can carry the board sideways, metres, at full height.")]
        public float MaxDistance = 6f;

        [Tooltip("Height of the rider's chest above the board, metres. The dive aims the chest at the ball.")]
        public float ChestHeight = 1f;

        [Tooltip("Longest look-ahead, seconds, when working out where the ball will be.")]
        public float LookAheadSeconds = 1.5f;

        [Header("Aim assist")]
        [Tooltip("1: the dive goes fully at the ball and the stick does nothing. 0: the stick " +
                 "alone aims. In between, the stick nudges the aim. With the stick untouched " +
                 "the dive always goes at the ball.")]
        [Range(0f, 1f)] public float AssistStrength = 0.8f;

        [Header("Strip")]
        [Tooltip("Strip a carrier when the rider's chest comes this close to the ball, metres.")]
        public float StripReach = 1.2f;

        [Tooltip("Speed the stripped ball flies off along the dive, m/s.")]
        public float StripSpeed = 8f;

        [Tooltip("Upward share of the stripped ball's flight, 0 flat to 1 straight up.")]
        [Range(0f, 1f)] public float StripLift = 0.2f;

        [Header("Cost")]
        [Tooltip("Seconds on landing the rider cannot drive, steer or ollie.")]
        public float RecoverySeconds = 0.8f;

        [Tooltip("How quickly the board stops sliding during recovery. Higher stops sooner.")]
        public float RecoveryBrake = 6f;

        [Tooltip("Seconds from one dive to the next being allowed. Counts from take-off.")]
        public float CooldownSeconds = 2f;

        [Header("Debug (read-only)")]
        [SerializeField] private bool _diving;
        [SerializeField] private float _recoveryRemaining;
        [SerializeField] private float _cooldownRemaining;
        [SerializeField] private string _lastEvent = "-";

        private BoardController _board;
        private BallHandler _handler;
        private BoardTrickController _tricks;
        private PlayerBoardInput _input;
        private Vector3 _diveDirection;
        private float _airTime;
        private bool _stripped;

        /// <summary>In the air from a dive.</summary>
        public bool Diving => _diving;

        /// <summary>Landed from a dive and not yet able to move.</summary>
        public bool Recovering => _recoveryRemaining > 0f;

        public float CooldownRemaining => _cooldownRemaining;
        public string LastEvent => _lastEvent;

        /// <summary>Raised on take-off.</summary>
        public event System.Action Dived;

        private float Gravity => Physics.gravity.magnitude * _board.GravityScale;

        private void Awake()
        {
            _board = GetComponent<BoardController>();
            _handler = GetComponent<BallHandler>();
            _tricks = GetComponent<BoardTrickController>();
            _input = GetComponent<PlayerBoardInput>();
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
            _cooldownRemaining = Mathf.Max(0f, _cooldownRemaining - dt);

            if (_diving)
            {
                TickDive(dt);
            }
            else if (Recovering)
            {
                TickRecovery(dt);
            }
            else if (DiveEnabled && _board.LastInput.DivePressed)
            {
                TryDive();
            }
        }

        /// <summary>Back to normal at a kickoff: no dive, no recovery, no cooldown.</summary>
        public void CancelForKickoff()
        {
            bool wasRecovering = Recovering;
            _diving = false;
            _recoveryRemaining = 0f;
            _cooldownRemaining = 0f;

            if (wasRecovering)
            {
                _board.ExternalTopSpeedScale = 1f;
                _board.ExternalTurnScale = 1f;
                _board.OllieBlocked = false;
            }
        }

        private void TryDive()
        {
            if (_cooldownRemaining > 0f)
            {
                _lastEvent = "dive: cooling down";
                return;
            }

            if (!_board.Grounded || _board.Frozen || (_tricks != null && _tricks.KnockedDown))
            {
                _lastEvent = "dive: not on the ground";
                return;
            }

            if (_handler != null && _handler.Carrying)
            {
                _lastEvent = "dive: carrying";
                return;
            }

            BallController ball = _handler != null ? _handler.Ball : null;

            if (ball == null)
            {
                return;
            }

            Vector3 launch = LaunchVelocity(ball);
            Rigidbody body = _board.Body;

            body.linearVelocity = launch;
            _board.SuppressGroundFor(0.15f);

            _diveDirection = new Vector3(launch.x, 0f, launch.z);
            _diveDirection = _diveDirection.sqrMagnitude > 0.0001f ? _diveDirection.normalized : Quaternion.Euler(0f, _board.FacingHeading, 0f) * Vector3.forward;

            _diving = true;
            _stripped = false;
            _airTime = 0f;
            _cooldownRemaining = CooldownSeconds;
            _lastEvent = $"DIVE {launch.magnitude:0.0} m/s";
            Dived?.Invoke();
        }

        private void TickDive(float dt)
        {
            _airTime += dt;
            TryStrip();

            // Landed: the board is back on the ground after leaving it. The short grace stops
            // the take-off step itself counting as a landing.
            if (_airTime > 0.2f && _board.Grounded)
            {
                _diving = false;
                _recoveryRemaining = RecoverySeconds;
                _lastEvent = "dive: recovering";
                TickRecovery(0f);
            }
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
            float keep = Mathf.Exp(-RecoveryBrake * dt);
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

            if (victim.StripImmune)
            {
                _lastEvent = "dive strip: blocked (helmet)";
                return;
            }

            victim.ForceRelease();
            Vector3 direction = Vector3.Slerp(_diveDirection, Vector3.up, StripLift).normalized;
            ball.Release(direction * StripSpeed, ball.PunchClips);
            _handler.AnnounceStrike(ball.Position);
            _lastEvent = "DIVE STRIP";
        }

        /// <summary>
        /// The take-off velocity. Steps the ball forward and takes the earliest moment the
        /// chest can meet it inside the dive's reach; with none in reach, the moment that comes
        /// closest, at full power. Then the stick nudges the flat part.
        /// </summary>
        private Vector3 LaunchVelocity(BallController ball)
        {
            float g = Gravity;
            float maxUp = Mathf.Sqrt(2f * g * Mathf.Max(0.1f, MaxHeight));
            float flightAtMax = 2f * maxUp / g;
            float maxFlat = Mathf.Max(0.1f, MaxDistance) / flightAtMax;

            Vector3 start = _board.Body.position;
            Vector3 chestStart = start + (Vector3.up * ChestHeight);
            float floor = start.y + ball.Radius;

            Vector3 ballPos = ball.Position;
            Vector3 ballVel = ball.Carried && ball.Holder is BallHandler carrier && carrier.Board != null && carrier.Board.Body != null
                ? carrier.Board.Body.linearVelocity
                : (ball.Carried ? Vector3.zero : ball.Velocity);
            float ballGravity = ball.Carried ? 0f : Physics.gravity.magnitude * ball.GravityScale;
            float damping = ball.LinearDamping;

            float step = Time.fixedDeltaTime;
            float bestMiss = float.MaxValue;
            Vector3 bestLaunch = Vector3.zero;
            Vector3 fallbackTarget = ballPos;

            for (float t = step; t <= LookAheadSeconds; t += step)
            {
                ballVel += Vector3.down * (ballGravity * step);
                ballVel *= 1f / (1f + (damping * step));
                ballPos += ballVel * step;

                if (ballPos.y < floor)
                {
                    ballPos.y = floor;
                    ballVel.y = 0f;
                }

                if (t < 0.15f)
                {
                    continue;
                }

                // Velocity that puts the chest on the ball at time t under gravity.
                Vector3 need = (ballPos - chestStart) / t;
                need.y += 0.5f * g * t;

                Vector3 flat = new Vector3(need.x, 0f, need.z);
                float over = Mathf.Max(0f, flat.magnitude - maxFlat) + Mathf.Max(0f, need.y - maxUp);

                if (over <= 0f)
                {
                    bestLaunch = new Vector3(need.x, Mathf.Max(0f, need.y), need.z);
                    bestMiss = 0f;
                    break;
                }

                if (over < bestMiss)
                {
                    bestMiss = over;
                    fallbackTarget = ballPos;
                }
            }

            if (bestMiss > 0f)
            {
                // Out of reach: full power toward the closest moment.
                Vector3 toward = fallbackTarget - start;
                toward.y = 0f;
                Vector3 dir = toward.sqrMagnitude > 0.0001f ? toward.normalized : Vector3.zero;
                bestLaunch = (dir * maxFlat) + (Vector3.up * maxUp);
            }

            return Nudge(bestLaunch, maxFlat);
        }

        /// <summary>The stick bends the flat part of the dive by (1 - Assist Strength), relative to the way the rider faces.</summary>
        private Vector3 Nudge(Vector3 launch, float maxFlat)
        {
            Vector2 stick = new Vector2(_board.LastInput.StickX, _board.LastInput.StickY);

            if (stick.sqrMagnitude < 0.01f || AssistStrength >= 1f)
            {
                return launch;
            }

            Vector3 stickWorld = Quaternion.Euler(0f, _board.FacingHeading, 0f) * new Vector3(stick.x, 0f, stick.y);
            Vector3 flat = new Vector3(launch.x, 0f, launch.z);
            Vector3 blended = Vector3.Lerp(stickWorld * maxFlat, flat, AssistStrength);
            return new Vector3(blended.x, launch.y, blended.z);
        }
    }
}
