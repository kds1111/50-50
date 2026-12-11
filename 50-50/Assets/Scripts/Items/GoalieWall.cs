using FiftyFifty.Ball;
using FiftyFifty.Board;
using FiftyFifty.Scoring;
using UnityEngine;

namespace FiftyFifty.Items
{
    /// <summary>
    /// The Goalie item: a glowing wall that sweeps from post to post just in front of the
    /// owner's goal. It stops the ball; players ride straight through it (an InvisibleBlocker
    /// set to Ball Only), so the goal still teleports them.
    ///
    /// An opponent who rides into it carrying the ball loses the ball there (2026-12-10): the
    /// ball is put on the pitch side of the wall and bounced away from the goal, and the rider
    /// carries on into the portal without it. A carrier who misses the wall keeps the ball.
    ///
    /// Gone after Goalie Seconds, or the moment anyone scores. Blinks in its last second and a
    /// half. Settings are on the owner's PlayerItems.
    /// </summary>
    public class GoalieWall : MonoBehaviour
    {
        private PlayerItems _owner;
        private Rigidbody _body;
        private MeshRenderer _look;
        private Vector3 _middle;
        private Vector3 _across;
        private Vector3 _outward;
        private BoxCollider _box;
        private float _travel;
        private float _age;

        /// <summary>The player whose wall this is.</summary>
        public PlayerItems Owner => _owner;

        private static readonly System.Collections.Generic.List<GoalieWall> Up = new();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => Up.Clear();

        /// <summary>Does this player have a goalie wall up right now?</summary>
        public static bool HasWall(PlayerItems owner)
        {
            foreach (GoalieWall wall in Up)
            {
                if (wall != null && wall._owner == owner)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Put a wall in front of the goal this player defends. False if there is no such goal.</summary>
        public static bool Raise(PlayerItems owner)
        {
            GoalTargetVolume mine = null;
            GoalTargetVolume theirs = null;

            foreach (GoalTargetVolume goal in FindObjectsByType<GoalTargetVolume>(FindObjectsSortMode.None))
            {
                if (goal.DefendedBy == owner.Side)
                {
                    mine = goal;
                }
                else
                {
                    theirs = goal;
                }
            }

            if (mine == null || !mine.TryGetComponent(out BoxCollider box))
            {
                return false;
            }

            Bounds bounds = box.bounds;

            // Out of the goal is toward the other goal, snapped to the nearer world axis: goals
            // sit along an axis, so the mouth is a face of the box.
            Vector3 toPitch = (theirs != null ? theirs.transform.position : Vector3.zero) - bounds.center;
            toPitch.y = 0f;
            Vector3 outward = Mathf.Abs(toPitch.x) > Mathf.Abs(toPitch.z)
                ? new Vector3(Mathf.Sign(toPitch.x), 0f, 0f)
                : new Vector3(0f, 0f, Mathf.Sign(toPitch.z));
            Vector3 across = Vector3.Cross(Vector3.up, outward);

            float depth = Mathf.Abs(Vector3.Dot(bounds.size, outward));
            float mouthWidth = Mathf.Abs(Vector3.Dot(bounds.size, across));
            float wallWidth = mouthWidth * Mathf.Clamp01(owner.GoalieWidthShare);
            float wallHeight = bounds.size.y * Mathf.Clamp01(owner.GoalieHeightShare);

            Vector3 middle = bounds.center + (outward * ((depth * 0.5f) + owner.GoalieDistance + (owner.GoalieThickness * 0.5f)));
            middle.y = bounds.min.y + (wallHeight * 0.5f);

            var go = new GameObject("Goalie Wall") { layer = 2 };
            go.transform.SetPositionAndRotation(middle, Quaternion.LookRotation(outward, Vector3.up));

            var collider = go.AddComponent<BoxCollider>();
            collider.size = new Vector3(wallWidth, wallHeight, owner.GoalieThickness);

            var body = go.AddComponent<Rigidbody>();
            body.isKinematic = true;
            body.interpolation = RigidbodyInterpolation.Interpolate;

            go.AddComponent<InvisibleBlocker>().Only = InvisibleBlocker.Blocks.BallOnly;

            var wall = go.AddComponent<GoalieWall>();
            wall._owner = owner;
            wall._body = body;
            wall._middle = middle;
            wall._across = across;
            wall._outward = outward;
            wall._box = collider;
            wall._travel = Mathf.Max(0f, (mouthWidth - wallWidth) * 0.5f);
            wall._look = ItemLook.Glow("Look", PrimitiveType.Cube, go.transform, owner.EffectMaterial, owner.GoalieColour, 1.8f, 0.5f);

            if (wall._look != null)
            {
                wall._look.transform.localScale = collider.size;
            }

            return true;
        }

        private void OnEnable()
        {
            Up.Add(this);
            GoalTargetVolume.Scored += OnScored;
        }

        private void OnDisable()
        {
            Up.Remove(this);
            GoalTargetVolume.Scored -= OnScored;
        }

        private void OnScored(GoalTargetVolume goal) => Destroy(gameObject);

        private void FixedUpdate()
        {
            if (_owner == null)
            {
                Destroy(gameObject);
                return;
            }

            _age += Time.fixedDeltaTime;

            if (_age >= _owner.GoalieSeconds)
            {
                Destroy(gameObject);
                return;
            }

            float sweep = Mathf.Sin(_age * _owner.GoalieSweepsPerSecond * Mathf.PI * 2f);
            _body.MovePosition(_middle + (_across * (sweep * _travel)));

            KnockOutCarriedBall();
        }

        /// <summary>
        /// A carried ball has no collider, so the wall cannot stop it on its own: check whether
        /// it is inside the wall, and if an opponent is carrying it, take it off them here.
        /// </summary>
        private void KnockOutCarriedBall()
        {
            foreach (PlayerItems player in PlayerItems.All)
            {
                if (player.Side == _owner.Side || player.Handler == null)
                {
                    continue;
                }

                BallHandler carrier = player.Handler;
                BallController ball = carrier.Ball;

                if (ball == null || ball.Holder != carrier || !Inside(ball.Position, ball.Radius))
                {
                    continue;
                }

                carrier.LoseBall(Vector3.zero);

                // Out on the pitch side, clear of the wall, then away from the goal.
                Vector3 clear = _body.position + (_outward * ((_box.size.z * 0.5f) + ball.Radius + 0.2f));
                clear.y = Mathf.Max(clear.y, ball.Position.y);
                ball.ResetTo(clear);
                ball.Push((_outward * _owner.GoalieBounceSpeed) + (Vector3.up * _owner.GoalieBounceLift));
                ball.LockCatch(_owner.GoalieNoCatchSeconds);

                ItemLook.Burst(clear, _owner.GoalieColour, 50, 8f, _owner.SparkMaterial);
                player.Play(player.BlockedClips);
            }
        }

        /// <summary>Is a sphere of this radius at this point touching the wall?</summary>
        private bool Inside(Vector3 point, float radius)
        {
            Vector3 local = Quaternion.Inverse(_body.rotation) * (point - _body.position);
            Vector3 half = (_box.size * 0.5f) + (Vector3.one * radius);
            return Mathf.Abs(local.x) <= half.x && Mathf.Abs(local.y) <= half.y && Mathf.Abs(local.z) <= half.z;
        }

        private void Update()
        {
            if (_look == null || _owner == null)
            {
                return;
            }

            bool ending = _owner.GoalieSeconds - _age < 1.5f;
            _look.enabled = !ending || Mathf.Repeat(Time.time * 8f, 1f) > 0.35f;
        }
    }
}
