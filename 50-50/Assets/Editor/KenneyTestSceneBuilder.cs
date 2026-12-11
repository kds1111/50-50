using System.Collections.Generic;
using System.Linq;
using FiftyFifty.Audio;
using FiftyFifty.Ball;
using FiftyFifty.Board;
using FiftyFifty.Board.Grinds;
using FiftyFifty.Match;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace FiftyFifty.EditorTools
{
    /// <summary>
    /// A test map dressed in Kenney's Mini Skate kit (CC0), to see what the game looks like with
    /// real art. A look test, not a replacement for the Arena.
    ///
    /// Built from a copy of Arena.unity, so everything tuned there comes along untouched: the
    /// board, ball, camera, match director, kickoff spots, goals and every sound. Only the terrain
    /// is thrown away and rebuilt from Kenney pieces, and the board and rider get Kenney models.
    /// Rebuild after tuning the Arena and the new tuning comes too. Arena.unity is never changed.
    ///
    /// The layout follows the Arena's rules: the same size and goals, rotationally symmetric,
    /// airtime at the sides rather than behind the goals. Quarter pipes line the side walls at
    /// mid-field, bowl corners and sides wrap the ends, and rails, a grind box, a kicker, a manual
    /// pad and stairs sit in the field.
    ///
    /// Grinds: Kenney's rails and grind box are meshes, and grinding reads box colliders, so each
    /// gets an invisible box along its grindable top. Curved rails are not grindable (lines are
    /// straight) and are left out.
    ///
    /// Player one rides as the skate boy and player two as the skate girl, animated from the
    /// board's state. The board is Kenney's skateboard with the wheels cut off, because it hovers.
    ///
    /// YOUR MAP. Once the dev has laid the map out by hand, 50-50 > Save Kenney Map As Prefab
    /// gathers every piece of terrain in the scene into Assets/Kenney/Kenney Map.prefab. From then
    /// on the build uses that prefab instead of the generated layout, so a rebuild is a fresh
    /// Arena copy plus the dev's map: new Arena tuning comes in, the layout is never lost. Edit
    /// the map in the scene, then Save Kenney Map As Prefab again to keep the edits.
    ///
    /// Menu: 50-50 > Build Kenney Test Scene. Writes Assets/Scenes/KenneyTest.unity.
    /// </summary>
    public static class KenneyTestSceneBuilder
    {
        private const string SourceScene = "Assets/Scenes/Arena.unity";
        private const string ScenePath = "Assets/Scenes/KenneyTest.unity";
        private const string Models = "Assets/Kenney/MiniSkate/Models/";
        private const string Generated = "Assets/Kenney/MiniSkate/Generated/";
        private const string MapPrefab = "Assets/Kenney/Kenney Map.prefab";
        private const string MapName = "Kenney Map";
        private const string MapMaterialFolder = "Assets/Kenney/MiniSkate/Generated/Map Materials";

        // The colours BuildFloorAndWalls paints with, for putting back lost materials.
        private static readonly Color WallColour = new(0.62f, 0.6f, 0.78f);
        private static readonly Color LineColour = new(0.93f, 0.42f, 0.2f);

        /// <summary>
        /// Metres per Kenney tile. Sets the size of every piece of terrain at once: at 4 a quarter
        /// pipe is 3.2 m tall, a low rail 1 m, a grind box 0.84 m.
        /// </summary>
        private const float Tile = 4f;

        /// <summary>The rider's height in metres. The greybox rider is about 1 m.</summary>
        private const float RiderHeight = 1.0f;

        /// <summary>Length of the board model in metres. The board's collider is 0.8 m.</summary>
        private const float DeckLength = 0.8f;

        /// <summary>
        /// Fraction of the skateboard's height below which its triangles are dropped: the wheels
        /// and trucks, so it reads as a hoverboard.
        /// </summary>
        private const float WheelCut = 0.53f;

        private static readonly string[] LoopingClips = { "skate", "skate-stand", "skate-air", "skate-grab", "idle" };

        private static Material _material;
        private static float _unit;

        private static float HalfWidth => ArenaSceneBuilder.HalfWidth;
        private static float HalfLength => ArenaSceneBuilder.HalfLength;

        [MenuItem("50-50/Build Kenney Test Scene")]
        public static void Build()
        {
            // The rebuild replaces the whole scene file, hand edits included, and they cannot be got
            // back: nothing in the trash, nothing in Unity's backup. Ask every time.
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) != null &&
                !EditorUtility.DisplayDialog(
                    "Replace the Kenney test scene?",
                    $"{ScenePath} already exists. Rebuilding throws it away and makes a fresh one " +
                    "from Arena" +
                    (AssetDatabase.LoadAssetAtPath<GameObject>(MapPrefab) != null
                        ? $" plus your map from {MapPrefab}. Map edits made in the scene since you " +
                          "last ran Save Kenney Map As Prefab are lost for good."
                        : ". There is no saved map prefab, so every change you made to the map by " +
                          "hand is lost for good. Run Save Kenney Map As Prefab first to keep it.") +
                    "\n\nAny board or other tuning done only in this scene is lost too.",
                    "Replace it", "Cancel"))
            {
                return;
            }

            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                return;
            }

            if (AssetDatabase.LoadAssetAtPath<GameObject>(Models + "floor-concrete.fbx") == null)
            {
                Debug.LogError($"[50-50] Kenney: no models in {Models}.");
                return;
            }

            if (!AssetDatabase.IsValidFolder(Generated.TrimEnd('/')))
            {
                AssetDatabase.CreateFolder("Assets/Kenney/MiniSkate", "Generated");
            }

            PrepareImports();
            _material = ColormapMaterial();
            _unit = UnitScale();
            Mesh deck = DeckMesh();
            RuntimeAnimatorController boyController = RiderController("character-skate-boy");
            RuntimeAnimatorController girlController = RiderController("character-skate-girl");

            Selection.objects = new Object[0];
            AssetDatabase.DeleteAsset(ScenePath);

            if (!AssetDatabase.CopyAsset(SourceScene, ScenePath))
            {
                Debug.LogError($"[50-50] Kenney: could not copy {SourceScene}.");
                return;
            }

            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

            StripTerrain(scene);

            var savedMap = AssetDatabase.LoadAssetAtPath<GameObject>(MapPrefab);

            if (savedMap != null)
            {
                PrefabUtility.InstantiatePrefab(savedMap, scene);
            }
            else
            {
                BuildFloorAndWalls();
                BuildLayout();
            }

            foreach (BoardController board in Object.FindObjectsByType<BoardController>(FindObjectsSortMode.None))
            {
                Reskin(board, deck, boyController, girlController);
            }

            foreach (MatchDirector director in Object.FindObjectsByType<MatchDirector>(FindObjectsSortMode.None))
            {
                // The tint recolours the greybox capsule, which is hidden here; the two
                // characters already tell the players apart.
                director.TintRidersBySide = false;
                EditorUtility.SetDirty(director);
            }

            PortalWiring.WireOpenScene();
            PowerUpWiring.WireOpenScene();
            PunchFeedbackWiring.WireOpenScene();
            DiveWiring.WireOpenScene();
            DiveWiring.WireAssist();
            QuarterPipeWiring.AddHelpers();
            AddToBuildSettings();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log($"[50-50] Kenney test scene written to {ScenePath}.");
        }

        // ------------------------------------------------------------------ imports

        /// <summary>
        /// The characters as Generic rigs with their skate clips looping, and the skateboard
        /// readable so its wheels can be cut off. Only reimports what changes.
        /// </summary>
        private static void PrepareImports()
        {
            foreach (string name in new[] { "character-skate-boy", "character-skate-girl" })
            {
                if (AssetImporter.GetAtPath(Models + name + ".fbx") is not ModelImporter importer)
                {
                    continue;
                }

                bool dirty = false;

                if (importer.animationType != ModelImporterAnimationType.Generic)
                {
                    importer.animationType = ModelImporterAnimationType.Generic;
                    importer.SaveAndReimport();
                }

                ModelImporterClipAnimation[] clips = importer.clipAnimations;

                if (clips == null || clips.Length == 0)
                {
                    clips = importer.defaultClipAnimations;
                    dirty = clips.Length > 0;
                }

                foreach (ModelImporterClipAnimation clip in clips)
                {
                    bool loop = LoopingClips.Contains(StateName(clip.name));

                    if (clip.loopTime != loop)
                    {
                        clip.loopTime = loop;
                        dirty = true;
                    }
                }

                if (dirty)
                {
                    importer.clipAnimations = clips;
                    importer.SaveAndReimport();
                }
            }

            if (AssetImporter.GetAtPath(Models + "skateboard.fbx") is ModelImporter board && !board.isReadable)
            {
                board.isReadable = true;
                board.SaveAndReimport();
            }
        }

        /// <summary>One material for the whole kit: every Kenney model samples the same palette texture.</summary>
        private static Material ColormapMaterial()
        {
            string path = Generated + "Kenney Colormap.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);

            if (material == null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, path);
            }

            material.mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(Models + "Textures/colormap.png");

            if (material.HasProperty("_Smoothness"))
            {
                material.SetFloat("_Smoothness", 0.15f);
            }

            EditorUtility.SetDirty(material);
            return material;
        }

        /// <summary>
        /// Scale that makes one Kenney tile one metre, whatever unit the FBX importer chose. The
        /// concrete floor is exactly one tile square.
        /// </summary>
        private static float UnitScale()
        {
            GameObject floor = Spawn("floor-concrete");
            float size = Measure(floor).size.x;
            Object.DestroyImmediate(floor);
            return size > 0.0001f ? 1f / size : 1f;
        }

        /// <summary>The skateboard with every triangle under the wheel cut removed, baked upright.</summary>
        private static Mesh DeckMesh()
        {
            GameObject board = Spawn("skateboard");
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var triangles = new List<int>();

            foreach (MeshFilter filter in board.GetComponentsInChildren<MeshFilter>())
            {
                Mesh source = filter.sharedMesh;
                int first = vertices.Count;
                Vector3[] v = source.vertices;
                Vector3[] n = source.normals;
                Vector2[] uv = source.uv;

                for (int i = 0; i < v.Length; i++)
                {
                    vertices.Add(filter.transform.TransformPoint(v[i]) * _unit);
                    normals.Add(i < n.Length ? filter.transform.TransformDirection(n[i]) : Vector3.up);
                    uvs.Add(i < uv.Length ? uv[i] : Vector2.zero);
                }

                for (int s = 0; s < source.subMeshCount; s++)
                {
                    triangles.AddRange(source.GetTriangles(s).Select(t => t + first));
                }
            }

            Object.DestroyImmediate(board);

            float minY = vertices.Min(p => p.y);
            float maxY = vertices.Max(p => p.y);
            float cut = minY + ((maxY - minY) * WheelCut);
            var kept = new List<int>();

            for (int i = 0; i < triangles.Count; i += 3)
            {
                if (vertices[triangles[i]].y >= cut && vertices[triangles[i + 1]].y >= cut && vertices[triangles[i + 2]].y >= cut)
                {
                    kept.Add(triangles[i]);
                    kept.Add(triangles[i + 1]);
                    kept.Add(triangles[i + 2]);
                }
            }

            var mesh = new Mesh { name = "skateboard-deck" };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(kept, 0);
            mesh.RecalculateBounds();

            string path = Generated + "skateboard-deck.asset";
            AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(mesh, path);
            return mesh;
        }

        /// <summary>An Animator Controller with one state per clip in the character's FBX, named after the clip.</summary>
        private static RuntimeAnimatorController RiderController(string model)
        {
            string path = Generated + model + ".controller";
            AssetDatabase.DeleteAsset(path);
            AnimatorController controller = AnimatorController.CreateAnimatorControllerAtPath(path);
            AnimatorStateMachine machine = controller.layers[0].stateMachine;

            IEnumerable<AnimationClip> clips = AssetDatabase.LoadAllAssetsAtPath(Models + model + ".fbx")
                .OfType<AnimationClip>()
                .Where(c => !c.name.StartsWith("__preview__"));

            int row = 0;

            foreach (AnimationClip clip in clips)
            {
                AnimatorState state = machine.AddState(StateName(clip.name), new Vector3(300f, row++ * 60f, 0f));
                state.motion = clip;

                if (state.name == "skate-stand")
                {
                    machine.defaultState = state;
                }
            }

            if (row == 0)
            {
                Debug.LogWarning($"[50-50] Kenney: no animation clips found in {model}.fbx; the rider will not move.");
            }

            PunchFeedbackWiring.AddSwingLayers(controller, Models + model + ".fbx");
            return controller;
        }

        /// <summary>A take named "Armature|skate" or "skate" is the state "skate".</summary>
        private static string StateName(string clipName)
        {
            int bar = clipName.LastIndexOf('|');
            return bar >= 0 ? clipName.Substring(bar + 1) : clipName;
        }

        // ------------------------------------------------------------------ scene

        /// <summary>
        /// Throws away every root object that is not gameplay: the greybox floor, walls, ramps,
        /// rails and safe points. Boards, ball, cameras, lights, goals, the match and the audio
        /// stay as the Arena has them.
        /// </summary>
        private static void StripTerrain(UnityEngine.SceneManagement.Scene scene)
        {
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                if (!IsGameplay(root))
                {
                    Object.DestroyImmediate(root);
                }
            }
        }

        /// <summary>
        /// Saves every piece of terrain in the open scene, everything that is not gameplay, as
        /// the map prefab Build Kenney Test Scene uses. Loose pieces are gathered under one
        /// "Kenney Map" object first; run it again after editing and the edits are saved into the
        /// prefab.
        /// </summary>
        [MenuItem("50-50/Save Kenney Map As Prefab")]
        public static void SaveMap()
        {
            var scene = EditorSceneManager.GetActiveScene();

            if (scene.path != ScenePath && !EditorUtility.DisplayDialog(
                    "Save this scene's map?",
                    $"The open scene is {scene.name}, not the Kenney test scene. Save its terrain as " +
                    "the Kenney map anyway?",
                    "Save it", "Cancel"))
            {
                return;
            }

            GameObject map = scene.GetRootGameObjects().FirstOrDefault(r => r.name == MapName);

            if (map == null)
            {
                map = new GameObject(MapName);
                Undo.RegisterCreatedObjectUndo(map, "Gather Kenney map");
            }

            int gathered = 0;

            foreach (GameObject root in scene.GetRootGameObjects())
            {
                if (root != map && !IsGameplay(root))
                {
                    Undo.SetTransformParent(root.transform, map.transform, "Gather Kenney map");
                    gathered++;
                }
            }

            int persisted = PersistSceneMaterials(map);

            bool isOurs = PrefabUtility.IsPartOfPrefabInstance(map) &&
                          PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(map) == MapPrefab;

            if (isOurs)
            {
                PrefabUtility.ApplyPrefabInstance(map, InteractionMode.UserAction);
            }
            else
            {
                if (AssetDatabase.LoadAssetAtPath<GameObject>(MapPrefab) != null && !EditorUtility.DisplayDialog(
                        "Replace the saved map?",
                        $"{MapPrefab} already holds a map. Replace it with this scene's?",
                        "Replace it", "Cancel"))
                {
                    return;
                }

                PrefabUtility.SaveAsPrefabAssetAndConnect(map, MapPrefab, InteractionMode.UserAction);
            }

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log($"[50-50] Kenney map saved to {MapPrefab} ({gathered} loose piece(s) gathered, " +
                      $"{persisted} scene-only material(s) saved as assets). Commit it to keep it safe.");
        }

        /// <summary>
        /// A material made in code (GreyboxParts.Paint) lives only inside the scene. A prefab
        /// cannot point at it, so saving the map stored those slots empty and the walls and
        /// halfway line rendered pink once a rebuild dropped the scene's own copy (2026-12-10).
        /// This saves each one as an asset first, so the prefab keeps it.
        /// </summary>
        private static int PersistSceneMaterials(GameObject map)
        {
            int saved = 0;

            foreach (Renderer renderer in map.GetComponentsInChildren<Renderer>(true))
            {
                Material[] materials = renderer.sharedMaterials;
                bool changed = false;

                for (int i = 0; i < materials.Length; i++)
                {
                    if (materials[i] == null || AssetDatabase.Contains(materials[i]))
                    {
                        continue;
                    }

                    EnsureFolder(MapMaterialFolder);
                    string path = AssetDatabase.GenerateUniqueAssetPath($"{MapMaterialFolder}/{renderer.name}.mat");
                    AssetDatabase.CreateAsset(materials[i], path);
                    changed = true;
                    saved++;
                }

                if (changed)
                {
                    Undo.RecordObject(renderer, "Save map materials");
                    renderer.sharedMaterials = materials;
                }
            }

            if (saved > 0)
            {
                AssetDatabase.SaveAssets();
            }

            return saved;
        }

        /// <summary>
        /// Puts back the materials the saved map lost: every visible renderer in the map prefab
        /// with an empty material slot gets the wall colour, or the line colour for the halfway
        /// line, as a saved asset. Fixes the pink walls. Menu: 50-50 > Repair Kenney Map Materials.
        /// </summary>
        [MenuItem("50-50/Repair Kenney Map Materials")]
        public static void RepairMapMaterials()
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(MapPrefab) == null)
            {
                Debug.LogWarning($"[50-50] No map prefab at {MapPrefab}.");
                return;
            }

            GameObject root = PrefabUtility.LoadPrefabContents(MapPrefab);
            int repaired = 0;

            try
            {
                foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(true))
                {
                    if (!renderer.enabled)
                    {
                        continue;
                    }

                    Material[] materials = renderer.sharedMaterials;
                    bool changed = false;

                    for (int i = 0; i < materials.Length; i++)
                    {
                        if (materials[i] != null)
                        {
                            continue;
                        }

                        bool line = renderer.name.Contains("Line");
                        materials[i] = ColourMaterial(line ? "Halfway Line" : "Wall", line ? LineColour : WallColour);
                        changed = true;
                    }

                    if (changed)
                    {
                        renderer.sharedMaterials = materials;
                        repaired++;
                    }
                }

                if (repaired > 0)
                {
                    PrefabUtility.SaveAsPrefabAsset(root, MapPrefab);
                }
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }

            Debug.Log($"[50-50] Kenney map: {repaired} renderer(s) given back a material. Commit the prefab and Map Materials folder.");
        }

        private static Material ColourMaterial(string name, Color colour)
        {
            string path = $"{MapMaterialFolder}/{name}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);

            if (material != null)
            {
                return material;
            }

            EnsureFolder(MapMaterialFolder);
            Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            material = new Material(shader) { color = colour };
            AssetDatabase.CreateAsset(material, path);
            AssetDatabase.SaveAssets();
            return material;
        }

        private static void EnsureFolder(string folder)
        {
            if (AssetDatabase.IsValidFolder(folder))
            {
                return;
            }

            int slash = folder.LastIndexOf('/');
            string parent = folder.Substring(0, slash);
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, folder.Substring(slash + 1));
        }

        /// <summary>
        /// Boards, ball, cameras, lights, goals, kickoff spots, the match and the audio. Everything
        /// else at the root of the scene is map.
        /// </summary>
        internal static bool IsGameplay(GameObject root)
        {
            return
                    root.GetComponentInChildren<BoardController>(true) != null ||
                    root.GetComponentInChildren<BallController>(true) != null ||
                    root.GetComponentInChildren<MatchDirector>(true) != null ||
                    root.GetComponentInChildren<KickoffSpot>(true) != null ||
                    root.GetComponentInChildren<GoalTargetVolume>(true) != null ||
                    root.GetComponentInChildren<UnityEngine.Camera>(true) != null ||
                    root.GetComponentInChildren<Light>(true) != null ||
                    root.GetComponentInChildren<SplitScreenAudio>(true) != null ||
                    root.GetComponentInChildren<GameMusic>(true) != null ||
                    root.GetComponentInChildren<BoardDebugHud>(true) != null;
        }

        private static void BuildFloorAndWalls()
        {
            var terrain = new GameObject("Kenney Terrain").transform;

            // One flat collider for the whole floor, so no seam between tiles can catch a board.
            GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.name = "Floor Collider";
            floor.transform.SetParent(terrain);
            floor.transform.localScale = new Vector3(HalfWidth * 2f, 1f, HalfLength * 2f);
            floor.transform.position = new Vector3(0f, -0.5f, 0f);
            floor.GetComponent<Renderer>().enabled = false;

            // The look: Kenney's concrete tile stretched over the floor. The texture is a palette
            // of flat colours, so stretching it does not blur anything.
            GameObject look = Spawn("floor-concrete");
            look.name = "Floor";
            look.transform.SetParent(terrain);
            look.transform.position = new Vector3(0f, 0.001f, 0f);
            look.transform.localScale = new Vector3(HalfWidth * 2f * _unit, _unit, HalfLength * 2f * _unit);

            GameObject line = GameObject.CreatePrimitive(PrimitiveType.Cube);
            line.name = "Halfway Line";
            line.transform.SetParent(terrain);
            line.transform.localScale = new Vector3(HalfWidth * 2f, 0.02f, 0.4f);
            line.transform.position = new Vector3(0f, 0.012f, 0f);
            Object.DestroyImmediate(line.GetComponent<BoxCollider>());
            GreyboxParts.Paint(line, new Color(0.93f, 0.42f, 0.2f));

            const float thickness = 1f;
            float height = ArenaSceneBuilder.WallHeight;
            float y = height * 0.5f;
            var wallColour = new Color(0.62f, 0.6f, 0.78f);

            Wall(terrain, new Vector3(0f, y, HalfLength + (thickness * 0.5f)), new Vector3(HalfWidth * 2f, height, thickness), "Wall +Z", wallColour);
            Wall(terrain, new Vector3(0f, y, -(HalfLength + (thickness * 0.5f))), new Vector3(HalfWidth * 2f, height, thickness), "Wall -Z", wallColour);
            Wall(terrain, new Vector3(HalfWidth + (thickness * 0.5f), y, 0f), new Vector3(thickness, height, HalfLength * 2f), "Wall +X", wallColour);
            Wall(terrain, new Vector3(-(HalfWidth + (thickness * 0.5f)), y, 0f), new Vector3(thickness, height, HalfLength * 2f), "Wall -X", wallColour);
        }

        private static void Wall(Transform parent, Vector3 position, Vector3 size, string name, Color colour)
        {
            GameObject wall = ArenaParts.CreateWall(position, size, name);
            wall.transform.SetParent(parent);
            GreyboxParts.Paint(wall, colour);
        }

        /// <summary>Half the map. <see cref="Place"/> puts every piece in again, turned 180 degrees about the centre.</summary>
        private static void BuildLayout()
        {
            float side = HalfWidth - (Tile * 0.5f);
            float end = HalfLength - (Tile * 0.5f);

            // The airtime, at the sides at mid-field: a run of tall quarter pipes on one wall, a
            // shorter run of low ones on the other, so there is a big trick and a small one.
            for (int i = 0; i < 3; i++)
            {
                Place(p => Transition("half-pipe", p, Vector3.right, "Quarter Pipe"), new Vector3(side, 0f, 6f + (i * Tile)));
            }

            for (int i = 0; i < 2; i++)
            {
                Place(p => Transition("half-pipe-low", p, Vector3.left, "Quarter Pipe Low"), new Vector3(-side, 0f, 22f + (i * Tile)));
            }

            // The ends: a bowl corner in each corner and bowl sides between it and the goal, so
            // a ball in the corner rolls back out and a rider can carve round.
            Place(p => Transition("bowl-corner-inner", p, new Vector3(1f, 0f, 1f), "Bowl Corner"), new Vector3(side, 0f, end));
            Place(p => Transition("bowl-corner-inner", p, new Vector3(-1f, 0f, 1f), "Bowl Corner"), new Vector3(-side, 0f, end));

            for (int i = 1; i <= 2; i++)
            {
                Place(p => Transition("bowl-side", p, Vector3.forward, "Bowl Side"), new Vector3(side - (i * Tile), 0f, end));
                Place(p => Transition("bowl-side", p, Vector3.forward, "Bowl Side"), new Vector3(-side + (i * Tile), 0f, end));
            }

            // A kicker pointing at the goal: a shortcut, not the whole game.
            Place(p => Transition("ramp", p, Vector3.forward, "Kicker"), new Vector3(6f, 0f, 26f));

            // Street: a grind box, a low rail, a manual pad, stairs.
            Place(p => GrindBox(p, 2), new Vector3(-8f, 0f, 14f));
            Place(p => Rail(p, 2), new Vector3(-2f, 0f, 34f));
            Place(p => Solid("obstacle-box", p, "Manual Pad"), new Vector3(10f, 0f, 20f));
            Place(p => Transition("steps", p, Vector3.forward, "Stairs"), new Vector3(13f, 0f, 31f));

            // Things to hit. The car is the wall-crash test.
            Place(p => Solid("vehicle", p, "Car"), new Vector3(-14f, 0f, 38f));
            Place(p => Solid("benches", p, "Benches"), new Vector3(side, 0f, 30f));
            Place(p => Solid("pallet", p, "Pallet"), new Vector3(-7f, 0f, 41f));

            // Bail recovery, spread so nowhere is far from one.
            Place(p => GreyboxParts.CreateSafePoint(p), new Vector3(0f, 0.4f, 24f));
            Place(p => GreyboxParts.CreateSafePoint(p), new Vector3(12f, 0.4f, 8f));
            Place(p => GreyboxParts.CreateSafePoint(p), new Vector3(-12f, 0.4f, 4f));
            Place(p => GreyboxParts.CreateSafePoint(p), new Vector3(6f, 0.4f, 38f));
        }

        /// <summary>Place a piece, then its 180-degree twin.</summary>
        private static void Place(System.Func<Vector3, GameObject> create, Vector3 position)
        {
            create(position);

            GameObject twin = create(new Vector3(-position.x, position.y, -position.z));
            twin.transform.rotation = Quaternion.Euler(0f, 180f, 0f) * twin.transform.rotation;
            twin.name += " (B)";
        }

        // ------------------------------------------------------------------ pieces

        /// <summary>A piece scaled to the map, painted, solid to the board.</summary>
        private static GameObject Piece(string model, Vector3 position, string name)
        {
            GameObject piece = Spawn(model);
            piece.name = name;
            piece.transform.position = position;
            piece.transform.localScale = Vector3.one * (Tile * _unit);
            return piece;
        }

        /// <summary>Something to ride up: turned so its high side faces <paramref name="highSide"/>. Collides as its mesh.</summary>
        private static GameObject Transition(string model, Vector3 position, Vector3 highSide, string name)
        {
            GameObject piece = Piece(model, position, name);
            FaceHighSide(piece, highSide);
            AddMeshColliders(piece);
            return piece;
        }

        /// <summary>A block, collides as its bounding box so nothing snags on detail.</summary>
        private static GameObject Solid(string model, Vector3 position, string name)
        {
            GameObject piece = Piece(model, position, name);
            AddBoundsCollider(piece, "Collider");
            return piece;
        }

        /// <summary>Kenney's grind box, <paramref name="tiles"/> long down Z, grindable along both top edges.</summary>
        private static GameObject GrindBox(Vector3 position, int tiles)
        {
            var root = new GameObject("Grind Box");
            root.transform.position = position;

            for (int i = 0; i < tiles; i++)
            {
                GameObject piece = Piece("obstacle-box-grind", position + Along(i, tiles), "obstacle-box-grind");
                AlignLongToZ(piece);
                piece.transform.SetParent(root.transform);
            }

            // Named Ledge so Wire Grinds recognises it; wide enough for one line per long edge.
            GameObject ledge = AddBoundsCollider(root, "Ledge");
            ledge.AddComponent<GrindRail>();
            return root;
        }

        /// <summary>Kenney's low rail, <paramref name="tiles"/> long down Z. Grinds along a bar at its top.</summary>
        private static GameObject Rail(Vector3 position, int tiles)
        {
            var root = new GameObject("Rail");
            root.transform.position = position;

            for (int i = 0; i < tiles; i++)
            {
                GameObject piece = Piece("rail-low", position + Along(i, tiles), "rail-low");
                AlignLongToZ(piece);
                AddMeshColliders(piece);
                piece.transform.SetParent(root.transform);
            }

            Bounds bounds = Measure(root);
            const float bar = 0.12f;

            var barGo = new GameObject("Bar");
            barGo.transform.SetParent(root.transform);
            barGo.transform.position = new Vector3(bounds.center.x, bounds.max.y - (bar * 0.5f), bounds.center.z);
            barGo.AddComponent<BoxCollider>().size = new Vector3(bar, bar, bounds.size.z);
            barGo.AddComponent<GrindRail>();
            return root;
        }

        private static Vector3 Along(int i, int tiles) => new(0f, 0f, (i - ((tiles - 1) * 0.5f)) * Tile);

        // ------------------------------------------------------------------ board and rider

        private static void Reskin(BoardController board, Mesh deck, RuntimeAnimatorController boy, RuntimeAnimatorController girl)
        {
            Transform root = board.transform;
            Transform mesh = board.DeckVisual != null ? board.DeckVisual : root.Find("BoardMesh");

            // Hide the greybox deck and stripe; the orange nose marker stays, because which way
            // round the board is cannot be read in the air without it.
            Hide(mesh, "Deck");
            Hide(mesh, "GripStripe");

            // The rider capsule keeps its collider: the ball and other boards still hit it.
            Hide(root, "Rider");

            if (mesh != null)
            {
                var deckGo = new GameObject("Kenney Deck");
                deckGo.transform.SetParent(mesh, false);
                deckGo.AddComponent<MeshFilter>().sharedMesh = deck;
                deckGo.AddComponent<MeshRenderer>().sharedMaterial = _material;

                Bounds b = deck.bounds;
                bool longX = b.size.x > b.size.z;
                float scale = DeckLength / Mathf.Max(0.0001f, longX ? b.size.x : b.size.z);
                deckGo.transform.localScale = Vector3.one * scale;
                deckGo.transform.localRotation = longX ? Quaternion.Euler(0f, 90f, 0f) : Quaternion.identity;

                // Deck top level with the greybox deck's top.
                deckGo.transform.localPosition = new Vector3(0f, 0.025f - (b.max.y * scale), 0f);
            }

            var riders = new GameObject("Kenney Riders");
            riders.transform.SetParent(root, false);

            GameObject one = Rider("character-skate-boy", riders.transform, boy, "P1 Skate Boy");
            GameObject two = Rider("character-skate-girl", riders.transform, girl, "P2 Skate Girl");
            two.SetActive(false);

            if (!root.TryGetComponent(out RiderSkin skin))
            {
                skin = root.gameObject.AddComponent<RiderSkin>();
            }

            skin.Models = new[] { one, two };
            EditorUtility.SetDirty(board.gameObject);
        }

        private static GameObject Rider(string model, Transform parent, RuntimeAnimatorController controller, string name)
        {
            GameObject rider = Spawn(model);
            rider.name = name;
            rider.transform.SetParent(parent, false);

            float height = Measure(rider).size.y;
            rider.transform.localScale = Vector3.one * (RiderHeight / Mathf.Max(0.0001f, height));
            rider.transform.localPosition = new Vector3(0f, 0.025f, 0f);
            Paint(rider);

            if (!rider.TryGetComponent(out Animator animator))
            {
                animator = rider.AddComponent<Animator>();
            }

            animator.runtimeAnimatorController = controller;
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;

            if (animator.avatar == null)
            {
                animator.avatar = AssetDatabase.LoadAllAssetsAtPath(Models + model + ".fbx").OfType<Avatar>().FirstOrDefault();
            }

            rider.AddComponent<RiderAnimator>();
            return rider;
        }

        private static void Hide(Transform parent, string child)
        {
            Transform target = parent != null ? parent.Find(child) : null;

            if (target == null)
            {
                return;
            }

            foreach (Renderer renderer in target.GetComponentsInChildren<Renderer>(true))
            {
                renderer.enabled = false;
            }
        }

        // ------------------------------------------------------------------ helpers

        private static GameObject Spawn(string model)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Models + model + ".fbx");
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            Paint(go);
            return go;
        }

        private static void Paint(GameObject go)
        {
            if (_material == null)
            {
                return;
            }

            foreach (Renderer renderer in go.GetComponentsInChildren<Renderer>(true))
            {
                renderer.sharedMaterials = Enumerable.Repeat(_material, Mathf.Max(1, renderer.sharedMaterials.Length)).ToArray();
            }
        }

        private static Bounds Measure(GameObject go)
        {
            Renderer[] renderers = go.GetComponentsInChildren<Renderer>();

            if (renderers.Length == 0)
            {
                return new Bounds(go.transform.position, Vector3.zero);
            }

            Bounds bounds = renderers[0].bounds;

            foreach (Renderer renderer in renderers)
            {
                bounds.Encapsulate(renderer.bounds);
            }

            return bounds;
        }

        /// <summary>
        /// Turns a ramp-like piece about its pivot so its high side faces the given direction.
        /// Works from the mesh itself, so it does not matter which way Kenney modelled it.
        /// </summary>
        private static void FaceHighSide(GameObject piece, Vector3 want)
        {
            var points = new List<Vector3>();

            foreach (MeshFilter filter in piece.GetComponentsInChildren<MeshFilter>())
            {
                points.AddRange(filter.sharedMesh.vertices.Select(filter.transform.TransformPoint));
            }

            if (points.Count == 0)
            {
                return;
            }

            // From the middle of its lowest points to the middle of its highest. Either alone can
            // sit dead centre (a bowl corner's high rim is an L round two edges), the pair cannot.
            float minY = points.Min(p => p.y);
            float maxY = points.Max(p => p.y);
            float band = (maxY - minY) * 0.12f;
            Vector3 high = Centroid(points.Where(p => p.y >= maxY - band));
            Vector3 low = Centroid(points.Where(p => p.y <= minY + band));
            Vector3 have = high - low;
            have.y = 0f;
            want.y = 0f;

            if (have.sqrMagnitude < 0.0001f || want.sqrMagnitude < 0.0001f)
            {
                return;
            }

            float angle = Mathf.Round(Vector3.SignedAngle(have, want, Vector3.up) / 90f) * 90f;
            piece.transform.RotateAround(piece.transform.position, Vector3.up, angle);
        }

        private static Vector3 Centroid(IEnumerable<Vector3> points)
        {
            Vector3 sum = Vector3.zero;
            int count = 0;

            foreach (Vector3 p in points)
            {
                sum += p;
                count++;
            }

            return count > 0 ? sum / count : Vector3.zero;
        }

        private static void AlignLongToZ(GameObject piece)
        {
            Bounds b = Measure(piece);

            if (b.size.x > b.size.z)
            {
                piece.transform.RotateAround(piece.transform.position, Vector3.up, 90f);
            }
        }

        private static void AddMeshColliders(GameObject piece)
        {
            foreach (MeshFilter filter in piece.GetComponentsInChildren<MeshFilter>())
            {
                filter.gameObject.AddComponent<MeshCollider>().sharedMesh = filter.sharedMesh;
            }
        }

        /// <summary>A child box collider around everything the object draws, axis-aligned.</summary>
        private static GameObject AddBoundsCollider(GameObject piece, string name)
        {
            Bounds bounds = Measure(piece);
            var go = new GameObject(name);
            go.transform.SetParent(piece.transform);
            go.transform.SetPositionAndRotation(bounds.center, Quaternion.identity);
            go.transform.localScale = Vector3.one;

            // Size in the child's local space, which carries the parent's scale.
            Vector3 lossy = go.transform.lossyScale;
            go.AddComponent<BoxCollider>().size = new Vector3(
                bounds.size.x / Mathf.Max(0.0001f, lossy.x),
                bounds.size.y / Mathf.Max(0.0001f, lossy.y),
                bounds.size.z / Mathf.Max(0.0001f, lossy.z));
            return go;
        }

        private static void AddToBuildSettings()
        {
            EditorBuildSettingsScene[] scenes = EditorBuildSettings.scenes;

            if (scenes.Any(s => s.path == ScenePath))
            {
                return;
            }

            EditorBuildSettings.scenes = scenes.Append(new EditorBuildSettingsScene(ScenePath, true)).ToArray();
        }
    }
}
