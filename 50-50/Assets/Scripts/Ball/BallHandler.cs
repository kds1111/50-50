using FiftyFifty.Board;
using UnityEngine;

namespace FiftyFifty.Ball
{
    /// <summary>
    /// Everything a body can do to the ball: grab it, carry it, punch it, and lose it (#7).
    ///
    /// Put one on the player's board and one on a dummy defender — it works either way. With a
    /// BoardController it takes its intent from that board's last input and applies the carry
    /// debuffs to it; without one it is a post that can hold a ball and be robbed, which is what
    /// makes stripping testable before a bot exists.
    ///
    /// Three rules from the grill are load-bearing here, and all three are toggles:
    ///   - Releasing does not throw. PUNCH is the shot, and punching while carrying releases
    ///     and strikes in the same tick.
    ///   - The hold limit ends in a fumble plus a grab cooldown. Deliberately NOT a bail —
    ///     bail semantics belong to #6.
    ///   - Carrying costs top speed, not the bank. Tricks stay legal while carrying, because
    ///     blocking trick credit would also make the carrier immune to mid-air disturbance,
    ///     and carrying would become the safest state in the game.
    ///
    /// Runs after the board (execution order) so it reads input the board has already taken
    /// this tick. It must never call Read() itself — that would eat the board's one-shot latches.
    /// </summary>
    [DefaultExecutionOrder(100)]
    public class BallHandler : MonoBehaviour
    {
        [Header("Wiring")]
        [Tooltip("The ball. Found in the scene if left empty.")]
        public BallController Ball;

        [Tooltip("The board this handler rides on. Leave empty for a dummy that just stands there.")]
        public BoardController Board;

        [Header("Carry point")]
        [Tooltip("Where the ball sits while carried, relative to the way the rider faces: X right, " +
                 "Y up, Z forward. Held out in front at chest height, a little to the right. The " +
                 "height: the shrink is what makes that readable — a full-size ball there would " +
                 "sit in the middle of the screen, in the lane you are about to punch it down.")]
        public Vector3 CarryOffset = new Vector3(0.25f, 1.05f, 0.45f);

        [Tooltip("Hold the ball clear of the body by its own size, so making the ball bigger " +
                 "pushes it further out instead of burying it in the rider.")]
        public bool ClearCarryForBallSize = true;

        [Tooltip("Gap between the carried ball's surface and the offset point above, in metres.")]
        public float CarryClearance = 0.1f;

        [Header("Grab")]
        public bool GrabEnabled = true;

        [Tooltip("How close the ball has to be to the carry point to be caught.")]
        public float CarryRadius = 1.6f;

        [Tooltip("Fastest the ball may be closing on you and still be caught, m/s. This is what " +
                 "stops a hard shot being vacuumed out of the air — it bounces off instead.")]
        public float MaxClosingSpeed = 9f;

        [Tooltip("Grabbing is allowed in the air. An aerial catch is a real play (#7).")]
        public bool AllowAirborneGrab = true;

        [Tooltip("Seconds after you let go before you can grab again, so holding the button " +
                 "through a punch does not instantly re-catch your own shot.")]
        public float RegrabDelay = 0.35f;

        [Header("Hold limit")]
        [Tooltip("Off makes possession unlimited — useful for tuning the carry, wrong for a game.")]
        public bool HoldLimitEnabled = true;

        [Tooltip("Seconds you may hold the ball before it is fumbled.")]
        public float HoldSeconds = 3f;

        [Tooltip("Seconds you cannot grab after the timer runs out. Without this, carry into " +
                 "re-grab into carry is a permanent state and the timer is not a limit.")]
        public float GrabCooldown = 1.5f;

        [Tooltip("Seconds the ball must be out of your hands before the hold meter starts " +
                 "refilling. This is what stops juggling: dropping and re-catching does not " +
                 "give you a fresh three seconds, it just pauses the clock.")]
        public float HoldRefillDelay = 2f;

        [Tooltip("Seconds of hold regained per second once refilling. 1 = real time, 0.5 = half " +
                 "as fast as you spent it, high numbers = near instant.")]
        public float HoldRefillRate = 1f;

        [Tooltip("Hold you need banked before you may grab at all. Without a floor you can grab " +
                 "on an empty meter and fumble in the same breath, which is a free punt.")]
        public float MinHoldToGrab = 0.5f;

