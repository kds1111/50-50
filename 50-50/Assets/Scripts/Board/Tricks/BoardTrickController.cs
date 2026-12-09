using System;
using UnityEngine;

namespace FiftyFifty.Board.Tricks
{
    /// <summary>
    /// Named tricks, the spin readout, and bail. The trick half of #6.
    ///
    /// ADDITIVE BY CONSTRUCTION. This component reads BoardController and writes only to its
    /// external hooks; it never touches the movement path. Untick it in the Inspector — or
    /// untick <see cref="TricksEnabled"/> without leaving Play — and the board behaves exactly
    /// as it did before tricks existed. That is a standing requirement on #6, not a nicety:
    /// the movement system feels right today and must stay recoverable at all times.
    ///
    /// The model (#6):
    ///   - SPIN is classified, never commanded by this component. Yaw accumulates in
    ///     BoardController as it always has; on landing it is named and reported. A spin is
    ///     never punished and can never bail.
    ///   - NAMED TRICKS are asked for by input, run for a FIXED duration, and are the only
    ///     thing in the game that can cost a player the bank.
    ///
    /// Spin is the safe scoring lane. Named tricks are the risky one. That ladder is the whole
    /// point of the hybrid, and every rule below exists to keep it true.
    ///
    /// What this component deliberately does NOT do:
    ///   - It does not rotate the board. Flips and shuvits rotate a cosmetic child mesh only;
    ///     simulation heading is never written (#16's law, #6 rule 8).
    ///   - It does not score. It reports what landed and what bailed; the bank (PlayerBank, #20)
    ///     decides what that is worth, by #8's rules.
    /// </summary>
    [DefaultExecutionOrder(100)]
    [RequireComponent(typeof(BoardController))]
    public class BoardTrickController : MonoBehaviour
    {
        /// <summary>
        /// One row of the trick table, Inspector-exposed so it can be driven to the right
        /// numbers by playing rather than by editing this file.
        /// </summary>
        [Serializable]
        public class TrickSettings
        {
            public string Name = "Trick";

            [Tooltip("Roll is nose-to-tail (kickflips). Yaw is vertical (shuvits). Both cosmetic.")]
            public TrickAxis Axis = TrickAxis.Roll;

            [Tooltip("Signed, in whole turns. A kickflip and a heelflip differ only in sign.")]
            public float Turns = 1f;

            [Tooltip("FIXED seconds the trick takes. Land before this elapses and you bail.\n\n" +
                     "PLACEHOLDER — expected to be wrong. These cannot be chosen honestly until " +
                     "#9's arena says what airtime its ramps give. Measure, then set.")]
            public float Seconds = 0.45f;

            [Tooltip("What landing this adds to the bank (#8). 0.05 for every flip to start; the " +
                     "spin bonus stacks on top, and repeating the trick decays both together.")]
            public float BankValue = 0.05f;

            public TrickDefinition ToDefinition() =>
                new TrickDefinition(Name, Axis, Turns, Seconds, BankValue);
        }

        [Header("Master switch")]
        [Tooltip("Off gives you the board exactly as it was before tricks existed — same scene, " +
                 "no recompile. First thing to try if movement ever feels wrong.")]
        public bool TricksEnabled = true;

        [Header("The table")]
        [Tooltip("Three tricks, per the map's done-list. Slot order matches the input bindings " +
                 "on PlayerBoardInput; the bindings themselves are still open on #6.")]
        public TrickSettings[] Tricks =
        {
            new TrickSettings { Name = "Kickflip", Axis = TrickAxis.Roll, Turns = -1f, Seconds = 0.45f, BankValue = 0.05f },
            new TrickSettings { Name = "Heelflip", Axis = TrickAxis.Roll, Turns = 1f, Seconds = 0.45f, BankValue = 0.05f },
            new TrickSettings { Name = "Shuvit", Axis = TrickAxis.Yaw, Turns = 0.5f, Seconds = 0.40f, BankValue = 0.05f },
        };

        [Header("Spin")]
        [Tooltip("How far from a clean half-turn still counts as that half-turn. Generous on " +
                 "purpose: airtime is short, so exact multiples are rare, and an unnamed rotation " +
                 "reads as a generic air rather than a guess.")]
        [Range(0.05f, 0.45f)] public float SpinTolerance = 0.2f;

