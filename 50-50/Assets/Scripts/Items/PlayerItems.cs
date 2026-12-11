using System.Collections.Generic;
using FiftyFifty.Audio;
using FiftyFifty.Ball;
using FiftyFifty.Board;
using FiftyFifty.Board.Tricks;
using FiftyFifty.Match;
using FiftyFifty.Scoring;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.InputSystem;

namespace FiftyFifty.Items
{
    /// <summary>
    /// A player's power-up: the one item they hold, using it, and being hit by other players'.
    ///
    /// Rules the dev set: one item at a time, picked up from item boxes. It fires on the punch
    /// button, and only while NOT carrying the ball: holding an item, punch uses the item instead
    /// of punching; carrying, punch is the normal punch and the item waits. A hit from a freeze
    /// shot or a landmine is a full bail (knocked down, ball loose, unbanked bank lost). The
    /// Helmet makes you faster and immune to items and to having the ball stripped.
    ///
    /// Sits on each board, next to its BallHandler. Added by 50-50 > Add Power-Ups To Open Scene.
    /// </summary>
    [DefaultExecutionOrder(110)]
    [RequireComponent(typeof(BoardController))]
    public class PlayerItems : MonoBehaviour
    {
        [Header("Freeze gun")]
        [Tooltip("Speed of the freeze shot, m/s.")]
        public float FreezeShotSpeed = 24f;

        [Tooltip("How sharply the shot curves toward its target, degrees per second.")]
        public float FreezeTurnRate = 220f;

        [Tooltip("Seconds before a shot that has not hit anything fizzles out.")]
        public float FreezeShotLifetime = 3f;

        [Tooltip("How close the shot must get to a player to hit them, metres.")]
        public float FreezeHitRadius = 1.3f;

        [Tooltip("Seconds the frozen player stays in their block of ice.")]
        public float FreezeIceSeconds = 1.2f;

        public Color FreezeColour = new(0.55f, 0.9f, 1f);

        [Header("Landmine")]
        [Tooltip("How far behind the player the mine drops, metres.")]
        public float MineDropDistance = 1.6f;

        [Tooltip("Seconds after dropping before the mine can go off.")]
        public float MineArmSeconds = 1f;

        [Tooltip("How close a player must ride to set it off, metres.")]
        public float MineTriggerRadius = 1.2f;

        [Tooltip("Seconds before an untouched mine disappears.")]
        public float MineLifetime = 30f;

        [Tooltip("Upward kick a blast gives the player it hits, m/s.")]
        public float MineBlastLift = 6f;

        public Color MineColour = new(1f, 0.25f, 0.2f);

        [Header("Helmet")]
        [Tooltip("Seconds the Helmet lasts.")]
        public float HelmetSeconds = 6f;

        [Tooltip("Top speed multiplier while wearing it. 1.35 = 35% faster.")]
        public float HelmetTopSpeedScale = 1.35f;

        [Tooltip("Size of the helmet, metres across.")]
        public float HelmetSize = 0.45f;

        [Tooltip("Height of the helmet above the board, metres, used only when the rider model " +
                 "has no bone named 'head' to sit it on.")]
        public float HelmetFallbackHeight = 1.7f;

        public Color HelmetColour = new(1f, 0.82f, 0.3f);

        [Header("Homing ball (the ultimate)")]
        [Tooltip("Seconds the homing ball takes to reach the goal.")]
        public float HomingFlightSeconds = 3f;

        [Tooltip("Slowest the homing ball flies, m/s.")]
        public float HomingMinSpeed = 10f;

        [Tooltip("How high it climbs on its way, metres above the goal's middle, so it clears " +
                 "ramps and rails.")]
        public float HomingArcHeight = 6f;

        [Tooltip("How close a defender must be to punch it away, metres.")]
        public float HomingPunchRange = 3f;

        [Tooltip("How hard a defender's punch knocks it away: forward and upward speed, m/s.")]
        public Vector2 HomingDeflect = new(14f, 6f);

        [Tooltip("Size of the homing ball, metres across.")]
        public float HomingBallSize = 0.7f;

        public Color HomingColour = new(1f, 0.55f, 1f);

        [Header("Goalie (added 2026-12-10)")]
        [Tooltip("Seconds the goalie wall stays up. It also goes the moment anyone scores.")]
        public float GoalieSeconds = 10f;

