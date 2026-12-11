using System.Collections.Generic;
using FiftyFifty.Ball;
using FiftyFifty.Match;
using FiftyFifty.UI;
using UnityEngine;

namespace FiftyFifty.Items
{
    /// <summary>
    /// The WallDash item (the dev's, 2026-12-10, from another game of theirs): for a few
    /// seconds the player leaves a solid, see-through wall behind them in their own colour, as
    /// tall as a rider. The other player bumps into it, and so does the ball; the owner rides
    /// straight through their own wall (2026-12-10). Hitting
    /// it is not a bail; landing a trick on it badly is, like anything else.
    ///
    /// The look is ONE mesh, a vertical ribbon that grows as the player rides: a new point
    /// every Wall Point Spacing metres or whenever they turn more than Wall Point Turn degrees,
    /// and the end stretched to them every frame, so it curves smoothly and never shows joins.
    /// Flat, unlit, translucent (the Wall Dash shader), in the colour the HUD gives the player.
    ///
    /// Collision is separate and invisible: a thin box under each stretch of the ribbon,
    /// overlapping at the joins. A mesh collider would have to be rebuilt every time the wall
    /// grows and only blocks from one side; boxes block from both. Both the ball and the boards
    /// use continuous collision, so the thin boxes do not let them tunnel through (researched
    /// 2026-12-10).
    ///
    /// The wall rises with the rider (2026-12-10): in the air its bottom is at the board, not
    /// the floor, so a player can jump to raise a wall across the goal. Wall Fills To Floor
    /// closes the gap underneath instead.
    ///
    /// The whole wall stays a while after the dash ends, blinks, then goes. Settings are on the
    /// owner's PlayerItems. The boxes sit on one kinematic Rigidbody so the chase camera (which
    /// skips anything on a rigidbody) does not pull in when riding beside the wall.
    /// </summary>
    public class WallDashTrail : MonoBehaviour
    {
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int OpacityId = Shader.PropertyToID("_Opacity");

        private PlayerItems _owner;
        private Collider[] _ownerColliders;
        private float _dashRemaining;
        private float _stayRemaining;

        // The ribbon: two vertices per point, floor and top.
        // Each point's position is its bottom; its top is kept alongside.
        private readonly List<Vector3> _points = new();
        private readonly List<float> _tops = new();
        private readonly List<Vector3> _vertices = new();
        private readonly List<Vector2> _uvs = new();
        private readonly List<int> _triangles = new();
        private Mesh _mesh;
        private MeshRenderer _renderer;
        private Vector3 _tip;
        private float _tipTop;
        private float _rideOffset = -1f;
        private bool _hasTip;

        /// <summary>Starts a trail behind this player.</summary>
        public static WallDashTrail Begin(PlayerItems owner)
        {
            var go = new GameObject("Wall Dash Trail");
            var body = go.AddComponent<Rigidbody>();
            body.isKinematic = true;

            var trail = go.AddComponent<WallDashTrail>();
            trail._owner = owner;
            trail._ownerColliders = owner.GetComponentsInChildren<Collider>(true);
            trail._dashRemaining = owner.WallDashSeconds;
            trail._stayRemaining = owner.WallStaySeconds;
            trail.BuildLook(PlayerColour(owner));
            return trail;
        }

        /// <summary>Seconds of wall-laying left.</summary>
        public float DashRemaining => _dashRemaining;

        // A goal clears every wall (2026-12-10), like the Goalie's.
        private void OnEnable() => GoalTargetVolume.Scored += OnScored;

        private void OnDisable() => GoalTargetVolume.Scored -= OnScored;

        private void OnScored(GoalTargetVolume goal) => Destroy(gameObject);

        /// <summary>
        /// The player's colour as the HUD shows it on their bank and score, so the wall matches
        /// what the players think of as theirs. Falls back to the item's own colour.
        /// </summary>
        private static Color PlayerColour(PlayerItems owner)
        {
            var hud = FindFirstObjectByType<MatchHud>();

            if (hud != null)
            {
                return hud.PlayerColour(owner.Side);
            }

            var director = FindFirstObjectByType<MatchDirector>();

            if (director != null)
            {
                return owner.Side == Scoring.Side.A ? director.SideAColor : director.SideBColor;
            }

            return owner.WallDashColour;
        }

