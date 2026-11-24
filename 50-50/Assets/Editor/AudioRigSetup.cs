using FiftyFifty.Audio;
using FiftyFifty.Board;
using FiftyFifty.Match;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace FiftyFifty.EditorTools
{
    /// <summary>
    /// Puts the sound components into the open scene: a SplitScreenAudio to tune the mix on, a
    /// BoardAudio on every board, a MatchAudio beside the MatchDirector. Anything already there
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

            foreach (BoardController board in Object.FindObjectsByType<BoardController>(FindObjectsSortMode.None))
            {
                if (!board.TryGetComponent(out BoardAudio _))
                {
                    Undo.AddComponent<BoardAudio>(board.gameObject);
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

            if (added > 0)
            {
                EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            }

            Debug.Log($"[50-50] Audio: {added} component(s) added to {EditorSceneManager.GetActiveScene().name}.");
        }
    }
}
