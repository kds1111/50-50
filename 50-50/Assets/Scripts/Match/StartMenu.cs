using FiftyFifty.Audio;
using FiftyFifty.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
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
    /// Drawn in the game's UI look (GameUIStyle), scaled with the screen. Mouse, keyboard
    /// (arrows / W S, Enter / Space) and any gamepad (stick or d-pad, A or Start) all drive it.
    ///
    /// The scene to load must be in Build Settings, in the editor too. The builder at
    /// 50-50 > Rebuild Start Menu Scene puts both there.
    /// </summary>
    public class StartMenu : MonoBehaviour
    {
        [Header("Match it starts")]
        [Tooltip("The scene Play loads. Must be in File > Build Settings.")]
        public string GameScene = "KenneyTest";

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

        [Tooltip("The selected item's panel.")]
        public Color Highlight = new(1f, 0.75f, 0.2f);

        [Tooltip("The look: font and colours. Empty finds the project's Game UI Style by itself.")]
        public GameUIStyle Style;

        [Tooltip("Grows or shrinks the whole menu together. 1 is the designed size.")]
        [Range(0.25f, 2f)] public float UiScale = 1f;

        [Tooltip("Sizes, in pixels on a 1080p screen.")]
        public float TitleSize = 240f;
        public float SubtitleSize = 46f;
        public float ItemSize = 84f;
        public float HintSize = 34f;

        [Tooltip("How much bigger the selected item is.")]
        public float SelectedGrow = 1.08f;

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
        private Canvas _canvas;
        private Image _backdrop;
        private TextMeshProUGUI _title;
        private TextMeshProUGUI _subtitle;
        private TextMeshProUGUI _hint;
        private readonly Image[] _itemPanels = new Image[Items.Length];
        private readonly TextMeshProUGUI[] _itemTexts = new TextMeshProUGUI[Items.Length];
        private GameUIStyle _style;

        private void Start()
        {
            // The arena locks nothing, but a menu reached from a match should never open with the
            // cursor hidden.
            Cursor.visible = true;
            Cursor.lockState = CursorLockMode.None;
            Build();
        }

        private void Build()
        {
            _style = Style != null ? Style : GameUIStyle.Load();
            Color cream = _style != null ? _style.Cream : Color.white;

            _canvas = GameUI.Canvas(transform, "Start Menu", 0);

            _backdrop = GameUI.Fill(_canvas.transform, "Backdrop").gameObject.AddComponent<Image>();
            _backdrop.raycastTarget = false;

            RectTransform title = GameUI.Pin(_canvas.transform, "Title", new Vector2(0.5f, 0.72f), new Vector2(0.5f, 0.5f), Vector2.zero);
            _title = GameUI.Text(title, "Text", _style, TitleSize, cream, TextAlignmentOptions.Center);

            RectTransform subtitle = GameUI.Pin(_canvas.transform, "Subtitle", new Vector2(0.5f, 0.56f), new Vector2(0.5f, 0.5f), Vector2.zero);
            _subtitle = GameUI.Text(subtitle, "Text", _style, SubtitleSize, new Color(cream.r, cream.g, cream.b, 0.75f), TextAlignmentOptions.Center);

            for (int i = 0; i < Items.Length; i++)
            {
                RectTransform item = GameUI.Pin(_canvas.transform, Items[i], new Vector2(0.5f, 0.4f), new Vector2(0.5f, 0.5f), Vector2.zero);
                _itemPanels[i] = GameUI.Panel(item, "Panel", Color.white);
                var panel = (RectTransform)_itemPanels[i].transform;
                panel.anchorMin = Vector2.zero;
                panel.anchorMax = Vector2.one;
                panel.offsetMin = Vector2.zero;
                panel.offsetMax = Vector2.zero;
                _itemTexts[i] = GameUI.Text(item, "Text", _style, ItemSize, cream, TextAlignmentOptions.Center);
                _itemTexts[i].text = Items[i];
            }

            RectTransform hint = GameUI.Pin(_canvas.transform, "Hint", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), Vector2.zero);
            _hint = GameUI.Text(hint, "Text", _style, HintSize, new Color(cream.r, cream.g, cream.b, 0.55f), TextAlignmentOptions.Bottom);
        }

        /// <summary>Every frame, so the Inspector's sizes and colours are live.</summary>
        private void LateUpdate()
        {
            if (_canvas == null)
            {
                return;
            }

            GameUI.SetScale(_canvas, UiScale);
            _backdrop.color = Background;
            _title.fontSize = TitleSize;
            _title.text = Title;
            _subtitle.fontSize = SubtitleSize;
            _subtitle.text = Subtitle;

            Color panel = _style != null ? _style.Panel : new Color(0f, 0f, 0f, 0.8f);
            float spacing = ItemSize * 1.9f;

            for (int i = 0; i < Items.Length; i++)
            {
                bool selected = i == _selected;
                var item = (RectTransform)_itemPanels[i].transform.parent;
                item.sizeDelta = new Vector2(ItemSize * 6.5f, ItemSize * 1.5f);
                item.anchoredPosition = new Vector2(0f, -i * spacing);

                // Eases toward its size rather than snapping, so moving the selection reads.
                float target = selected ? SelectedGrow : 1f;
                float scale = Mathf.Lerp(item.localScale.x, target, 1f - Mathf.Exp(-14f * Time.unscaledDeltaTime));
                item.localScale = new Vector3(scale, scale, 1f);

                _itemPanels[i].color = selected ? Highlight : panel;
                _itemTexts[i].fontSize = ItemSize;
            }

            var hint = (RectTransform)_hint.transform.parent;
            hint.anchoredPosition = new Vector2(0f, HintSize * 1.6f);
            _hint.fontSize = HintSize;
            string match = Mode == MatchMode.MatchPlay ? "1v1 split-screen" : "free skate";
            string clock = TimerEnabled ? $"{MatchMinutes:0.#} min" : "no timer";
            _hint.text = $"{match}  ·  {clock}";
        }

        /// <summary>The menu item under the mouse, or -1.</summary>
        private int ItemUnder(Vector2 screenPoint)
        {
            for (int i = 0; i < Items.Length; i++)
            {
                if (_itemPanels[i] != null &&
                    RectTransformUtility.RectangleContainsScreenPoint((RectTransform)_itemPanels[i].transform, screenPoint, null))
                {
                    return i;
                }
            }

            return -1;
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

            // Hover selects, but only once the mouse moves, so a parked cursor never fights the
            // stick or the arrow keys. A click chooses.
            Mouse mouse = Mouse.current;

            if (mouse != null)
            {
                int under = ItemUnder(mouse.position.ReadValue());

                if (under >= 0 && under != _selected && mouse.delta.ReadValue().sqrMagnitude > 0f)
                {
                    _selected = under;
                    SplitScreenAudio.Play2D(MoveClip, Volume, group: Output);
                }

                if (under >= 0 && mouse.leftButton.wasPressedThisFrame)
                {
                    _selected = under;
                    confirm = true;
                }
            }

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
    }
}