        [Tooltip("How hard a fumble throws the ball forward. Forward rather than at your feet, " +
                 "so running the clock out still advances the ball instead of stalling play.")]
        public float FumbleForwardSpeed = 6f;

        [Header("Punch — the shot")]
        public bool PunchEnabled = true;

        [Tooltip("Impulse a punch adds, m/s. Your own velocity is added on top.")]
        public float PunchPower = 14f;

        [Tooltip("Upward part of a punch, as a fraction of its power. A little lift keeps shots " +
                 "off the floor without turning every punch into a lob.")]
        [Range(0f, 1f)] public float PunchLift = 0.18f;

        [Tooltip("Total width of the punch arc in front of you, in degrees.")]
        public float PunchConeDegrees = 90f;

        [Tooltip("How far a punch reaches, measured flat along the ground, in metres.")]
        public float PunchReach = 2f;

        [Tooltip("How far above the punch origin the ball can be and still be hit.")]
        public float PunchReachUp = 1.2f;

        [Tooltip("How far below the punch origin the ball can be and still be hit. Generous: " +
                 "a loose ball sits on the floor, roughly a metre under your hands.")]
        public float PunchReachDown = 1.8f;

        [Tooltip("Seconds between punches.")]
        public float PunchCooldown = 0.4f;

        [Tooltip("ON: you must drop the ball before you can shoot it — a slower, more contested " +
                 "game. OFF (default): punching while carrying releases and strikes in one press.")]
        public bool TwoBeatRelease = false;

        [Tooltip("A punch that strips a carrier sends the ball away along your aim. Off drops it " +
                 "at their feet instead.")]
        public bool StripSendsBall = true;

        [Header("Scramble (2026-12-10: the kickoff grab-punch fight)")]
        [Tooltip("Seconds after a grab in which nobody can strip you. Every grab gets a moment " +
                 "of possession instead of being undone the same instant.")]
        public float GrabProtectSeconds = 0.5f;

        [Tooltip("Seconds after a strip in which nobody can catch the ball, the stripper " +
                 "included, so it travels and has to be chased.")]
        public float StripNoCatchSeconds = 0.4f;

        [Tooltip("Seconds a stripped player cannot punch. They already cannot grab for Grab " +
                 "Cooldown. Winning a strip then means something.")]
        public float StripStaggerSeconds = 0.35f;

        [Tooltip("Speed a stripped player is knocked along the strip, m/s.")]
        public float StripKnockback = 3f;

        [Tooltip("Both players punch the loose ball within Clash Window of each other: it pops " +
                 "straight up and both are knocked apart. A tip-off instead of a slap fight.")]
        public bool ClashEnabled = true;

        [Tooltip("Seconds between the two punches that still counts as together.")]
        public float ClashWindow = 0.12f;

        [Tooltip("Extra reach for the second punch of a clash, metres: the first punch has " +
                 "already moved the ball a little.")]
        public float ClashExtraReach = 1.5f;

        [Tooltip("Speed the ball pops straight up in a clash, m/s.")]
        public float ClashPopSpeed = 9f;

        [Tooltip("Speed both players are knocked apart in a clash, m/s.")]
        public float ClashKnockback = 5f;

        [Tooltip("Seconds nobody can catch the ball after a clash.")]
        public float ClashNoCatchSeconds = 0.5f;

        [Tooltip("Seconds the whole game freezes on a strip or a clash, so the hit lands. 0: off.")]
        [Range(0f, 0.2f)] public float HitStopSeconds = 0.05f;

        [Header("Carry debuffs — play these against each other")]
        [Tooltip("Top speed lost while carrying, as a fraction.")]
        [Range(0f, 0.9f)] public float CarryTopSpeedPenalty = 0.15f;

        [Tooltip("Steering lost while carrying, as a fraction.")]
        [Range(0f, 0.9f)] public float CarryTurnPenalty = 0f;

        [Tooltip("Forbid the ollie while carrying.")]
        public bool CarryBlocksOllie = false;

        [Tooltip("Tricks land but are credited nothing while carrying. WARNING: with this on, a " +
                 "carrier is never 'in a trick', so ball contact cannot disturb them either — " +
                 "carrying becomes the safest state in the game. Default off for that reason.")]
        public bool CarryBlocksTrickCredit = false;

