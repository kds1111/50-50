using FiftyFifty.Ball;
using FiftyFifty.Board;
using FiftyFifty.Match;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace FiftyFifty.EditorTools
{
    /// <summary>
    /// A goalkeeping practice scene for the dive. A copy of KenneyTest.unity (the playable map,
    /// with everything tuned there), plus:
    ///
    /// - a ShotMachine that throws the ball in an arc at side A's goal every few seconds;
    /// - Free Skate with kickoffs off, so a goal does not reset everyone mid-practice;
    /// - the dive switched on, on every player board, refilling in 3 s instead of a match's 60.
    ///
    /// Player one starts in front of the goal, facing out. KenneyTest.unity is never changed.
    /// Rebuild after changing KenneyTest and the changes come along.
    ///
    /// Menu: 50-50 > Build Dive Test Scene. Writes Assets/Scenes/DiveTest.unity.
    ///
    /// Also builds the strip test: the same copy and settings, but instead of the shot machine
    /// a dummy in the middle holds the ball for you to punch or dive it loose
    /// (50-50 > Build Strip Test Scene, Assets/Scenes/StripTest.unity).
    /// </summary>
    public static class DiveTestSceneBuilder
    {
        private const string SourceScene = "Assets/Scenes/KenneyTest.unity";
        private const string ScenePath = "Assets/Scenes/DiveTest.unity";
        private const string StripScenePath = "Assets/Scenes/StripTest.unity";

        // Seconds to refill a dive in the practice scene only. Change it on the board afterwards.
        private const float PracticeChargeSeconds = 3f;

        [MenuItem("50-50/Build Dive Test Scene")]
        public static void Build()
        {
            if (!CopyAndPrepare(ScenePath, "Dive", out var scene, out int dives))
            {
                return;
            }

            new GameObject("Shot Machine").AddComponent<ShotMachine>();

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log($"[50-50] Dive test scene written to {ScenePath}. Dive on for {dives} board(s). " +
                      "Shots every few seconds; G or D-pad right shoots now.");
        }

        [MenuItem("50-50/Build Strip Test Scene")]
        public static void BuildStrip()
        {
            if (!CopyAndPrepare(StripScenePath, "Strip", out var scene, out _))
            {
                return;
            }

            CreateDummy();

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log($"[50-50] Strip test scene written to {StripScenePath}. The dummy in the middle " +
                      "holds the ball; punch or dive it loose. G or D-pad right gives it back.");
        }

        /// <summary>
        /// A capsule that holds the ball and never lets go on its own, like BallTest's dummy
        /// defender: AutoGrab, no hold limit, catches anything. StripDrill puts it in the middle
        /// at Play and hands the ball back after each strip.
        /// </summary>
        private static void CreateDummy()
        {
            GameObject body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            body.name = "Strip Dummy";
            body.transform.localScale = new Vector3(0.6f, 1f, 0.6f);
            GreyboxParts.Paint(body, new Color(0.35f, 0.5f, 0.75f));

            var handler = body.AddComponent<BallHandler>();
            handler.Board = null;
            handler.AutoGrab = true;
            handler.HoldLimitEnabled = false;
            handler.PunchEnabled = false;
            handler.CarryRadius = 2.2f;
            handler.MaxClosingSpeed = 60f;
            handler.GrabCooldown = 1f;

            // Like a rider's carry point: chest height, out in front, a little to the right.
            // The capsule's middle is already a metre up.
            handler.CarryOffset = new Vector3(0.25f, 0.05f, 0.45f);

            body.AddComponent<StripDrill>();
        }

        private static bool CopyAndPrepare(string path, string label, out UnityEngine.SceneManagement.Scene scene, out int dives)
        {
            scene = default;
            dives = 0;

            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                return false;
            }

            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(path) != null &&
                !EditorUtility.DisplayDialog(
                    $"Rebuild {label} Test Scene",
                    $"{path} already exists. Rebuilding throws it away and makes a fresh copy " +
                    $"of {SourceScene}. Anything tuned in that scene itself is lost.",
                    "Rebuild", "Cancel"))
            {
                return false;
            }

            AssetDatabase.DeleteAsset(path);

            if (!AssetDatabase.CopyAsset(SourceScene, path))
            {
                Debug.LogError($"[50-50] Could not copy {SourceScene} to {path}.");
                return false;
            }

            scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);

            foreach (MatchDirector director in Object.FindObjectsByType<MatchDirector>(FindObjectsSortMode.None))
            {
                director.Mode = MatchMode.FreeSkate;
                director.KickoffEnabled = false;
                director.TimerEnabled = false;
                EditorUtility.SetDirty(director);
            }

            foreach (BoardController board in Object.FindObjectsByType<BoardController>(FindObjectsSortMode.None))
            {
                if (!board.TryGetComponent(out BallHandler _))
                {
                    continue;
                }

                if (!board.TryGetComponent(out BoardDive dive))
                {
                    dive = board.gameObject.AddComponent<BoardDive>();
                }

                dive.DiveEnabled = true;

                // A dive a minute is the match rule; practice needs one every shot.
                dive.ChargeSeconds = PracticeChargeSeconds;
                EditorUtility.SetDirty(dive);
                dives++;
            }

            return true;
        }
    }
}
