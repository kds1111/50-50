using FiftyFifty.Audio;
using FiftyFifty.Ball;
using FiftyFifty.Board;
using FiftyFifty.Match;
using FiftyFifty.Scoring;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Audio;

namespace FiftyFifty.EditorTools
{
    /// <summary>
    /// Puts the sound components into the open scene: a SplitScreenAudio to tune the mix on, a
    /// GameMusic, a BoardAudio on every board (and a BankAudio on every board with a bank), a
    /// MatchAudio beside the MatchDirector, and the temporary SoundDebugOverlay. Then routes each
    /// sound component to its group in Assets/AudioMix/Game.mixer (Music, Board, Ball, Match, Bank,
    /// Menu, with SFX as the fallback), wherever no group is set yet. Anything already there
    /// is left alone, tuning and clips included, so running it twice is harmless. Undoable.
    ///
    /// Player two needs nothing: the director clones player one's board, BoardAudio and all.
    ///
    /// Menu: 50-50 > Add Audio To Open Scene. Save the scene afterwards.
    /// </summary>
    public static class AudioRigSetup
    {
        [MenuItem("50-50/Add Audio To Open Scene")]
        public static void Add()
        {
            int added = 0;

            if (Object.FindFirstObjectByType<SplitScreenAudio>() == null)
            {
                var go = new GameObject("Split Screen Audio");
                go.AddComponent<SplitScreenAudio>();
                Undo.RegisterCreatedObjectUndo(go, "Add Split Screen Audio");
                added++;
            }

            if (Object.FindFirstObjectByType<GameMusic>() == null)
            {
                var go = new GameObject("Game Music");
                go.AddComponent<GameMusic>();
                Undo.RegisterCreatedObjectUndo(go, "Add Game Music");
                added++;
            }

            foreach (BoardController board in Object.FindObjectsByType<BoardController>(FindObjectsSortMode.None))
            {
                if (!board.TryGetComponent(out BoardAudio _))
                {
                    Undo.AddComponent<BoardAudio>(board.gameObject);
                    added++;
                }

                if (board.TryGetComponent(out PlayerBank _) && !board.TryGetComponent(out BankAudio _))
                {
                    Undo.AddComponent<BankAudio>(board.gameObject);
                    added++;
                }
            }

            foreach (MatchDirector director in Object.FindObjectsByType<MatchDirector>(FindObjectsSortMode.None))
            {
                if (!director.TryGetComponent(out MatchAudio _))
                {
                    Undo.AddComponent<MatchAudio>(director.gameObject);
                    added++;
                }
            }

            if (Object.FindFirstObjectByType<SoundDebugOverlay>() == null)
            {
                var go = new GameObject("Sound Debug Overlay (temp)");
                go.AddComponent<SoundDebugOverlay>();
                Undo.RegisterCreatedObjectUndo(go, "Add Sound Debug Overlay");
                added++;
            }

            added += RouteToMixer();

            if (added > 0)
            {
                EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            }

            Debug.Log($"[50-50] Audio: {added} component(s) added to {EditorSceneManager.GetActiveScene().name}.");
        }

        private const string MixerPath = "Assets/AudioMix/Game.mixer";

        /// <summary>Each sound component's Output to its group, where none is set. Returns how many.</summary>
        private static int RouteToMixer()
        {
            var mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>(MixerPath);

            if (mixer == null)
            {
                Debug.LogWarning($"[50-50] Audio: no mixer at {MixerPath}; sounds left unrouted.");
                return 0;
            }

            int routed = 0;
            routed += Route<SplitScreenAudio>(mixer, "SFX");
            routed += Route<GameMusic>(mixer, "Music");
            routed += Route<BoardAudio>(mixer, "Board");
            routed += Route<BallController>(mixer, "Ball");
            routed += Route<MatchAudio>(mixer, "Match");
            routed += Route<BankAudio>(mixer, "Bank");
            routed += Route<StartMenu>(mixer, "Menu");
            routed += Route<GoalPortal>(mixer, "Match");
            routed += Route<GoalBurst>(mixer, "Match");
            routed += Route<FiftyFifty.Items.PlayerItems>(mixer, "Match");
            return routed;
        }

        private static int Route<T>(AudioMixer mixer, string groupName) where T : Component
        {
            AudioMixerGroup group = System.Array.Find(mixer.FindMatchingGroups(groupName), g => g.name == groupName);

            if (group == null)
            {
                Debug.LogWarning($"[50-50] Audio: no group '{groupName}' in {mixer.name}.");
                return 0;
            }

            int routed = 0;

            foreach (T component in Object.FindObjectsByType<T>(FindObjectsSortMode.None))
            {
                var so = new SerializedObject(component);
                SerializedProperty output = so.FindProperty("Output");

                if (output != null && output.objectReferenceValue == null)
                {
                    output.objectReferenceValue = group;
                    so.ApplyModifiedProperties();
                    routed++;
                }
            }

            return routed;
        }
    }
}