        [Header("Dummy defender")]
        [Tooltip("Grabs the ball whenever it is loose and in range, with no input at all. " +
                 "Turns a static prop into something to practise stripping against.")]
        public bool AutoGrab = false;

        [Header("Debug (read-only)")]
        [SerializeField] private bool _carrying;
        [SerializeField] private float _holdRemaining;
        [SerializeField] private float _timeSinceRelease;
        [SerializeField] private float _grabCooldownRemaining;
        [SerializeField] private float _punchCooldownRemaining;
        [SerializeField] private float _lastPunchSpeed;
        [SerializeField] private float _carryTime;
        [SerializeField] private string _lastEvent = "-";

        public bool Carrying => _carrying;

        /// <summary>
        /// Set by the power-ups while a player holds an item: punch fires the item instead, so
        /// this handler does not punch. Only while not carrying; a carrier punches as normal.
        /// </summary>
        [System.NonSerialized] public bool PunchSuppressed;

        /// <summary>
        /// Set by the power-ups while this player is frozen in ice: they can neither hold nor
        /// grab the ball. A knockdown does the same on its own (see HandsOut).
        /// </summary>
        [System.NonSerialized] public bool HandsBlocked;

        /// <summary>Frozen or knocked down: no carrying, no grabbing.</summary>
        public bool HandsOut => HandsBlocked || (_trickController != null && _trickController.KnockedDown);

        /// <summary>Set by the Helmet power-up: nobody can strip the ball from this player.</summary>
        [System.NonSerialized] public bool StripImmune;

        /// <summary>Just grabbed it: inside GrabProtectSeconds.</summary>
        public bool FreshGrab => _carrying && _carryTime < GrabProtectSeconds;

        /// <summary>Nobody can strip this player right now: a helmet, or a fresh grab.</summary>
        public bool StripBlocked => StripImmune || FreshGrab;

        /// <summary>Would a punch connect right now? On the HUD, so a whiff is legible.</summary>
        public bool BallInPunchArc => Ball != null && !Ball.Carried && InPunchArc();

        /// <summary>
        /// Would pressing punch right now do something to the ball? A loose ball in the arc, or
        /// an opponent carrying it within reach (a strip). False while carrying (that is a shot,
        /// not a reach), on cooldown, while an item would fire instead, or against a helmet.
        /// The reach ring shows exactly this.
        /// </summary>
        public bool PunchWouldConnect
        {
            get
            {
                if (!PunchEnabled || Ball == null || _carrying || PunchSuppressed || _punchCooldownRemaining > 0f)
                {
                    return false;
                }

                if (Board != null && Board.Frozen)
                {
                    return false;
                }

                if (Ball.Carried && !(Ball.Holder is BallHandler victim && victim != this && !victim.StripBlocked))
                {
                    return false;
                }

                return InPunchArc();
            }
        }

        /// <summary>
        /// The punch button swung: a punch, a whiff, a shot from a carry, or an item fired.
        /// Raised once per swing that got past the cooldown. The swing animation and sound hang
        /// off this.
        /// </summary>
        public event System.Action Swung;

        /// <summary>The punch hit the ball (a punch, a shot from a carry, or a strip), at the ball's position.</summary>
        public event System.Action<Vector3> Struck;

        /// <summary>Tell the swing animation and sound that the punch button swung for something else (an item).</summary>
        public void AnnounceSwing() => Swung?.Invoke();

        /// <summary>Tell the hit burst something else (the dive) knocked the ball, at this position.</summary>
        public void AnnounceStrike(Vector3 at) => Struck?.Invoke(at);
        public float HoldRemaining => _holdRemaining;
        public bool HoldMeterFull => _holdRemaining >= HoldSeconds - 0.01f;
        public bool CanGrabNow => !HoldLimitEnabled || _holdRemaining >= MinHoldToGrab;
        public float GrabCooldownRemaining => _grabCooldownRemaining;
        public float PunchCooldownRemaining => _punchCooldownRemaining;
        public float LastPunchSpeed => _lastPunchSpeed;
        public string LastEvent => _lastEvent;

        /// <summary>Where the ball sits while this handler carries it.</summary>
        public Vector3 CarryWorldPoint => BodyPosition + (BodyRotation * EffectiveCarryOffset);