        [Header("Bail")]
        [Tooltip("Whether an unfinished trick bails at all. Off makes every trick land, which is " +
                 "how board feel gets judged with the scoring rules out of the way.")]
        public bool BailEnabled = true;

        [Header("Input")]
        [Tooltip("How long a trick request stays alive waiting to leave the ground. Covers the " +
                 "case where the trick button is pressed a frame before the ollie.")]
        public float InputBufferSeconds = 0.25f;

        [Tooltip("Several named tricks in one air, one after another (decided 2026-12-08). Off: " +
                 "one per air, the old rule.")]
        public bool MultipleTricksPerAir = true;

        [Tooltip("While a trick is running, presses are ignored, except in its last this-many " +
                 "seconds: such a press is held and starts the next trick the moment this one ends.")]
        public float ChainWindowSeconds = 0.15f;

        [Tooltip("Seconds the rider stays down. The board keeps its momentum and slides through " +
                 "this — it is a knockdown, not a wall.")]
        public float KnockdownSeconds = 1.1f;

        [Tooltip("Respawn after the knockdown. Off leaves you where the slide stopped.")]
        public bool RespawnAfterKnockdown = true;

        [Header("Bail respawn (#25)")]
        [Tooltip("Rings searched outward from the point where you lost it, in metres. The fall " +
                 "point itself is always tried first. Past the last ring the nearest SafePoint " +
                 "is used instead.")]
        public float[] SearchRadii = { 1f, 2f, 4f, 6f };

        [Tooltip("Spots sampled on each ring, in the same order as the radii above.")]
        public int[] SamplesPerRing = { 4, 6, 8, 10 };

        [Tooltip("Steepest ground, in degrees, a respawn will stand you on.")]
        public float MaxGroundSlope = 30f;

        [Tooltip("The space a board needs to be put back without overlapping anything solid. " +
                 "The ball is ignored — a respawning board just shoves it.")]
        public Vector3 Clearance = new(0.7f, 0.5f, 1.4f);

        [Tooltip("How far above a candidate spot the ground probe starts.")]
        public float ProbeHeight = 1.5f;

        [Tooltip("How far a spot may sit below the point you fell from and still count as " +
                 "beside it. Past this it is off an edge, not next to you.")]
        public float MaxStepDown = 3f;

        [Tooltip("How far down the out-of-bounds probe looks before deciding there is no floor " +
                 "at all. Nothing within this goes straight to a SafePoint.")]
        public float MaxDrop = 50f;

        [Tooltip("Lifts the clearance test off the floor so it does not graze the slab it stands " +
                 "on. The arena is flat boxes with seams, and every seam would otherwise reject.")]
        public float ClearanceSkin = 0.05f;

        [Tooltip("Below this speed, m/s, the direction you were travelling is noise — a slide " +
                 "or a shove — so the board's own heading is used for which way you face coming " +
                 "back instead.")]
        public float TravelSpeedFloor = 2f;

        [Header("Bail flash (#25)")]
        [Tooltip("Flash the greybox while you are down. Stands in for the fall animation. It is " +
                 "a picture of the state, not a rule: nothing yet stops a downed player being " +
                 "hit, stripped, or grabbing and punching. What down means is still open.")]
        public bool FlashWhileDown = true;

        [Tooltip("Flashes per second while down.")]
        public float FlashesPerSecond = 10f;

        [Header("Visual")]
        [Tooltip("Degrees per second the cosmetic mesh straightens up after a bail.")]
        public float VisualRecoverSpeed = 720f;

        [Header("Debug (read-only)")]
        [SerializeField] private string _lastTrick = "-";
        [SerializeField] private string _lastSpin = "-";
        [SerializeField] private string _lastOutcome = "-";
        [SerializeField] private bool _knockedDown;

        private BoardController _board;
        private readonly NamedTrickRun _run = new();
        private TrickDefinition[] _definitions;
        private Quaternion _restRotation = Quaternion.identity;
        private Quaternion _liveRotation = Quaternion.identity;
        private float _knockdownTimer;
        private System.Func<bool> _tag;
        private bool _tricksWereEnabled = true;
        private bool _wasGrounded = true;
        private readonly TrickInputBuffer _buffer = new();

