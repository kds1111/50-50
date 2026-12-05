using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace FiftyFifty.Audio
{
    /// <summary>
    /// TEMPORARY debugging aid: prints every sound on screen as it plays, so you can tell which
    /// clip is which. Delete this component (and the file) once the sounds are settled.
    ///
    /// Top right: the music, then every loop that can be heard right now with its volume, then
    /// the last few one-shots, newest at the top, fading out. Each line names the clip and the
    /// mixer group it went through. Toggle with the key below.
    /// </summary>
    public class SoundDebugOverlay : MonoBehaviour
    {
        [Tooltip("Shows and hides the overlay.")]
        public Key ToggleKey = Key.F2;

        public bool Visible = true;

        [Tooltip("Seconds a one-shot stays listed after it starts.")]
        public float LineSeconds = 3f;

        [Tooltip("Most one-shots listed at once; older ones drop off.")]
        public int MaxLines = 14;

        [Tooltip("List loops (hover, slide, grind) whenever they are audible.")]
        public bool ShowLoops = true;

        [Tooltip("Loops quieter than this are left off the list.")]
        [Range(0f, 0.2f)] public float LoopAudibleVolume = 0.01f;

        public int FontSize = 16;

        private struct Line
        {
            public string Text;
            public float Time;
        }

        private readonly List<Line> _lines = new();
        private GUIStyle _style;

        private void OnEnable() => SplitScreenAudio.Started += OnStarted;

        private void OnDisable() => SplitScreenAudio.Started -= OnStarted;

        private void OnStarted(SplitScreenAudio.Voice voice)
        {
            // Loops start silent and are shown live below instead.
            if (voice.IsLoop)
            {
                return;
            }

            string where = voice.Is2D ? "2D" : "3D";
            _lines.Insert(0, new Line
            {
                Text = $"{Name(voice.PlayingClip)}   [{Group(voice)} · {where} · vol {voice.Volume:0.00}]",
                Time = Time.unscaledTime,
            });

            if (_lines.Count > MaxLines)
            {
                _lines.RemoveRange(MaxLines, _lines.Count - MaxLines);
            }
        }

        private void Update()
        {
            Keyboard keys = Keyboard.current;

            if (keys != null && ToggleKey != Key.None && keys[ToggleKey].wasPressedThisFrame)
            {
                Visible = !Visible;
            }

            _lines.RemoveAll(l => Time.unscaledTime - l.Time > LineSeconds);
        }

        private void OnGUI()
        {
            if (!Visible)
            {
                return;
            }

            _style ??= new GUIStyle(GUI.skin.label) { richText = true };
            _style.fontSize = FontSize;

            var text = new System.Text.StringBuilder();
            text.AppendLine($"<b>SOUNDS</b>  ({ToggleKey} hides)");

            GameMusic music = GameMusic.Current;

            if (music != null && music.Track != null)
            {
                string group = music.Output != null ? music.Output.name : "no group";
                text.AppendLine($"<color=#9cf>♪ {music.Track.name}   [{group} · vol {music.CurrentVolume:0.00}]</color>");
            }

            if (ShowLoops)
            {
                foreach (SplitScreenAudio.Voice voice in SplitScreenAudio.ActiveVoices)
                {
                    if (voice.IsLoop && voice.Volume >= LoopAudibleVolume)
                    {
                        text.AppendLine($"<color=#fd8>⟳ {Name(voice.PlayingClip)}   [{Group(voice)} · vol {voice.Volume:0.00} · pitch {voice.Pitch:0.00}]</color>");
                    }
                }
            }

            foreach (Line line in _lines)
            {
                float age = Time.unscaledTime - line.Time;
                int alpha = (int)(255 * Mathf.Clamp01(1f - (age / Mathf.Max(0.01f, LineSeconds))));
                text.AppendLine($"<color=#ffffff{alpha:x2}>{line.Text}</color>");
            }

            string content = text.ToString();
            float width = Mathf.Min(Screen.width * 0.5f, 640f);
            float height = _style.CalcHeight(new GUIContent(content), width) + 8f;
            var rect = new Rect(Screen.width - width - 10f, 10f, width, height);

            GUI.color = new Color(0f, 0f, 0f, 0.6f);
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = Color.white;
            GUI.Label(new Rect(rect.x + 6f, rect.y + 4f, rect.width - 12f, rect.height), content, _style);
        }

        private static string Name(AudioClip clip) => clip != null ? clip.name : "(none)";

        private static string Group(SplitScreenAudio.Voice voice)
        {
            if (voice.MixerGroup != null)
            {
                return voice.MixerGroup.name;
            }

            SplitScreenAudio audio = SplitScreenAudio.Instance;
            return audio != null && audio.Output != null ? audio.Output.name : "no group";
        }
    }
}
