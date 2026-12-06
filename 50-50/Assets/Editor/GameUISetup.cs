using FiftyFifty.Board;
using FiftyFifty.Match;
using FiftyFifty.UI;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;

namespace FiftyFifty.EditorTools
{
    /// <summary>
    /// Sets up the game's UI look and puts the new HUD in the open scene.
    ///
    /// Assets, made once and left alone after (delete one to have it made again):
    ///   - TextMeshPro's essential resources, imported if the project has none. That import
    ///     finishes after this returns, so the first run asks to be run again.
    ///   - Fredoka Bold as a TextMeshPro font asset (Assets/UI/Fonts/Fredoka-Bold.ttf, OFL).
    ///   - Its material: a clean dark outline and a soft drop shadow, so text reads over the game.
    ///   - The Game UI Style everything reads, in Assets/UI/Resources/GameUI so it is found by itself.
    ///
    /// The open scene: a MatchHud next to the MatchDirector, and the old debug readouts
    /// (BoardDebugHud) removed. Run it in Arena and in the Kenney test scene; the start menu
    /// needs nothing in its scene. Undoable; save the scene afterwards.
    ///
    /// Menu: 50-50 > Set Up Game UI.
    /// </summary>
    public static class GameUISetup
    {
        private const string Folder = "Assets/UI/Resources/GameUI";
        private const string FontFile = "Assets/UI/Fonts/Fredoka-Bold.ttf";
        private const string FontAssetPath = Folder + "/Fredoka Bold SDF.asset";
        private const string MaterialPath = Folder + "/Fredoka Bold Outline.mat";
        private const string StylePath = Folder + "/Game UI Style.asset";

        [MenuItem("50-50/Set Up Game UI")]
        public static void SetUp()
        {
            if (Shader.Find("TextMeshPro/Distance Field") == null)
            {
                TMP_PackageResourceImporter.ImportResources(true, false, false);
                EditorUtility.DisplayDialog(
                    "Importing TextMeshPro",
                    "TextMeshPro's essential resources are being imported. When the import finishes, " +
                    "run 50-50 > Set Up Game UI again.",
                    "OK");
                return;
            }

            EnsureFolder("Assets/UI");
            EnsureFolder("Assets/UI/Resources");
            EnsureFolder(Folder);

            TMP_FontAsset font = FontAsset();

            if (font == null)
            {
                return;
            }

            Material look = TextMaterial(font);
            Style(font, look);
            AssetDatabase.SaveAssets();

            WireScene();
        }

        private static void EnsureFolder(string path)
        {
            if (!AssetDatabase.IsValidFolder(path))
            {
                int slash = path.LastIndexOf('/');
                AssetDatabase.CreateFolder(path.Substring(0, slash), path.Substring(slash + 1));
            }
        }

        /// <summary>
        /// A dynamic font asset: letters are drawn into its atlas the first time they are used,
        /// so nothing has to be baked by hand.
        /// </summary>
        private static TMP_FontAsset FontAsset()
        {
            var existing = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontAssetPath);

            if (existing != null)
            {
                return existing;
            }

            var source = AssetDatabase.LoadAssetAtPath<Font>(FontFile);

            if (source == null)
            {
                Debug.LogError($"[50-50] Game UI: no font at {FontFile}.");
                return null;
            }

            TMP_FontAsset font = TMP_FontAsset.CreateFontAsset(source, 90, 9, GlyphRenderMode.SDFAA, 1024, 1024);
            font.name = "Fredoka Bold SDF";
            AssetDatabase.CreateAsset(font, FontAssetPath);

            // The atlas and material are made in memory; they must live inside the asset too, or
            // the font comes back blank next time the project opens.
            font.atlasTextures[0].name = "Fredoka Bold SDF Atlas";
            AssetDatabase.AddObjectToAsset(font.atlasTextures[0], font);
            font.material.name = "Fredoka Bold SDF Material";
            AssetDatabase.AddObjectToAsset(font.material, font);

            EditorUtility.SetDirty(font);
            return font;
        }

        /// <summary>
        /// A clean dark outline round every letter and a soft shadow under it, so white and
        /// coloured text both read over any part of the arena.
        /// </summary>
        private static Material TextMaterial(TMP_FontAsset font)
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);

            if (material != null)
            {
                return material;
            }

            material = new Material(font.material) { name = "Fredoka Bold Outline" };
            material.shader = Shader.Find("TextMeshPro/Distance Field");
            material.SetTexture(ShaderUtilities.ID_MainTex, font.atlasTexture);

            material.SetColor("_OutlineColor", new Color(0.09f, 0.07f, 0.13f, 1f));
            material.SetFloat("_OutlineWidth", 0.22f);
            material.SetFloat("_OutlineSoftness", 0f);

            material.EnableKeyword("UNDERLAY_ON");
            material.SetColor("_UnderlayColor", new Color(0f, 0f, 0f, 0.5f));
            material.SetFloat("_UnderlayOffsetX", 0.4f);
            material.SetFloat("_UnderlayOffsetY", -0.6f);
            material.SetFloat("_UnderlaySoftness", 0.25f);

            AssetDatabase.CreateAsset(material, MaterialPath);
            return material;
        }

        private static void Style(TMP_FontAsset font, Material look)
        {
            var style = AssetDatabase.LoadAssetAtPath<GameUIStyle>(StylePath);

            if (style == null)
            {
                style = ScriptableObject.CreateInstance<GameUIStyle>();
                AssetDatabase.CreateAsset(style, StylePath);
            }

            if (style.Font == null)
            {
                style.Font = font;
            }

            if (style.TextMaterial == null)
            {
                style.TextMaterial = look;
            }

            EditorUtility.SetDirty(style);
        }

        private static void WireScene()
        {
            int added = 0;
            int removed = 0;

            foreach (MatchDirector director in Object.FindObjectsByType<MatchDirector>(FindObjectsSortMode.None))
            {
                if (!director.TryGetComponent(out MatchHud _))
                {
                    Undo.AddComponent<MatchHud>(director.gameObject);
                    added++;
                }
            }

            // The old corner readouts: speed, air time, last trick, controls. The bank they also
            // showed is on the new HUD.
            foreach (BoardDebugHud hud in Object.FindObjectsByType<BoardDebugHud>(FindObjectsSortMode.None))
            {
                GameObject go = hud.gameObject;

                if (go.GetComponents<Component>().Length <= 2)
                {
                    Undo.DestroyObjectImmediate(go);
                }
                else
                {
                    Undo.DestroyObjectImmediate(hud);
                }

                removed++;
            }

            if (added + removed > 0)
            {
                EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            }

            Debug.Log($"[50-50] Game UI ready. {EditorSceneManager.GetActiveScene().name}: HUD added {added}, " +
                      $"debug readouts removed {removed}. Save the scene to keep it.");
        }
    }
}
