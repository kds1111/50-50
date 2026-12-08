using System.Collections.Generic;
using System.Linq;
using FiftyFifty.Ball;
using FiftyFifty.Board;
using FiftyFifty.Scoring;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Audio;

namespace FiftyFifty.EditorTools
{
    /// <summary>
    /// Puts the punch feedback into the open scene:
    ///   - On every rider model (anything with a RiderAnimator): a RiderSwing with a punch and a
    ///     kick, plus the two swing layers in its Animator Controller, "Swing Arms" (masked to
    ///     torso, arms and head) and "Swing Body" (the whole model). Each layer has four swing
    ///     states playing empty placeholder clips that RiderSwing fills from its Moves list.
    ///   - On every player board: a PunchFeedback (reach ring, hit burst, swing sound slot).
    ///
    /// Fills only empty slots, so anything set by hand stays. The controller layers are rebuilt
    /// each run (they hold nothing tunable). Menu: 50-50 > Add Punch Feedback To Open Scene.
    /// Undoable for the scene; save the scene afterwards.
    /// </summary>
    public static class PunchFeedbackWiring
    {
        private const string ConfettiPath = "Assets/VFX/Confetti.mat";
        private const string MixerPath = "Assets/AudioMix/Game.mixer";

        // The second player's ring is drawn larger, so both rings show when both are in reach.
        private const float RingRadiusA = 0.75f;
        private const float RingRadiusB = 0.95f;

        [MenuItem("50-50/Add Punch Feedback To Open Scene")]
        public static void WireOpenScene()
        {
            if (AssetDatabase.LoadAssetAtPath<Material>(ConfettiPath) == null)
            {
                PortalWiring.WireOpenScene();
            }

            var confetti = AssetDatabase.LoadAssetAtPath<Material>(ConfettiPath);
            var mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>(MixerPath);
            AudioMixerGroup boardGroup = mixer == null ? null : System.Array.Find(mixer.FindMatchingGroups("Board"), g => g.name == "Board");

            var doneControllers = new HashSet<AnimatorController>();
            int riders = 0;

            foreach (RiderAnimator rider in Object.FindObjectsByType<RiderAnimator>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                var animator = rider.GetComponent<Animator>();
                var controller = animator.runtimeAnimatorController as AnimatorController;
                string modelPath = ModelOf(animator, controller);

                if (controller == null || string.IsNullOrEmpty(modelPath))
                {
                    Debug.LogWarning($"[50-50] Punch feedback: {rider.name} has no Animator Controller asset or model; skipped.", rider);
                    continue;
                }

                if (doneControllers.Add(controller))
                {
                    AddSwingLayers(controller, modelPath);
                }

                RiderSwing swing = rider.GetComponent<RiderSwing>();
                swing = swing != null ? swing : Undo.AddComponent<RiderSwing>(rider.gameObject);
                Undo.RecordObject(swing, "Add punch feedback");

                if (swing.Moves == null || swing.Moves.Length == 0)
                {
                    swing.Moves = new[]
                    {
                        new RiderSwing.Move { Clip = Clip(modelPath, "attack-melee-right"), ArmsOnly = true },
                        new RiderSwing.Move { Clip = Clip(modelPath, "attack-kick-right"), ArmsOnly = false },
                    };
                }

                EditorUtility.SetDirty(swing);
                riders++;
            }

            int players = 0;

            foreach (BoardController board in Object.FindObjectsByType<BoardController>(FindObjectsSortMode.None))
            {
                if (!board.TryGetComponent(out BallHandler _))
                {
                    continue;
                }

                bool added = !board.TryGetComponent(out PunchFeedback feedback);
                feedback = added ? Undo.AddComponent<PunchFeedback>(board.gameObject) : feedback;
                Undo.RecordObject(feedback, "Add punch feedback");

                if (added)
                {
                    bool sideB = board.TryGetComponent(out PlayerBank bank) && bank.Side == Side.B;
                    feedback.RingRadius = sideB ? RingRadiusB : RingRadiusA;
                }

                if (feedback.Material == null) feedback.Material = confetti;
                if (feedback.Output == null) feedback.Output = boardGroup;

                EditorUtility.SetDirty(feedback);
                players++;
            }

            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            Debug.Log($"[50-50] Punch feedback: swing on {riders} rider model(s), ring and burst on {players} board(s). Save the scene.");
        }