        /// <summary>
        /// The carry offset, pushed outward by the carried ball's radius. CarryOffset alone is
        /// a point, and a point is the wrong thing to aim at: the bigger the ball, the further
        /// its surface reaches back toward the rider, so a fixed offset that looks right at
        /// 0.7 m clips straight through the body at 1.2 m.
        /// </summary>
        public Vector3 EffectiveCarryOffset
        {
            get
            {
                if (!ClearCarryForBallSize || Ball == null)
                {
                    return CarryOffset;
                }

                var flat = new Vector3(CarryOffset.x, 0f, CarryOffset.z);


                if (flat.sqrMagnitude < 0.0001f)
                {
                    return CarryOffset;
                }

                return CarryOffset + (flat.normalized * (Ball.CarriedRadius + CarryClearance));
            }
        }

        // Board.Body is null outside play mode (Awake has not run), which gizmos hit.
        private Vector3 BodyPosition =>
            Board != null && Board.Body != null ? Board.Body.position : transform.position;

        // A dummy never moves, so reading its transform is safe. A board's transform is the
        // rendered pose during the physics step and must never be read there.
        //
        // The rider's facing, not the board's nose: the ball is carried in front of the rider as
        // seen, and punched the way they face, whichever end of the board leads.
        private Quaternion BodyRotation =>
            Board != null ? Quaternion.Euler(0f, Board.FacingHeading, 0f) : transform.rotation;

        private Vector3 BodyVelocity =>
            Board != null && Board.Body != null ? Board.Body.linearVelocity : Vector3.zero;

        private Vector3 AimDirection => BodyRotation * Vector3.forward;

        private void Awake()
        {
            if (Ball == null)
            {
                Ball = FindFirstObjectByType<BallController>();
            }

            if (Board == null)
            {
                Board = GetComponent<BoardController>();
            }

            _holdRemaining = HoldSeconds;
        }

        private void FixedUpdate()
        {
            SimulateTick(Time.fixedDeltaTime);
        }

        /// <summary>One step of possession. Public and dt-explicit, like everything else here.</summary>
        public void SimulateTick(float dt)
        {
            // Held by the match, exactly as the board and the ball are (#24, #29). This is the
            // load-bearing one of the three: a frozen board throws its input away, so without
            // this the handler read GrabHeld = false, took it for the player letting go, and
            // dropped the ball at the whistle. Nothing in a freeze may cost you possession.
            //
            // Cooldowns and the hold timer are held too. A fumble fired during a countdown
            // would throw the ball across an arena in which nothing else is allowed to move.
            if (Board != null && Board.Frozen)
            {
                if (_carrying)
                {
                    // The carrier's real velocity, not zero. A frozen board keeps its vertical
                    // velocity and keeps falling, so zero here would have the readout say the
                    // ball is still while MovePosition walks it down — which is exactly the
                    // contradiction the ternary in BallController was removed to avoid.
                    Ball?.SetCarryPoint(CarryWorldPoint, BodyVelocity);
                }

                return;
            }

            _grabCooldownRemaining = Mathf.Max(0f, _grabCooldownRemaining - dt);
            _punchCooldownRemaining = Mathf.Max(0f, _punchCooldownRemaining - dt);

            SyncGrabToggle();

            if (Ball == null)
            {
                return;
            }

            BoardInputState input = Board != null ? Board.LastInput : default;
            bool grabHeld = AutoGrab || input.GrabHeld;

            if (_carrying)
            {
                _carryTime += dt;
                Ball.SetCarryPoint(CarryWorldPoint, BodyVelocity);
                TickHoldTimer(dt);
            }
            else
            {
                RefillHoldMeter(dt);
            }

            // Frozen or down and somehow still holding it (2026-12-10: a freeze hit could leave
            // the ball with the player): it goes, every step, whatever caused it.
            if (_carrying && HandsOut)
            {
                LoseBall(BodyVelocity + (AimDirection * FumbleForwardSpeed));
            }

            if (input.PunchPressed && (_carrying || !PunchSuppressed))
            {
                TryPunch();
            }

            if (_carrying && !grabHeld)
            {
                Drop();
            }
            else if (!_carrying && grabHeld)
            {
                TryGrab();
            }

            ApplyCarryDebuffs();
        }

