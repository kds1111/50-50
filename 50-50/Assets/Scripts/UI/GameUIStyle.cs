using TMPro;
using UnityEngine;

namespace FiftyFifty.UI
{
    /// <summary>
    /// The game's one look for text: Fredoka Bold with a clean outline and a drop shadow, and the
    /// colours the HUD and menus use. One asset, so changing the font or a colour changes every
    /// screen.
    ///
    /// Made by 50-50 > Set Up Game UI, at Assets/UI/Resources/GameUI/Game UI Style. Anything that
    /// is not given one finds it there by itself.
    /// </summary>
    [CreateAssetMenu(menuName = "50-50/Game UI Style", fileName = "Game UI Style")]
    public class GameUIStyle : ScriptableObject
    {
        public const string ResourcePath = "GameUI/Game UI Style";

        [Tooltip("The font. Must be a TextMeshPro font asset.")]
        public TMP_FontAsset Font;

        [Tooltip("The font's look: its material, with the outline and the drop shadow. Edit the " +
                 "material to change both on every screen at once.")]
        public Material TextMaterial;

        [Tooltip("Plain text: the clock, the countdown, menu items.")]
        public Color Cream = new(1f, 0.95f, 0.86f);

        [Tooltip("Bank events: what a trick or a grind just paid.")]
        public Color Gold = new(1f, 0.85f, 0.42f);

        [Tooltip("The rounded panels behind the scoreboard and menu items.")]
        public Color Panel = new(0.07f, 0.06f, 0.1f, 0.82f);

        [Tooltip("The selected menu item's panel.")]
        public Color Highlight = new(1f, 0.6f, 0.25f, 1f);

        private static GameUIStyle _loaded;
        private static bool _warned;

        /// <summary>The project's style, from Resources. Null, with one warning, if Set Up Game UI has not run.</summary>
        public static GameUIStyle Load()
        {
            if (_loaded == null)
            {
                _loaded = Resources.Load<GameUIStyle>(ResourcePath);

                if (_loaded == null && !_warned)
                {
                    _warned = true;
                    Debug.LogWarning("[50-50] No Game UI Style: run 50-50 > Set Up Game UI. Using the default font for now.");
                }
            }

            return _loaded;
        }
    }
}