        /// <summary>
        /// Rebuilds the two swing layers in a rider's controller. Also called by the Kenney builder
        /// when it makes the controllers, so a rebuilt map keeps the swing.
        /// </summary>
        public static void AddSwingLayers(AnimatorController controller, string modelPath)
        {
            AnimationClip[] slots = SlotClips(modelPath);

            for (int i = controller.layers.Length - 1; i >= 0; i--)
            {
                string layerName = controller.layers[i].name;

                if (layerName == RiderSwing.ArmsLayer || layerName == RiderSwing.BodyLayer)
                {
                    controller.RemoveLayer(i);
                }
            }

            AddLayer(controller, RiderSwing.ArmsLayer, UpperBodyMask(modelPath), slots);
            AddLayer(controller, RiderSwing.BodyLayer, null, slots);
            EditorUtility.SetDirty(controller);
        }

        private static void AddLayer(AnimatorController controller, string layerName, AvatarMask mask, AnimationClip[] slots)
        {
            controller.AddLayer(layerName);
            AnimatorControllerLayer[] layers = controller.layers;
            int index = layers.Length - 1;

            layers[index].defaultWeight = 0f;
            layers[index].avatarMask = mask;
            layers[index].blendingMode = AnimatorLayerBlendingMode.Override;

            AnimatorStateMachine machine = layers[index].stateMachine;
            AnimatorState idle = machine.AddState("empty", new Vector3(300f, 0f, 0f));
            idle.writeDefaultValues = false;
            machine.defaultState = idle;

            for (int i = 0; i < slots.Length; i++)
            {
                AnimatorState swing = machine.AddState(RiderSwing.SlotState(i), new Vector3(300f, 60f * (i + 1), 0f));
                swing.motion = slots[i];
                swing.writeDefaultValues = false;
            }

            controller.layers = layers;
        }

        /// <summary>
        /// The empty placeholder clips the swing states play until RiderSwing swaps its moves in.
        /// One set for every model, saved beside the controllers.
        /// </summary>
        private static AnimationClip[] SlotClips(string modelPath)
        {
            string folder = System.IO.Path.GetDirectoryName(modelPath).Replace('\\', '/').Replace("/Models", "/Generated");
            var slots = new AnimationClip[RiderSwing.SlotCount];

            for (int i = 0; i < slots.Length; i++)
            {
                string path = $"{folder}/{RiderSwing.SlotClip(i)}.anim";
                slots[i] = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);

                if (slots[i] == null)
                {
                    slots[i] = new AnimationClip { name = RiderSwing.SlotClip(i) };
                    AssetDatabase.CreateAsset(slots[i], path);
                }
            }

            return slots;
        }

        /// <summary>
        /// A mask that lets the swing move the torso, arms and head but not the root or the legs,
        /// so the rider stays planted on the board. Saved beside the controllers.
        /// </summary>
        private static AvatarMask UpperBodyMask(string modelPath)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
            string path = System.IO.Path.GetDirectoryName(modelPath).Replace('\\', '/');
            path = path.Replace("/Models", "/Generated") + "/" + model.name + " Upper Body.mask";

            var mask = AssetDatabase.LoadAssetAtPath<AvatarMask>(path);

            if (mask == null)
            {
                mask = new AvatarMask();
                AssetDatabase.CreateAsset(mask, path);
            }

            mask.transformCount = 0;
            mask.AddTransformPath(model.transform, true);

            for (int i = 0; i < mask.transformCount; i++)
            {
                string bone = mask.GetTransformPath(i).Split('/').Last();
                mask.SetTransformActive(i, bone == "torso" || bone.StartsWith("arm") || bone == "head");
            }

            EditorUtility.SetDirty(mask);
            return mask;
        }

        /// <summary>
        /// The character model file the rider's clips come from. Kenney's riders have no Avatar,
        /// so this falls back to the file holding the controller's first clip.
        /// </summary>
        private static string ModelOf(Animator animator, AnimatorController controller)
        {
            if (animator.avatar != null)
            {
                return AssetDatabase.GetAssetPath(animator.avatar);
            }

            AnimationClip clip = controller != null
                ? controller.animationClips.FirstOrDefault(c => c != null && AssetDatabase.GetAssetPath(c).EndsWith(".fbx"))
                : null;

            return clip != null ? AssetDatabase.GetAssetPath(clip) : null;
        }

        private static AnimationClip Clip(string modelPath, string clipName)
        {
            return AssetDatabase.LoadAllAssetsAtPath(modelPath)
                .OfType<AnimationClip>()
                .FirstOrDefault(c => c.name == clipName || c.name.EndsWith("|" + clipName));
        }
    }
}