        private void TickHoldTimer(float dt)
        {
            if (!HoldLimitEnabled)
            {
                _holdRemaining = HoldSeconds;
                return;
            }

            _holdRemaining -= dt;

            if (_holdRemaining > 0f)
            {
                return;
            }

            // Fumbled, not bailed. What a bail costs is #6's decision, not this ticket's.
            Ball.Release(BodyVelocity + (AimDirection * FumbleForwardSpeed), Ball.FumbleClips);
            _carrying = false;
            _holdRemaining = 0f;
            _timeSinceRelease = 0f;
            _grabCooldownRemaining = GrabCooldown;
            _lastEvent = "FUMBLE (held too long)";
        }

        /// <summary>
        /// The hold meter is a budget, not a per-grab timer. It only starts coming back once the
        /// ball has been out of your hands for a while — otherwise dropping and re-catching
        /// refills it, and you can juggle the ball down the pitch forever with no clock on you.
        /// </summary>
        private void RefillHoldMeter(float dt)
        {
            if (!HoldLimitEnabled)
            {
                _holdRemaining = HoldSeconds;
                return;
            }

            _timeSinceRelease += dt;

            if (_timeSinceRelease < HoldRefillDelay)
            {
                return;
            }

            _holdRemaining = Mathf.Min(HoldSeconds, _holdRemaining + (HoldRefillRate * dt));
        }

        private void TryGrab()
        {
            if (!GrabEnabled || _grabCooldownRemaining > 0f || Ball.Carried || Ball.CatchLocked || HandsOut)
            {
                return;
            }

            if (!CanGrabNow)
            {
                _lastEvent = $"no grab — meter {_holdRemaining:0.0}s / needs {MinHoldToGrab:0.0}s";
                return;
            }

            if (!AllowAirborneGrab && Board != null && !Board.Grounded)
            {
                return;
            }

            if (Vector3.Distance(Ball.Position, CarryWorldPoint) > CarryRadius)
            {
                return;
            }

            // Closing speed, not raw speed: a ball travelling alongside you at 20 m/s is catchable,
            // one arriving at your chest at 20 m/s is a shot and should bounce off.
            Vector3 relative = Ball.Velocity - BodyVelocity;
            Vector3 toCarrier = (CarryWorldPoint - Ball.Position).normalized;
            float closing = Vector3.Dot(relative, toCarrier);

            if (closing > MaxClosingSpeed)
            {
                _lastEvent = $"missed catch (closing {closing:0.0} m/s)";
                return;
            }

            Ball.Attach(this, CarryWorldPoint, BodyVelocity);
            _carrying = true;
            _carryTime = 0f;
            _lastEvent = $"GRAB ({_holdRemaining:0.0}s of hold left)";
        }

        private void Drop()
        {
            Ball.Release(BodyVelocity);
            _carrying = false;
            _timeSinceRelease = 0f;
            _grabCooldownRemaining = Mathf.Max(_grabCooldownRemaining, RegrabDelay);
            _lastEvent = "drop";
        }

        private void TryPunch()
        {
            if (!PunchEnabled || _punchCooldownRemaining > 0f)
            {
                return;
            }

            _punchCooldownRemaining = PunchCooldown;
            Swung?.Invoke();

            if (_carrying)
            {
                if (TwoBeatRelease)
                {
                    _lastEvent = "punch blocked (two-beat: drop first)";
                    return;
                }

                _carrying = false;
                _timeSinceRelease = 0f;
                _grabCooldownRemaining = Mathf.Max(_grabCooldownRemaining, RegrabDelay);
                Strike("PUNCH (from carry)");
                return;
            }

            if (TryClash())
            {
                return;
            }

            if (!InPunchArc())
            {
                _lastEvent = "punch — whiff";
                return;
            }

            // Stripping someone. The ball is at their carry point, so aiming at the body and
            // aiming at the ball are nearly the same shot — which is the distinction #17 has
            // to decide is worth keeping.
            if (Ball.Carried && Ball.Holder is BallHandler victim && victim != this)
            {
                if (victim.StripBlocked)
                {
                    _lastEvent = victim.StripImmune ? "punch — blocked (helmet)" : "punch — blocked (just grabbed)";
                    return;
                }

                victim.ForceRelease(AimDirection);
                HitStop.Freeze(HitStopSeconds);

                if (!StripSendsBall)
                {
                    Ball.Release(Vector3.zero, Ball.PunchClips);
                    Ball.LockCatch(StripNoCatchSeconds);
                    Struck?.Invoke(Ball.Position);
                    _lastEvent = "STRIP (dropped at their feet)";
                    return;
                }

                Strike("STRIP");
                Ball.LockCatch(StripNoCatchSeconds);
                return;
            }

            Strike("PUNCH");
        }

