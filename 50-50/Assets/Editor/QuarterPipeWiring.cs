using System.Collections.Generic;
using System.Linq;
using FiftyFifty.Board;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace FiftyFifty.EditorTools
{
    /// <summary>
    /// Quarter pipe helpers for the open scene. Every Kenney quarter pipe, bowl side and bowl
    /// corner (recognised by name or model) gets:
    ///   - a QuarterPipe marker, which is what makes boards always come back down off it;
    ///   - a "Ball Ramp": an invisible slope on its top deck that only the ball touches, rising
    ///     away from the arena so a ball that lands up there rolls back in.
    /// A second menu adds "Lip Wall"s: invisible walls straight up from each lip that only
    /// boards touch. Try it; it also stops anyone on a deck from dropping in from it.
    ///
    /// The deck, lip and facing are measured from each piece's mesh, so any rotation works.
    /// Bowl corners have a curved lip, so theirs are built as CornerSegments short straight
    /// sections following the curve, each tangent to it, grouped under one "Ball Ramp" or
    /// "Lip Wall" object. To rebuild after a change, run Remove All, then Add again.
    /// Runs on the scene as it is and skips what is already there; the Remove menu takes all of
    /// it out again (markers included). Undoable; save the scene, and use Save Kenney Map As
    /// Prefab if the map prefab should keep them.
    /// </summary>
    public static class QuarterPipeWiring
    {
        private const string BallRampName = "Ball Ramp";
        private const string LipWallName = "Lip Wall";
        private const int IgnoreRaycastLayer = 2;

        // Slope of the ball ramp, degrees. Steep enough that a resting ball rolls; see #28.
        private const float BallRampAngle = 20f;
        private const float BallRampThickness = 0.4f;

        // Height and thickness of a lip wall, metres.
        private const float LipWallHeight = 6f;
        private const float LipWallThickness = 0.2f;

        // Straight sections per curved bowl corner. More follows the curve more closely.
        private const int CornerSegments = 8;

        private static readonly string[] Matches = { "half-pipe", "bowl-side", "bowl-corner", "quarter pipe", "bowl side", "bowl corner" };

        [MenuItem("50-50/Quarter Pipes/Add Quarter Pipe Helpers To Open Scene")]
        public static void AddHelpers()
        {
            int pieces = 0;
            int ramps = 0;

            foreach (MeshFilter filter in Pieces())
            {
                pieces++;

                if (!filter.TryGetComponent(out QuarterPipe _))
                {
                    Undo.AddComponent<QuarterPipe>(filter.gameObject);
                }

                if (filter.transform.Find(BallRampName) == null)
                {
                    foreach ((Transform parent, Shape shape) in Sections(filter, BallRampName))
                    {
                        BuildBallRamp(parent, shape);
                    }

                    ramps++;
                }
            }

            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            Debug.Log($"[50-50] Quarter pipes: {pieces} piece(s) marked, {ramps} ball ramp(s) added. Save the scene.");
        }

        [MenuItem("50-50/Quarter Pipes/Add Lip Walls (Boards Only) To Open Scene")]
        public static void AddLipWalls()
        {
            int walls = 0;

            foreach (MeshFilter filter in Pieces())
            {
                if (filter.transform.Find(LipWallName) == null)
                {
                    foreach ((Transform parent, Shape shape) in Sections(filter, LipWallName))
                    {
                        BuildLipWall(parent, shape);
                    }

                    walls++;
                }
            }

            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            Debug.Log($"[50-50] Quarter pipes: {walls} lip wall(s) added. Save the scene.");
        }

        [MenuItem("50-50/Quarter Pipes/Remove Lip Walls From Open Scene")]
        public static void RemoveLipWalls() => Remove(removeRamps: false, removeMarkers: false);

        [MenuItem("50-50/Quarter Pipes/Remove All Quarter Pipe Helpers From Open Scene")]
        public static void RemoveAll() => Remove(removeRamps: true, removeMarkers: true);

        private static void Remove(bool removeRamps, bool removeMarkers)
        {
            int removed = 0;

            foreach (MeshFilter filter in Pieces())
            {
                foreach (string name in removeRamps ? new[] { LipWallName, BallRampName } : new[] { LipWallName })
                {
                    Transform child = filter.transform.Find(name);
                    if (child != null)
                    {
                        Undo.DestroyObjectImmediate(child.gameObject);
                        removed++;
                    }
                }

                if (removeMarkers && filter.TryGetComponent(out QuarterPipe marker))
                {
                    Undo.DestroyObjectImmediate(marker);
                    removed++;
                }
            }

            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            Debug.Log($"[50-50] Quarter pipes: removed {removed} helper(s). Save the scene.");
        }

        private static IEnumerable<MeshFilter> Pieces()
        {
            return Object.FindObjectsByType<MeshFilter>(FindObjectsSortMode.None).Where(IsPiece);
        }

        private static bool IsPiece(MeshFilter filter)
        {
            if (filter.sharedMesh == null || filter.name == BallRampName || filter.name == LipWallName)
            {
                return false;
            }

            if (Has(filter.sharedMesh.name))
            {
                return true;
            }

            for (Transform t = filter.transform; t != null; t = t.parent)
            {
                if (Has(t.name))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool Has(string name)
        {
            string lower = name.ToLowerInvariant();
            return Matches.Any(lower.Contains);
        }

        /// <summary>A piece measured in world space.</summary>
        private struct Shape
        {
            public Vector3 ToWall;   // flat, from the arena toward the back of the piece
            public Vector3 Across;   // flat, along the lip
            public float LipDepth;   // along ToWall, where the deck starts
            public float BackDepth;  // along ToWall, where the deck ends
            public float AcrossMin;
            public float AcrossMax;
            public float DeckY;
        }

        /// <summary>
        /// Where to build: one straight section on the piece itself, or, for a curved bowl
        /// corner, several sections under a group object named after what is being built.
        /// </summary>
        private static List<(Transform, Shape)> Sections(MeshFilter filter, string groupName)
        {
            var result = new List<(Transform, Shape)>();

            if (!IsCorner(filter))
            {
                if (Measure(filter, out Shape shape))
                {
                    result.Add((filter.transform, shape));
                }

                return result;
            }

            List<Shape> arc = MeasureCorner(filter);

            if (arc.Count == 0)
            {
                return result;
            }

            var group = new GameObject(groupName);
            group.transform.SetParent(filter.transform, false);
            Undo.RegisterCreatedObjectUndo(group, $"Add {groupName}");

            foreach (Shape shape in arc)
            {
                result.Add((group.transform, shape));
            }

            return result;
        }

        private static bool IsCorner(MeshFilter filter)
        {
            if (filter.sharedMesh.name.ToLowerInvariant().Contains("corner"))
            {
                return true;
            }

            for (Transform t = filter.transform; t != null; t = t.parent)
            {
                if (t.name.ToLowerInvariant().Contains("corner"))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// A curved bowl corner, cut into straight sections along its lip. The curve's centre is
        /// the corner of the piece the face curves around (the one the low points sit nearest,
        /// checked by the lip being further from it than the floor is). Each section is tangent
        /// to the lip at its middle, so its ends sit just behind the lip and never over the face.
        /// </summary>
        private static List<Shape> MeasureCorner(MeshFilter filter)
        {
            var shapes = new List<Shape>();
            List<Vector3> points = filter.sharedMesh.vertices.Select(filter.transform.TransformPoint).ToList();

            if (points.Count == 0)
            {
                return shapes;
            }

            float minY = points.Min(p => p.y);
            float maxY = points.Max(p => p.y);
            float height = maxY - minY;

            if (height < 0.01f)
            {
                return shapes;
            }

            List<Vector3> top = points.Where(p => p.y >= maxY - (height * 0.03f)).ToList();
            List<Vector3> low = points.Where(p => p.y <= minY + (height * 0.12f)).ToList();

            Bounds b = filter.sharedMesh.bounds;
            Vector3[] corners =
            {
                filter.transform.TransformPoint(new Vector3(b.min.x, b.min.y, b.min.z)),
                filter.transform.TransformPoint(new Vector3(b.min.x, b.min.y, b.max.z)),
                filter.transform.TransformPoint(new Vector3(b.max.x, b.min.y, b.min.z)),
                filter.transform.TransformPoint(new Vector3(b.max.x, b.min.y, b.max.z)),
            };

            Vector3 lowCentre = Centroid(low);
            Vector3 centre = corners.OrderBy(c => Flat(c - lowCentre).sqrMagnitude).First();

            // A concave corner's lip is further from the centre than its floor edge; if not,
            // the curve goes round the opposite corner.
            if (top.Average(p => Flat(p - centre).magnitude) < low.Average(p => Flat(p - centre).magnitude))
            {
                centre = corners.OrderByDescending(c => Flat(c - lowCentre).sqrMagnitude).First();
            }

            Vector3 middle = Flat(filter.transform.TransformPoint(b.center) - centre).normalized;

            if (middle.sqrMagnitude < 0.0001f)
            {
                return shapes;
            }

            float Angle(Vector3 p) => Vector3.SignedAngle(middle, Flat(p - centre), Vector3.up);
            float Radius(Vector3 p) => Flat(p - centre).magnitude;

            float from = top.Min(Angle);
            float to = top.Max(Angle);
            float step = (to - from) / CornerSegments;

            if (step <= 0.01f)
            {
                return shapes;
            }

            for (int i = 0; i < CornerSegments; i++)
            {
                float a0 = from + (i * step);
                float a1 = a0 + step;
                List<Vector3> rim = top.Where(p => Angle(p) >= a0 - 0.01f && Angle(p) <= a1 + 0.01f).ToList();
                List<Vector3> all = points.Where(p => Angle(p) >= a0 - 0.01f && Angle(p) <= a1 + 0.01f).ToList();

                if (rim.Count == 0)
                {
                    continue;
                }

                float lipRadius = rim.Min(Radius);
                float backRadius = Mathf.Max(lipRadius + 0.1f, all.Max(Radius));
                Vector3 toWall = Quaternion.AngleAxis((a0 + a1) * 0.5f, Vector3.up) * middle;
                Vector3 across = Vector3.Cross(Vector3.up, toWall).normalized;
                Vector3 lipPoint = centre + (toWall * lipRadius);

                // Tangent at the middle, long enough to meet its neighbours with a little overlap.
                float half = lipRadius * Mathf.Tan(step * 0.5f * Mathf.Deg2Rad) * 1.1f;
                float acrossAt = Vector3.Dot(lipPoint, across);

                shapes.Add(new Shape
                {
                    ToWall = toWall,
                    Across = across,
                    LipDepth = Vector3.Dot(lipPoint, toWall),
                    BackDepth = Vector3.Dot(centre + (toWall * backRadius), toWall),
                    AcrossMin = acrossAt - half,
                    AcrossMax = acrossAt + half,
                    DeckY = maxY,
                });
            }

            return shapes;
        }

        private static Vector3 Flat(Vector3 v) => new(v.x, 0f, v.z);

        private static bool Measure(MeshFilter filter, out Shape shape)
        {
            shape = default;
            List<Vector3> points = filter.sharedMesh.vertices.Select(filter.transform.TransformPoint).ToList();

            if (points.Count == 0)
            {
                return false;
            }

            float minY = points.Min(p => p.y);
            float maxY = points.Max(p => p.y);
            float height = maxY - minY;

            if (height < 0.01f)
            {
                return false;
            }

            Vector3 high = Centroid(points.Where(p => p.y >= maxY - (height * 0.12f)));
            Vector3 low = Centroid(points.Where(p => p.y <= minY + (height * 0.12f)));
            Vector3 toWall = Vector3.ProjectOnPlane(high - low, Vector3.up);

            if (toWall.sqrMagnitude < 0.0001f)
            {
                Debug.LogWarning($"[50-50] Quarter pipes: could not tell which way {filter.name} faces; skipped.", filter);
                return false;
            }

            toWall.Normalize();
            Vector3 across = Vector3.Cross(Vector3.up, toWall).normalized;
            List<Vector3> top = points.Where(p => p.y >= maxY - (height * 0.03f)).ToList();

            shape = new Shape
            {
                ToWall = toWall,
                Across = across,
                LipDepth = top.Min(p => Vector3.Dot(p, toWall)),
                BackDepth = points.Max(p => Vector3.Dot(p, toWall)),
                AcrossMin = points.Min(p => Vector3.Dot(p, across)),
                AcrossMax = points.Max(p => Vector3.Dot(p, across)),
                DeckY = maxY,
            };

            return true;
        }

        /// <summary>
        /// A slab whose top face starts level with the deck at the lip and rises toward the
        /// back, so a ball on the deck rolls back over the lip into the pipe.
        /// </summary>
        private static void BuildBallRamp(Transform piece, Shape s)
        {
            float depth = Mathf.Max(0.1f, s.BackDepth - s.LipDepth);
            float rad = BallRampAngle * Mathf.Deg2Rad;
            Vector3 forward = ((s.ToWall * Mathf.Cos(rad)) + (Vector3.up * Mathf.Sin(rad))).normalized;
            Vector3 up = Vector3.Cross(forward, s.Across).normalized;
            if (up.y < 0f) up = -up;

            float length = depth / Mathf.Cos(rad);
            Vector3 lip = (s.ToWall * s.LipDepth) + (s.Across * ((s.AcrossMin + s.AcrossMax) * 0.5f)) + (Vector3.up * s.DeckY);
            Vector3 centre = lip + (forward * (length * 0.5f)) - (up * (BallRampThickness * 0.5f));

            Build(piece, BallRampName, centre, Quaternion.LookRotation(forward, up),
                new Vector3(s.AcrossMax - s.AcrossMin, BallRampThickness, length), InvisibleBlocker.Blocks.BallOnly);
        }

        /// <summary>A thin wall straight up from the lip, just behind it, that only boards hit.</summary>
        private static void BuildLipWall(Transform piece, Shape s)
        {
            Vector3 centre =
                (s.ToWall * (s.LipDepth + (LipWallThickness * 0.5f))) +
                (s.Across * ((s.AcrossMin + s.AcrossMax) * 0.5f)) +
                (Vector3.up * (s.DeckY + (LipWallHeight * 0.5f)));

            Build(piece, LipWallName, centre, Quaternion.LookRotation(s.ToWall, Vector3.up),
                new Vector3(s.AcrossMax - s.AcrossMin, LipWallHeight, LipWallThickness), InvisibleBlocker.Blocks.BoardsOnly);
        }

        private static void Build(Transform piece, string name, Vector3 centre, Quaternion rotation, Vector3 size, InvisibleBlocker.Blocks only)
        {
            // Inside a corner's group the sections are numbered; the group carries the name.
            if (piece.name == name)
            {
                name = $"Section {piece.childCount + 1}";
            }

            var go = new GameObject(name) { layer = IgnoreRaycastLayer };
            go.transform.SetPositionAndRotation(centre, rotation);
            go.AddComponent<BoxCollider>().size = size;
            go.AddComponent<InvisibleBlocker>().Only = only;

            // World size kept: the piece's scale is undone on the child.
            go.transform.SetParent(piece, worldPositionStays: true);
            Undo.RegisterCreatedObjectUndo(go, $"Add {name}");
        }

        private static Vector3 Centroid(IEnumerable<Vector3> points)
        {
            Vector3 sum = Vector3.zero;
            int count = 0;

            foreach (Vector3 p in points)
            {
                sum += p;
                count++;
            }

            return count > 0 ? sum / count : Vector3.zero;
        }
    }
}
