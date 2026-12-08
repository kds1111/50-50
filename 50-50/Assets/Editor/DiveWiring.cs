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
    }
}
