using FiftyFifty.Audio;
using FiftyFifty.Ball;
using FiftyFifty.Board;
using UnityEngine;

namespace FiftyFifty.CameraRig
{
    /// <summary>
    /// Chase camera that follows the direction the board is being DRIVEN on the ground plane,
    /// with right-stick orbit on top. It reads BoardController.DriveHeading, not Heading: the
    /// two differ by half a turn when rolling tail-first, and keeping them apart is the whole of
    /// #19 - land a 180 and the board points the other way while the view does not move.
    ///
    /// It deliberately ignores the board's roll and pitch: a camera that tumbles with a
    /// flipping board makes air unreadable, and unreadable air means you cannot tell whether
    /// a landing was your fault.
    ///
    /// In the air it also stops chasing the heading. Spinning a 180 should not spin the view,
    /// because that is exactly when the player is trying to read where they will land. The
    /// camera holds the heading it had at takeoff and follows the spin only a little way, so
    /// the rotation is still legible without the world turning underneath you.
    ///
    /// Walls: the camera never sits inside the map. It pulls in along its line to the rider,
    /// instantly, to just in front of whatever is in the way, and rises as it comes in so it
    /// looks down over the rider rather than into their back; once clear it eases back out.
    /// Only the map blocks it: anything with a Rigidbody (boards, riders, the ball) and
    /// trigger volumes are ignored.
    ///
    /// Ball cam (D-pad down / V, a toggle): the camera sits behind the rider on the line from
    /// the ball through them and looks toward the ball. While this player carries the ball it
    /// is the normal camera. The right stick and recenter work the same in both modes.
    /// </summary>
    public class BoardChaseCamera : MonoBehaviour
    {
        [Header("Target")]
        public Transform Target;

        [Tooltip("Optional. Used to read the camera stick. Found on the target if empty.")]
        public BoardInputSource InputSource;

        [Tooltip("Optional. Used to know whether the board is airborne. Found on the target if empty.")]
        public BoardController Board;

        [Header("Framing")]
        [Tooltip("Where the camera sits relative to the board's heading.")]
        public Vector3 Offset = new Vector3(0f, 2.1f, -5f);

        [Tooltip("How high above the board the camera aims.")]
        public float LookAtHeight = 0.7f;

        [Header("Follow")]
        [Tooltip("How quickly the camera catches up in position. Higher = stiffer.")]
        public float PositionDamping = 8f;

        [Tooltip("How quickly the camera swings to the board's heading on the ground.")]
        public float HeadingDamping = 4f;

        [Header("Airborne")]
        [Tooltip("How far the camera will follow a spin while airborne, in degrees either way. " +
                 "0 keeps the view perfectly still; 180 would follow the spin completely.")]
        [Range(0f, 180f)] public float AirHeadingFollow = 35f;

        [Tooltip("How quickly the camera follows within that limit. Lower than the ground " +
                 "value on purpose — a lazy camera in the air is a readable one.")]
        public float AirHeadingDamping = 2.5f;

        [Header("Orbit (right stick)")]
        public float OrbitSpeed = 140f;
        public float PitchSpeed = 90f;
        public float MinPitch = -15f;
        public float MaxPitch = 55f;

        [Tooltip("Seconds of no input before the camera drifts back behind the board. 0 = never.")]
        public float RecenterDelay = 1.2f;

        public float RecenterSpeed = 2.5f;

        [Header("Walls")]
        [Tooltip("Keep the camera out of walls, ramps and rails by pulling in toward the rider.")]
        public bool AvoidWalls = true;

        [Tooltip("Layers that count as walls. Boards, riders and the ball never block, whatever this says.")]
        public LayerMask WallLayers = ~0;

        [Tooltip("How far the camera keeps from a wall, metres (the size of the camera's bubble).")]
        public float WallPadding = 0.3f;

        [Tooltip("Degrees the camera rises when pulled all the way in, so it looks down over the " +
                 "rider instead of into their back. Rises in proportion to how far it pulled in.")]
        [Range(0f, 80f)] public float CloseLift = 30f;

        [Tooltip("How quickly the camera eases back out once the wall is gone. Pulling in is always instant.")]
        public float WallReturnSpeed = 2f;

        [Header("Ball cam (D-pad down / V)")]
        [Tooltip("How quickly the view swings to keep the ball ahead.")]
        public float BallCamHeadingDamping = 5f;

        [Tooltip("Where the camera aims, from the rider (0) to the ball (1). In between keeps both in frame.")]
        [Range(0f, 1f)] public float BallCamLookBlend = 0.5f;

        [Tooltip("The aim never goes further above the rider than this, metres, so a high ball cannot " +
                 "tip the rider out of the bottom of the frame.")]
        public float BallCamMaxLookUp = 4f;

        [Tooltip("The ball. Found in the scene if empty.")]
        public BallController Ball;


