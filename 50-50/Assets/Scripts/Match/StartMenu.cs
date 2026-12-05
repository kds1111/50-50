using FiftyFifty.Audio;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace FiftyFifty.Match
{
    /// <summary>
    /// The start menu: Play sets up a timed match and loads the arena; Exit quits.
    ///
    /// Everything the match is set up with is a field here, so what the menu starts is tuned in
    /// the Inspector like the rest of the game. The arena's own MatchDirector values still apply
    /// when the arena is played directly — this only overrides them when it does the loading.
    ///
    /// Drawn with IMGUI like every other readout in the project. Mouse, keyboard (arrows / W S,
    /// Enter / Space) and any gamepad (stick or d-pad, A or Start) all drive it.
    ///
    /// The scene to load must be in Build Settings, in the editor too. The builder at
    /// 50-50 > Rebuild Start Menu Scene puts both there.
    /// </summary>
    public class StartMenu : MonoBehaviour
    {
        [Header("Match it starts")]
        [Tooltip("The scene Play loads. Must be in File > Build Settings.")]
        public string GameScene = "Arena";

        [Tooltip("Free Skate: you alone. Match Play: split-screen 1v1.")]
        public MatchMode Mode = MatchMode.MatchPlay;

        [Tooltip("The match clock. On by default — that is what the menu is for.")]
        public bool TimerEnabled = true;

        [Tooltip("Match length in minutes.")]
        public float MatchMinutes = 5f;

        [Header("Look")]
        public string Title = "50-50";
        public string Subtitle = "arena soccer on skateboards";
        public Color Background = new(0.08f, 0.09f, 0.12f);
        public Color Highlight = new(1f, 0.75f, 0.2f);

        [Header("Sound")]
        [Tooltip("Mixer group these sounds play through. Empty uses Split Screen Audio's Output.")]
        public AudioMixerGroup Output;

        [Tooltip("Moving between items.")]
        public AudioClip MoveClip;

        [Tooltip("Choosing one. Play loads the arena at once, so keep this short or it is cut off.")]
        public AudioClip ConfirmClip;

        [Range(0f, 1f)] public float Volume = 0.8f;

        private static readonly string[] Items = { "Play", "Exit" };

        private int _selected;
        private bool _stickHeld;
        private Vector2 _lastMouse;
        private GUIStyle _title;
        private GUIStyle _subtitle;
        private GUIStyle _button;
        private GUIStyle _hint;
        private Texture2D _backdrop;

        private void Start()
        {
            // The arena locks nothing, but a menu reached from a match should never open with the
            // cursor hidden.
            Cursor.visible = true;
            Cursor.lockState = CursorLockMode.None;
        }

        private void Update()
        {
            int move = 0;
            bool confirm = false;

            Keyboard keys = Keyboard.current;

            if (keys != null)
            {
                if (keys.upArrowKey.wasPressedThisFrame || keys.wKey.wasPressedThisFrame) move--;
                if (keys.downArrowKey.wasPressedThisFrame || keys.sKey.wasPressedThisFrame) move++;
                confirm |= keys.enterKey.wasPressedThisFrame || keys.numpadEnterKey.wasPressedThisFrame ||
                           keys.spaceKey.wasPressedThisFrame;
            }

            bool stickAny = false;

            foreach (Gamepad pad in Gamepad.all)
            {
                if (pad.dpad.up.wasPressedThisFrame) move--;
                if (pad.dpad.down.wasPressedThisFrame) move++;

                float y = pad.leftStick.y.ReadValue();

                if (Mathf.Abs(y) > 0.6f)
                {
                    stickAny = true;

                    if (!_stickHeld)
                    {
                        move += y > 0f ? -1 : 1;
                    }
                }

                confirm |= pad.buttonSouth.wasPressedThisFrame || pad.startButton.wasPressedThisFrame;
            }

            _stickHeld = stickAny;

            if (move != 0)
            {
                _selected = (_selected + move + Items.Length) % Items.Length;
                SplitScreenAudio.Play2D(MoveClip, Volume, group: Output);
            }

            if (confirm)
            {
                Choose(_selected);
            }
        }

        private void Choose(int index)
        {
            SplitScreenAudio.Play2D(ConfirmClip, Volume, group: Output);

            if (index == 0)
            {
                Play();
            }
            else
            {
                Exit();
            }
        }

        public void Play()
        {
            MatchLaunch.Set(Mode, TimerEnabled, MatchMinutes, gameObject.scene.name);
            SceneManager.LoadScene(GameScene);
        }

        public void Exit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        private void OnGUI()
        {
            float unit = Screen.height / 100f;

            _backdrop ??= MakeTexture(Background);
            GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), _backdrop);

            _title ??= new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            _subtitle ??= new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter };
            _button ??= new GUIStyle(GUI.skin.button) { fontStyle = FontStyle.Bold };
            _hint ??= new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter };

            // Sized from the screen height every pass, so it reads the same in a small Game view
            // and on a projector.
            _title.fontSize = Mathf.RoundToInt(unit * 14f);
            _subtitle.fontSize = Mathf.RoundToInt(unit * 3.5f);
            _button.fontSize = Mathf.RoundToInt(unit * 5f);
            _hint.fontSize = Mathf.RoundToInt(unit * 2.5f);
            _subtitle.normal.textColor = new Color(1f, 1f, 1f, 0.6f);
            _hint.normal.textColor = new Color(1f, 1f, 1f, 0.45f);

            GUI.Label(new Rect(0f, unit * 14f, Screen.width, unit * 18f), Title, _title);
            GUI.Label(new Rect(0f, unit * 32f, Screen.width, unit * 6f), Subtitle, _subtitle);

            float width = unit * 40f;
            float height = unit * 10f;
            float x = (Screen.width - width) * 0.5f;

            Vector2 mouse = Event.current.mousePosition;
            bool mouseMoved = Event.current.type == EventType.Repaint && mouse != _lastMouse;

            if (Event.current.type == EventType.Repaint)
            {
                _lastMouse = mouse;
            }

            for (int i = 0; i < Items.Length; i++)
            {
                var rect = new Rect(x, unit * (48f + i * 14f), width, height);

                Color old = GUI.color;
                GUI.color = i == _selected ? Highlight : Color.white;

                // Hover selects, but only once the mouse moves, so a parked cursor never fights
                // the stick or the arrow keys.
                if (Event.current.type == EventType.Repaint && mouseMoved && rect.Contains(mouse) && _selected != i)
                {
                    _selected = i;
                    SplitScreenAudio.Play2D(MoveClip, Volume, group: Output);
                }

                if (GUI.Button(rect, Items[i], _button))
                {
                    Choose(i);
                }

                GUI.color = old;
            }

            string match = Mode == MatchMode.MatchPlay ? "1v1 split-screen" : "free skate";
            string clock = TimerEnabled ? $"{MatchMinutes:0.#} min" : "no timer";
            GUI.Label(new Rect(0f, Screen.height - unit * 8f, Screen.width, unit * 5f),
                $"{match}  ·  {clock}", _hint);
        }

        private void OnDestroy()
        {
            if (_backdrop != null)
            {
                Destroy(_backdrop);
            }
        }

        private static Texture2D MakeTexture(Color color)
        {
            var texture = new Texture2D(1, 1);
            texture.SetPixel(0, 0, color);
            texture.Apply();
            return texture;
        }
    }
}