        [Tooltip("Width of the wall as a share of the goal mouth. It sweeps across the rest.")]
        [Range(0.1f, 1f)] public float GoalieWidthShare = 0.4f;

        [Tooltip("Height of the wall as a share of the goal mouth.")]
        [Range(0.1f, 1f)] public float GoalieHeightShare = 1f;

        [Tooltip("How many times a second the wall goes post to post and back.")]
        public float GoalieSweepsPerSecond = 0.35f;

        [Tooltip("Thickness of the wall, metres. Thicker is harder for a hard shot to slip through.")]
        public float GoalieThickness = 0.8f;

        [Tooltip("Gap between the goal mouth and the wall, metres.")]
        public float GoalieDistance = 0.6f;

        [Tooltip("An opponent who carries the ball into the wall loses it: it is bounced away " +
                 "from the goal at this speed, m/s.")]
        public float GoalieBounceSpeed = 10f;

        [Tooltip("Upward part of that bounce, m/s.")]
        public float GoalieBounceLift = 3f;

        [Tooltip("Seconds nobody can catch the bounced ball, so the carrier cannot just grab it back.")]
        public float GoalieNoCatchSeconds = 0.4f;

        public Color GoalieColour = new(0.4f, 1f, 0.55f);

        [Header("Shockwave (added 2026-12-10)")]
        [Tooltip("Opponents and the ball inside this many metres are blown away.")]
        public float ShockRadius = 7f;

        [Tooltip("Speed an opponent is blown away at, m/s. Not a bail.")]
        public float ShockPush = 14f;

        [Tooltip("Upward part of the push on an opponent, m/s.")]
        public float ShockLift = 3f;

        [Tooltip("Speed the ball is blown away at, m/s. A carrier in range loses it.")]
        public float ShockBallPush = 12f;

        [Tooltip("Seconds nobody can catch the ball after it is blown out of a carrier's hands.")]
        public float ShockNoCatchSeconds = 0.4f;

        public Color ShockColour = new(1f, 1f, 0.6f);

        [Header("Magnet (added 2026-12-10)")]
        [Tooltip("Seconds the magnet lasts.")]
        public float MagnetSeconds = 6f;

        [Tooltip("A loose ball inside this many metres is pulled toward you.")]
        public float MagnetRadius = 10f;

        [Tooltip("How hard the ball is pulled, m/s².")]
        public float MagnetPull = 22f;

        public Color MagnetColour = new(1f, 0.35f, 0.35f);

        [Header("Rocket (added 2026-12-10)")]
        [Tooltip("Seconds the rocket lasts.")]
        public float RocketSeconds = 2.5f;

        [Tooltip("Top speed multiplier while it lasts. 1.8 = 80% faster.")]
        public float RocketTopSpeedScale = 1.8f;

        [Tooltip("Instant forward kick when fired, m/s.")]
        public float RocketKick = 8f;

        public Color RocketColour = new(1f, 0.6f, 0.15f);

        [Header("Wall Dash (the dev's, 2026-12-10)")]
        [Tooltip("Seconds the player lays wall behind them.")]
        public float WallDashSeconds = 6f;

        [Tooltip("Seconds the wall stays after the dash ends, before it goes.")]
        public float WallStaySeconds = 10f;

        [Tooltip("Height of the wall, metres. About a rider's height.")]
        public float WallHeight = 1.9f;

        [Tooltip("Thickness of the wall, metres.")]
        public float WallThickness = 0.3f;

        [Tooltip("In the air the wall rises with the rider. Off (default): a gap is left " +
                 "underneath, the wall floating at the rider's height. On: it reaches down to " +
                 "the floor, a taller wall with no gap.")]
        public bool WallFillsToFloor;

        [Tooltip("How far behind the player the wall is laid, metres. The owner passes through " +
                 "their own wall, so this is only how the wall trails them.")]
        public float WallBehindDistance = 1.2f;

        [Tooltip("A new point on the wall's line every this many metres. Smaller follows the " +
                 "path more closely.")]
        public float WallPointSpacing = 0.5f;

        [Tooltip("Also a new point whenever the line turns this many degrees, so tight turns " +
                 "stay round.")]
        public float WallPointTurn = 8f;

        [Tooltip("How see-through the wall is: 0 invisible, 1 solid.")]
        [Range(0f, 1f)] public float WallOpacity = 0.35f;