        // Captured when the bail fires, not when the knockdown ends: a bail leaves you where you
        // LOST it, and the board slides on for the whole knockdown (#25).
        private Vector3 _fallPoint;
        private float _fallFacing;
        private Renderer[] _renderers;

        /// <summary>The trick currently turning, or null. Drives the ball's disturbance tag.</summary>
        public TrickDefinition RunningTrick => _run.InTrick ? _run.Trick : null;

        /// <summary>
        /// The tag #7's ball reads. Only a NAMED trick makes a player punishable (#6 rule 12) —
        /// an ollie or a pure spin never does, so blocking a goal stays free — and only for the
        /// trick's own duration (rule 13), not from press to touchdown.
        /// </summary>
        public bool InNamedTrick => TricksEnabled && !_knockedDown && _run.InTrick;

        public bool KnockedDown => _knockedDown;

        public string LastTrick => _lastTrick;
        public string LastSpin => _lastSpin;
        public string LastOutcome => _lastOutcome;
        public float TrickProgress => _run.Progress;

        /// <summary>
        /// Raised on a bail, before the knockdown starts. #7 filed the rule this exists for: a
        /// carrier who bails should fumble the ball.
        /// </summary>
        public event Action Bailed;

        /// <summary>
        /// Raised on every clean touchdown — a landed trick, a pure spin, or a plain ollie. The
        /// bank (#20) is what prices it; this component only says what happened.
        /// </summary>
        public event Action<TrickLanding> Landed;

        private void Awake()
        {
            _board = GetComponent<BoardController>();
            // Only what is meant to be seen. A renderer switched off on purpose (a placeholder
            // hidden under a real model) must stay off when the knockdown flash ends.
            _renderers = Array.FindAll(GetComponentsInChildren<Renderer>(true), r => r.enabled);
            RebuildDefinitions();
        }

        private void OnEnable()
        {
            // Taking ownership of the trick tag. While this is set, BoardController stops using
            // the stand-in it shipped with on #7 — which under rule 12 is inverted rather than
            // approximate, since it treats any spin as a trick.
            //
            // The delegate is cached rather than made fresh each time: the master switch is
            // meant to be flicked while driving, and each install would otherwise allocate a
            // new closure over this component.
            _board ??= GetComponent<BoardController>();
            _tag ??= () => InNamedTrick;
            _board.NamedTrickTag = TricksEnabled ? _tag : null;
            _tricksWereEnabled = TricksEnabled;
        }

        private void OnDisable()
        {
            HandEverythingBack();
        }

        /// <summary>
        /// Leave no trace on the board. Run both when the component is disabled and when
        /// <see cref="TricksEnabled"/> is switched off, because the two promise the same thing —
        /// the board exactly as it was before tricks existed.
        /// </summary>
        private void HandEverythingBack()
        {
            if (_board == null)
            {
                return;
            }

            _board.NamedTrickTag = null;
            _board.TrickVisualRotation = Quaternion.identity;
            SetVisible(true);
            ReleaseKnockdownHolds();
            _knockedDown = false;
            _run.Reset();
            _buffer.Clear();
            _restRotation = Quaternion.identity;
            _liveRotation = Quaternion.identity;
        }

        /// <summary>
        /// Fires whenever the Inspector changes, including mid-Play. Tuning by driving is the
        /// point (#1's working style), and it must not cost a recompile between numbers — but it
        /// must not allocate a fresh table every physics step either.
        /// </summary>
        private void OnValidate()
        {
            RebuildDefinitions();
        }

        private void RebuildDefinitions()
        {
            int count = Tricks != null ? Tricks.Length : 0;
            _definitions = new TrickDefinition[count];

            for (int i = 0; i < count; i++)
            {
                _definitions[i] = Tricks[i] != null ? Tricks[i].ToDefinition() : null;
            }
        }

