using System.Collections.Generic;
using System.Linq;
using FiftyFifty.Match;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace FiftyFifty.EditorTools
{
    /// <summary>
    /// The start menu scene: a camera and a StartMenu, nothing else. The menu draws itself.
    ///
    /// Also puts the menu first in Build Settings and the arena second — SceneManager can only
    /// load a scene that is listed there, in the editor as much as in a build. Anything else
    /// already listed is kept, after those two.
    ///
    /// Menu: 50-50 > Rebuild Start Menu Scene. A rebuild resets the StartMenu's tuned values.
    /// </summary>
    public static class StartMenuSceneBuilder
    {
        private const string ScenePath = "Assets/Scenes/StartMenu.unity";
        private const string ArenaPath = "Assets/Scenes/Arena.unity";

        [MenuItem("50-50/Rebuild Start Menu Scene")]
        public static void Build()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                return;
            }

            Selection.objects = new Object[0];

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var cameraGo = new GameObject("Main Camera") { tag = "MainCamera" };
            var cam = cameraGo.AddComponent<UnityEngine.Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.08f, 0.09f, 0.12f);
            cameraGo.AddComponent<AudioListener>();

            new GameObject("Start Menu").AddComponent<StartMenu>();

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, ScenePath);

            AddToBuildSettings();

            Debug.Log($"[50-50] Start menu written to {ScenePath}, and listed first in Build Settings " +
                      "with the arena second. Open it and press Play.");
        }

        private static void AddToBuildSettings()
        {
            var scenes = new List<EditorBuildSettingsScene>
            {
                new(ScenePath, true),
                new(ArenaPath, true),
            };

            scenes.AddRange(EditorBuildSettings.scenes.Where(s => s.path != ScenePath && s.path != ArenaPath));
            EditorBuildSettings.scenes = scenes.ToArray();
        }
    }
}