        [Tooltip("The wall's material (Wall Dash shader). Empty uses VFX/Resources/Wall Dash. " +
                 "Its top and bottom edge glow is set on the material.")]
        public Material WallMaterial;

        [Tooltip("Used only when the scene has no match to take the player's colour from.")]
        public Color WallDashColour = new(0.3f, 0.55f, 1f);

        [Header("Testing")]
        [Tooltip("Player one only: each press swaps the item in hand for the next one, so every " +
                 "item can be tried without hunting for boxes. None to switch off.")]
        public Key CycleItemKey = Key.F2;

        [Header("Look")]
        [Tooltip("Glow material for shots, mines, the helmet and the ice (the Portal Swirl material).")]
        public Material EffectMaterial;

        [Tooltip("Spark material for hits and blasts (the Confetti material).")]
        public Material SparkMaterial;

        [Header("Sounds")]
        public AudioClip[] PickupClips;
        public AudioClip[] FreezeFireClips;
        public AudioClip[] FreezeHitClips;
        public AudioClip[] MineDropClips;
        public AudioClip[] MineBlastClips;
        public AudioClip[] HelmetClips;
        public AudioClip[] HomingLaunchClips;
        [Tooltip("A hit that the Helmet blocked.")]
        public AudioClip[] BlockedClips;
        [Range(0f, 1f)] public float Volume = 0.9f;
        public AudioMixerGroup Output;

        [Header("Debug (read-only)")]
        [SerializeField] private ItemKind _held;
        [SerializeField] private float _helmetRemaining;
        [SerializeField] private float _magnetRemaining;
        [SerializeField] private float _rocketRemaining;
        [SerializeField] private string _lastEvent = "-";

        /// <summary>Every player with items, for shots and mines to find their targets.</summary>
        public static readonly List<PlayerItems> All = new();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => All.Clear();

        private BoardController _board;
        private BallHandler _handler;
        private BoardTrickController _tricks;
        private PlayerBank _bank;
        private MeshRenderer _helmet;
        private MeshRenderer _ice;
        private float _iceRemaining;

        public ItemKind Held => _held;
        public bool Protected => _helmetRemaining > 0f;
        public BoardController Board => _board;
        public BallHandler Handler => _handler;
        public Side Side => _bank != null ? _bank.Side : Side.A;
        public string LastEvent => _lastEvent;

        /// <summary>Where a shot aims at this player: the middle of the rider, not the board.</summary>
        public Vector3 Centre => _board.Body != null ? _board.Body.position + (Vector3.up * 1f) : transform.position;

        /// <summary>Seconds of Helmet left, for the HUD.</summary>
        public float HelmetRemaining => _helmetRemaining;

        public float MagnetRemaining => _magnetRemaining;
        public float RocketRemaining => _rocketRemaining;

        /// <summary>Seconds of wall-laying left, for the HUD.</summary>
        public float WallDashRemaining => _wallDash != null ? _wallDash.DashRemaining : 0f;

        private WallDashTrail _wallDash;

        /// <summary>
        /// An item is still working: Helmet, Magnet, Rocket, a Wall Dash still laying wall, or a
        /// Goalie wall still up. No new item until it is done (2026-12-10).
        /// </summary>
        public bool ItemActive =>
            Protected || _magnetRemaining > 0f || _rocketRemaining > 0f || WallDashRemaining > 0f || GoalieWall.HasWall(this);

        private void Awake()
        {
            _board = GetComponent<BoardController>();
            _handler = GetComponent<BallHandler>();
            _tricks = GetComponent<BoardTrickController>();
            _bank = GetComponent<PlayerBank>();
        }

        private void OnEnable()
        {
            All.Add(this);
            GoalTargetVolume.Scored += OnGoal;
        }

        private void OnDisable()
        {
            All.Remove(this);
            GoalTargetVolume.Scored -= OnGoal;
            _board.ItemTopSpeedScale = 1f;
        }

        /// <summary>
        /// A goal ends every item that is part-used: Helmet, Magnet, Rocket and Wall Dash stop
        /// (the walls and the Goalie clear themselves). An item still in hand, never used, is
        /// kept for after the kickoff (2026-12-10).
        /// </summary>
        private void OnGoal(GoalTargetVolume goal)
        {
            _helmetRemaining = 0f;
            _magnetRemaining = 0f;
            _rocketRemaining = 0f;
            _wallDash = null;
        }