        private void Strike(string label)
        {
            Vector3 direction = (AimDirection + (Vector3.up * PunchLift)).normalized;
            Vector3 velocity = BodyVelocity + (direction * PunchPower);

            Struck?.Invoke(Ball.Position);
            Ball.Release(velocity, Ball.PunchClips);
            Ball.NoteStrike(this);

            _lastPunchSpeed = velocity.magnitude;
            _lastEvent = $"{label} {_lastPunchSpeed:0.0} m/s";
        }

        /// <summary>
        /// The other player punched the loose ball a moment ago and this punch comes in on top:
        /// the ball pops straight up, both riders are knocked apart, and for a moment nobody can
        /// catch it. Turns the kickoff slap fight into a tip-off.
        /// </summary>
        private bool TryClash()
        {
            if (!ClashEnabled || _carrying || Ball.Carried || Ball.SinceStrike > ClashWindow)
            {
                return false;
            }

            if (!(Ball.LastStriker is BallHandler other) || other == this)
            {
                return false;
            }

            if (Vector3.Distance(PunchOrigin, Ball.Position) > PunchReach + ClashExtraReach + Ball.Radius)
            {
                return false;
            }

            Vector3 apart = BodyPosition - other.BodyPosition;
            apart.y = 0f;
            apart = apart.sqrMagnitude > 0.0001f ? apart.normalized : -AimDirection;

            Knock(apart * ClashKnockback);
            other.Knock(-apart * ClashKnockback);

            Struck?.Invoke(Ball.Position);
            Ball.Release(Vector3.up * ClashPopSpeed, Ball.PunchClips);
            Ball.LockCatch(ClashNoCatchSeconds);

            // Nobody's strike any more: a third punch is a normal punch, not another clash.
            Ball.NoteStrike(null);
            HitStop.Freeze(HitStopSeconds);

            _lastEvent = "CLASH";
            other._lastEvent = "CLASH";
            return true;
        }

        /// <summary>A shove along the ground. A dummy with no board stands firm.</summary>
        private void Knock(Vector3 velocity)
        {
            if (Board != null && Board.Body != null)
            {
                Board.Body.linearVelocity += new Vector3(velocity.x, 0f, velocity.z);
            }
        }

        /// <summary>
        /// The arc is measured FLAT, with height handled separately. Measuring the angle in 3D
        /// looks right and plays wrong: the punch starts at chest height and a loose ball sits
        /// on the floor, so standing next to it puts the ball nearly 60 degrees below your aim
        /// and every punch at your own feet whiffs.
        /// </summary>
        private bool InPunchArc()
        {
            Vector3 origin = PunchOrigin;
            Vector3 toBall = Ball.Position - origin;

            float height = toBall.y;
            if (height > PunchReachUp + Ball.Radius || height < -(PunchReachDown + Ball.Radius))
            {
                return false;
            }

            Vector3 flat = new Vector3(toBall.x, 0f, toBall.z);
            if (flat.magnitude > PunchReach + Ball.Radius)
            {
                return false;
            }

            // Right on top of the ball: there is no direction to compare, so it counts.
            if (flat.sqrMagnitude < 0.0001f)
            {
                return true;
            }

            Vector3 aimFlat = new Vector3(AimDirection.x, 0f, AimDirection.z);

            return Vector3.Angle(aimFlat, flat) <= PunchConeDegrees * 0.5f;
        }

        private Vector3 PunchOrigin =>
            BodyPosition + (BodyRotation * new Vector3(0f, CarryOffset.y, 0f));

        /// <summary>
        /// Losing the ball for any reason the player did not choose — the hold limit fumbling it,
        /// being stripped, bailing while carrying — has to switch the grab toggle back off.
        ///
        /// A held button cannot go out of sync with the world; a toggle can. Without this the
        /// toggle still reads "carrying" while your hands are empty, so the next tap would clear
        /// an invisible state instead of grabbing, and feel like a dropped input.
        /// </summary>
        private void SyncGrabToggle()
        {
            if (_wasCarrying && !_carrying && Board != null)
            {
                if (Board.InputSource is FiftyFifty.Board.PlayerBoardInput player)
                {
                    player.ClearGrabToggle();
                }
            }

            _wasCarrying = _carrying;
        }