        private void BuildLook(Color colour)
        {
            Material material = _owner.WallMaterial != null ? _owner.WallMaterial : Resources.Load<Material>("Wall Dash");

            var look = new GameObject("Look");
            look.transform.SetParent(transform, false);

            _mesh = new Mesh { name = "Wall Dash" };
            _mesh.MarkDynamic();
            look.AddComponent<MeshFilter>().sharedMesh = _mesh;

            _renderer = look.AddComponent<MeshRenderer>();
            _renderer.sharedMaterial = material;
            _renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _renderer.receiveShadows = false;

            // A property block converts the colour for the project's linear colour space the same
            // way the UI's is, so the hue matches the HUD.
            var block = new MaterialPropertyBlock();
            block.SetColor(ColorId, colour);
            block.SetFloat(OpacityId, _owner.WallOpacity);
            _renderer.SetPropertyBlock(block);
        }

        private void OnDestroy()
        {
            if (_mesh != null)
            {
                Destroy(_mesh);
            }
        }

        private void FixedUpdate()
        {
            if (_owner == null)
            {
                Destroy(gameObject);
                return;
            }

            float dt = Time.fixedDeltaTime;

            if (_dashRemaining > 0f)
            {
                _dashRemaining -= dt;
                Sample();

                if (_dashRemaining <= 0f && _hasTip)
                {
                    // The dash is over: the stretch to the last spot becomes solid wall too.
                    AddPoint(_tip, _tipTop);
                    _hasTip = false;
                    Rebuild();
                }

                return;
            }

            _stayRemaining -= dt;

            if (_stayRemaining <= 0f)
            {
                Destroy(gameObject);
            }
        }

        /// <summary>
        /// The spot behind the player, on the floor. A new point is fixed there once it is far
        /// enough from the last, or the line has turned enough; otherwise it is only the tip,
        /// which the visible wall stretches to.
        /// </summary>
        private void Sample()
        {
            Rigidbody board = _owner.Board.Body;

            if (board == null)
            {
                return;
            }

            Vector3 travel = board.linearVelocity;
            travel.y = 0f;
            Vector3 back = travel.sqrMagnitude > 1f
                ? -travel.normalized
                : Quaternion.Euler(0f, _owner.Board.FacingHeading, 0f) * Vector3.back;

            // How high the board rides above the ground, learned while on it, so in the air the
            // wall's base can sit where the board's wheels are.
            if (_owner.Board.Grounded || _rideOffset < 0f)
            {
                _rideOffset = Mathf.Max(0f, board.position.y - Floor(board.position).y);
            }

            Vector3 spot = Floor(board.position + (back * _owner.WallBehindDistance));
            float riderBase = Mathf.Max(spot.y, board.position.y - _rideOffset);
            float top = riderBase + _owner.WallHeight;

            if (!_owner.WallFillsToFloor)
            {
                spot.y = riderBase;
            }

            _tip = spot;
            _tipTop = top;
            _hasTip = true;

            if (_points.Count == 0)
            {
                AddPoint(spot, top);
                Rebuild();
                return;
            }

            Vector3 last = _points[_points.Count - 1];
            Vector3 run = spot - last;
            run.y = 0f;
            float distance = run.magnitude;

            bool farEnough = distance >= _owner.WallPointSpacing;
            bool turned = false;

            if (_points.Count >= 2 && distance > 0.05f)
            {
                Vector3 before = last - _points[_points.Count - 2];
                before.y = 0f;
                turned = Vector3.Angle(before, run) >= _owner.WallPointTurn;
            }

            if (farEnough || turned)
            {
                AddPoint(spot, top);
            }

            Rebuild();
        }

