using FiftyFifty.Match;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace FiftyFifty.EditorTools
{
    /// <summary>
    /// Puts an ArenaBoundary around the map in the open scene: measured from every solid piece of
    /// terrain, so its invisible walls sit just outside the outermost wall, with a high ceiling.
    /// Run it again after the map grows and it re-measures the one that is there.
    ///
    /// It is map, not gameplay, so Save Kenney Map As Prefab takes it into the map prefab.
    ///
    /// Menu: 50-50 > Add Invisible Boundary To Open Scene. Undoable; save the scene afterwards.
    /// </summary>
    public static class BoundaryWiring
    {
        /// <summary>Ceiling height above the floor, metres. Room for a ball in low gravity.</summary>
        private const float CeilingHeight = 60f;

        [MenuItem("50-50/Add Invisible Boundary To Open Scene")]
        public static void WireOpenScene()
        {
            var scene = EditorSceneManager.GetActiveScene();
            ArenaBoundary boundary = Object.FindFirstObjectByType<ArenaBoundary>();
            Bounds? map = null;

            foreach (GameObject root in scene.GetRootGameObjects())
            {
                if (KenneyTestSceneBuilder.IsGameplay(root))
                {
                    continue;
                }

                foreach (Collider collider in root.GetComponentsInChildren<Collider>())
                {
                    if (collider.isTrigger || collider.GetComponentInParent<ArenaBoundary>() != null)
                    {
                        continue;
                    }

                    Bounds b = collider.bounds;

                    if (map is Bounds m)
                    {
                        m.Encapsulate(b);
                        map = m;
                    }
                    else
                    {
                        map = b;
                    }
                }
            }

            if (map is not Bounds bounds)
            {
                Debug.LogWarning("[50-50] Boundary: no terrain colliders found to measure the map from.");
                return;
            }

            if (boundary == null)
            {
                var go = new GameObject("Invisible Boundary");
                Undo.RegisterCreatedObjectUndo(go, "Add invisible boundary");
                boundary = go.AddComponent<ArenaBoundary>();
            }
            else
            {
                Undo.RecordObject(boundary, "Resize invisible boundary");
                Undo.RecordObject(boundary.transform, "Resize invisible boundary");
            }

            // Bottom face at the bottom of the floor, so the closed floor sits under it, never in it.
            boundary.transform.SetPositionAndRotation(new Vector3(bounds.center.x, bounds.min.y, bounds.center.z), Quaternion.identity);
            boundary.Size = new Vector3(bounds.size.x, Mathf.Max(CeilingHeight, bounds.size.y), bounds.size.z);

            EditorUtility.SetDirty(boundary);
            EditorSceneManager.MarkSceneDirty(scene);
            Debug.Log($"[50-50] Boundary: {boundary.Size.x:0} x {boundary.Size.z:0} m, ceiling {boundary.Size.y:0} m. Save the scene to keep it.");
        }
    }
}