        private bool _wasCarrying;

        /// <summary>
        /// A bail while carrying fumbles the ball. #7 filed this rule on #6 because bail did not
        /// exist yet; this is it arriving.
        ///
        /// Subscribed rather than polled, and optional: a board with no trick component simply
        /// never raises it, so nothing here changes in a scene that has none.
        /// </summary>
        private void OnEnable()
        {
            _trickController = Board != null
                ? Board.GetComponent<FiftyFifty.Board.Tricks.BoardTrickController>()
                : null;

            if (_trickController != null)
            {
                _trickController.Bailed += OnBoardBailed;
            }
        }

        private void OnDisable()
        {
            if (_trickController != null)
            {
                _trickController.Bailed -= OnBoardBailed;
            }
        }

        private void OnBoardBailed()
        {
            if (!_carrying || Ball == null)
            {
                return;
            }

            Ball.Release(BodyVelocity + (AimDirection * FumbleForwardSpeed), Ball.FumbleClips);
            _carrying = false;
            _timeSinceRelease = 0f;
            _grabCooldownRemaining = Mathf.Max(_grabCooldownRemaining, GrabCooldown);
            _lastEvent = "BAIL FUMBLE";
        }

        private FiftyFifty.Board.Tricks.BoardTrickController _trickController;

        /// <summary>
        /// Stripped by another player: lose the ball, stagger (no punching for a moment) and
        /// get knocked along the strip.
        /// </summary>
        public void ForceRelease(Vector3 knockDirection)
        {
            ForceRelease();
            _punchCooldownRemaining = Mathf.Max(_punchCooldownRemaining, StripStaggerSeconds);
            Knock(knockDirection.normalized * StripKnockback);
        }

        /// <summary>
        /// Let go of the ball for good: it leaves at the given velocity, and the grab cooldown
        /// runs. Safe to call when not carrying. For hits that knock the ball loose.
        /// </summary>
        public void LoseBall(Vector3 velocity)
        {
            bool holding = Ball != null && Ball.Holder == this;

            if (!holding && !_carrying)
            {
                return;
            }

            if (holding)
            {
                Ball.Release(velocity, Ball.FumbleClips);
            }

            _carrying = false;
            _timeSinceRelease = 0f;
            _grabCooldownRemaining = Mathf.Max(_grabCooldownRemaining, GrabCooldown);
            _lastEvent = "LOST THE BALL";
        }

        /// <summary>Someone took it off us. Called by whoever did.</summary>
        public void ForceRelease()
        {
            _carrying = false;
            _timeSinceRelease = 0f;
            _grabCooldownRemaining = Mathf.Max(_grabCooldownRemaining, GrabCooldown);
            _lastEvent = "STRIPPED";
        }

        private void ApplyCarryDebuffs()
        {
            if (Board == null)
            {
                return;
            }

            Board.ExternalTopSpeedScale = _carrying ? 1f - CarryTopSpeedPenalty : 1f;
            Board.ExternalTurnScale = _carrying ? 1f - CarryTurnPenalty : 1f;
            Board.OllieBlocked = _carrying && CarryBlocksOllie;
            Board.TrickCreditBlocked = _carrying && CarryBlocksTrickCredit;
        }

        /// <summary>Puts possession back to nothing. Used by the test scene's reset keys.</summary>
        public void ResetPossession()
        {
            _carrying = false;
            _holdRemaining = HoldSeconds;
            _timeSinceRelease = HoldRefillDelay;
            _grabCooldownRemaining = 0f;
            _punchCooldownRemaining = 0f;
            _lastEvent = "-";
            ApplyCarryDebuffs();
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(0.2f, 0.9f, 0.6f, 0.9f);
            Gizmos.DrawWireSphere(CarryWorldPoint, Ball != null ? Ball.CarriedRadius : 0.12f);

            Vector3 origin = PunchOrigin;
            Gizmos.color = new Color(1f, 0.5f, 0.15f, 0.9f);

            float half = PunchConeDegrees * 0.5f;
            for (float angle = -half; angle <= half; angle += half)
            {
                Vector3 direction = Quaternion.AngleAxis(angle, Vector3.up) * AimDirection;
                Gizmos.DrawLine(origin, origin + (direction * PunchReach));
            }
        }
    }
}
