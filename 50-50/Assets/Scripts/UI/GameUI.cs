using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace FiftyFifty.UI
{
    /// <summary>
    /// Builds the pieces every screen is made of: a canvas that scales with the screen, styled
    /// text, and rounded panels. Plain helpers, so the HUD and the menu look the same because
    /// they are made the same way.
    ///
    /// Sizes are in pixels on a 1920 x 1080 screen; the canvas scales them to whatever the screen
    /// really is, times the UI Scale each screen exposes.
    /// </summary>
    public static class GameUI
    {
        public static readonly Vector2 ReferenceResolution = new(1920f, 1080f);

        private static Sprite _rounded;

        /// <summary>A screen-wide overlay canvas. <paramref name="order"/> stacks it above or below others.</summary>
        public static Canvas Canvas(Transform parent, string name, int order)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);

            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = order;

            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = ReferenceResolution;
            scaler.matchWidthOrHeight = 1f;

            return canvas;
        }

        /// <summary>
        /// UI Scale on a canvas: a bigger scale is a smaller reference screen, so everything on it
        /// grows together and keeps its layout.
        /// </summary>
        public static void SetScale(Canvas canvas, float scale)
        {
            if (canvas != null && canvas.TryGetComponent(out CanvasScaler scaler))
            {
                scaler.referenceResolution = ReferenceResolution / Mathf.Max(0.1f, scale);
            }
        }

        /// <summary>A child rect filling its parent.</summary>
        public static RectTransform Fill(Transform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rect = (RectTransform)go.transform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            return rect;
        }

        /// <summary>A child rect pinned to one point of its parent (0,0 bottom left, 1,1 top right).</summary>
        public static RectTransform Pin(Transform parent, string name, Vector2 anchor, Vector2 pivot, Vector2 offset)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rect = (RectTransform)go.transform;
            rect.anchorMin = anchor;
            rect.anchorMax = anchor;
            rect.pivot = pivot;
            rect.anchoredPosition = offset;
            rect.sizeDelta = Vector2.zero;
            return rect;
        }

        /// <summary>Text in the game's font and look.</summary>
        public static TextMeshProUGUI Text(Transform parent, string name, GameUIStyle style, float size, Color color, TextAlignmentOptions align)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);

            var text = go.AddComponent<TextMeshProUGUI>();

            if (style != null && style.Font != null)
            {
                text.font = style.Font;

                if (style.TextMaterial != null)
                {
                    text.fontSharedMaterial = style.TextMaterial;
                }
            }

            text.text = "";
            text.fontSize = size;
            text.color = color;
            text.alignment = align;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.overflowMode = TextOverflowModes.Overflow;
            text.raycastTarget = false;

            var rect = (RectTransform)go.transform;
            rect.sizeDelta = new Vector2(0f, size * 1.2f);
            return text;
        }

        /// <summary>A rounded panel, stretchy without distorting its corners.</summary>
        public static Image Panel(Transform parent, string name, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);

            var image = go.AddComponent<Image>();
            image.sprite = Rounded();
            image.type = Image.Type.Sliced;
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        /// <summary>A white rounded square, sliced so only its corners keep their shape. Made once.</summary>
        private static Sprite Rounded()
        {
            if (_rounded != null)
            {
                return _rounded;
            }

            const int size = 64;
            const float radius = 30f;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color32[size * size];

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    // Distance outside the rounded rectangle, antialiased over one pixel.
                    float dx = Mathf.Max(0f, Mathf.Abs(x + 0.5f - (size * 0.5f)) - ((size * 0.5f) - radius));
                    float dy = Mathf.Max(0f, Mathf.Abs(y + 0.5f - (size * 0.5f)) - ((size * 0.5f) - radius));
                    float alpha = Mathf.Clamp01(radius - Mathf.Sqrt((dx * dx) + (dy * dy)) + 0.5f);
                    pixels[(y * size) + x] = new Color32(255, 255, 255, (byte)(alpha * 255f));
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply();

            float border = radius + 1f;
            _rounded = Sprite.Create(texture, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f, 0,
                SpriteMeshType.FullRect, new Vector4(border, border, border, border));
            _rounded.name = "Rounded Panel";
            return _rounded;
        }
    }
}
