using FiftyFifty.Ball;
using FiftyFifty.Board;
using FiftyFifty.Board.Tricks;
using UnityEngine;
using UnityEngine.InputSystem;

namespace FiftyFifty.Match
{
    /// <summary>
    /// Press F1 in any game scene to show or hide a debug readout in each player's half:
    /// speed, ground, the last punch/dive/assist events, and Assist's live checks. Starts
    /// hidden. Needs no setup: it adds itself to every scene when the scene loads.
    /// </summary>
    public class GameDebugOverlay : MonoBehaviour
    {
        public Key ToggleKey = Key.F1;

        public static bool Shown;

        private GUIStyle _style;
        private MatchDirector _director;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AddToScene()
        {
            if (FindFirstObjectByType<GameDebugOverlay>() == null)
            {
                var go = new GameObject("Game Debug Overlay (F1)");
                go.AddComponent<GameDebugOverlay>();
                DontDestroyOnLoad(go);
            }
        }

        private void Update()
        {
            Keyboard keys = Keyboard.current;

            if (keys != null && keys[ToggleKey].wasPressedThisFrame)
            {
                Shown = !Shown;
            }
        }

        private void OnGUI()
        {
            if (!Shown)
            {
                return;
            }

            _style ??= new GUIStyle(GUI.skin.box) { alignment = TextAnchor.UpperLeft, wordWrap = true, richText = false };
            _style.fontSize = Mathf.Max(12, Screen.height / 60);

            if (_director == null)
            {
                _director = FindFirstObjectByType<MatchDirector>();
            }

            if (_director != null && _director.PlayerCount > 0)
            {
                for (int i = 0; i < _director.PlayerCount; i++)
                {
                    Draw(_director.PlayerBoard(i), _director.PlayerRegion(i), i + 1);
                }

                return;
            }

            // No match: every board, stacked.
            BoardController[] boards = FindObjectsByType<BoardController>(FindObjectsSortMode.None);
            for (int i = 0; i < boards.Length; i++)
            {
                Draw(boards[i], new Rect(0f, i / (float)boards.Length, 1f, 1f / boards.Length), i + 1);
            }
        }

        private void Draw(BoardController board, Rect region, int number)
        {
            if (board == null)
            {
                return;
            }

            string text = $"P{number} DEBUG (F1)   speed {board.Speed:0.0} m/s   grounded {board.Grounded}   frozen {board.Frozen}";

            if (board.TryGetComponent(out BoardTrickController tricks))
            {
                text += $"   knocked down {tricks.KnockedDown}";
            }

            if (board.TryGetComponent(out BoardAssist assist))
            {
                text += "\n" + assist.DebugLine;
            }
            else
            {
                text += "\nASSIST: not on this board (run 50-50 > Add Assist To Open Scene, then save)";
            }

            if (board.TryGetComponent(out BoardDive dive))
            {
                text += $"\nDIVE {(dive.DiveEnabled ? "enabled" : "OFF")}   cooldown {dive.CooldownRemaining:0.0}   last: {dive.LastEvent}";
            }

            if (board.TryGetComponent(out BallHandler handler))
            {
                text += $"\nBALL last: {handler.LastEvent}   carrying {handler.Carrying}";
            }

            float width = region.width * Screen.width;
            var rect = new Rect(
                (region.x * Screen.width) + 12f,
                (region.y * Screen.height) + (Screen.height * 0.12f * region.height),
                Mathf.Min(width - 24f, Screen.height * 1.1f),
                _style.fontSize * 7.5f);

            GUI.Box(rect, text, _style);
        }
    }
}