        private float _orbitYaw;
        private float _orbitPitch;
        private float _idleTime;
        private Quaternion _heading = Quaternion.identity;
        private float _anchorHeading;
        private bool _wasGrounded = true;
        private Vector3 _follow;
        private float _clearRatio = 1f;
        private BallHandler _handler;
        private readonly RaycastHit[] _hits = new RaycastHit[16];

        /// <summary>Ball cam is switched on for this player (whether or not they carry the ball).</summary>
        public bool BallCamOn => InputSource is PlayerBoardInput player && player.BallCamOn;

        /// <summary>Ball cam is on and actually looking at the ball: not while this player carries it.</summary>
        private bool BallCamLooking => BallCamOn && Ball != null && !(_handler != null && _handler.Carrying);

        private void Start()
        {
            if (Target != null && InputSource == null)
            {
                InputSource = Target.GetComponent<BoardInputSource>();
            }

            if (Target != null && Board == null)
            {
                Board = Target.GetComponent<BoardController>();
            }

            if (Target != null)
            {
                _handler = Target.GetComponent<BallHandler>();
            }

            if (Ball == null)
            {
                Ball = FindFirstObjectByType<BallController>();
            }

            _anchorHeading = BoardHeading();

            if (Target != null)
            {
                _heading = FlatHeading();
            }

            _follow = transform.position;
        }

        /// <summary>
        /// Jump straight to the resting spot behind the target: no damping, no orbit. For a
        /// kickoff (#24), which teleports the board — otherwise the view swoops across the arena
        /// after every goal.
        /// </summary>
        public void SnapToTarget()
        {
            if (Target == null)
            {
                return;
            }

            _orbitYaw = 0f;
            _orbitPitch = 0f;
            _idleTime = 0f;
            _anchorHeading = BoardHeading();
            _heading = BallCamLooking ? Quaternion.Euler(0f, YawToBall(), 0f) : FlatHeading();
            _follow = Target.position + (_heading * Offset);
            _clearRatio = 1f;
            Place(_follow, 1f);
        }

        // Every chase camera is a player's ears as well as their eyes: game sound is heard from
        // each one and summed (see SplitScreenAudio).
        private void OnEnable() => SplitScreenAudio.AddEar(transform);

        private void OnDisable() => SplitScreenAudio.RemoveEar(transform);

        private void LateUpdate()
        {
            if (Target == null)
            {
                return;
            }

            float dt = Time.deltaTime;

            // Read the stick without consuming the board's input latches: the camera must
            // never eat an ollie or a trick. BoardInputSource.Read clears one-shots, so the
            // camera reads the device separately via whatever the source exposes publicly.
            Vector2 look = CameraLook();

            if (look.sqrMagnitude > 0.0001f)
            {
                _orbitYaw += look.x * OrbitSpeed * dt;
                _orbitPitch = Mathf.Clamp(_orbitPitch - (look.y * PitchSpeed * dt), MinPitch, MaxPitch);
                _idleTime = 0f;
            }
            else
            {
                _idleTime += dt;
                if (RecenterDelay > 0f && _idleTime > RecenterDelay)
                {
                    _orbitYaw = Mathf.Lerp(_orbitYaw, 0f, RecenterSpeed * dt);
                    _orbitPitch = Mathf.Lerp(_orbitPitch, 0f, RecenterSpeed * dt);
                }
            }

            UpdateHeading(dt);

            Quaternion orbit = Quaternion.Euler(_orbitPitch, _orbitYaw, 0f);
            Vector3 wanted = Target.position + (_heading * orbit * Offset);

            // Followed as if there were no walls, then pushed out of them, so a wall never
            // fights the damping and the camera comes back to the same place when it clears.
            _follow = Vector3.Lerp(_follow, wanted, PositionDamping * dt);
            Place(_follow, dt);
        }

        private Vector3 Pivot => Target.position + (Vector3.up * LookAtHeight);

        /// <summary>
        /// Put the camera at the followed spot, pulled in front of any wall between it and the
        /// rider (instantly), lifted as it comes in, and eased back out once clear. Then aim.
        /// </summary>
        private void Place(Vector3 follow, float dt)
        {
            Vector3 pivot = Pivot;
            Vector3 toCamera = follow - pivot;
            float distance = toCamera.magnitude;

            if (!AvoidWalls || distance < 0.01f)
            {
                transform.position = follow;
                Aim(pivot);
                return;
            }

            Vector3 direction = toCamera / distance;
            float ratio = Clearance(pivot, direction, distance) / distance;

            // In at once, out gently.
            _clearRatio = ratio < _clearRatio ? ratio : Mathf.MoveTowards(_clearRatio, ratio, WallReturnSpeed * dt);

            // Rise in proportion to how far in it has come, around the camera's own sideways axis.
            Vector3 side = Vector3.Cross(Vector3.up, direction);
            if (side.sqrMagnitude > 0.0001f && CloseLift > 0f)
            {
                direction = Quaternion.AngleAxis(-CloseLift * (1f - _clearRatio), side.normalized) * direction;
            }

            // The lifted line can meet something the straight one did not; never sit inside it.
            float reach = Mathf.Min(distance * _clearRatio, Clearance(pivot, direction, distance));
            transform.position = pivot + (direction * reach);
            Aim(pivot);
        }