        /// <summary>Hand this player an item. False, and nothing changes, if their hand is full.</summary>
        public bool Give(ItemKind kind)
        {
            if (kind == ItemKind.None || _held != ItemKind.None || ItemActive)
            {
                return false;
            }

            _held = kind;
            _lastEvent = $"got {kind}";

            // Now, not next step: the handler runs before this component, so a punch on the very
            // next step would otherwise still be a punch.
            if (_handler != null)
            {
                _handler.PunchSuppressed = true;
            }

            Play(PickupClips);
            return true;
        }

        /// <summary>
        /// Hit by another player's item. A full bail unless the Helmet is on. True when it landed.
        /// </summary>
        public bool TakeHit(string what, Color colour)
        {
            if (Protected)
            {
                _lastEvent = $"{what} blocked by helmet";
                ItemLook.Burst(Centre, HelmetColour, 30, 6f, SparkMaterial);
                Play(BlockedClips);
                return false;
            }

            _lastEvent = $"hit by {what}";
            ItemLook.Burst(Centre, colour, 60, 9f, SparkMaterial);

            bool bailed = _tricks != null && _tricks.Bail();

            if (!bailed && _handler != null)
            {
                // Bails are switched off (or the player is already down): still lose the ball.
                // LoseBall lets go of it too; ForceRelease alone left it stuck to them.
                _handler.LoseBall(_board.Body != null ? _board.Body.linearVelocity : Vector3.zero);
            }

            return true;
        }

        /// <summary>A freeze shot hit: stopped dead in a block of ice, then the bail.</summary>
        public void TakeFreeze(Color colour)
        {
            if (!TakeHit("freeze", colour))
            {
                return;
            }

            if (_board.Body != null)
            {
                _board.Body.linearVelocity = Vector3.zero;
            }

            _iceRemaining = FreezeIceSeconds;

            if (_handler != null)
            {
                // Now, not next step: the handler has already run this step.
                _handler.HandsBlocked = true;
                _handler.LoseBall(Vector3.zero);
            }

            if (_ice == null)
            {
                _ice = ItemLook.Glow("Ice", PrimitiveType.Cube, transform, EffectMaterial, FreezeColour, 1.6f, 0.55f);

                if (_ice != null)
                {
                    _ice.transform.localPosition = new Vector3(0f, 0.95f, 0f);
                    _ice.transform.localScale = new Vector3(1.2f, 2f, 1.2f);
                }
            }

            if (_ice != null)
            {
                _ice.gameObject.SetActive(true);
            }

            Play(FreezeHitClips);
        }

        /// <summary>A landmine went off under this player.</summary>
        public void TakeBlast(Color colour, float lift)
        {
            if (TakeHit("landmine", colour) && _board.Body != null)
            {
                _board.Body.linearVelocity += Vector3.up * lift;
            }
        }

        private void FixedUpdate()
        {
            float dt = Time.fixedDeltaTime;

            if (_helmetRemaining > 0f)
            {
                _helmetRemaining = Mathf.Max(0f, _helmetRemaining - dt);
            }

            _magnetRemaining = Mathf.Max(0f, _magnetRemaining - dt);
            _rocketRemaining = Mathf.Max(0f, _rocketRemaining - dt);

            float topSpeed = 1f;
            if (Protected) topSpeed = Mathf.Max(topSpeed, HelmetTopSpeedScale);
            if (_rocketRemaining > 0f) topSpeed = Mathf.Max(topSpeed, RocketTopSpeedScale);
            _board.ItemTopSpeedScale = topSpeed;

            if (_magnetRemaining > 0f)
            {
                PullBall(dt);
            }

            if (_handler != null)
            {
                _handler.PunchSuppressed = _held != ItemKind.None;
                _handler.StripImmune = Protected;
                _handler.HandsBlocked = _iceRemaining > 0f;
            }

            if (_iceRemaining > 0f)
            {
                _iceRemaining -= dt;

                if (_board.Body != null)
                {
                    Vector3 v = _board.Body.linearVelocity;
                    _board.Body.linearVelocity = new Vector3(0f, Mathf.Min(0f, v.y), 0f);
                }
            }

            if (_held == ItemKind.None || _board.Frozen || !_board.LastInput.PunchPressed)
            {
                return;
            }

            if ((_handler != null && _handler.Carrying) || (_tricks != null && _tricks.KnockedDown))
            {
                return;
            }

            Use(_held);
        }

