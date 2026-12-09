using FiftyFifty.Ball;
using FiftyFifty.Board;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace FiftyFifty.EditorTools
{
    /// <summary>
    /// Puts a BoardDive on every player board in the open scene (every board with a
    /// BallHandler). Leaves existing ones alone. The dive starts switched OFF: tick Dive Enabled
    /// on the board to try it. Menu: 50-50 > Add Dive To Open Scene. Undoable; save afterwards.
    /// </summary>
    public static class DiveWiring
    {
        [MenuItem("50-50/Add Dive To Open Scene")]
        public static void WireOpenScene()
        {
            int added = 0;

            foreach (BoardController board in Object.FindObjectsByType<BoardController>(FindObjectsSortMode.None))
            {
                if (!board.TryGetComponent(out BallHandler _) || board.TryGetComponent(out BoardDive _))
                {
                    continue;
                }

                Undo.AddComponent<BoardDive>(board.gameObject);
                added++;
            }

            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            Debug.Log($"[50-50] Dive: added to {added} board(s). It is off until you tick Dive Enabled. Save the scene.");
        }

        /// <summary>
        /// Puts a BoardAssist (training wheels) on every player board. Players toggle it with
        /// D-pad up / T; it starts on. Remove the component to take it out entirely.
        /// Menu: 50-50 > Add Assist To Open Scene.
        /// </summary>
        [MenuItem("50-50/Add Assist To Open Scene")]
        public static void WireAssist()
        {
            int added = 0;

            foreach (BoardController board in Object.FindObjectsByType<BoardController>(FindObjectsSortMode.None))
            {
                if (!board.TryGetComponent(out BallHandler _) || board.TryGetComponent(out BoardAssist _))
                {
                    continue;
                }

                Undo.AddComponent<BoardAssist>(board.gameObject);
                added++;
            }

            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            Debug.Log($"[50-50] Assist: added to {added} board(s). Save the scene.");
        }
    }
}
