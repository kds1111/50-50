using FiftyFifty.Ball;
using FiftyFifty.Match;
using FiftyFifty.Scoring;
using UnityEngine;

namespace FiftyFifty.Items
{
    /// <summary>
    /// The ultimate: a second, glowing ball that flies itself into the opponent's goal over a
    /// few seconds and scores a real goal, cashing the thrower's bank like any goal. It arcs up
    /// over the map and passes through scenery, so the only counter is a defender punching it
    /// away when it comes within reach; a punched homing ball loses its homing, drops, and fades.
    /// </summary>
    public class HomingBall : MonoBehaviour
    {
        private PlayerItems _owner;
        private GoalTargetVolume _goal;
        private BoxCollider _goalBox;
        private Vector3 _target;
        private Vector3 _velocity;
        private float _speed;
        private float _age;
        private bool _deflected;
        private float _deflectedFor;
        private MeshRenderer _look;

        /// <summary>Launch one toward the thrower's opponents' goal. False if there is no such goal.</summary>
        public static bool Launch(PlayerItems owner, Vector3 from)
        {
            Side opponents = GoalRule.Opponent(owner.Side);
            GoalTargetVolume goal = null;

            foreach (GoalTargetVolume g in FindObjectsByType<GoalTargetVolume>(FindObjectsSortMode.None))
            {
                if (g.DefendedBy == opponents)
                {
                    goal = g;
                    break;
                }
            }

            if (goal == null)
            {
                return false;
            }

            var box = goal.GetComponent<BoxCollider>();
            var portal = goal.GetComponent<GoalPortal>();
            Vector3 target = box != null ? box.bounds.center : goal.transform.position;

            if (portal != null)
            {
                GoalPortal.Mouth mouth = portal.Measure();
                target = mouth.Centre + (Vector3.up * (mouth.Height * 0.5f)) + (mouth.Into * 0.5f);
            }

            var go = new GameObject("Homing Ball");
            go.transform.position = from;
            var ball = go.AddComponent<HomingBall>();
            ball._owner = owner;
            ball._goal = goal;
            ball._goalBox = box;
            ball._target = target;

            float distance = Vector3.Distance(from, target);
            ball._speed = Mathf.Max(owner.HomingMinSpeed, distance / Mathf.Max(0.5f, owner.HomingFlightSeconds));

            // Up first, toward the goal: the arc comes from steering down onto the target.
            Vector3 flat = Vector3.ProjectOnPlane(target - from, Vector3.up).normalized;
            ball._velocity = (flat + (Vector3.up * 1.2f)).normalized * ball._speed;

            ball._look = ItemLook.Glow("Glow", PrimitiveType.Sphere, go.transform, owner.EffectMaterial, owner.HomingColour, 3f, 0.95f);

            if (ball._look != null)
            {
                ball._look.transform.localScale = Vector3.one * owner.HomingBallSize;
            }

            return true;
        }

        private void FixedUpdate()
        {
            float dt = Time.fixedDeltaTime;
            _age += dt;

            if (_owner == null || _goal == null)
            {
                Destroy(gameObject);
                return;
            }

            Vector3 position = transform.position;

            if (_deflected)
            {
                _deflectedFor += dt;
                _velocity += Physics.gravity * dt;
                transform.position = position + (_velocity * dt);

                if (_deflectedFor > 2f)
                {
                    ItemLook.Burst(transform.position, _owner.HomingColour, 20, 4f, _owner.SparkMaterial);
                    Destroy(gameObject);
                }

                return;
            }

            if (_goalBox != null && (_goalBox.ClosestPoint(position) - position).sqrMagnitude < 0.0001f)
            {
                _goal.ScoreFrom(_velocity);
                ItemLook.Burst(position, _owner.HomingColour, 80, 10f, _owner.SparkMaterial);
                Destroy(gameObject);
                return;
            }

            if (TryDeflect(position))
            {
                return;
            }

            // Aim above the goal until close, then dive in: an arc over everything in between.
            Vector3 toGoal = _target - position;
            float flatDistance = new Vector2(toGoal.x, toGoal.z).magnitude;
            float lift = Mathf.Clamp01((flatDistance - 6f) / 20f) * _owner.HomingArcHeight;
            Vector3 aim = _target + (Vector3.up * lift) - position;

            float turn = Mathf.Lerp(120f, 540f, Mathf.Clamp01(_age / Mathf.Max(0.5f, _owner.HomingFlightSeconds))) * Mathf.Deg2Rad * dt;
            _velocity = Vector3.RotateTowards(_velocity, aim, turn, 0f).normalized * _speed;
            transform.position = position + (_velocity * dt);

            // A ball that somehow cannot get in gives up rather than circling for ever.
            if (_age > (_owner.HomingFlightSeconds * 3f) + 3f)
            {
                Destroy(gameObject);
            }
        }

        /// <summary>A defender in reach pressing punch knocks it away.</summary>
        private bool TryDeflect(Vector3 position)
        {
            foreach (PlayerItems player in PlayerItems.All)
            {
                if (player.Side == _owner.Side || player.Board.Body == null || !player.Board.LastInput.PunchPressed)
                {
                    continue;
                }

                Vector3 away = position - player.Centre;

                if (away.magnitude > _owner.HomingPunchRange)
                {
                    continue;
                }

                _deflected = true;
                Vector3 facing = Quaternion.Euler(0f, player.Board.FacingHeading, 0f) * Vector3.forward;
                _velocity = (facing * _owner.HomingDeflect.x) + (Vector3.up * _owner.HomingDeflect.y);
                ItemLook.Burst(position, _owner.HomingColour, 40, 8f, _owner.SparkMaterial);
                player.Play(player.BlockedClips);
                return true;
            }

            return false;
        }

        private void Update()
        {
            if (_look != null)
            {
                _look.transform.Rotate(0f, 360f * Time.deltaTime, 0f, Space.Self);
            }
        }
    }
}