        /// <summary>
        /// Runs in FixedUpdate and after BoardController's own step, so the grounded flag and
        /// accumulated yaw it reads are this tick's, not last tick's. Script execution order is
        /// set in the scene builder.
        /// </summary>
        private void FixedUpdate()
        {
            float dt = Time.fixedDeltaTime;

            // Before any early return: a held press goes stale on its own schedule, whether or
            // not this step reaches the trick logic. Draining it only on steps that get that far
            // would let switching tricks back on resurrect a press made long ago.
            _buffer.WindowSeconds = InputBufferSeconds;
            _buffer.Tick(dt);

            if (TricksEnabled != _tricksWereEnabled)
            {
                _tricksWereEnabled = TricksEnabled;

                if (TricksEnabled)
                {
                    _board.NamedTrickTag = _tag;
                }
                else
                {
                    // The same teardown a disabled component runs, not just the tag. Handing
                    // back the tag alone left _run committed and still Running: flick the switch
                    // back and the next plain ollie read as a named trick, every new trick that
                    // air was refused, and touchdown bailed for a press made before the switch
                    // moved. The switch promises the board as it was, so it has to mean it.
                    HandEverythingBack();
                }
            }

            if (!TricksEnabled)
            {
                if (_knockedDown)
                {
                    EndKnockdown(respawn: false);
                }

                _wasGrounded = _board.Grounded;
                return;
            }

            if (_knockedDown)
            {
                TickKnockdown(dt);
                _wasGrounded = _board.Grounded;
                return;
            }

            bool grounded = _board.Grounded;

            // Buffered on every step, grounded or not — the press that matters most is the one
            // made a frame before leaving the ground.
            BufferInput();

            if (!grounded)
            {
                TryCommitFromBuffer();
                _run.Tick(dt);
            }
            else if (!_wasGrounded)
            {
                Touchdown();
            }

            _wasGrounded = grounded;
        }

        /// <summary>
        /// Picks up a trick request, whether it was made in the air or a moment before the pop.
        ///
        /// The buffer is not a nicety. Pressing "A and B together" means pressing them one frame
        /// apart in some order, and if the trick button lands first the board is still grounded
        /// when the request arrives — so without a buffer, half of all correctly-played chords
        /// would silently do nothing, and it would look like dropped inputs rather than a rule.
        /// </summary>
        private void BufferInput()
        {
            int slot = _board.LastInput.TrickSlot;

            // 0 means nothing asked for. Slots are 1-based in the input struct so that the
            // struct's default value means "no input", which is what a network input struct
            // has to mean.
            if (slot <= 0 || slot > _definitions.Length || _definitions[slot - 1] == null)
            {
                return;
            }

            // Mid-trick presses do not count, except near the end, where they queue the next.
            if (_run.InTrick && _run.Remaining > ChainWindowSeconds)
            {
                return;
            }

            _buffer.Accept(slot);
        }

        private void TryCommitFromBuffer()
        {
            int slot = _buffer.Live;

            if (slot <= 0)
            {
                return;
            }

            // Never while one runs (no cancelling, #6 rule 5). Several per air since 2026-12-08;
            // with Multiple Tricks Per Air off, one per air as #6 rule 3 had it.
            if (!MultipleTricksPerAir && _run.Committed)
            {
                return;
            }

            TrickDefinition finished = _run.State == TrickRunState.Finished ? _run.Trick : null;

            if (_run.TryCommit(_definitions[slot - 1]))
            {
                // The finished trick's turn stays on the mesh; the new one turns from there.
                if (finished != null)
                {
                    _restRotation = _restRotation * RotationFor(finished, 1f);
                }

                _buffer.Clear();
            }
        }