        /// <summary>How far the camera can go from the pivot along a direction before a wall, up to the full distance.</summary>
        private float Clearance(Vector3 pivot, Vector3 direction, float distance)
        {
            int count = Physics.SphereCastNonAlloc(pivot, WallPadding, direction, _hits, distance, WallLayers, QueryTriggerInteraction.Ignore);
            float nearest = distance;

            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = _hits[i];

                // Moving bodies (boards, riders, the ball) are not walls. A hit at distance 0
                // means the pivot itself starts inside something; ignore that too, or the
                // camera would collapse onto the rider.
                // Ignore Raycast layer: the invisible ball ramps and lip walls, never camera walls.
                if (hit.collider.attachedRigidbody != null || hit.distance <= 0f || hit.collider.gameObject.layer == 2)
                {
                    continue;
                }

                nearest = Mathf.Min(nearest, hit.distance);
            }

            return Mathf.Max(0.05f, nearest);
        }

        private void Aim(Vector3 pivot)
        {
            Vector3 look = pivot;

            if (BallCamLooking)
            {
                look = Vector3.Lerp(pivot, Ball.Position, BallCamLookBlend);
                look.y = Mathf.Min(look.y, pivot.y + BallCamMaxLookUp);
            }

            transform.LookAt(look);
        }

        /// <summary>The flat direction from the rider to the ball, in degrees.</summary>
        private float YawToBall()
        {
            Vector3 to = Ball.Position - Target.position;
            to.y = 0f;
            return to.sqrMagnitude > 0.01f ? Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg : BoardHeading();
        }

        /// <summary>
        /// On the ground the camera sits behind the board. In the air it holds the heading it
        /// had at takeoff, following the spin only as far as AirHeadingFollow allows, so a 180
        /// reads as the board turning rather than the world turning.
        ///
        /// Landing no longer swings the view, because since #19 an air spin does not move the
        /// heading at all — the board and rider turn, the direction being driven does not. The
        /// camera follows the drive direction, so after a landed 180 it sits exactly where it
        /// was, looking at the front of a rider who is now riding backwards.
        ///
        /// The only thing that turns the view is the flip button, and that turns the drive
        /// direction with it.
        /// </summary>
        private void UpdateHeading(float dt)
        {
            bool grounded = Board == null || Board.Grounded;
            float boardHeading = BoardHeading();

            if (BallCamLooking)
            {
                // Ball cam: keep the ball ahead, on the ground and in the air alike. Leaving
                // ball cam mid-air picks up from here as if this were the take-off heading.
                _heading = Quaternion.Slerp(_heading, Quaternion.Euler(0f, YawToBall(), 0f), Mathf.Clamp01(BallCamHeadingDamping * dt));
                _anchorHeading = _heading.eulerAngles.y;
                _wasGrounded = grounded;
                return;
            }

            if (grounded)
            {
                if (!_wasGrounded)
                {
                    // Landed: the board's heading is authoritative again.
                    _anchorHeading = boardHeading;
                }

                _wasGrounded = true;
                _heading = Quaternion.Slerp(_heading, FlatHeading(), Mathf.Clamp01(HeadingDamping * dt));
                return;
            }

            if (_wasGrounded)
            {
                // Took off: remember where the view was pointing and keep it.
                _anchorHeading = _heading.eulerAngles.y;
                _wasGrounded = false;
            }

            float spun = Mathf.DeltaAngle(_anchorHeading, boardHeading);
            float allowed = Mathf.Clamp(spun, -AirHeadingFollow, AirHeadingFollow);
            Quaternion wanted = Quaternion.Euler(0f, _anchorHeading + allowed, 0f);

            _heading = Quaternion.Slerp(_heading, wanted, Mathf.Clamp01(AirHeadingDamping * dt));
        }

        /// <summary>
        /// The direction the player is DRIVING, not the way the board points.
        ///
        /// Those differ by a half turn whenever the tail is leading, and that difference is the
        /// whole reason landing a 180 does not swing the view: the board turned, the direction
        /// being driven did not. Land a 90 and they agree again, so the camera does swing round
        /// behind the board — which is correct, because that is where you are now going.
        /// </summary>
        private float BoardHeading()
        {
            if (Board != null)
            {
                return Board.DriveHeading;
            }

            return Target != null ? Target.eulerAngles.y : 0f;
        }

        /// <summary>Flattened — roll and pitch are deliberately discarded.</summary>
        private Quaternion FlatHeading()
        {
            return Quaternion.Euler(0f, BoardHeading(), 0f);
        }

        private Vector2 CameraLook()
        {
            var player = InputSource as PlayerBoardInput;
            return player != null ? player.PeekCameraLook() : Vector2.zero;
        }
    }
}