        private void AddPoint(Vector3 point, float top)
        {
            if (_points.Count > 0)
            {
                Vector3 last = _points[_points.Count - 1];
                Vector3 run = point - last;
                run.y = 0f;

                if (run.magnitude < 0.05f)
                {
                    return;
                }

                AddCollider(last, _tops[_tops.Count - 1], point, top);
            }

            _points.Add(point);
            _tops.Add(top);
        }

        /// <summary>An invisible box under the stretch from a to b, a little longer so the joins overlap.</summary>
        private void AddCollider(Vector3 a, float aTop, Vector3 b, float bTop)
        {
            Vector3 run = b - a;
            run.y = 0f;
            float bottom = Mathf.Min(a.y, b.y);
            float height = Mathf.Max(aTop, bTop) - bottom;
            float thickness = _owner.WallThickness;

            var piece = new GameObject("Wall Piece");
            piece.transform.SetParent(transform, false);
            Vector3 middle = (a + b) * 0.5f;
            middle.y = bottom;
            piece.transform.SetPositionAndRotation(
                middle + (Vector3.up * (height * 0.5f)),
                Quaternion.LookRotation(run.normalized, Vector3.up));
            var box = piece.AddComponent<BoxCollider>();
            box.size = new Vector3(thickness, height, run.magnitude + thickness);

            // The owner passes through their own wall.
            foreach (Collider own in _ownerColliders)
            {
                if (own != null)
                {
                    Physics.IgnoreCollision(box, own);
                }
            }
        }

        /// <summary>The ribbon from every fixed point, then the live tip.</summary>
        private void Rebuild()
        {
            _vertices.Clear();
            _uvs.Clear();
            _triangles.Clear();

            float along = 0f;
            int count = _points.Count + (_hasTip ? 1 : 0);

            for (int i = 0; i < count; i++)
            {
                Vector3 p = i < _points.Count ? _points[i] : _tip;
                float top = i < _points.Count ? _tops[i] : _tipTop;

                if (i > 0)
                {
                    Vector3 previous = _points[i - 1];
                    along += new Vector3(p.x - previous.x, 0f, p.z - previous.z).magnitude;
                }

                _vertices.Add(p);
                _vertices.Add(new Vector3(p.x, top, p.z));
                _uvs.Add(new Vector2(along, 0f));
                _uvs.Add(new Vector2(along, 1f));

                if (i > 0)
                {
                    int v = i * 2;
                    _triangles.Add(v - 2);
                    _triangles.Add(v - 1);
                    _triangles.Add(v);
                    _triangles.Add(v);
                    _triangles.Add(v - 1);
                    _triangles.Add(v + 1);
                }
            }

            _mesh.Clear();
            _mesh.SetVertices(_vertices);
            _mesh.SetUVs(0, _uvs);
            _mesh.SetTriangles(_triangles, 0, false);
            _mesh.RecalculateBounds();
        }

        private static readonly RaycastHit[] Hits = new RaycastHit[16];

        /// <summary>
        /// The floor under a point: the nearest thing below that is not a player's board or this
        /// wall itself (either would read as ground and lift the wall).
        /// </summary>
        private Vector3 Floor(Vector3 point)
        {
            int count = Physics.RaycastNonAlloc(point + (Vector3.up * 0.5f), Vector3.down, Hits, 30f, ~0, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue;
            Vector3 floor = point;

            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = Hits[i];
                Rigidbody body = hit.collider.attachedRigidbody;

                if (body != null && (body.GetComponent<Board.BoardController>() != null || body.transform == transform))
                {
                    continue;
                }

                if (hit.distance < best)
                {
                    best = hit.distance;
                    floor = hit.point;
                }
            }

            return floor;
        }

        private void Update()
        {
            if (_renderer == null || _owner == null || _dashRemaining > 0f)
            {
                return;
            }

            // Blinks in its last second and a half, so players know it is about to open up.
            _renderer.enabled = _stayRemaining > 1.5f || Mathf.Repeat(Time.time * 8f, 1f) > 0.35f;
        }
    }
}
