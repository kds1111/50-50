using FiftyFifty.Ball;
using FiftyFifty.Board;
using FiftyFifty.Items;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Audio;

namespace FiftyFifty.EditorTools
{
    /// <summary>
    /// Puts the power-ups into the open scene: PlayerItems on every board, and four item boxes in
    /// two mirrored pairs (rotationally symmetric through the centre spot, like the map), sat on
    /// the floor. Fills only empty material, sound and mixer slots, so nothing set by hand is
    /// replaced. Boxes already in the scene are left where they are; delete them to re-place.
    ///
    /// The boxes are map, not gameplay, so Save Kenney Map As Prefab takes them into the map.
    /// Menu: 50-50 > Add Power-Ups To Open Scene. Undoable; save the scene afterwards.
    /// </summary>
    public static class PowerUpWiring
    {
        private const string SwirlPath = "Assets/VFX/Portal Swirl.mat";
        private const string ConfettiPath = "Assets/VFX/Confetti.mat";
        private const string TempFolder = "Assets/Audio_assets/Temp/";
        private const string MixerPath = "Assets/AudioMix/Game.mixer";

        // Box spots as fractions of the half-width (across) and half-length (toward a goal).
        // Each is mirrored through the centre, so four boxes from two spots.
        private static readonly Vector2[] Spots = { new(0.5f, 0.2f), new(-0.55f, 0.55f) };

        [MenuItem("50-50/Add Power-Ups To Open Scene")]
        public static void WireOpenScene()
        {
            // The portal menu makes the two materials if they are missing; run it first.
            if (AssetDatabase.LoadAssetAtPath<Material>(SwirlPath) == null)
            {
                PortalWiring.WireOpenScene();
            }

            var swirl = AssetDatabase.LoadAssetAtPath<Material>(SwirlPath);
            var sparks = AssetDatabase.LoadAssetAtPath<Material>(ConfettiPath);
            var mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>(MixerPath);
            AudioMixerGroup match = mixer == null ? null : System.Array.Find(mixer.FindMatchingGroups("Match"), g => g.name == "Match");

            int players = 0;

            foreach (BoardController board in Object.FindObjectsByType<BoardController>(FindObjectsSortMode.None))
            {
                PlayerItems items = board.GetComponent<PlayerItems>();
                items = items != null ? items : Undo.AddComponent<PlayerItems>(board.gameObject);
                Undo.RecordObject(items, "Add power-ups");

                if (items.EffectMaterial == null) items.EffectMaterial = swirl;
                if (items.SparkMaterial == null) items.SparkMaterial = sparks;
                if (items.Output == null) items.Output = match;

                items.PickupClips = Fill(items.PickupClips, "TEMP Item Pickup");
                items.FreezeFireClips = Fill(items.FreezeFireClips, "TEMP Freeze Shot");
                items.FreezeHitClips = Fill(items.FreezeHitClips, "TEMP Freeze Hit");
                items.MineDropClips = Fill(items.MineDropClips, "TEMP Mine Drop");
                items.MineBlastClips = Fill(items.MineBlastClips, "TEMP Mine Blast");
                items.HelmetClips = Fill(items.HelmetClips, "TEMP Helmet On");
                items.HomingLaunchClips = Fill(items.HomingLaunchClips, "TEMP Homing Launch");
                items.BlockedClips = Fill(items.BlockedClips, "TEMP Item Blocked");

                EditorUtility.SetDirty(items);
                players++;
            }

            int boxes = Object.FindObjectsByType<ItemBox>(FindObjectsSortMode.None).Length;

            if (boxes == 0)
            {
                boxes = PlaceBoxes(swirl);
            }
            else
            {
                foreach (ItemBox box in Object.FindObjectsByType<ItemBox>(FindObjectsSortMode.None))
                {
                    if (box.BoxMaterial == null)
                    {
                        Undo.RecordObject(box, "Add power-ups");
                        box.BoxMaterial = swirl;
                        EditorUtility.SetDirty(box);
                    }
                }
            }

            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            Debug.Log($"[50-50] Power-ups: {players} player(s) can hold items, {boxes} item box(es) on the map. Save the scene to keep it.");
        }

        private static AudioClip[] Fill(AudioClip[] clips, string tempName)
        {
            if (clips != null && clips.Length > 0)
            {
                return clips;
            }

            var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(TempFolder + tempName + ".wav");
            return clip != null ? new[] { clip } : clips;
        }

        private static int PlaceBoxes(Material swirl)
        {
            GoalTargetVolume[] goals = Object.FindObjectsByType<GoalTargetVolume>(FindObjectsSortMode.InstanceID);

            if (goals.Length != 2)
            {
                Debug.LogWarning("[50-50] Power-ups: need the two goals to find the pitch; no boxes placed. Add ItemBox objects by hand.");
                return 0;
            }

            Vector3 a = goals[0].transform.position;
            Vector3 b = goals[1].transform.position;
            Vector3 centre = (a + b) * 0.5f;
            Vector3 along = Vector3.ProjectOnPlane(b - a, Vector3.up);
            float halfLength = along.magnitude * 0.5f;
            along.Normalize();
            Vector3 across = Vector3.Cross(Vector3.up, along);

            var boundary = Object.FindFirstObjectByType<Match.ArenaBoundary>();
            float halfWidth = boundary != null
                ? Mathf.Min(boundary.Size.x, boundary.Size.z) * 0.5f
                : halfLength * 0.45f;

            var root = new GameObject("Item Boxes");
            Undo.RegisterCreatedObjectUndo(root, "Add power-ups");
            int placed = 0;

            foreach (Vector2 spot in Spots)
            {
                foreach (float mirror in new[] { 1f, -1f })
                {
                    Vector3 flat = centre + (across * (spot.x * halfWidth * mirror)) + (along * (spot.y * halfLength * mirror));
                    Vector3 position = flat + (Vector3.up * 1.2f);

                    if (Physics.Raycast(flat + (Vector3.up * 60f), Vector3.down, out RaycastHit hit, 120f, ~0, QueryTriggerInteraction.Ignore))
                    {
                        position = hit.point + (Vector3.up * 1.2f);
                    }

                    var go = new GameObject($"Item Box {placed + 1}");
                    go.transform.SetParent(root.transform, false);
                    go.transform.position = position;
                    go.AddComponent<SphereCollider>().isTrigger = true;
                    go.AddComponent<ItemBox>().BoxMaterial = swirl;
                    placed++;
                }
            }

            return placed;
        }
    }
}
