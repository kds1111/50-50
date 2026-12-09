using UnityEngine;

namespace FiftyFifty.Board
{
    /// <summary>
    /// Skateboard movement.
    ///
    /// Physics owns POSITION. The controller owns ROTATION. The rigidbody's rotation is
    /// frozen, and orientation is set directly each step from a heading angle plus the slope
    /// underneath. Nothing can torque the board, so it cannot end up on its back, cannot roll
    /// while carving, and cannot tumble out of an ollie.
    ///
    /// That is a deliberate trade (settled on #16): the board no longer reacts physically to
    /// being knocked. When contact should spin a player, that becomes an explicit rule rather
    /// than an argument with the solver.
    ///
    /// Model:
    ///   - Constant acceleration on the right trigger.
    ///   - Grip: sideways velocity is scrubbed, not simulated per truck, and drops for a
    ///     crooked landing or a held powerslide (#18).
    ///   - No switch stance. A lead-end flag picks which end of the board drives (#19).
    ///   - Instant ollie, single height.
    ///   - In the air: yaw only. The board stays flat and lands flat.
    ///   - On the ground: the board follows the slope it is riding.
    ///   - Roll is visual only, on the deck mesh, and never touches physics.
    ///
    /// All simulation runs in FixedUpdate. Nothing mutates board state outside it.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class BoardController : MonoBehaviour
    {
        [Header("Input")]
        [Tooltip("Where intent comes from. Leave empty to find one on this object.")]
        public BoardInputSource InputSource;

        [Header("Suspension")]
        [Tooltip("Points the board is suspended from, in local space. Four is a skateboard.")]
        public Vector3[] WheelPoints =
        {
            new Vector3(-0.14f, 0f, 0.28f),
            new Vector3(0.14f, 0f, 0.28f),
            new Vector3(-0.14f, 0f, -0.28f),
            new Vector3(0.14f, 0f, -0.28f),
        };

        [Tooltip("How far the board floats above the ground at rest.")]
        public float RideHeight = 0.18f;

        [Tooltip("How far past the ride height the suspension still reaches.")]
        public float SuspensionTravel = 0.22f;

        [Tooltip("Stiffness, as acceleration per metre of error.")]
        public float SpringStrength = 140f;

        [Tooltip("Bounce absorption. Critical damping is roughly 2 x sqrt(SpringStrength) " +
                 "(~24 at strength 140). Keep it at or above that: overdamped never bounces, " +
                 "it just settles. Below it the board rings on bumps.")]
        public float SpringDamper = 24f;

        [Tooltip("Extra reach below full extension where a wheel still counts as touching, " +
                 "so ground contact does not flicker at the edge of the ray.")]
        public float GroundedHysteresis = 0.08f;

        [Tooltip("Cap on suspension acceleration, m/s squared.")]
        public float MaxSpringAcceleration = 220f;

        [Tooltip("How close to the ride height counts as actually landed. Small: this is what " +
                 "makes a landing register on the ground rather than in mid-air.")]
        public float GroundedTolerance = 0.06f;

        [Header("Drive")]
        [Tooltip("Acceleration at full trigger, in m/s squared.")]
        public float Acceleration = 14f;

        [Tooltip("Speed the board will not accelerate past. Gravity and ramps can still exceed it.")]
        public float TopSpeed = 12f;

        [Tooltip("How quickly a coasting board loses speed.")]
        public float RollingResistance = 0.25f;

        [Tooltip("Deceleration at full brake.")]
        public float BrakeStrength = 9f;

        [Tooltip("Once stopped, holding the brake backs the board up. Off makes the brake a " +
                 "brake and nothing else.")]
        public bool ReverseEnabled = true;

        [Tooltip("Forward speed below which the brake stops braking and starts reversing. Small " +
                 "and positive: it is the handover point, not a deadzone.")]
        public float ReverseThreshold = 0.4f;

        [Tooltip("Acceleration while reversing, m/s squared. Deliberately weaker than forward " +
                 "drive — reversing is for getting off a wall, not for playing.")]
        public float ReverseAcceleration = 7f;

        [Tooltip("Fastest the board will travel backwards, m/s.")]
        public float ReverseTopSpeed = 5f;

        [Tooltip("Seconds the brake must stay held after stopping before it starts reversing. " +
                 "Without it, every brake down to walking pace rolls you backwards by accident.")]
        public float ReverseEngageDelay = 0.25f;

        [Header("Steering")]
        [Tooltip("Turn rate in degrees per second at full lock.")]
        public float TurnRate = 130f;

        [Tooltip("Speed at which steering reaches full strength. Below this it scales down.")]
        public float FullSteerSpeed = 3f;

        [Tooltip("How much sideways velocity is scrubbed, as a fraction per 1/60s. 1 = fully on " +
                 "rails, 0 = frictionless ice. Tuned down from 0.92 to 0.2 by playing #18: the " +
                 "rails version drove like the board was slotted into the floor.")]
        [Range(0f, 1f)] public float SidewaysGrip = 0.2f;

        [Tooltip("Steer like a car backing up, where the stick swings the tail. Off by default: " +
                 "the board's rotation is commanded rather than simulated, so 'left turns left' " +
                 "stays true whichever way you are rolling.")]
        public bool InvertSteerInReverse = false;

        [Header("Lead end (#19)")]
        [Tooltip("Below this speed a landing has no meaningful direction of travel, so which " +
                 "end leads is left as it was rather than picked from noise.")]
        public float LeadEndMinSpeed = 1f;

        [Header("Traction — landing slide (#18)")]
        [Tooltip("Land crooked and the board keeps its heading while momentum carries on the old " +
                 "line, grip returning over the next moment. Off restores the on-rails board.")]
        public bool LandingSlideEnabled = true;

        [Tooltip("Degrees between the nose and the direction of travel that count as a straight " +
                 "landing. Every real landing is a degree or two out; without this the board " +
                 "skates on every touchdown.")]
        public float SlideDeadzoneDegrees = 15f;

        [Tooltip("Angle between the leading end and the direction of travel at which the slide " +
                 "is at full strength. Measured from the lead end (#19), so 90 — fully sideways — " +
                 "is the most crooked a landing can be, and a clean 180 does not slide at all.")]
        public float SlideFullAngleDegrees = 90f;

        [Tooltip("Sideways grip at a full-strength slide, against SidewaysGrip when hooked up. " +
                 "Careful with this number: grip is a fraction removed per 1/60s, so it bites far " +
                 "harder than it reads — a floor of 0.2 still scrubs a quarter of the slide every " +
                 "step. 0 is a free slide that keeps every bit of sideways momentum.")]
        [Range(0f, 1f)] public float SlideGripFloor = 0f;

        [Tooltip("Seconds of slide at the edge of the deadzone — a barely crooked landing.")]
        public float SlideSecondsAtDeadzone = 0.25f;

        [Tooltip("Seconds of slide at a full-strength landing.")]
        public float SlideSecondsAtFullAngle = 0.8f;

        [Tooltip("Fraction of sideways speed taken at the moment of a full-strength landing, so " +
                 "landing crooked costs something. 0 makes a slide free.")]
        [Range(0f, 1f)] public float SlideLandingScrub = 0.18f;

        [Tooltip("Slowest landing that can slide, m/s. Below it the board just sets down.")]
        public float SlideMinSpeed = 2f;

        [Header("Traction — powerslide (#18)")]
        [Tooltip("L3 (or Left Shift) plus a steering direction breaks traction for a quick turn.")]
        public bool PowerslideEnabled = true;

        [Tooltip("Sideways grip while the powerslide is held. 0 keeps all of your momentum " +
                 "through the drift, which is what it was tuned to by playing #18.")]
        [Range(0f, 1f)] public float PowerslideGrip = 0f;

        [Tooltip("Turn rate multiplier while held. Breaking traction alone gives a SLOWER turn, " +
                 "not a faster one — the board pivots at the same rate while momentum ignores " +
                 "it — so the sharpness has to be explicit.")]
        public float PowerslideTurnMultiplier = 1.7f;

        [Tooltip("Slowest speed at which the powerslide does anything, m/s. Without a floor it " +
                 "is a free pivot button and the steering model stops mattering.")]
        public float PowerslideMinSpeed = 3f;

        [Tooltip("Ignore the throttle while powersliding, so the drift spends the speed you had. " +
                 "This is what stops drifting every corner being strictly better than turning.")]
        public bool PowerslideBlocksThrottle = true;

        [Tooltip("Fraction of speed per second bled while powersliding. 0 by default — the " +
                 "throttle block is the intended cost; this is the second dial if it is not enough.")]
        [Range(0f, 1f)] public float PowerslideDragPerSecond = 0f;

        [Tooltip("Seconds for grip to ramp back after the powerslide is released.")]
        public float PowerslideRecoverySeconds = 0.35f;

        [Header("Facing")]
        [Tooltip("How quickly the rider, and a carried ball, turn to face the way the board is " +
                 "travelling. Higher = quicker. It eases round, never snaps.")]
        public float FacingSmoothing = 6f;

        [Tooltip("Speed, m/s, below which the rider faces the way the board is pointed rather than " +
                 "the way it is drifting, so a nudge at rest does not swing the rider round.")]
        public float FacingMinSpeed = 1f;

        [Tooltip("In the air, keep facing the way you are travelling. Off: the rider turns with the " +
                 "board in the air, so a spin reads as a spin rather than the board turning under a " +
                 "rider who stays still.")]
        public bool FaceMomentumInAir = false;

        [Header("Slope")]
        [Tooltip("How quickly the board tilts to match the ground it is riding. Higher = snappier.")]
        public float SlopeFollowSpeed = 12f;

        [Tooltip("Steepest slope the board will tilt to match, in degrees. Past this it levels off " +
                 "and loses the surface. For quarter pipes that reach vertical, use 89 (not 90: at " +
                 "exactly vertical there is no 'up the wall' to face).")]
        public float MaxSlopeAngle = 60f;

        [Tooltip("Leaving a steep ramp into the air, keep the ramp's angle until landing instead of " +
                 "levelling off, so the board drops back onto the face lined up with it. Spins turn " +
                 "the board flat against the face.")]
        public bool HoldRampAngleInAir = true;

        [Tooltip("Steepness, degrees, the board must be leaving from for it to keep the ramp's angle " +
                 "in the air. Shallower take-offs level off as usual.")]
        public float HoldRampMinAngle = 50f;

        [Tooltip("Metres below its take-off height the board may fall while holding the ramp's angle. " +
                 "Further, and it missed the ramp: it levels off before reaching the floor.")]
        public float HoldRampDropBelow = 1.5f;

        [Tooltip("Longest the board holds the ramp's angle in one jump, in seconds, whatever happens.")]
        public float HoldRampMaxSeconds = 3f;

        [Tooltip("Leaving a steep ramp going up, how much of the speed carrying the board over the " +
                 "top is taken away, so it goes straight up and drops back in as off a real quarter " +
                 "pipe. 1: all of it. 0: none, the board keeps its forward drift. Speed along the " +
                 "ramp, sideways, is never touched. Also how much an ollie on a steep face pops up " +
                 "rather than out from the face.")]
        [Range(0f, 1f)] public float StraightenVertAir = 1f;

        [Tooltip("Steepness, degrees, the board must be leaving from for its air to be straightened. " +
                 "Below it, ramps launch you forward as usual — a kicker should.")]
        public float StraightenMinAngle = 60f;

        [Header("Quarter pipe return")]
        [Tooltip("Off a quarter pipe (any piece with a QuarterPipe marker), going up, the board " +
                 "never carries over the top: all speed toward the wall is removed for the whole " +
                 "air, so it always comes back down onto the face. Off: the older behaviour " +
                 "(Straighten Vert Air and Straighten Min Angle above).")]
        public bool VertReturn = true;

        [Tooltip("Steepness, degrees, of the quarter pipe where the board leaves it for Vert Return " +
                 "to apply. Low, so a diagonal take-off low on the curve still comes back.")]
        public float VertReturnMinAngle = 20f;

        [Tooltip("In the air off a quarter pipe, turn the board (nose or tail, whichever is nearer) " +
                 "to point straight down the face, so it lands rolling away from the wall. Off: " +
                 "the board keeps whatever way the player pointed it.")]
        public bool VertLandDownhill = true;

        [Tooltip("How fast that turn is, degrees per second.")]
        public float VertLandTurnSpeed = 360f;

        [Header("Ollie")]
        [Tooltip("Upward speed added by an ollie, in m/s.")]
        public float PopVelocity = 5.2f;

        [Tooltip("Seconds after landing before another ollie is allowed.")]
        public float PopCooldown = 0.12f;

        [Tooltip("Seconds after a pop where the suspension ignores the ground, so the spring " +
                 "does not immediately fight the jump.")]
        public float PopGroundIgnoreTime = 0.12f;

        [Header("Air")]
        [Tooltip("Spin rate in the air, degrees per second. Stick left/right. Yaw only — the " +
                 "board stays flat, so it always lands flat.")]
        public float AirYawRate = 320f;

        [Tooltip("How quickly the board flattens out after leaving a slope.")]
        public float AirFlattenSpeed = 8f;

        [Tooltip("Air resistance.")]
        public float AirDrag = 0.02f;

        [Header("Landing")]
        [Tooltip("Seconds after touchdown where the suspension is extra damped.")]
        public float LandingSettleTime = 0.2f;

        [Tooltip("How much stiffer the damper is during that settle window.")]
        public float LandingSettleDamping = 1f;

        [Header("Disturbance (ball contact)")]
        [Tooltip("Biggest heading wobble a hit can cause, in degrees either way. Capped hard on " +
                 "purpose (#7): a ball should cost you your line, never your orientation.")]
        public float MaxDisturbanceDegrees = 22f;

        [Tooltip("How fast the wobble oscillates, in Hz.")]
        public float DisturbanceFrequency = 3.5f;

        [Tooltip("How quickly the wobble dies away. Higher = shorter.")]
        public float DisturbanceDecay = 6f;

        [Tooltip("How long Disturbed stays true after a hit. NOTHING SIMULATED READS THIS - the " +
                 "only consumer is the ball's debug readout. It was written for a landing grade " +
                 "that does not exist: #6 and #8 made landing a binary land-or-bail and struck " +
                 "Sketchy, so there is no grade for contact to soften. Wire it to something or " +
                 "drop it.")]
        public float DisturbedFlagSeconds = 0.5f;

        [Tooltip("FALLBACK for #6's trick tag, used only when no BoardTrickController is " +
                 "present: airborne yaw past this many turns counts as being in a trick, which " +
                 "is what makes a plain ollie immune to ball contact. #6 landed and sets " +
                 "NamedTrickTag, which takes precedence - see that field. The fallback is kept " +
                 "on purpose rather than replaced, because it is what lets the trick component " +
                 "be removed without changing how the ball behaves.")]
        public float TrickYawTurnsThreshold = 0.25f;

        [Header("Physics")]
        [Tooltip("Extra gravity. 1 = normal. Higher makes airs snappier and less floaty.")]
        public float GravityScale = 1.6f;

        [Header("Visuals")]
        [Tooltip("Deck mesh, leaned into turns. VISUAL ONLY — never affects physics or heading.")]
        public Transform DeckVisual;

        [Tooltip("How far the deck tips into a full-lock turn, in degrees.")]
        public float LeanAngle = 14f;

        [Tooltip("How quickly the visual lean follows the stick.")]
        public float LeanSpeed = 8f;

        [Header("Debug (read-only)")]
        [SerializeField] private bool _grounded;
        [SerializeField] private float _speed;
        [SerializeField] private int _wheelsOnGround;
        [SerializeField] private float _heading;
        [SerializeField] private float _timeInAir;
        [SerializeField] private float _airYawTurns;
        [SerializeField] private float _landedYawTurns;
        /// <summary>
        /// Which end of the board is forward: +1 nose, -1 tail.
        ///
        /// A skateboard rolls along its wheels, so the direction you drive is always the
        /// board's own line — this only picks which way along it. That is the whole of #19:
        /// land a 180 and the board genuinely points backwards, this flips to -1, and you
        /// carry on exactly as you were, rolling tail-first. Nothing has to be corrected,
        /// because nothing is out of place.
        ///
        /// Simulation state: it decides what the throttle does, so it belongs in reconcile
        /// data.
        /// </summary>
        [SerializeField] private float _leadEnd = 1f;

        [SerializeField] private bool _powersliding;
        [SerializeField] private float _grip;
        [SerializeField] private bool _disturbed;

        public bool Grounded => _grounded;
        public float Speed => _speed;

        /// <summary>What the wheels last touched (kept through the air). Null before the first touch.</summary>
        public Collider GroundCollider => _groundCollider;

        /// <summary>The wheels are on a quarter pipe or bowl piece (one with a QuarterPipe marker).</summary>
        public bool OnQuarterPipe => _grounded && _groundCollider != null && _groundCollider.GetComponentInParent<QuarterPipe>() != null;
        public float TimeInAir => _timeInAir;
        public float Heading => _heading;

        /// <summary>Which end leads: +1 nose, -1 tail.</summary>
        public float LeadEnd => _leadEnd;

        /// <summary>
        /// The direction the player is actually driving — the board's heading, or a half turn
        /// from it when rolling tail-first. This is what the camera follows, which is why landing
        /// a 180 does not move the view: the board turned, the direction being driven did not.
        /// </summary>
        public float DriveHeading => _heading + (_leadEnd < 0f ? 180f : 0f);

        /// <summary>
        /// The way the rider faces, compass degrees: eased toward the direction of travel. The
        /// rider model and a carried ball both follow it, so the ball is always in front of the
        /// rider as seen.
        /// </summary>
        public float FacingHeading => _facing;

        /// <summary>The physics body. Read its pose rather than the transform — with
        /// interpolation on, the transform is the rendered pose, not the simulated one.</summary>
        public Rigidbody Body => _rb;

        /// <summary>Signed turns of yaw accumulated since leaving the ground. Reset by a pop.</summary>
        public float AirYawTurns => _airYawTurns;

        /// <summary>
        /// The yaw of the air that just ended, kept from touchdown until the next one. This is what
        /// a spin is named from.
        ///
        /// It exists because touchdown zeroes <see cref="AirYawTurns"/> in the same step, and the
        /// trick system reads after this controller does — so reading the live value on landing
        /// always saw 0, and every spin since the ball landed (#7) classified as a generic air.
        /// </summary>
        public float LandedYawTurns => _landedYawTurns;

        /// <summary>An ollie would fire this tick if asked for.</summary>
        public bool CanOllie => !OllieBlocked && _popTimer <= 0f;

        /// <summary>
        /// Set by a component that can take over the board's motion — BoardGrindController while
        /// it is enabled, null otherwise. Null is the board exactly as it was before grinds.
        /// </summary>
        [System.NonSerialized] public IBoardMotionOverride MotionOverride;

        /// <summary>
        /// Held still by the match: during a kickoff countdown and after the final whistle (#24).
        /// Input is ignored and the board does not roll. The camera still orbits — it reads the
        /// stick on its own, never through the board.
        /// </summary>
        [System.NonSerialized] public bool Frozen;

        /// <summary>
        /// Whether the rider is in a trick, which is what makes them vulnerable to the ball.
        ///
        /// #6 landed and supplies the real answer through <see cref="NamedTrickTag"/>. The yaw
        /// expression below is the fallback, used only when no trick component is present or it
        /// is switched off: a plain ollie accumulates no yaw, so it never counts as a trick,
        /// which is what keeps ollieing to block a goal free of risk. The two are not
        /// approximations of each other — under #6 only a NAMED trick makes you punishable and
        /// a pure spin never does, where the fallback treats any spin as one.
        /// </summary>
        public bool InTrick => NamedTrickTag != null
            ? NamedTrickTag()
            : !_grounded && Mathf.Abs(_airYawTurns) >= TrickYawTurnsThreshold;

        /// <summary>
        /// Set by BoardTrickController while it is enabled, and null otherwise. Null falls back
        /// to the yaw expression in <see cref="InTrick"/>, which is what makes the trick
        /// component removable without changing how the ball behaves in a scene without it.
        /// </summary>
        [System.NonSerialized] public System.Func<bool> NamedTrickTag;

        /// <summary>
        /// Cosmetic rotation of the deck mesh, set by BoardTrickController. Identity by default,
        /// which is exactly what the board looked like before tricks existed.
        ///
        /// VISUAL ONLY, and that is load-bearing: #16 froze the rigidbody's rotation and made
        /// the controller the sole owner of orientation, because every rotation bug this project
        /// had came from something else negotiating it. A kickflip turns this mesh 360 degrees
        /// while the simulation board stays flat and level underneath, so suspension, landing
        /// detection and grip never see an upside-down board.
        /// </summary>
        [System.NonSerialized] public Quaternion TrickVisualRotation = Quaternion.identity;

        /// <summary>Grip is below normal: either a crooked landing or a held powerslide.</summary>
        public bool Sliding => _grip < SidewaysGrip - 0.001f;

        /// <summary>The powerslide is held and biting.</summary>
        public bool Powersliding => _powersliding;

        /// <summary>Sideways grip in force this tick, for readouts.</summary>
        public float Grip => _grip;

        /// <summary>Degrees between the leading end and the direction of travel. 0 when barely
        /// moving. Measured from the lead end, so rolling tail-first in a straight line reads 0.</summary>
        public float SlipAngle
        {
            get
            {
                Vector3 flat = Vector3.ProjectOnPlane(_rb != null ? _rb.linearVelocity : Vector3.zero, Vector3.up);
                return flat.magnitude < 0.2f ? 0f : Vector3.Angle(Vector3.ProjectOnPlane(_forward * _leadEnd, Vector3.up), flat);
            }
        }

        /// <summary>True for a moment after ball contact ruined the board's line.</summary>
        public bool Disturbed => _disturbed;

        /// <summary>The intent this board acted on last tick. Read it rather than calling
        /// Read() again — the input source clears its one-shot latches when read, so a second
        /// caller would silently eat an ollie or a punch.</summary>
        public BoardInputState LastInput => _input;

        // The four below are written from outside by two owners: BallHandler every tick for the
        // carry debuffs (#7), and BoardTrickController during a knockdown, which zeroes the
        // board and re-asserts over the handler each step.

        /// <summary>Scales top speed from outside: the carry debuff, or 0 while knocked down.</summary>
        [System.NonSerialized] public float ExternalTopSpeedScale = 1f;

        /// <summary>
        /// A second top-speed multiplier, for power-ups (the Helmet). Separate from
        /// ExternalTopSpeedScale because the ball handler rewrites that one every step.
        /// </summary>
        [System.NonSerialized] public float ItemTopSpeedScale = 1f;

        /// <summary>Scales steering from outside, same idea.</summary>
        [System.NonSerialized] public float ExternalTurnScale = 1f;

        /// <summary>Set from outside to forbid the ollie: a carry debuff, or a knockdown.</summary>
        [System.NonSerialized] public bool OllieBlocked;

        /// <summary>
        /// Set from outside when tricks performed right now must not be credited. Nothing in
        /// this class reads it; PlayerBank does, so the bank has one place to look.
        /// </summary>
        [System.NonSerialized] public bool TrickCreditBlocked;

        /// <summary>
        /// The board just popped. Raised inside the physics step, for presentation (sound) only:
        /// a listener must not change the board.
        /// </summary>
        public event System.Action Popped;

        /// <summary>
        /// Stop the wheels finding the ground for a moment, as an ollie does, so a launch from
        /// outside (the dive) is not pulled back down by the suspension on its first step.
        /// </summary>
        public void SuppressGroundFor(float seconds)
        {
            _popIgnoreTimer = Mathf.Max(_popIgnoreTimer, seconds);
        }

        /// <summary>
        /// The board just touched down — the ground or a rail — with the seconds it spent in the
        /// air. Raised inside the physics step, for presentation only.
        /// </summary>
        public event System.Action<float> TouchedDown;

        private Rigidbody _rb;
        private PhysicsScene _physicsScene;
        private BoardInputState _input;
        private Vector3 _groundNormal = Vector3.up;
        private Vector3 _surfaceUp = Vector3.up;
        private bool _holdingRampAngle;
        private float _facing;
        private float _facingLastHeading;
        private bool _groundedLastOrientation;
        private Vector3 _holdUp = Vector3.up;
        private float _holdTakeoffY;
        private float _holdSeconds;
        private Collider _groundCollider;
        private bool _vertReturning;
        private Vector3 _vertOver;
        private float _popTimer;
        private float _popIgnoreTimer;
        private float _settleTimer;
        private float _reverseHoldTimer;
        private float _slideTimer;
        private float _slideDuration;
        private float _slideGrip;
        private float _powerslideRecoveryTimer;
        private float _wobbleAmplitude;
        private float _wobblePhase;
        private float _wobbleOffset;
        private float _disturbedTimer;
        private float _visualLean;
        private Vector3[] _wheelOrigins;
        private float[] _wheelDistances;
        private int _hitCount;
        private Vector3 _up = Vector3.up;
        private Vector3 _forward = Vector3.forward;
        private Vector3 _right = Vector3.right;
        private Vector3 _spawnPosition;
        private float _spawnHeading;

        private void Awake()
        {
            _rb = GetComponent<Rigidbody>();

            // Cast into THIS object's physics scene, not the global one. Identical in an ordinary
            // scene, and the difference is what lets the probes measure the board in a private
            // world without touching the scene you have open. It is also the shape stacked
            // scenes want later, where a server and a client each own their own physics.
            _physicsScene = gameObject.scene.GetPhysicsScene();
            _rb.interpolation = RigidbodyInterpolation.Interpolate;
            _rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            _rb.useGravity = false;

            // The whole point: physics never rotates the board. Orientation is ours.
            _rb.freezeRotation = true;

            if (InputSource == null)
            {
                InputSource = GetComponent<BoardInputSource>();
            }

            if (DeckVisual == null)
            {
                // BoardMesh is the cosmetic group everything visible hangs off. Deck is the
                // older, looser shape — scenes built before #6 still have it, and still work.
                DeckVisual = transform.Find("BoardMesh") ?? transform.Find("Deck");
            }

            _spawnPosition = transform.position;
            _grip = SidewaysGrip;
            _spawnHeading = transform.eulerAngles.y;
            _heading = _spawnHeading;
            _facing = _heading;
            _facingLastHeading = _heading;
            _surfaceUp = Vector3.up;
        }

        private void FixedUpdate()
        {
            SimulateTick(Time.fixedDeltaTime);
        }

        /// <summary>
        /// One simulation step. Public and dt-explicit so a test harness can drive the board
        /// without the player loop — which is how this gets measured rather than guessed at.
        /// </summary>
        public void SimulateTick(float dt)
        {
            _input = InputSource != null ? InputSource.Read() : default;

            if (Frozen)
            {
                // Read and thrown away, so a press during the countdown does not fire at "go".
                _input = default;
                Vector3 v = _rb.linearVelocity;
                _rb.linearVelocity = new Vector3(0f, v.y, 0f);
            }

            // Read the PHYSICS pose, never the transform. With interpolation on, transform is
            // the rendered pose during FixedUpdate — a slightly different height than physics
            // actually has. Feeding that into the suspension makes the spring chase its own
            // interpolation, which self-oscillates: the board bounces with no input at all.
            _up = _rb.rotation * Vector3.up;
            _forward = _rb.rotation * Vector3.forward;
            _right = _rb.rotation * Vector3.right;

            bool wasGrounded = _grounded;

            // A grind (#12) may own this tick's motion. Asked before gravity, because a board
            // held on a rail must not also be falling.
            if (MotionOverride != null && MotionOverride.Step(this, dt))
            {
                HoldForOverride(wasGrounded);
            }
            else
            {
                _rb.AddForce(Physics.gravity * GravityScale, ForceMode.Acceleration);
                ApplySuspension(dt);

                if (_grounded)
                {
                    if (!wasGrounded)
                    {
                        OnTouchdown(landingSlide: true);
                    }

                    UpdateTraction(dt);
                    Steer(dt);
                    ApplyDrive(dt);
                    ApplyGrip(dt);
                }
                else
                {
                    if (wasGrounded)
                    {
                        StraightenTakeoff();
                    }

                    EndTraction();
                    _timeInAir += dt;
                    SpinInAir(dt);
                    _rb.AddForce(-_rb.linearVelocity * AirDrag, ForceMode.Acceleration);
                }
            }

            ApplyOllie();
            ApplyVertReturn(dt);
            ApplyHeadingFlip();
            UpdateDisturbance(dt);
            ApplyOrientation(dt);
            UpdateFacing(dt);

            _popTimer = Mathf.Max(0f, _popTimer - dt);
            _popIgnoreTimer = Mathf.Max(0f, _popIgnoreTimer - dt);
            _settleTimer = Mathf.Max(0f, _settleTimer - dt);
            _speed = _rb.linearVelocity.magnitude;
        }

        /// <summary>
        /// A spring per wheel, in two passes.
        ///
        /// Pass one finds which wheels are in contact; pass two applies the spring, sharing
        /// the load across exactly those wheels. Two passes because the share depends on the
        /// count — doing it in one pass is what made gravity compensation four times too weak,
        /// so the board sank below its ride height and the spring carried the weight instead
        /// of just correcting error. A spring under constant load rings; that was the bounce.
        /// </summary>
        private void ApplySuspension(float dt)
        {
            if (_popIgnoreTimer > 0f)
            {
                _wheelsOnGround = 0;
                _grounded = false;
                return;
            }

            float maxDistance = RideHeight + SuspensionTravel;
            float probeDistance = maxDistance + GroundedHysteresis;

            _wheelsOnGround = 0;
            _hitCount = 0;
            Vector3 normalSum = Vector3.zero;
            bool nearRideHeight = false;

            EnsureWheelBuffers();

            // Pass one: who is touching?
            for (int i = 0; i < WheelPoints.Length; i++)
            {
                Vector3 origin = _rb.position + (_rb.rotation * WheelPoints[i]);

                if (!_physicsScene.Raycast(origin, -_up, out RaycastHit hit, probeDistance))
                {
                    continue;
                }

                normalSum += hit.normal;

                if (hit.distance > maxDistance)
                {
                    continue;
                }

                _wheelOrigins[_hitCount] = origin;
                _wheelDistances[_hitCount] = hit.distance;
                _hitCount++;

                // Grounded means resting on the surface, NOT merely within suspension reach.
                // Using the full reach meant touchdown fired while the board was still a
                // whole suspension-travel above the ground, killing its fall in mid-air and
                // then dropping it — which read as a bounce.
                _groundCollider = hit.collider;

                if (hit.distance <= RideHeight + GroundedTolerance)
                {
                    nearRideHeight = true;
                }
            }

            _wheelsOnGround = _hitCount;
            _grounded = nearRideHeight;

            if (normalSum.sqrMagnitude > 0.001f)
            {
                _groundNormal = normalSum.normalized;
            }

            if (_hitCount == 0)
            {
                return;
            }

            // Pass two: share the load across the wheels that are actually touching.
            float share = 1f / _hitCount;
            float gravityShare = Physics.gravity.magnitude * GravityScale * share;
            float damper = _settleTimer > 0f ? SpringDamper * LandingSettleDamping : SpringDamper;

            for (int i = 0; i < _hitCount; i++)
            {
                Vector3 origin = _wheelOrigins[i];
                float offset = RideHeight - _wheelDistances[i];

                Vector3 wheelVelocity = _rb.GetPointVelocity(origin);
                float verticalSpeed = Vector3.Dot(wheelVelocity, _up);

                float spring = ((offset * SpringStrength) - (verticalSpeed * damper)) * share;
                float accel = spring + gravityShare;

                // Never pull the board down: a suspension that sucks makes ramps magnetic.
                accel = Mathf.Clamp(accel, 0f, MaxSpringAcceleration * share);

                // Never REVERSE the board's fall, only arrest it. Without this the damper
                // computes a huge force from the impact speed and applies it for a whole
                // step, which converts a 7 m/s landing into a 2 m/s rebound — the bounce.
                if (verticalSpeed < 0f)
                {
                    float arrest = (-verticalSpeed / dt) * share;
                    accel = Mathf.Min(accel, arrest + gravityShare);
                }

                _rb.AddForceAtPosition(_up * accel, origin, ForceMode.Acceleration);
            }
        }

        private void EnsureWheelBuffers()
        {
            if (_wheelOrigins == null || _wheelOrigins.Length < WheelPoints.Length)
            {
                _wheelOrigins = new Vector3[WheelPoints.Length];
                _wheelDistances = new float[WheelPoints.Length];
            }
        }

        /// <summary>Steering turns the heading. Nothing else rotates the board on the ground.</summary>
        private void Steer(float dt)
        {
            // Measured against the leading end, so "reversing" means going backwards relative to
            // the way the player is driving rather than relative to the nose.
            //
            // The steer sign needs no correction for the lead end: turning the board rotates both
            // of its ends the same way, so pushing right curves your travel right whichever end
            // is in front.
            float forwardSpeed = Vector3.Dot(_rb.linearVelocity, _forward * _leadEnd);

            // Steering authority normally comes from how fast you are going FORWARD, which is
            // right until the board is sideways: mid-drift the nose points away from the travel,
            // forward speed collapses, and the powerslide's extra turn rate is cancelled out by
            // its own effect. While drifting, the board is still moving quickly — measure that.
            float steerSpeed = _powersliding
                ? Vector3.ProjectOnPlane(_rb.linearVelocity, _groundNormal).magnitude
                : Mathf.Abs(forwardSpeed);

            float speedFactor = Mathf.Clamp01(steerSpeed / Mathf.Max(0.01f, FullSteerSpeed));

            float direction = InvertSteerInReverse && forwardSpeed < -0.2f ? -1f : 1f;

            float turnRate = TurnRate * (_powersliding ? PowerslideTurnMultiplier : 1f);

            _heading += _input.Steer * turnRate * ExternalTurnScale * speedFactor * direction * dt;
        }

        /// <summary>
        /// In the air the heading keeps turning, which is all a 180 is. The board rotates for
        /// real — wheels, collider and mesh together — because a board that looked turned but
        /// was not would be rolling across its own wheels, and that is a slide, not a spin.
        /// </summary>
        private void SpinInAir(float dt)
        {
            float delta = _input.Steer * AirYawRate * dt;
            _heading += delta;
            _airYawTurns += delta / 360f;
        }

        /// <summary>
        /// Swap which end of the board leads.
        ///
        /// Nothing rotates. The board keeps pointing exactly where it was; the throttle, the
        /// steering and the camera all just start meaning the other way along its line, which
        /// is why it reads as the player changing their mind rather than the world turning.
        ///
        /// Ground only. In the air it would silently change where a player ends up driving
        /// with nothing visible happening, which reads as broken rather than powerful.
        ///
        /// Grip does not fight it. Grip scrubs velocity perpendicular to the board, and
        /// swapping ends does not move the board, so there is nothing new to scrub: momentum
        /// is kept and the throttle simply starts working against it. The drive code already
        /// copes with a negative forward speed without a special case.
        /// </summary>
        private void ApplyHeadingFlip()
        {
            if (!_input.HeadingFlipPressed || !_grounded)
            {
                return;
            }

            _leadEnd = -_leadEnd;
        }

        /// <summary>
        /// A ball hit while mid-trick puts a damped wobble on the heading. It is an offset, not
        /// a change to the heading itself, so it decays back to the line the player chose rather
        /// than stealing it. Amplitude is clamped: contact costs you your line, not your bearings.
        /// </summary>
        public void Disturb(float strength01)
        {
            float added = Mathf.Clamp01(strength01) * MaxDisturbanceDegrees;
            _wobbleAmplitude = Mathf.Min(MaxDisturbanceDegrees, _wobbleAmplitude + added);
            _wobblePhase = 0f;
            _disturbedTimer = DisturbedFlagSeconds;
        }

        private void UpdateDisturbance(float dt)
        {
            _disturbedTimer = Mathf.Max(0f, _disturbedTimer - dt);
            _disturbed = _disturbedTimer > 0f;

            if (_wobbleAmplitude <= 0.01f)
            {
                _wobbleAmplitude = 0f;
                _wobbleOffset = 0f;
                return;
            }

            _wobblePhase += DisturbanceFrequency * 360f * dt;
            _wobbleAmplitude *= Mathf.Exp(-DisturbanceDecay * dt);
            _wobbleOffset = _wobbleAmplitude * Mathf.Sin(_wobblePhase * Mathf.Deg2Rad);
        }

        private void ApplyDrive(float dt)
        {
            // Everything below is written in terms of "forward", and the lead end is what that
            // word means. Resolving it once here is why rolling tail-first needs no special case
            // anywhere else in the drive, the brake or the reverse.
            Vector3 forward = Vector3.ProjectOnPlane(_forward * _leadEnd, _groundNormal).normalized;
            float forwardSpeed = Vector3.Dot(_rb.linearVelocity, forward);

            bool throttleAllowed = !(_powersliding && PowerslideBlocksThrottle);

            if (throttleAllowed && _input.Throttle > 0.01f && forwardSpeed < TopSpeed * ExternalTopSpeedScale * ItemTopSpeedScale)
            {
                _rb.AddForce(forward * (_input.Throttle * Acceleration), ForceMode.Acceleration);
            }

            _rb.AddForce(-_rb.linearVelocity * RollingResistance, ForceMode.Acceleration);

            if (_input.Brake <= 0.01f)
            {
                _reverseHoldTimer = 0f;
                return;
            }

            // One button, two jobs: it scrubs speed while the board is still rolling forward,
            // and once that is spent it backs up. Without the handover you can bury yourself in
            // a wall and have no way out (#7 put walls in the test scene and found this).
            if (forwardSpeed > ReverseThreshold || !ReverseEnabled)
            {
                _reverseHoldTimer = 0f;
                _rb.AddForce(-_rb.linearVelocity * (_input.Brake * BrakeStrength), ForceMode.Acceleration);
                return;
            }

            _reverseHoldTimer += dt;

            if (_reverseHoldTimer < ReverseEngageDelay)
            {
                _rb.AddForce(-_rb.linearVelocity * (_input.Brake * BrakeStrength), ForceMode.Acceleration);
                return;
            }

            if (forwardSpeed > -ReverseTopSpeed * ExternalTopSpeedScale * ItemTopSpeedScale)
            {
                _rb.AddForce(-forward * (_input.Brake * ReverseAcceleration), ForceMode.Acceleration);
            }
        }

        /// <summary>
        /// Scrub sideways velocity so the board goes where it points. Done on the velocity
        /// directly rather than as forces at each truck — per-wheel lateral forces are exactly
        /// what were rolling the board over while carving.
        /// </summary>
        private void ApplyGrip(float dt)
        {
            Vector3 velocity = _rb.linearVelocity;
            Vector3 right = _right;
            float lateral = Vector3.Dot(velocity, right);

            // Frame-rate independent: grip is "fraction removed per 1/60s".
            float scrub = 1f - Mathf.Pow(1f - Mathf.Clamp01(_grip), dt * 60f);
            _rb.linearVelocity = velocity - (right * (lateral * scrub));
        }

        /// <summary>
        /// One traction model, two ways in (#18). Grip is temporarily low and then it comes back:
        /// a crooked landing lowers it for a moment scaled by how crooked, and the powerslide
        /// lowers it for as long as it is held. Sharing the model is what makes landing straight
        /// into a drift work without a line of code for that case.
        ///
        /// Nothing here touches the heading. The board still points exactly where the player
        /// aimed it (#16) — all that changes is whether it travels that way.
        /// </summary>
        private void UpdateTraction(float dt)
        {
            float speed = Vector3.ProjectOnPlane(_rb.linearVelocity, _groundNormal).magnitude;

            bool wantsPowerslide = PowerslideEnabled
                                   && _input.PowerslideHeld
                                   && speed >= PowerslideMinSpeed;

            if (_powersliding && !wantsPowerslide)
            {
                _powerslideRecoveryTimer = PowerslideRecoverySeconds;
            }

            _powersliding = wantsPowerslide;

            if (_powersliding)
            {
                _slideTimer = 0f;
                _grip = PowerslideGrip;

                if (PowerslideDragPerSecond > 0f)
                {
                    _rb.AddForce(-_rb.linearVelocity * PowerslideDragPerSecond, ForceMode.Acceleration);
                }

                return;
            }

            if (_powerslideRecoveryTimer > 0f)
            {
                _powerslideRecoveryTimer = Mathf.Max(0f, _powerslideRecoveryTimer - dt);

                float recovered = PowerslideRecoverySeconds <= 0f
                    ? 1f
                    : 1f - (_powerslideRecoveryTimer / PowerslideRecoverySeconds);

                _grip = Mathf.Lerp(PowerslideGrip, SidewaysGrip, recovered);
                return;
            }

            if (_slideTimer > 0f)
            {
                _slideTimer = Mathf.Max(0f, _slideTimer - dt);

                float through = _slideDuration <= 0f ? 1f : 1f - (_slideTimer / _slideDuration);
                _grip = Mathf.Lerp(_slideGrip, SidewaysGrip, through);
                return;
            }

            _grip = SidewaysGrip;
        }

        /// <summary>Airborne: no surface, no traction state to carry into the landing.</summary>
        private void EndTraction()
        {
            _powersliding = false;
            _grip = SidewaysGrip;
        }

        /// <summary>
        /// Pick which end of the board leads, from the way it is actually travelling.
        ///
        /// The board is never rotated to suit. It rolls along its wheels wherever a spin left
        /// it pointing, and all this decides is which way along that line the throttle, the
        /// steering and the camera mean.
        ///
        /// Land a 180 and the nearer end is the tail, so you roll tail-first and every
        /// control keeps meaning what it meant — nothing was corrected, because nothing was
        /// out of place. Land a 90 and the board is across its own travel, which is a slide,
        /// and the traction model on #18 already owns that: grip drops, you slide out, grip
        /// pulls you onto the line. A crooked landing stops being a thing to fix and becomes
        /// the thing that system was built for.
        ///
        /// An exact 90 is a tie. It resolves nose-first, the state the player was already in,
        /// and it only lasts the length of the slide anyway.
        /// </summary>
        private void PickLeadEnd()
        {
            // Along the surface touched, not the flat world: dropping back into a quarter pipe the
            // travel is almost straight down, which flattened to nothing and left the lead end
            // pointing up the face, so the landing slide read a clean fakie re-entry as fully
            // crooked. On flat ground this is the same answer as before.
            Vector3 flat = Vector3.ProjectOnPlane(_rb.linearVelocity, _groundNormal);

            if (flat.magnitude < LeadEndMinSpeed)
            {
                return;
            }

            Vector3 nose = Vector3.ProjectOnPlane(_rb.rotation * Vector3.forward, _groundNormal);
            _leadEnd = Vector3.Dot(nose, flat.normalized) >= 0f ? 1f : -1f;
        }

        /// <summary>
        /// How crooked was that landing? The angle between the leading end and the direction of
        /// travel decides how long the board slides, how little grip it has, and how much
        /// sideways speed it loses on touchdown.
        ///
        /// Runs after <see cref="PickLeadEnd"/>, so the angle is at most 90: a clean 180 lands
        /// tail-first with nothing to slide, exactly as #19 settled. Measuring from the nose
        /// instead read every landed 180 as the most crooked landing possible.
        /// </summary>
        private void BeginLandingSlide()
        {
            if (!LandingSlideEnabled)
            {
                return;
            }

            Vector3 velocity = _rb.linearVelocity;
            Vector3 flat = Vector3.ProjectOnPlane(velocity, _groundNormal);

            if (flat.magnitude < SlideMinSpeed)
            {
                return;
            }

            Vector3 lead = Vector3.ProjectOnPlane(_forward * _leadEnd, _groundNormal);

            if (lead.sqrMagnitude < 0.0001f)
            {
                return;
            }

            float angle = Vector3.Angle(lead, flat);
            float span = Mathf.Max(0.01f, SlideFullAngleDegrees - SlideDeadzoneDegrees);
            float crooked = Mathf.Clamp01((angle - SlideDeadzoneDegrees) / span);

            if (crooked <= 0f)
            {
                return;
            }

            _slideGrip = Mathf.Lerp(SidewaysGrip, SlideGripFloor, crooked);
            _slideDuration = Mathf.Lerp(SlideSecondsAtDeadzone, SlideSecondsAtFullAngle, crooked);
            _slideTimer = _slideDuration;
            _grip = _slideGrip;

            // The cost of landing crooked, taken once rather than bled, so it is predictable.
            float lateral = Vector3.Dot(velocity, _right);
            _rb.linearVelocity = velocity - (_right * (lateral * SlideLandingScrub * crooked));
        }

        private void ApplyOllie()
        {
            if (!_input.PopPressed || !_grounded || _popTimer > 0f || OllieBlocked)
            {
                return;
            }

            Vector3 velocity = _rb.linearVelocity;
            velocity -= Vector3.Project(velocity, _groundNormal);

            // On a steep face the pop goes up rather than out, so an ollie on vert goes higher
            // and comes back to the face instead of throwing the board across the floor.
            Vector3 pop = _groundNormal;

            if (StraightenVertAir > 0f && Vector3.Angle(Vector3.up, _groundNormal) >= StraightenMinAngle)
            {
                pop = Vector3.Lerp(_groundNormal, Vector3.up, StraightenVertAir).normalized;
            }

            _rb.linearVelocity = velocity + (pop * PopVelocity);
            StraightenTakeoff();

            _popTimer = PopCooldown;
            _popIgnoreTimer = PopGroundIgnoreTime;
            _grounded = false;
            _airYawTurns = 0f;

            Popped?.Invoke();
        }

        /// <summary>
        /// The whole of the board's rotation, in one place: face the heading, tilt to the
        /// slope while grounded, flatten out in the air. Roll is never part of it.
        /// </summary>
        private void ApplyOrientation(float dt)
        {
            Vector3 targetUp = Vector3.up;

            if (_grounded)
            {
                _holdingRampAngle = false;

                if (Vector3.Angle(Vector3.up, _groundNormal) <= MaxSlopeAngle)
                {
                    targetUp = _groundNormal;
                }
            }
            else
            {
                if (_groundedLastOrientation)
                {
                    BeginRampHold();
                }

                if (_holdingRampAngle)
                {
                    _holdSeconds += dt;

                    // Fallen well below where it left, or held too long: it missed the ramp, so
                    // level off before the floor arrives.
                    if (_holdSeconds > HoldRampMaxSeconds || _rb.position.y < _holdTakeoffY - HoldRampDropBelow)
                    {
                        _holdingRampAngle = false;
                    }
                    else
                    {
                        targetUp = _holdUp;
                    }
                }
            }

            _groundedLastOrientation = _grounded;

            float followSpeed = _grounded ? SlopeFollowSpeed : AirFlattenSpeed;
            _surfaceUp = Vector3.Slerp(_surfaceUp, targetUp, Mathf.Clamp01(followSpeed * dt)).normalized;

            Vector3 headingForward = Quaternion.Euler(0f, _heading + _wobbleOffset, 0f) * Vector3.forward;
            Vector3 forwardOnSurface = OntoSurface(headingForward, _surfaceUp);

            if (forwardOnSurface.sqrMagnitude < 0.0001f)
            {
                return;
            }

            _rb.MoveRotation(Quaternion.LookRotation(forwardOnSurface.normalized, _surfaceUp));
        }

        /// <summary>
        /// The heading laid onto a tilted surface, straight down the world's up axis, so that seen
        /// from above it still points the same compass direction. On a near-vertical face any
        /// heading into the face comes out pointing up it, which is what riding a quarter pipe
        /// needs. Squaring it onto the surface instead turned a board on a steep face sideways,
        /// because the part of the heading that pointed into the face was simply thrown away.
        /// </summary>
        private static Vector3 OntoSurface(Vector3 heading, Vector3 surfaceUp)
        {
            // Floor on the divisor: at exactly vertical there is no compass direction that maps up.
            float rise = Mathf.Max(surfaceUp.y, 0.02f);
            return heading - (Vector3.up * (Vector3.Dot(heading, surfaceUp) / rise));
        }

        /// <summary>
        /// Off a steep face going up, take away the speed carrying the board over the top. A real
        /// quarter pipe is vertical at the lip, so you go straight up and come straight back down;
        /// a modelled one rarely quite is (Kenney's tops out near 83 degrees), and the few percent
        /// of speed still heading over the top carries the board past the deck. Only speed into
        /// the face goes: speed along it, and anything a pop added away from it, stays.
        /// </summary>
        private void StraightenTakeoff()
        {
            Vector3 velocity = _rb.linearVelocity;

            if (StraightenVertAir <= 0f || velocity.y <= 0f || Vector3.Angle(Vector3.up, _surfaceUp) < StraightenMinAngle)
            {
                return;
            }

            // Into the face, flat: the way over the top.
            Vector3 over = -Vector3.ProjectOnPlane(_surfaceUp, Vector3.up);

            if (over.sqrMagnitude < 0.0001f)
            {
                return;
            }

            over.Normalize();
            float toward = Vector3.Dot(velocity, over);

            if (toward > 0f)
            {
                _rb.linearVelocity = velocity - (over * (toward * StraightenVertAir));
            }
        }

        /// <summary>
        /// Eases the rider's facing toward the way the board is travelling: the flat direction of
        /// its velocity, or, when barely moving, the way it is being driven. In the air it turns
        /// with the board instead, unless Face Momentum In Air is on.
        /// </summary>
        private void UpdateFacing(float dt)
        {
            float spun = Mathf.DeltaAngle(_facingLastHeading, _heading);
            _facingLastHeading = _heading;

            if (!_grounded && !FaceMomentumInAir)
            {
                _facing += spun;
                return;
            }

            Vector3 flat = Vector3.ProjectOnPlane(_rb.linearVelocity, Vector3.up);
            float target = flat.magnitude >= FacingMinSpeed
                ? Mathf.Atan2(flat.x, flat.z) * Mathf.Rad2Deg
                : DriveHeading;

            _facing = Mathf.LerpAngle(_facing, target, 1f - Mathf.Exp(-FacingSmoothing * dt));
        }

        /// <summary>
        /// The board just left the surface. Off a steep face, or out of a coping grind that asked
        /// for it, it keeps that angle in the air until it lands.
        /// </summary>
        private void BeginRampHold()
        {
            Vector3 up = _surfaceUp;
            bool steep = Vector3.Angle(Vector3.up, up) >= HoldRampMinAngle;

            // Off a quarter pipe, going up, at any steepness past VertReturnMinAngle: come back
            // down onto it, whatever the angle in.
            bool quarterPipe = _groundCollider != null && _groundCollider.GetComponentInParent<QuarterPipe>() != null;
            _vertOver = -Vector3.ProjectOnPlane(up, Vector3.up);
            _vertReturning = VertReturn
                             && quarterPipe
                             && _rb.linearVelocity.y > 0f
                             && Vector3.Angle(Vector3.up, up) >= VertReturnMinAngle
                             && _vertOver.sqrMagnitude > 0.0001f;

            if (_vertReturning)
            {
                _vertOver.Normalize();
            }

            _holdingRampAngle = HoldRampAngleInAir && (steep || _vertReturning);
            _holdUp = up;
            _holdTakeoffY = _rb.position.y;
            _holdSeconds = 0f;
        }

        /// <summary>
        /// In the air off a quarter pipe: no speed over the top, ever, so the board always drops
        /// back onto the face. With Vert Land Downhill, the board also turns (nose or tail,
        /// whichever is nearer) to point down the face, so it lands rolling away from the wall.
        /// </summary>
        private void ApplyVertReturn(float dt)
        {
            if (!_vertReturning)
            {
                return;
            }

            if (_grounded)
            {
                _vertReturning = false;
                return;
            }

            Vector3 v = _rb.linearVelocity;
            float over = Vector3.Dot(v, _vertOver);

            if (over > 0f)
            {
                _rb.linearVelocity = v - (_vertOver * over);
            }

            if (VertLandDownhill && VertLandTurnSpeed > 0f)
            {
                float downhill = Mathf.Atan2(-_vertOver.x, -_vertOver.z) * Mathf.Rad2Deg;
                float nose = Mathf.DeltaAngle(_heading, downhill);
                float tail = Mathf.DeltaAngle(_heading, downhill + 180f);
                float turn = Mathf.Abs(nose) <= Mathf.Abs(tail) ? nose : tail;
                _heading += Mathf.Clamp(turn, -VertLandTurnSpeed * dt, VertLandTurnSpeed * dt);
            }
        }

        /// <summary>
        /// The override moved the board this tick. It counts as standing on something — that is
        /// what lets an ollie pop out of a grind and a trick resolve on touching a rail — but
        /// there is no surface to suspend from, drive on or grip.
        /// </summary>
        private void HoldForOverride(bool wasGrounded)
        {
            _grounded = true;
            _wheelsOnGround = 0;
            _groundNormal = Vector3.up;

            if (!wasGrounded)
            {
                // No landing slide: a boardslide is across its own travel by definition, and
                // the slide would read it as the most crooked landing possible.
                OnTouchdown(landingSlide: false);
            }

            EndTraction();
            _slideTimer = 0f;
            _powerslideRecoveryTimer = 0f;
        }

        /// <summary>
        /// Point the board. For a motion override (a grind snapping to its rail) and nothing
        /// else — steering and the air spin already own the heading everywhere else.
        /// </summary>
        public void SetHeading(float heading)
        {
            _heading = heading;
        }

        private void OnTouchdown(bool landingSlide)
        {
            float airTime = _timeInAir;
            _settleTimer = LandingSettleTime;
            _timeInAir = 0f;
            _landedYawTurns = _airYawTurns;
            _airYawTurns = 0f;

            PickLeadEnd();

            if (landingSlide)
            {
                BeginLandingSlide();
            }

            // Deliberately does NOT cancel the board's fall. It used to, and the spring then
            // fired in the same step at a force computed from the impact speed that had just
            // been cancelled — which is what launched the board back up. The suspension alone
            // absorbs the landing now, and cannot overshoot.

            TouchedDown?.Invoke(airTime);
        }

        /// <summary>Visual lean only. Outside the physics step because it changes nothing.</summary>
        private void Update()
        {
            if (DeckVisual == null)
            {
                return;
            }

            float wanted = _grounded ? -_input.Steer * LeanAngle : 0f;
            _visualLean = Mathf.Lerp(_visualLean, wanted, Mathf.Clamp01(LeanSpeed * Time.deltaTime));

            DeckVisual.localRotation = TrickVisualRotation * Quaternion.Euler(0f, 0f, _visualLean);
        }

        /// <summary>
        /// Put the board down somewhere specific, stopped, facing a given heading. Used by the
        /// bail recovery (#25: where you fell, or a safe point as the fallback) and by the
        /// kickoff reset (#24). The board's own spawn is left alone.
        /// </summary>
        public void RespawnAt(Vector3 position, float heading)
        {
            _rb.linearVelocity = Vector3.zero;
            _rb.angularVelocity = Vector3.zero;
            _heading = heading;
            _facing = heading;
            _facingLastHeading = heading;
            _surfaceUp = Vector3.up;
            _holdingRampAngle = false;
            _vertReturning = false;
            _reverseHoldTimer = 0f;
            _slideTimer = 0f;
            _powerslideRecoveryTimer = 0f;
            _powersliding = false;
            _grip = SidewaysGrip;
            _airYawTurns = 0f;
            _landedYawTurns = 0f;
            _leadEnd = 1f;
            _wobbleAmplitude = 0f;
            _wobbleOffset = 0f;
            _disturbedTimer = 0f;

            Quaternion upright = Quaternion.Euler(0f, heading, 0f);
            _rb.position = position;
            _rb.rotation = upright;
            transform.SetPositionAndRotation(position, upright);
            _timeInAir = 0f;
        }

        /// <summary>
        /// Move the board somewhere else mid-ride, turned about the vertical by yawDelta degrees,
        /// with a new velocity. For a portal goal: unlike RespawnAt it keeps everything the board
        /// is doing (airborne, spinning, riding fakie), turned as one piece. Only a ramp-angle
        /// hold is dropped, because the ramp it was holding is now somewhere else.
        /// </summary>
        public void Teleport(Vector3 position, float yawDelta, Vector3 velocity)
        {
            Quaternion turn = Quaternion.Euler(0f, yawDelta, 0f);
            Quaternion rotation = turn * _rb.rotation;

            _heading += yawDelta;
            _facing += yawDelta;
            _facingLastHeading += yawDelta;
            _surfaceUp = turn * _surfaceUp;
            _holdingRampAngle = false;
            _vertReturning = false;

            _rb.position = position;
            _rb.rotation = rotation;
            _rb.linearVelocity = velocity;
            _rb.angularVelocity = Vector3.zero;
            transform.SetPositionAndRotation(position, rotation);
        }

        /// <summary>Back to where the board started the scene: the debug reset, and the bail's last resort when no safe point exists.</summary>
        public void Respawn()
        {
            RespawnAt(_spawnPosition, _spawnHeading);
        }

        private void OnDrawGizmosSelected()
        {
            if (WheelPoints == null)
            {
                return;
            }

            Gizmos.color = Color.cyan;
            float maxDistance = RideHeight + SuspensionTravel;
            foreach (Vector3 local in WheelPoints)
            {
                Vector3 origin = transform.TransformPoint(local);
                Gizmos.DrawSphere(origin, 0.02f);
                Gizmos.DrawLine(origin, origin - (transform.up * maxDistance));
            }
        }
    }
}
