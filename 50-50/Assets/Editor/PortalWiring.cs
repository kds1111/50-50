using FiftyFifty.Ball;
using FiftyFifty.Match;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Audio;

namespace FiftyFifty.EditorTools
{
    /// <summary>
    /// Makes the two goals in the open scene into a pair of portals, each the other's exit, with
    /// the swirl, the light, the flare and the confetti burst. Creates the two materials in
    /// Assets/VFX the first time. Fills only empty sound slots and empty mixer outputs, so a
    /// finished sound put in by hand is never replaced.
    ///
    /// Run it again at any time; it updates what is there. Menu: 50-50 > Make Goals Into Portals.
    /// Undoable; save the scene afterwards.
    /// </summary>
    public static class PortalWiring
    {
        private const string SwirlPath = "Assets/VFX/Portal Swirl.mat";
        private const string ConfettiPath = "Assets/VFX/Confetti.mat";
        private const string WhooshPath = "Assets/Audio_assets/Temp/TEMP Portal Whoosh.wav";
        private const string PopPath = "Assets/Audio_assets/Temp/TEMP Confetti Pop.wav";
        private const string MixerPath = "Assets/AudioMix/Game.mixer";

        [MenuItem("50-50/Make Goals Into Portals")]
        public static void WireOpenScene()
        {
            GoalTargetVolume[] goals = Object.FindObjectsByType<GoalTargetVolume>(FindObjectsSortMode.InstanceID);

            if (goals.Length != 2)
            {
                Debug.LogWarning($"[50-50] Portals: found {goals.Length} goals in the open scene; portals need exactly two.");
                return;
            }

            Material swirl = MaterialFor(SwirlPath, "FiftyFifty/Portal Swirl");
            Material confetti = MaterialFor(ConfettiPath, "FiftyFifty/Confetti");
            var whoosh = AssetDatabase.LoadAssetAtPath<AudioClip>(WhooshPath);
            var pop = AssetDatabase.LoadAssetAtPath<AudioClip>(PopPath);
            AudioMixerGroup match = MatchGroup();

            var portals = new GoalPortal[2];

            for (int i = 0; i < 2; i++)
            {
                GameObject go = goals[i].gameObject;
                // Explicit null checks, never ??: Unity's fake-null objects slip past ?? in the editor.
                portals[i] = go.GetComponent<GoalPortal>();
                portals[i] = portals[i] != null ? portals[i] : Undo.AddComponent<GoalPortal>(go);
                GoalBurst burst = go.GetComponent<GoalBurst>();
                burst = burst != null ? burst : Undo.AddComponent<GoalBurst>(go);

                Undo.RecordObject(portals[i], "Make goals into portals");
                Undo.RecordObject(burst, "Make goals into portals");

                if (portals[i].SwirlMaterial == null) portals[i].SwirlMaterial = swirl;
                if (burst.ConfettiMaterial == null) burst.ConfettiMaterial = confetti;

                if ((portals[i].TeleportClips == null || portals[i].TeleportClips.Length == 0) && whoosh != null)
                {
                    portals[i].TeleportClips = new[] { whoosh };
                }

                if ((burst.PopClips == null || burst.PopClips.Length == 0) && pop != null)
                {
                    burst.PopClips = new[] { pop };
                }

                if (portals[i].Output == null) portals[i].Output = match;
                if (burst.Output == null) burst.Output = match;
                EditorUtility.SetDirty(burst);
            }

            portals[0].Exit = portals[1];
            portals[1].Exit = portals[0];
            EditorUtility.SetDirty(portals[0]);
            EditorUtility.SetDirty(portals[1]);

            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            Debug.Log("[50-50] Portals: both goals are portals now, paired with each other. Save the scene to keep it.");
        }

        private static Material MaterialFor(string path, string shaderName)
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);

            if (material != null)
            {
                return material;
            }

            Shader shader = Shader.Find(shaderName);

            if (shader == null)
            {
                Debug.LogWarning($"[50-50] Portals: shader {shaderName} not found; is Assets/VFX imported?");
                return null;
            }

            material = new Material(shader);
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        private static AudioMixerGroup MatchGroup()
        {
            var mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>(MixerPath);
            return mixer == null ? null : System.Array.Find(mixer.FindMatchingGroups("Match"), g => g.name == "Match");
        }
    }
}