        private void Touchdown()
        {
            // The yaw of the air that just ended. The live value is already zeroed: the board's
            // own touchdown ran earlier this step.
            float turns = _board.LandedYawTurns;
            string spin = SpinClassifier.Classify(turns, SpinTolerance);
            int halfTurns = SpinClassifier.HalfTurns(turns, SpinTolerance);

            TrickDefinition attempted = _run.Trick;
            TrickLandingOutcome outcome = _run.Land();

            _lastSpin = spin;

            switch (outcome)
            {
                case TrickLandingOutcome.Landed:
                    // The mesh keeps whatever the trick left it in. A full roll is 360 degrees
                    // and therefore identity; a shuvit is 180 and stays there, which is correct
                    // — with no switch stance (#19) the board rides either way round.
                    // Earlier tricks of this air already turned the rest pose as they finished.
                    _restRotation = _restRotation * RotationFor(attempted, 1f);
                    _liveRotation = _restRotation;
                    _lastTrick = string.Join(" + ", System.Linq.Enumerable.Select(_run.LastLanded, t => t.Name));
                    _lastOutcome = "LANDED";

                    // One report per trick, in order. The spin belongs to the air, so it rides
                    // on the last report only, or it would be paid once per trick.
                    for (int i = 0; i < _run.LastLanded.Count; i++)
                    {
                        bool last = i == _run.LastLanded.Count - 1;
                        Landed?.Invoke(new TrickLanding(
                            _run.LastLanded[i],
                            last ? spin : SpinClassifier.GenericAir,
                            last ? halfTurns : 0));
                    }

                    break;

                case TrickLandingOutcome.Bailed:
                    _lastTrick = attempted != null ? attempted.Name : "-";

                    if (BailEnabled)
                    {
                        _lastOutcome = "BAIL";
                        BeginKnockdown();
                    }
                    else
                    {
                        _lastOutcome = "bail (disabled)";
                        _liveRotation = _restRotation;
                    }

                    break;

                default:
                    _lastTrick = "-";
                    _lastOutcome = spin == SpinClassifier.GenericAir ? "air" : "spin";
                    _liveRotation = _restRotation;
                    Landed?.Invoke(new TrickLanding(null, spin, halfTurns));
                    break;
            }
        }

        /// <summary>
        /// A fall that did not come from a trick — coming off a grind (#12). Same bail, same cost
        /// (#6 rule 17): knockdown, respawn, bank forfeited, ball fumbled.
        ///
        /// Returns false when nothing happened: tricks off, bails off, or already down. The caller
        /// then just lets the player drop, which is what "bail off" means everywhere else.
        /// </summary>
        public bool Bail()
        {
            if (!isActiveAndEnabled || !TricksEnabled || !BailEnabled || _knockedDown)
            {
                return false;
            }

            _run.Reset();
            _buffer.Clear();
            _lastOutcome = "BAIL";
            BeginKnockdown();
            return true;
        }

        /// <summary>
        /// A kickoff puts everyone back (#24). Whatever was in progress is cancelled with no
        /// consequence: a trick in the air neither bails nor pays, a knockdown simply ends. No
        /// respawn — the kickoff places the board itself.
        ///
        /// The trick cancel is the one that matters. Without it, a trick still turning when the
        /// board is moved to its kickoff spot would touch down there unfinished and bail, wiping a
        /// bank the goal had only just reset.
        /// </summary>
        public void CancelForKickoff()
        {
            if (_knockedDown)
            {
                _knockedDown = false;
                ReleaseKnockdownHolds();
            }

            // A kickoff can land mid-flash, and a board left invisible is worse than any bug the
            // flash was meant to show.
            SetVisible(true);

            _run.Reset();
            _buffer.Clear();
            _restRotation = Quaternion.identity;
            _liveRotation = Quaternion.identity;
            _lastOutcome = "-";
        }

        private void BeginKnockdown()
        {
            _knockedDown = true;
            _knockdownTimer = KnockdownSeconds;

            // The board keeps its momentum and slides (#6 rule 15). Zeroing the scales removes
            // drive and steering without removing velocity, which is the difference between a
            // knockdown and hitting a wall.
            _board.ExternalTopSpeedScale = 0f;
            _board.ExternalTurnScale = 0f;
            _board.OllieBlocked = true;
            _board.TrickCreditBlocked = true;

            // Where you lost it, and which way you were going when you did. Read from the body
            // rather than the transform — this runs inside the physics step (#26).
            Vector3 travel = _board.Body.linearVelocity;
            travel.y = 0f;

            float travelHeading = travel.sqrMagnitude > 0.0001f
                ? Mathf.Atan2(travel.x, travel.z) * Mathf.Rad2Deg
                : _board.Heading;

            _fallPoint = _board.Body.position;
            _fallFacing = RespawnPlacement.Facing(
                travel.magnitude, travelHeading, _board.Heading, TravelSpeedFloor);

            Bailed?.Invoke();
        }

