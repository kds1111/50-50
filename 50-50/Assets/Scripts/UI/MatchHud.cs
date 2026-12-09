using System.Collections.Generic;
using FiftyFifty.Items;
using FiftyFifty.Match;
using FiftyFifty.Scoring;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace FiftyFifty.UI
{
    /// <summary>
    /// What the players read during a match: the scoreboard (both scores and the clock)
    /// in the middle, each player's bank at the bottom right of their own half of the screen,
    /// the kickoff countdown and GO in each half, and the result at full time.
    ///
    /// Sits next to the MatchDirector and only reads it. The director adds one if the scene has
    /// none; add it to the scene yourself to tune it. Every size is in pixels on a 1080p screen
    /// and scales with the real one, and UI Scale grows or shrinks the whole lot at once.
    ///
    /// In a top and bottom split the scoreboard sits on the seam between the halves; side by
    /// side, or alone, it sits at the top.
    /// </summary>
    [RequireComponent(typeof(MatchDirector))]
    public class MatchHud : MonoBehaviour
    {
        [Tooltip("The look. Empty finds the project's Game UI Style by itself.")]
        public GameUIStyle Style;

        [Tooltip("Grows or shrinks the whole HUD together. 1 is the designed size.")]
        [Range(0.25f, 2f)] public float UiScale = 1f;

        [Header("Scoreboard")]
        [Tooltip("How scores are written. 0.0 is one decimal place, 0 whole numbers.")]
        public string ScoreFormat = "0.0";

        public float ScoreSize = 60f;
        public float ClockSize = 46f;

        [Tooltip("Gap, in pixels, between the scoreboard and the top of the screen when it sits there.")]
        public float TopMargin = 24f;

        [Header("Bank")]
        [Tooltip("How the bank multiplier is written.")]
        public string BankFormat = "×0.00";

        public float BankLabelSize = 22f;
        public float BankSize = 58f;
        public float BankEventSize = 26f;

        [Tooltip("Seconds the last bank event (\"+0.80 Kickflip\") stays under the bank.")]
        public float BankEventSeconds = 3f;

        [Tooltip("Gap, in pixels, between the bank and its half's bottom right corner.")]
        public float BankMargin = 36f;

        [Header("Power-up")]
        [Tooltip("Size of the held-item line, bottom left of each player's half.")]
        public float ItemSize = 40f;

        [Header("Combo")]
        [Tooltip("Size of the combo line, low in the middle of each player's half: the latest " +
                 "trick while a combo builds, \"COMBO\" once it has two pieces, the payout when it lands.")]
        public float ComboSize = 34f;

        [Tooltip("Seconds a landed trick or combo, and its payout, stays up after landing.")]
        public float ComboShowSeconds = 3f;

        [Tooltip("How much the word COMBO grows and shrinks, as a fraction of its size. 0.06 is a 6% pulse.")]
        [Range(0f, 0.3f)] public float ComboPulse = 0.06f;

        [Tooltip("Pulses per second.")]
        public float ComboPulseSpeed = 1.5f;

        [Tooltip("How far the word COMBO wobbles up and down, as a fraction of a line. 0 for none.")]
        [Range(0f, 0.2f)] public float ComboShake = 0.04f;

        [Tooltip("How fast it wobbles, per second.")]
        public float ComboShakeSpeed = 14f;

        [Tooltip("Gap, in pixels, between the combo line and the bottom of the half.")]
        public float ComboMargin = 120f;

        [Header("Ball cam")]
        [Tooltip("Size of the BALL CAM label, top left of a player's half while their ball cam is on.")]
        public float BallCamSize = 28f;

        [Header("Assist")]
        [Tooltip("Size of the ASSIST ON / OFF line, under the ball cam label, shown briefly after toggling.")]
        public float AssistSize = 22f;

        [Tooltip("Seconds ASSIST ON / OFF stays up after toggling.")]
        public float AssistShowSeconds = 2f;

        [Header("Banners")]
        [Tooltip("The kickoff countdown and GO.")]
        public float BannerSize = 150f;

        [Tooltip("The full-time result.")]
        public float ResultSize = 90f;

        [Tooltip("The play-again line under the result.")]
        public float HintSize = 30f;

        private sealed class PlayerView
        {
            public RectTransform Region;
            public TextMeshProUGUI BankLabel;
            public TextMeshProUGUI Bank;
            public TextMeshProUGUI Event;
            public TextMeshProUGUI Banner;
            public TextMeshProUGUI Item;
            public TextMeshProUGUI BallCam;
            public TextMeshProUGUI Assist;
            public TextMeshProUGUI Combo;
            public FiftyFifty.Board.PlayerBoardInput Input;
            public FiftyFifty.CameraRig.BoardChaseCamera Camera;
            public PlayerItems Items;
        }

        private MatchDirector _director;
        private GameUIStyle _style;
        private Canvas _canvas;
        private RectTransform _board;
        private Image _boardPanel;
        private TextMeshProUGUI _scoreA;
        private TextMeshProUGUI _clock;
        private TextMeshProUGUI _scoreB;
        private RectTransform _result;
        private TextMeshProUGUI _resultText;
        private TextMeshProUGUI _hintText;
        private readonly List<PlayerView> _views = new();

        private void Awake()
        {
            _director = GetComponent<MatchDirector>();
        }

        private void OnDestroy()
        {
            if (_canvas != null)
            {
                Destroy(_canvas.gameObject);
            }
        }

        /// <summary>Built on the first frame the director has its players, so player two exists.</summary>
        private void Build()
        {
            _style = Style != null ? Style : GameUIStyle.Load();
            Color cream = _style != null ? _style.Cream : Color.white;
            Color panel = _style != null ? _style.Panel : new Color(0f, 0f, 0f, 0.8f);

            // Its own root, not under the director, so nothing about the director's transform
            // can move or scale it.
            _canvas = GameUI.Canvas(null, "Match HUD", 10);

            for (int i = 0; i < _director.PlayerCount; i++)
            {
                Color side = SideColor(_director.PlayerSide(i));
                var view = new PlayerView { Region = GameUI.Fill(_canvas.transform, $"Player {i + 1}") };

                RectTransform bank = GameUI.Pin(view.Region, "Bank", new Vector2(1f, 0f), new Vector2(1f, 0f), Vector2.zero);
                view.BankLabel = GameUI.Text(bank, "Label", _style, BankLabelSize, side, TextAlignmentOptions.BottomRight);
                view.Bank = GameUI.Text(bank, "Value", _style, BankSize, side, TextAlignmentOptions.BottomRight);
                view.Event = GameUI.Text(bank, "Event", _style, BankEventSize, _style != null ? _style.Gold : Color.yellow, TextAlignmentOptions.BottomRight);
                view.BankLabel.text = "BANK";

                RectTransform item = GameUI.Pin(view.Region, "Item", Vector2.zero, Vector2.zero, Vector2.zero);
                view.Item = GameUI.Text(item, "Text", _style, ItemSize, cream, TextAlignmentOptions.BottomLeft);
                var board = _director.PlayerBoard(i);
                view.Items = board != null ? board.GetComponent<PlayerItems>() : null;

                RectTransform ballCam = GameUI.Pin(view.Region, "Ball Cam", new Vector2(0f, 1f), new Vector2(0f, 1f), Vector2.zero);
                view.BallCam = GameUI.Text(ballCam, "Text", _style, BallCamSize, cream, TextAlignmentOptions.TopLeft);
                view.Camera = _director.PlayerCamera(i);
                view.Assist = GameUI.Text(ballCam, "Assist", _style, AssistSize, cream, TextAlignmentOptions.TopLeft);
                view.Input = board != null ? board.GetComponent<FiftyFifty.Board.PlayerBoardInput>() : null;

                RectTransform combo = GameUI.Pin(view.Region, "Combo", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), Vector2.zero);
                view.Combo = GameUI.Text(combo, "Text", _style, ComboSize, _style != null ? _style.Gold : Color.yellow, TextAlignmentOptions.Bottom);

                RectTransform middle = GameUI.Pin(view.Region, "Banner", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero);
                view.Banner = GameUI.Text(middle, "Text", _style, BannerSize, cream, TextAlignmentOptions.Center);

                _views.Add(view);
            }

            _board = GameUI.Pin(_canvas.transform, "Scoreboard", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero);
            _boardPanel = GameUI.Panel(_board, "Panel", panel);
            _scoreA = GameUI.Text(_board, "Score A", _style, ScoreSize, SideColor(Side.A), TextAlignmentOptions.Center);
            _clock = GameUI.Text(_board, "Clock", _style, ClockSize, cream, TextAlignmentOptions.Center);
            _scoreB = GameUI.Text(_board, "Score B", _style, ScoreSize, SideColor(Side.B), TextAlignmentOptions.Center);

            _result = GameUI.Pin(_canvas.transform, "Result", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero);
            Image resultPanel = GameUI.Panel(_result, "Panel", panel);
            ((RectTransform)resultPanel.transform).sizeDelta = new Vector2(1400f, 360f);
            _resultText = GameUI.Text(_result, "Text", _style, ResultSize, cream, TextAlignmentOptions.Center);
            _hintText = GameUI.Text(_result, "Hint", _style, HintSize, cream, TextAlignmentOptions.Center);
        }

        private void LateUpdate()
        {
            if (_director == null || !_director.isActiveAndEnabled || _director.PlayerCount == 0)
            {
                return;
            }

            if (_canvas == null)
            {
                Build();
            }

            GameUI.SetScale(_canvas, UiScale);
            UpdatePlayers();
            UpdateScoreboard();
            UpdateResult();
        }

        private void UpdatePlayers()
        {
            string banner = _director.CountdownShowing
                ? Mathf.CeilToInt(_director.PhaseRemaining).ToString()
                : _director.GoShowing ? "GO!" : "";

            for (int i = 0; i < _views.Count && i < _director.PlayerCount; i++)
            {
                PlayerView view = _views[i];

                // The director's regions are y-down, as the screen is read; anchors are y-up.
                Rect r = _director.PlayerRegion(i);
                view.Region.anchorMin = new Vector2(r.x, 1f - r.y - r.height);
                view.Region.anchorMax = new Vector2(r.x + r.width, 1f - r.y);

                var bank = (RectTransform)view.Bank.transform.parent;
                bank.anchoredPosition = new Vector2(-BankMargin, BankMargin);

                // Stacked from the bottom up: event, value, label.
                Stack(view.Event, BankEventSize, 0f);
                Stack(view.Bank, BankSize, !string.IsNullOrEmpty(view.Event.text) ? BankEventSize * 1.15f : 0f);
                Stack(view.BankLabel, BankLabelSize, ((RectTransform)view.Bank.transform).anchoredPosition.y + (BankSize * 1.05f));

                PlayerBank playerBank = _director.PlayerBankOf(i);
                bool hasBank = playerBank != null && playerBank.isActiveAndEnabled;
                bank.gameObject.SetActive(hasBank);

                if (hasBank)
                {
                    Set(view.Bank, playerBank.Bank.ToString(BankFormat));
                    Set(view.Event, playerBank.SecondsSinceEvent < BankEventSeconds ? playerBank.LastEvent : "");
                }

                view.Banner.fontSize = BannerSize;
                Set(view.Banner, banner);

                var itemPin = (RectTransform)view.Item.transform.parent;
                itemPin.anchoredPosition = new Vector2(BankMargin, BankMargin);
                var itemRect = (RectTransform)view.Item.transform;
                view.Item.fontSize = ItemSize;
                itemRect.anchorMin = itemRect.anchorMax = Vector2.zero;
                itemRect.pivot = Vector2.zero;
                itemRect.sizeDelta = new Vector2(ItemSize * 12f, ItemSize * 1.2f);
                itemRect.anchoredPosition = Vector2.zero;
                Set(view.Item, ItemLine(view.Items));

                var ballCamPin = (RectTransform)view.BallCam.transform.parent;
                ballCamPin.anchoredPosition = new Vector2(BankMargin, -BankMargin);
                var ballCamRect = (RectTransform)view.BallCam.transform;
                view.BallCam.fontSize = BallCamSize;
                ballCamRect.anchorMin = ballCamRect.anchorMax = new Vector2(0f, 1f);
                ballCamRect.pivot = new Vector2(0f, 1f);
                ballCamRect.sizeDelta = new Vector2(BallCamSize * 8f, BallCamSize * 1.2f);
                ballCamRect.anchoredPosition = Vector2.zero;
                Set(view.BallCam, view.Camera != null && view.Camera.BallCamOn ? "BALL CAM" : "");

                var assistRect = (RectTransform)view.Assist.transform;
                view.Assist.fontSize = AssistSize;
                assistRect.anchorMin = assistRect.anchorMax = new Vector2(0f, 1f);
                assistRect.pivot = new Vector2(0f, 1f);
                assistRect.sizeDelta = new Vector2(AssistSize * 8f, AssistSize * 1.2f);
                assistRect.anchoredPosition = new Vector2(0f, -BallCamSize * 1.2f);
                var comboPin = (RectTransform)view.Combo.transform.parent;
                comboPin.anchoredPosition = new Vector2(0f, ComboMargin);
                var comboRect = (RectTransform)view.Combo.transform;
                view.Combo.fontSize = ComboSize;
                comboRect.anchorMin = comboRect.anchorMax = new Vector2(0.5f, 0f);
                comboRect.pivot = new Vector2(0.5f, 0f);
                comboRect.sizeDelta = new Vector2(ComboSize * 16f, ComboSize * 2.6f);
                comboRect.anchoredPosition = Vector2.zero;
                Set(view.Combo, hasBank ? Animate(ComboLine(playerBank)) : "");

                bool showAssist = view.Input != null && Time.unscaledTime - view.Input.AssistToggledAt < AssistShowSeconds;
                Set(view.Assist, showAssist ? (view.Input.AssistOn ? "ASSIST ON" : "ASSIST OFF") : "");
            }
        }

        /// <summary>
        /// Kept short on purpose: the latest trick while a combo builds, with COMBO above it once
        /// there are two pieces, and the payout for a moment after it lands.
        /// </summary>
        private string ComboLine(PlayerBank bank)
        {
            if (bank.ComboPieces >= 2)
            {
                return $"COMBO x{bank.ComboMultiplier:0.00}\n{bank.ComboLatest}";
            }

            if (bank.ComboPieces == 1)
            {
                return bank.ComboLatest;
            }

            return bank.SecondsSinceComboPaid < ComboShowSeconds ? bank.ComboPaid : "";
        }

        /// <summary>
        /// The COMBO line breathes: a small grow-and-shrink plus a little wobble, on the first
        /// line only, so the trick name under it stays still and readable.
        /// </summary>
        private string Animate(string line)
        {
            if (string.IsNullOrEmpty(line) || !line.StartsWith("COMBO"))
            {
                return line;
            }

            float t = Time.unscaledTime;
            float size = 100f * (1f + (ComboPulse * Mathf.Sin(t * ComboPulseSpeed * Mathf.PI * 2f)));
            float wobble = ComboShake * Mathf.Sin(t * ComboShakeSpeed * Mathf.PI * 2f);

            int end = line.IndexOf('\n');
            string head = end >= 0 ? line.Substring(0, end) : line;
            string rest = end >= 0 ? line.Substring(end) : "";

            return $"<size={size:0}%><voffset={wobble:0.000}em>{head}</voffset></size>{rest}";
        }

        /// <summary>What the player holds, or how long the Helmet has left. Empty with nothing.</summary>
        private static string ItemLine(PlayerItems items)
        {
            if (items == null || !items.isActiveAndEnabled)
            {
                return "";
            }

            if (items.Protected)
            {
                return $"HELMET  {Mathf.CeilToInt(items.HelmetRemaining)}";
            }

            return items.Held switch
            {
                ItemKind.FreezeGun => "FREEZE GUN",
                ItemKind.Landmine => "LANDMINE",
                ItemKind.Helmet => "HELMET",
                ItemKind.HomingBall => "HOMING BALL!",
                _ => "",
            };
        }

        private static void Stack(TextMeshProUGUI text, float size, float y)
        {
            text.fontSize = size;
            var rect = (RectTransform)text.transform;
            rect.anchorMin = rect.anchorMax = new Vector2(1f, 0f);
            rect.pivot = new Vector2(1f, 0f);
            rect.sizeDelta = new Vector2(0f, size * 1.2f);
            rect.anchoredPosition = new Vector2(0f, y);
        }

        private void UpdateScoreboard()
        {
            bool two = _director.PlayerCount > 1;
            bool clock = _director.TimerEnabled;

            // On the seam in a top and bottom split; at the top otherwise.
            bool seam = two && _director.Mode == MatchMode.MatchPlay && _director.SplitTopBottom;
            _board.anchorMin = _board.anchorMax = seam ? new Vector2(0.5f, 0.5f) : new Vector2(0.5f, 1f);
            _board.pivot = seam ? new Vector2(0.5f, 0.5f) : new Vector2(0.5f, 1f);
            _board.anchoredPosition = seam ? Vector2.zero : new Vector2(0f, -TopMargin);

            _scoreA.fontSize = _scoreB.fontSize = ScoreSize;
            _clock.fontSize = ClockSize;

            if (two)
            {
                Set(_scoreA, _director.ScoreFor(Side.A).ToString(ScoreFormat));
                Set(_scoreB, _director.ScoreFor(Side.B).ToString(ScoreFormat));
            }
            else
            {
                // Alone: your score, in your side's colour.
                _scoreA.color = SideColor(_director.PlayerSide(0));
                Set(_scoreA, _director.ScoreFor(_director.PlayerSide(0)).ToString(ScoreFormat));
            }

            if (clock)
            {
                int seconds = Mathf.CeilToInt(_director.ClockRemaining);
                Set(_clock, $"{seconds / 60}:{seconds % 60:00}");
            }

            _scoreB.gameObject.SetActive(two);
            _clock.gameObject.SetActive(clock);

            // Laid out left to right from what is showing, sized to the text, so a wider score
            // never overlaps the clock.
            float gap = ScoreSize * 0.45f;
            float padX = ScoreSize * 0.55f;
            var parts = new List<TextMeshProUGUI> { _scoreA };

            if (clock)
            {
                parts.Add(_clock);
            }

            if (two)
            {
                parts.Add(_scoreB);
            }

            float total = -gap;

            foreach (TextMeshProUGUI part in parts)
            {
                total += part.preferredWidth + gap;
            }

            float x = -total * 0.5f;

            foreach (TextMeshProUGUI part in parts)
            {
                float w = part.preferredWidth;
                var rect = (RectTransform)part.transform;
                rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
                rect.sizeDelta = new Vector2(w, part.fontSize * 1.2f);
                rect.anchoredPosition = new Vector2(x + (w * 0.5f), 0f);
                x += w + gap;
            }

            float height = ScoreSize * 1.45f;
            _board.sizeDelta = new Vector2(total + (padX * 2f), height);
            ((RectTransform)_boardPanel.transform).anchorMin = Vector2.zero;
            ((RectTransform)_boardPanel.transform).anchorMax = Vector2.one;
            ((RectTransform)_boardPanel.transform).offsetMin = Vector2.zero;
            ((RectTransform)_boardPanel.transform).offsetMax = Vector2.zero;
        }

        private void UpdateResult()
        {
            bool over = _director.Phase == MatchPhase.Over;
            _result.gameObject.SetActive(over);

            if (!over)
            {
                return;
            }

            _resultText.fontSize = ResultSize;
            _hintText.fontSize = HintSize;
            ((RectTransform)_resultText.transform).anchoredPosition = new Vector2(0f, ResultSize * 0.35f);
            ((RectTransform)_hintText.transform).anchoredPosition = new Vector2(0f, -ResultSize * 0.6f);

            Set(_resultText, _director.ResultText);
            Set(_hintText, _director.CanReturnToMenu
                ? "Enter / Start  play again     Esc / Select  menu"
                : "Enter / Start  play again");
        }

        private Color SideColor(Side side) => side == Side.A ? _director.SideAColor : _director.SideBColor;

        /// <summary>Only touches the text when it changes, so an unchanged frame rebuilds nothing.</summary>
        private static void Set(TextMeshProUGUI text, string value)
        {
            value ??= "";

            if (text.text != value)
            {
                text.text = value;
            }
        }
    }
}
