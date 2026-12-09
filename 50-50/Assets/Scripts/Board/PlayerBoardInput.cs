using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace FiftyFifty.Board
{
    /// <summary>
    /// Reads a gamepad and keyboard directly and turns them into <see cref="BoardInputState"/>.
    ///
    /// Default control map (every button below is an Inspector field):
    ///   Left stick    — steer on the ground, spin (yaw) in the air (#16)
    ///   Right stick   — camera only
    ///   Right trigger — accelerate (analog)
    ///   Left trigger  — brake
    ///   A / Space     — ollie
    ///   A + B/X/Y     — named trick by chord; Space + J/K/L on the keyboard (#6)
    ///   RB / E        — grab the ball; tap to take it, tap again to let go (see GrabIsToggle)
    ///   LB / F        — punch: the shot, and what strips a carrier (#7)
    ///   LB + RB / Q   — dive, when DiveChord is on (BoardDive turns it on)
    ///   D-pad down / V — ball cam on or off (camera only, never reaches the board)
    ///   D-pad up / T  — Assist on or off (BoardAssist: steers you clear of what you ran into)
    ///   L3 / Shift    — powerslide, held, with the left stick for direction (#18)
    ///   R3 / C        — swap which end leads (#19)
    ///
    /// Buttons are Inspector fields rather than an Input Actions asset: the mapping is still
    /// moving, and a rebinding menu is its own ticket. Swap the whole class for an actions
    /// asset when it settles — the bindings are the only thing that has to move.
    /// </summary>
    public class PlayerBoardInput : BoardInputSource
    {
        [Header("Deadzones")]
        [Tooltip("Stick movement below this is treated as zero.")]
        [Range(0f, 0.5f)] public float StickDeadzone = 0.15f;

        [Header("Bindings — ball")]
        [Tooltip("Gamepad button that carries the ball. Tap to grab, tap again to let go — see " +
                 "GrabIsToggle.")]
        public GamepadButton GrabButton = GamepadButton.RightShoulder;

        [Tooltip("Tap to grab and tap again to release, rather than holding the button down the " +
                 "whole time you are carrying.\n\n" +
                 "The simulation never learns the difference: GrabHeld still means 'wants to be " +
                 "carrying', so the hold limit, the fumble and the grab cooldown are untouched " +
                 "(#7). Off restores the held grab.")]
        public bool GrabIsToggle = true;

        [Tooltip("Gamepad button that punches. Punch is the shot.")]
        public GamepadButton PunchButton = GamepadButton.LeftShoulder;

        [Tooltip("Keyboard equivalent of the grab button.")]
        public Key GrabKey = Key.E;

        [Tooltip("Keyboard equivalent of the punch button.")]
        public Key PunchKey = Key.F;

        [Tooltip("Keyboard dive key. On a pad the dive is the grab and punch buttons together.")]
        public Key DiveKey = Key.Q;

        [Tooltip("Seconds to wait, after the grab or punch button goes down, for the other one " +
                 "to make a dive. Nobody presses two buttons on the same frame. A lone press " +
                 "still punches or grabs, this much later. Only while the dive is on.")]
        [Range(0f, 0.2f)] public float DiveChordWindow = 0.06f;

        /// <summary>
        /// Whether grab + punch together means dive. Set by BoardDive from its Dive Enabled box;
        /// off, punch and grab fire the instant they are pressed, as before the dive existed.
        /// </summary>
        [System.NonSerialized] public bool DiveChord;

        [Header("Bindings — movement")]
        [Tooltip("Gamepad button that ollies. Also the default trick modifier — see TrickModifier.")]
        public GamepadButton OllieButton = GamepadButton.South;

        [Tooltip("Keyboard equivalent of the ollie button.")]
        public Key OllieKey = Key.Space;

        [Tooltip("Gamepad button held to powerslide. Left stick click by default, so the hand " +
                 "steering is the hand drifting.")]
        public GamepadButton PowerslideButton = GamepadButton.LeftStick;

        [Tooltip("Keyboard equivalent of the powerslide button.")]
        public Key PowerslideKey = Key.LeftShift;

        [Tooltip("Reverses the direction you drive. Right stick click by default.\n\n" +
                 "Simulation input, not a camera control: it swaps which end of the board leads " +
                 "(#19). Nothing rotates; the throttle and the camera start meaning the other way " +
                 "along the board's line, so the view comes with it for free. Ground only.")]
        public GamepadButton HeadingFlipButton = GamepadButton.RightStick;

        [Tooltip("Keyboard equivalent of the heading flip.")]
        public Key HeadingFlipKey = Key.C;

        [Header("Bindings — camera")]
        [Tooltip("Turns ball cam on and off: the camera looks at the ball instead of down the road.")]
        public GamepadButton BallCamButton = GamepadButton.DpadDown;

        [Tooltip("Keyboard equivalent of the ball cam button.")]
        public Key BallCamKey = Key.V;

        /// <summary>
        /// Ball cam, toggled by its button. Camera state, not simulation: the board never reads
        /// it, so it stays out of BoardInputState. Starts off; kept through kickoffs.
        /// </summary>
        public bool BallCamOn { get; private set; }

        [Header("Bindings — assist")]
        [Tooltip("Turns Assist (training wheels) on and off for this player.")]
        public GamepadButton AssistButton = GamepadButton.DpadUp;

        [Tooltip("Keyboard equivalent of the Assist button.")]
        public Key AssistKey = Key.T;

        /// <summary>Assist, toggled by its button. Starts on. Read by BoardAssist.</summary>
        public bool AssistOn { get; private set; } = true;

        /// <summary>Unscaled time Assist was last toggled, for the HUD's brief ASSIST ON / OFF. Negative: never.</summary>
        public float AssistToggledAt { get; private set; } = -100f;

        [Header("Tricks (#6 — bindings still open)")]
        [Tooltip("Held (or just pressed) alongside a trick button. Defaults to A, the same button " +
                 "as OllieButton — keep the two matched if you rebind either.\n\n" +
                 "Reusing the ollie button is safe rather than clever: the ollie already ignores a press made " +
                 "in the air, so holding A and tapping a trick button mid-air cannot re-pop. " +
                 "Pressing them together on the ground gives ollie-and-flip as one motion, " +
                 "which is what a kickflip physically is. Both readings work with one binding.")]
        public GamepadButton TrickModifier = GamepadButton.South;

        [Tooltip("Off (default since 2026-12-08): B, X or Y alone does a trick; press A to ollie, " +
                 "then the trick button, in succession. Tricks only start in the air. On: the old " +
                 "chord, A held (or just pressed) together with the trick button.")]
        public bool TricksNeedModifier;

        [Tooltip("Trick buttons, in table order. Slot 1 is the first entry on BoardTrickController.")]
        public GamepadButton[] TrickButtons =
        {
            GamepadButton.East,
            GamepadButton.West,
            GamepadButton.North,
        };

        [Tooltip("Keyboard equivalent of the trick modifier.")]
        public Key TrickModifierKey = Key.Space;

        [Tooltip("Keyboard equivalents of the trick buttons, in the same order.")]
        public Key[] TrickKeys = { Key.J, Key.K, Key.L };

        [Tooltip("Seconds a trick press stays valid after the modifier was pressed. Two buttons " +
                 "are never pressed on the same frame, so a chord needs a window or it is a " +
                 "dexterity test rather than an input.")]
        public float ChordGraceSeconds = 0.2f;

        [Header("Device (split-screen, #24)")]
        [Tooltip("0 for player one, 1 for player two. MatchDirector sets this; a lone board leaves it at 0.")]
        public int PlayerIndex;

        [Tooltip("Players sharing this machine. With one, this board reads the keyboard and whichever " +
                 "pad was touched last. With more, pads are dealt out in connection order and the " +
                 "keyboard stays with player one.")]
        public int PlayersOnThisMachine = 1;

        [Tooltip("Force a particular pad, by connection order from 0. -1 deals them out automatically.")]
        public int PadOverride = -1;

        [Tooltip("Whether this board reads the keyboard at all. Only player one's does in split-screen.")]
        public bool UseKeyboard = true;

        [Header("Read-only (for debugging in play mode)")]
        [SerializeField] private Vector2 _debugLeftStick;
        [SerializeField] private float _debugThrottle;
        [SerializeField] private bool _debugPopLatched;

        // One-shot latches. Set in Update (which can run many times per fixed step, or none),
        // consumed in Read. Without them, a quick tap between fixed steps is silently lost.
        private bool _popLatched;
        private bool _punchLatched;
        private int _trickSlotLatched;
        private float _modifierHeldUntil;
        private bool _grabToggled;
        private bool _headingFlipLatched;
        private bool _diveLatched;

        // The dive chord: a punch or grab press waits here for up to DiveChordWindow.
        private bool _punchPending;
        private bool _grabPending;
        private float _pendingUntil;

        // After a dive, a held grab (GrabIsToggle off) is ignored until the button comes up,
        // or the dive would also start carrying.
        private bool _grabHeldIgnored;

        private void Update()
        {
            Gamepad pad = ResolvePad();
            Keyboard keys = UseKeyboard ? Keyboard.current : null;

            if ((pad != null && pad[OllieButton].wasPressedThisFrame)
                || (keys != null && keys[OllieKey].wasPressedThisFrame))
            {
                _popLatched = true;
            }

            bool punchDown = (pad != null && pad[PunchButton].wasPressedThisFrame)
                             || (keys != null && keys[PunchKey].wasPressedThisFrame);

            PollTrickChord(pad, keys);

            bool grabDown = (pad != null && pad[GrabButton].wasPressedThisFrame)
                            || (keys != null && keys[GrabKey].wasPressedThisFrame);

            if (keys != null && keys[DiveKey].wasPressedThisFrame && DiveChord)
            {
                _diveLatched = true;
            }

            PollDiveChord(punchDown, grabDown);

            bool grabUp = !((pad != null && pad[GrabButton].isPressed) || (keys != null && keys[GrabKey].isPressed));

            if (grabUp)
            {
                _grabHeldIgnored = false;
            }

            if ((pad != null && pad[HeadingFlipButton].wasPressedThisFrame)
                || (keys != null && keys[HeadingFlipKey].wasPressedThisFrame))
            {
                _headingFlipLatched = true;
            }

            if ((pad != null && pad[BallCamButton].wasPressedThisFrame)
                || (keys != null && keys[BallCamKey].wasPressedThisFrame))
            {
                BallCamOn = !BallCamOn;
            }

            if ((pad != null && pad[AssistButton].wasPressedThisFrame)
                || (keys != null && keys[AssistKey].wasPressedThisFrame))
            {
                AssistOn = !AssistOn;
                AssistToggledAt = Time.unscaledTime;
            }

            _debugPopLatched = _popLatched;
        }

        /// <summary>
        /// Grab and punch together make a dive. With the dive off, each fires on the frame it is
        /// pressed. With it on, a press waits up to <see cref="DiveChordWindow"/> for the other:
        /// both arrive and it is a dive with neither a punch nor a grab; the wait runs out and
        /// the lone press fires as normal. Wall clock on purpose, like the trick chord below:
        /// this is input gathering, and only the resulting one-shots reach the simulation.
        /// </summary>
        private void PollDiveChord(bool punchDown, bool grabDown)
        {
            if (!DiveChord)
            {
                _punchPending = false;
                _grabPending = false;

                if (punchDown) _punchLatched = true;
                if (grabDown) _grabToggled = !_grabToggled;
                return;
            }

            bool otherWaiting = (punchDown && _grabPending) || (grabDown && _punchPending) || (punchDown && grabDown);

            if (otherWaiting)
            {
                _punchPending = false;
                _grabPending = false;
                _diveLatched = true;
                _grabHeldIgnored = true;
                return;
            }

            if (punchDown || grabDown)
            {
                _punchPending |= punchDown;
                _grabPending |= grabDown;
                _pendingUntil = Time.unscaledTime + DiveChordWindow;
            }

            if ((_punchPending || _grabPending) && Time.unscaledTime > _pendingUntil)
            {
                if (_punchPending) _punchLatched = true;
                if (_grabPending) _grabToggled = !_grabToggled;
                _punchPending = false;
                _grabPending = false;
            }
        }

        /// <summary>
        /// A held modifier plus a direction button, rather than a raw chord. The modifier opens
        /// a short window (<see cref="ChordGraceSeconds"/>) so pressing "A+B" does not require
        /// hitting both on one frame, which no player does.
        ///
        /// The latched slot is consumed by Read and cleared there, so one press produces exactly
        /// one trick request however the frame rate and the fixed step line up.
        ///
        /// The window reads the wall clock on purpose. This is input gathering, not simulation:
        /// what leaves here is <see cref="BoardInputState.TrickSlot"/>, and that is what a
        /// replayed tick reuses. Nothing re-reads the clock on replay. Unscaled so a pause or a
        /// slowed timescale does not stretch the window.
        /// </summary>
        private void PollTrickChord(Gamepad pad, Keyboard keys)
        {
            bool modifierDown = (pad != null && pad[TrickModifier].wasPressedThisFrame)
                                || (keys != null && keys[TrickModifierKey].wasPressedThisFrame);

            bool modifierHeld = (pad != null && pad[TrickModifier].isPressed)
                                || (keys != null && keys[TrickModifierKey].isPressed);

            if (modifierDown)
            {
                _modifierHeldUntil = Time.unscaledTime + ChordGraceSeconds;
            }

            bool windowOpen = !TricksNeedModifier || modifierHeld || Time.unscaledTime <= _modifierHeldUntil;

            if (!windowOpen)
            {
                return;
            }

            int count = TrickButtons != null ? TrickButtons.Length : 0;

            for (int i = 0; i < count; i++)
            {
                bool padPressed = pad != null && pad[TrickButtons[i]].wasPressedThisFrame;
                bool keyPressed = keys != null
                                  && TrickKeys != null
                                  && i < TrickKeys.Length
                                  && keys[TrickKeys[i]].wasPressedThisFrame;

                if (padPressed || keyPressed)
                {
                    _trickSlotLatched = i + 1;
                    return;
                }
            }
        }

        public override BoardInputState Read()
        {
            Gamepad pad = ResolvePad();
            Keyboard keys = UseKeyboard ? Keyboard.current : null;

            Vector2 left = Vector2.zero;
            float throttle = 0f;
            float brake = 0f;

            if (pad != null)
            {
                left = pad.leftStick.ReadValue();
                throttle = pad.rightTrigger.ReadValue();
                brake = pad.leftTrigger.ReadValue();
            }

            if (keys != null)
            {
                if (keys.aKey.isPressed) left.x -= 1f;
                if (keys.dKey.isPressed) left.x += 1f;
                if (keys.wKey.isPressed) left.y += 1f;
                if (keys.sKey.isPressed) left.y -= 1f;

                // Keyboard fallback: W accelerates, S brakes.
                if (keys.wKey.isPressed) throttle = 1f;
                if (keys.sKey.isPressed) brake = 1f;
            }

            bool grabHeld = GrabIsToggle
                ? _grabToggled
                : !_grabPending && !_grabHeldIgnored
                  && ((pad != null && pad[GrabButton].isPressed)
                      || (keys != null && keys[GrabKey].isPressed));

            bool powerslideHeld = (pad != null && pad[PowerslideButton].isPressed)
                                  || (keys != null && keys[PowerslideKey].isPressed);

            left = ApplyDeadzone(Vector2.ClampMagnitude(left, 1f));
            _debugLeftStick = left;
            _debugThrottle = throttle;

            var state = new BoardInputState
            {
                Steer = left.x,
                Throttle = Mathf.Clamp01(throttle),
                Brake = Mathf.Clamp01(brake),
                PopPressed = _popLatched,
                GrabHeld = grabHeld,
                PunchPressed = _punchLatched,
                PowerslideHeld = powerslideHeld,
                TrickSlot = _trickSlotLatched,
                HeadingFlipPressed = _headingFlipLatched,
                DivePressed = _diveLatched,
                StickX = left.x,
                StickY = left.y,
            };

            _popLatched = false;
            _punchLatched = false;
            _trickSlotLatched = 0;
            _headingFlipLatched = false;
            _diveLatched = false;

            return state;
        }

        /// <summary>
        /// Force the grab toggle off.
        ///
        /// Needed because a toggle can go out of sync with reality in a way a held button never
        /// can: fumble the ball on the hold limit, get stripped, or bail while carrying, and the
        /// toggle still says "carrying" while your hands are empty. The player would then have
        /// to tap once to clear a state they can no longer see before they could grab again,
        /// which reads as a dropped input.
        /// </summary>
        public void ClearGrabToggle()
        {
            _grabToggled = false;
        }

        /// <summary>
        /// Camera stick, read without consuming the one-shot latches. The camera runs in
        /// LateUpdate and must never eat an ollie or a trick by calling Read. Not part of
        /// <see cref="BoardInputState"/>: the camera is presentation, not simulation.
        /// </summary>
        public Vector2 PeekCameraLook()
        {
            Gamepad pad = ResolvePad();
            Keyboard keys = UseKeyboard ? Keyboard.current : null;

            Vector2 look = pad != null ? pad.rightStick.ReadValue() : Vector2.zero;

            if (keys != null)
            {
                if (keys.leftArrowKey.isPressed) look.x -= 1f;
                if (keys.rightArrowKey.isPressed) look.x += 1f;
                if (keys.upArrowKey.isPressed) look.y += 1f;
                if (keys.downArrowKey.isPressed) look.y -= 1f;
            }

            return ApplyDeadzone(Vector2.ClampMagnitude(look, 1f));
        }

        /// <summary>This player's pad, dealt by PadDealing. Resolved on every read, so a pad
        /// plugged in or pulled out mid-session is picked up without a restart.</summary>
        private Gamepad ResolvePad()
        {
            int index = PadDealing.PadFor(PlayerIndex, PlayersOnThisMachine, Gamepad.all.Count, PadOverride);

            return index switch
            {
                PadDealing.AnyPad => Gamepad.current,
                PadDealing.NoPad => null,
                _ => Gamepad.all[index],
            };
        }

        private Vector2 ApplyDeadzone(Vector2 v)
        {
            return v.magnitude < StickDeadzone ? Vector2.zero : v;
        }
    }
}