        private void TickKnockdown(float dt)
        {
            // Re-asserted every step: BallHandler writes TrickCreditBlocked from its own state
            // each tick, so a one-shot set here would be overwritten.
            _board.ExternalTopSpeedScale = 0f;
            _board.ExternalTurnScale = 0f;
            _board.OllieBlocked = true;

            _knockdownTimer -= dt;

            // Driven by the knockdown's own countdown, so the flash marks exactly the window you
            // are down and untouchable for — and never reads the wall clock (#26).
            if (FlashWhileDown)
            {
                SetVisible(Mathf.Repeat(_knockdownTimer * FlashesPerSecond, 1f) < 0.5f);
            }

            if (_knockdownTimer <= 0f)
            {
                EndKnockdown(RespawnAfterKnockdown);
            }
        }

        private void EndKnockdown(bool respawn)
        {
            _knockedDown = false;
            ReleaseKnockdownHolds();
            _run.Reset();
            _buffer.Clear();
            _restRotation = Quaternion.identity;
            SetVisible(true);

            if (!respawn)
            {
                return;
            }

            // Asked now rather than when the bail fired: the world moved for a whole knockdown,
            // and testing early is how you respawn into a board that arrived while you were down.
            var settings = new RespawnSpotFinder.Settings
            {
                Radii = SearchRadii,
                SamplesPerRing = SamplesPerRing,
                MaxGroundSlope = MaxGroundSlope,
                Clearance = Clearance,
                StandHeight = _board.RideHeight,
                Skin = ClearanceSkin,
                ProbeHeight = ProbeHeight,
                MaxStepDown = MaxStepDown,
                MaxDrop = MaxDrop,
            };

            if (RespawnSpotFinder.TryFind(
                    gameObject.scene.GetPhysicsScene(), _fallPoint, _fallFacing, settings, transform,
                    out Vector3 spot))
            {
                _board.RespawnAt(spot, _fallFacing);
                return;
            }

            // Nothing clear nearby, or the fall point was somewhere no search should start from:
            // out of bounds, or inside a goal.
            SafePoint point = SafePoint.Nearest(_fallPoint);

            if (point != null)
            {
                _board.RespawnAt(point.Position, point.Yaw);
            }
            else
            {
                // No safe points in the scene at all. Falls back to the board's own spawn rather
                // than failing hard.
                _board.Respawn();
            }
        }

        /// <summary>The whole greybox, board and rider together — one signal, one meaning.</summary>
        private void SetVisible(bool visible)
        {
            if (_renderers == null)
            {
                return;
            }

            for (int i = 0; i < _renderers.Length; i++)
            {
                if (_renderers[i] != null)
                {
                    _renderers[i].enabled = visible;
                }
            }
        }

        private void ReleaseKnockdownHolds()
        {
            _board.ExternalTopSpeedScale = 1f;
            _board.ExternalTurnScale = 1f;
            _board.OllieBlocked = false;

            // Set by BeginKnockdown and never cleared before the bank existed to notice. In a
            // scene with a BallHandler it was rewritten every tick and so looked fine; without
            // one, the first bail blocked trick credit for the rest of the session.
            _board.TrickCreditBlocked = false;
        }

        private Quaternion RotationFor(TrickDefinition trick, float progress)
        {
            if (trick == null)
            {
                return Quaternion.identity;
            }

            float degrees = trick.Turns * 360f * progress;

            // Roll is about the board's nose-to-tail axis, which is local Z — the same axis the
            // visual lean uses. Yaw is local Y.
            return trick.Axis == TrickAxis.Roll
                ? Quaternion.Euler(0f, 0f, degrees)
                : Quaternion.Euler(0f, degrees, 0f);
        }

        /// <summary>
        /// Cosmetic only, and outside the physics step because it changes nothing. The result
        /// is handed to BoardController, which composes it with the visual lean — so a board
        /// with no trick component gets identity and looks exactly as it always did.
        /// </summary>
        private void Update()
        {
            if (_board == null)
            {
                return;
            }

            if (!TricksEnabled)
            {
                _board.TrickVisualRotation = Quaternion.identity;
                return;
            }

            if (_run.Committed)
            {
                _liveRotation = _restRotation * RotationFor(_run.Trick, _run.Progress);
            }
            else
            {
                // Straighten up rather than snap: a bail leaves the mesh mid-roll, and popping
                // it level in one frame reads as a glitch.
                _liveRotation = Quaternion.RotateTowards(
                    _liveRotation, _restRotation, VisualRecoverSpeed * Time.deltaTime);
            }

            _board.TrickVisualRotation = _liveRotation;
        }
    }
}