        private void Update()
        {
            CycleForTesting();

            if (_helmet != null && _helmet.gameObject.activeSelf != Protected)
            {
                _helmet.gameObject.SetActive(Protected);
            }

            if (Protected && _helmet == null)
            {
                BuildHelmet();
            }

            if (_helmet != null && Protected)
            {
                // Blink in the last second and a half, so the player knows it is running out.
                bool ending = _helmetRemaining < 1.5f;
                bool shown = !ending || Mathf.Repeat(Time.time * 8f, 1f) > 0.35f;
                _helmet.enabled = shown;
            }

            if (_ice != null && _iceRemaining <= 0f && _ice.gameObject.activeSelf)
            {
                _ice.gameObject.SetActive(false);
            }
        }

        private void Use(ItemKind kind)
        {
            _held = ItemKind.None;

            if (_handler != null)
            {
                _handler.PunchSuppressed = false;
                _handler.AnnounceSwing();
            }

            Vector3 position = _board.Body.position;
            Vector3 facing = Quaternion.Euler(0f, _board.FacingHeading, 0f) * Vector3.forward;

            switch (kind)
            {
                case ItemKind.FreezeGun:
                    FreezeShot.Fire(this, Centre + (facing * 1f), facing * FreezeShotSpeed, NearestOpponent());
                    _lastEvent = "fired freeze";
                    Play(FreezeFireClips);
                    break;

                case ItemKind.Landmine:
                    Landmine.Drop(this, position - (facing * MineDropDistance));
                    _lastEvent = "dropped mine";
                    Play(MineDropClips);
                    break;

                case ItemKind.Helmet:
                    _helmetRemaining = HelmetSeconds;
                    _lastEvent = "helmet on";
                    Play(HelmetClips);
                    break;

                case ItemKind.HomingBall:
                    if (HomingBall.Launch(this, Centre + (facing * 1.2f) + (Vector3.up * 0.5f)))
                    {
                        _lastEvent = "homing ball!";
                        Play(HomingLaunchClips);
                    }
                    else
                    {
                        _lastEvent = "homing ball: no goal to fly at";
                    }

                    break;

                case ItemKind.Goalie:
                    _lastEvent = GoalieWall.Raise(this) ? "goalie up" : "goalie: no goal to guard";
                    Play(HelmetClips);
                    break;

                case ItemKind.Shockwave:
                    Shockwave();
                    Play(MineBlastClips);
                    break;

                case ItemKind.Magnet:
                    _magnetRemaining = MagnetSeconds;
                    _lastEvent = "magnet on";
                    ItemLook.Burst(Centre, MagnetColour, 30, 5f, SparkMaterial);
                    Play(PickupClips);
                    break;

                case ItemKind.WallDash:
                    _wallDash = WallDashTrail.Begin(this);
                    _lastEvent = "wall dash";
                    Play(HelmetClips);
                    break;

                case ItemKind.Rocket:
                    _rocketRemaining = RocketSeconds;
                    _board.Body.linearVelocity += facing * RocketKick;
                    _lastEvent = "rocket!";
                    ItemLook.Burst(position - facing, RocketColour, 40, 6f, SparkMaterial);
                    Play(HomingLaunchClips);
                    break;
            }
        }

