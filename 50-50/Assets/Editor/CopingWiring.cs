using System.Collections.Generic;
using System.Linq;
using FiftyFifty.Board.Grinds;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace FiftyFifty.EditorTools
{
    /// <summary>
    /// Makes the lip of every Kenney quarter pipe and bowl side in the open scene grindable: an
    /// invisible grind bar along the coping, tucked just inside the lip so riding up the face
    /// never catches on it, plus a RampCoping that remembers the face's angle so leaving the
    /// grind tips the board back in.
    ///
    /// Works on the scene as it is: never deletes, moves or rebuilds anything, and skips any
    /// piece that already has a coping, so it is safe on a hand-built map and safe to run twice.
    /// Bowl corners are skipped: their lip is curved, and grind lines are straight.
    ///
    /// Pieces are recognised by the Kenney model they use (half-pipe, half-pipe-low, bowl-side,
    /// bowl-side-low) or by being named Quarter Pipe or Bowl Side. The lip and the face are
    /// measured from the mesh, so a piece turned any way round works.
    ///
    /// Menu: 50-50 > Make Quarter Pipe Copings Grindable. Undoable; save the scene afterwards.
    /// </summary>
    public static class CopingWiring
    {
        private const string CopingName = "Coping";

        /// <summary>Thickness of the invisible bar, metres. Thin, so it sits inside the lip.</summary>
        private const float Bar = 0.12f;

        private static readonly string[] Matches = { "half-pipe", "bowl-side", "quarter pipe" };

        [MenuItem("50-50/Make Quarter Pipe Copings Grindable")]
        public static void WireOpenScene()
        {
            int added = 0;
            int skipped = 0;

            foreach (MeshFilter filter in Object.FindObjectsByType<MeshFilter>(FindObjectsSortMode.None))
            {
                if (!IsQuarterPipe(filter))
                {
                    continue;
                }

                if (filter.transform.Find(CopingName) != null)
                {
                    skipped++;
                    continue;
                }

                if (AddCoping(filter))
                {
                    added++;
                }
            }

            if (added > 0)
            {
                EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            }

            Debug.Log($"[50-50] Copings: {added} added, {skipped} already there. Save the scene to keep them.");
        }

        private static bool IsQuarterPipe(MeshFilter filter)
        {
            if (filter.sharedMesh == null)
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
            return !lower.Contains("corner") && Matches.Any(lower.Contains);
        }

        private static bool AddCoping(MeshFilter filter)
        {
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

            // Toward the wall: from the middle of the low points to the middle of the high ones.
            Vector3 high = Centroid(points.Where(p => p.y >= maxY - (height * 0.12f)));
            Vector3 low = Centroid(points.Where(p => p.y <= minY + (height * 0.12f)));
            Vector3 toWall = Vector3.ProjectOnPlane(high - low, Vector3.up);

            if (toWall.sqrMagnitude < 0.0001f)
            {
                Debug.LogWarning($"[50-50] Copings: could not tell which way {filter.name} faces; skipped.", filter);
                return false;
            }

            toWall.Normalize();
            Vector3 across = Vector3.Cross(Vector3.up, toWall).normalized;

            // The lip: the top point furthest out toward the bowl.
            float lipDepth = points.Where(p => p.y >= maxY - (height * 0.03f)).Min(p => Vector3.Dot(p, toWall));
            float acrossMin = points.Min(p => Vector3.Dot(p, across));
            float acrossMax = points.Max(p => Vector3.Dot(p, across));

            // The face just below the lip: the highest point of the curve under it.
            Vector3[] face = points
                .Where(p => p.y < maxY - (height * 0.05f) && p.y > maxY - (height * 0.4f))
                .OrderByDescending(p => p.y)
                .ToArray();

            Vector3 faceUp = -toWall;

            if (face.Length > 0)
            {
                float rise = maxY - face[0].y;
                float run = Mathf.Max(0f, lipDepth - Vector3.Dot(face[0], toWall));
                faceUp = ((-toWall * rise) + (Vector3.up * run)).normalized;
            }

            // Tucked just inside the lip, its top level with the deck, so nothing sticks out of
            // the face for a board riding up it to catch on.
            Vector3 centre =
                (toWall * (lipDepth + (Bar * 0.5f))) +
                (across * ((acrossMin + acrossMax) * 0.5f)) +
                (Vector3.up * (maxY - (Bar * 0.5f)));

            var coping = new GameObject(CopingName);
            coping.transform.SetPositionAndRotation(centre, Quaternion.LookRotation(across, Vector3.up));
            coping.AddComponent<BoxCollider>().size = new Vector3(Bar, Bar, acrossMax - acrossMin);
            coping.AddComponent<GrindRail>();

            var marker = coping.AddComponent<RampCoping>();
            marker.LocalFaceUp = coping.transform.InverseTransformDirection(faceUp);

            // World size kept: the parent's scale is undone on the child.
            coping.transform.SetParent(filter.transform, worldPositionStays: true);
            marker.LocalFaceUp = coping.transform.InverseTransformDirection(faceUp);

            Undo.RegisterCreatedObjectUndo(coping, "Make coping grindable");
            return true;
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