        /// <summary>
        /// Blows every opponent in range away from you (not a bail; a Helmet blocks it), knocks
        /// the ball out of a carrier's hands, and blows a loose ball away too.
        /// </summary>
        private void Shockwave()
        {
            Vector3 here = _board.Body.position;
            ItemLook.Burst(Centre, ShockColour, 120, ShockRadius * 2f, SparkMaterial);
            int hit = 0;

            foreach (PlayerItems other in All)
            {
                if (other == this || other.Side == Side || other.Board.Body == null)
                {
                    continue;
                }

                Vector3 away = other.Board.Body.position - here;
                away.y = 0f;

                if (away.magnitude > ShockRadius)
                {
                    continue;
                }

                away = away.sqrMagnitude > 0.0001f ? away.normalized : Quaternion.Euler(0f, _board.FacingHeading, 0f) * Vector3.forward;

                if (other.Protected)
                {
                    ItemLook.Burst(other.Centre, other.HelmetColour, 30, 6f, SparkMaterial);
                    other.Play(other.BlockedClips);
                    continue;
                }

                other.Board.Body.linearVelocity += (away * ShockPush) + (Vector3.up * ShockLift);
                hit++;

                BallHandler victim = other.Handler;
                BallController ball = victim != null ? victim.Ball : null;

                if (ball != null && ball.Holder == victim)
                {
                    victim.ForceRelease(away);
                    ball.Release((away * ShockBallPush) + (Vector3.up * ShockLift), ball.PunchClips);
                    ball.LockCatch(ShockNoCatchSeconds);
                }
            }

            BallController loose = _handler != null ? _handler.Ball : null;

            if (loose != null && loose.Holder == null)
            {
                Vector3 away = loose.Position - here;
                away.y = 0f;

                if (away.magnitude <= ShockRadius && away.sqrMagnitude > 0.0001f)
                {
                    loose.Push((away.normalized * ShockBallPush) + (Vector3.up * ShockLift));
                }
            }

            _lastEvent = hit > 0 ? $"shockwave hit {hit}" : "shockwave";
        }

        /// <summary>Pulls a loose ball in range toward where this player carries it.</summary>
        private void PullBall(float dt)
        {
            BallController ball = _handler != null ? _handler.Ball : null;

            if (ball == null || ball.Holder != null || _handler.Carrying)
            {
                return;
            }

            Vector3 toward = _handler.CarryWorldPoint - ball.Position;
            float distance = toward.magnitude;

            if (distance > MagnetRadius || distance < 0.5f)
            {
                return;
            }

            ball.Push(toward / distance * (MagnetPull * dt));
        }

        /// <summary>Player one's test key: the item in hand becomes the next one, wrapping round.</summary>
        private void CycleForTesting()
        {
            if (CycleItemKey == Key.None || Keyboard.current == null || !Keyboard.current[CycleItemKey].wasPressedThisFrame)
            {
                return;
            }

            if (!TryGetComponent(out PlayerBoardInput input) || input.PlayerIndex != 0)
            {
                return;
            }

            int next = ((int)_held % ItemOdds.KindCount) + 1;
            _held = (ItemKind)next;
            _lastEvent = $"test: holding {_held}";
        }

        /// <summary>The nearest player on the other side, or null when there is none.</summary>
        public PlayerItems NearestOpponent()
        {
            PlayerItems best = null;
            float bestDistance = float.MaxValue;

            foreach (PlayerItems other in All)
            {
                if (other == this || other.Side == Side)
                {
                    continue;
                }

                float d = (other.Centre - Centre).sqrMagnitude;

                if (d < bestDistance)
                {
                    bestDistance = d;
                    best = other;
                }
            }

            return best;
        }

        private void BuildHelmet()
        {
            Transform head = FindHead();
            _helmet = ItemLook.Glow("Helmet", PrimitiveType.Sphere, head != null ? head : transform, EffectMaterial, HelmetColour, 2.4f, 0.95f);

            if (_helmet == null)
            {
                return;
            }

            Transform t = _helmet.transform;

            if (head != null)
            {
                // World size and place, whatever scale the rider's bones carry.
                Vector3 parentScale = head.lossyScale;
                Vector3 want = new(HelmetSize, HelmetSize * 0.85f, HelmetSize * 1.05f);
                t.localScale = new Vector3(want.x / Mathf.Max(parentScale.x, 0.0001f), want.y / Mathf.Max(parentScale.y, 0.0001f), want.z / Mathf.Max(parentScale.z, 0.0001f));
                t.position = head.position + (Vector3.up * (HelmetSize * 0.3f));
            }
            else
            {
                t.localScale = Vector3.one * HelmetSize;
                t.localPosition = new Vector3(0f, HelmetFallbackHeight, 0f);
            }
        }

        /// <summary>The active rider's head bone, by name. Null if the model has none.</summary>
        private Transform FindHead()
        {
            foreach (Transform t in GetComponentsInChildren<Transform>(false))
            {
                if (t.name.ToLowerInvariant().Contains("head"))
                {
                    return t;
                }
            }

            return null;
        }

        internal void Play(AudioClip[] clips)
        {
            SplitScreenAudio.PlayAt(clips, Centre, Volume, 1f, Output);
        }
    }
}
