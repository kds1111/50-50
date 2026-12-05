using System.Linq;
using FiftyFifty.Audio;
using FiftyFifty.Ball;
using FiftyFifty.Match;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace FiftyFifty.EditorTools
{
    /// <summary>
    /// Fills every empty sound slot in the open scene with a stand-in, so the whole game can be
    /// heard at once before the real sounds exist. Runs Add Audio To Open Scene first.
    ///
    /// The dev's finished sounds go in first, and win over any TEMP clip already in their slot:
    /// a finished sound is never displaced by a stand-in. Then stand-ins fill whatever is still
    /// empty. Any other clip you placed is never replaced.
    ///
    /// The stand-ins are in Assets/Audio_assets/Temp (synthesised, named TEMP ...) and
    /// Assets/Audio_assets/Candidates (from the dev's own sound drop). Undoable.
    ///
    /// Menu: 50-50 > Fill Empty Sound Slots With Temp Sounds. Run it in each scene, then save.
    /// </summary>
    public static class TempSoundWiring
    {
        private const string Root = "Assets/Audio_assets/";
        private const string Temp = Root + "Temp/TEMP ";
        private const string Candidates = Root + "Candidates/";
        private const string MusicTrack = Root + "Music/french touch track 118bpm Eb min.wav";

        private static int _filled;
        private static int _missing;

        [MenuItem("50-50/Fill Empty Sound Slots With Temp Sounds")]
        public static void Fill()
        {
            AudioRigSetup.Add();
            StreamMusic();

            _filled = 0;
            _missing = 0;

            foreach (GameMusic music in Object.FindObjectsByType<GameMusic>(FindObjectsSortMode.None))
            {
                Edit(music, so => One(so, "Track", MusicTrack));
            }

            foreach (BoardAudio board in Object.FindObjectsByType<BoardAudio>(FindObjectsSortMode.None))
            {
                Edit(board, so =>
                {
                    // Finished first. The idle hover file in the moving slot is moved to its own.
                    FinishedOne(so, "HoverIdleLoop", Root + "hover_LOOP.wav");
                    FinishedOne(so, "HoverMoveLoop", Root + "moving hover_LOOP.wav", Root + "hover_LOOP.wav");
                    FinishedMany(so, "HoverStartClips", Root + "Sci Fi Woosh Whoosh.wav");
                    FinishedOne(so, "GrindLoop", Root + "Grind loop.wav");
                    FinishedMany(so, "PopClips", Folder(Root + "Jump"));
                    FinishedMany(so, "TrickLandedClips", Folder(Root + "Landed"));
                    FinishedMany(so, "BailClips", Folder(Root + "Failed land"));

                    One(so, "HoverIdleLoop", Temp + "Hover Idle Loop.wav");
                    Many(so, "HoverStartClips", Root + "Sci Fi Woosh Whoosh.wav");
                    One(so, "SlideLoop", Temp + "Slide Loop.wav");
                    Many(so, "LandClips", Temp + "Land 1.wav", Temp + "Land 2.wav", Temp + "Land 3.wav");
                    Many(so, "GrindStartClips", Temp + "Grind Lock On 1.wav", Temp + "Grind Lock On 2.wav");
                    Many(so, "CrashClips", Temp + "Wall Crash 1.wav", Temp + "Wall Crash 2.wav", Temp + "Wall Crash 3.wav");
                    Many(so, "BumpClips", Temp + "Player Bump 1.wav", Temp + "Player Bump 2.wav", Temp + "Player Bump 3.wav");
                });
            }

            foreach (BankAudio bank in Object.FindObjectsByType<BankAudio>(FindObjectsSortMode.None))
            {
                Edit(bank, so =>
                {
                    Many(so, "CreditedClips", Candidates + "Magic Mystical Shimmer Spell.wav");
                    Many(so, "CementedClips", Candidates + "Accent Shimmer Bell Sound.wav");
                    Many(so, "ForfeitedClips", Temp + "Bank Lost.wav");
                });
            }

            foreach (MatchAudio match in Object.FindObjectsByType<MatchAudio>(FindObjectsSortMode.None))
            {
                Edit(match, so =>
                {
                    One(so, "CountdownTick", Temp + "Countdown Tick.wav");
                    One(so, "Go", Temp + "Kickoff Whistle.wav");
                    One(so, "Goal", Temp + "Goal Horn And Crowd.wav");
                    One(so, "FullTime", Temp + "Full Time Whistle.wav");
                });
            }

            foreach (BallController ball in Object.FindObjectsByType<BallController>(FindObjectsSortMode.None))
            {
                Edit(ball, so =>
                {
                    Many(so, "GrabClips", Temp + "Ball Grab.wav");
                    Many(so, "ReleaseClips", Temp + "Ball Release.wav");
                    Many(so, "PunchClips", Candidates + "Rubber Ball Impact.wav", Candidates + "Rubber Ball Impact 02.wav", Candidates + "Rubber Ball Impact 03.wav");
                    Many(so, "FumbleClips", Temp + "Ball Fumble.wav");
                });
            }

            foreach (StartMenu menu in Object.FindObjectsByType<StartMenu>(FindObjectsSortMode.None))
            {
                Edit(menu, so =>
                {
                    One(so, "MoveClip", Temp + "Menu Move.wav");
                    One(so, "ConfirmClip", Temp + "Menu Confirm.wav");
                });
            }

            if (_filled > 0)
            {
                EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            }

            Debug.Log($"[50-50] Temp sounds: {_filled} slot(s) filled in {EditorSceneManager.GetActiveScene().name}" +
                      (_missing > 0 ? $", {_missing} clip(s) not found (see warnings)." : "."));
        }

        /// <summary>
        /// A three-minute song held decompressed in memory is tens of megabytes. Streamed and
        /// compressed, it is read off disk as it plays.
        /// </summary>
        private static void StreamMusic()
        {
            if (AssetImporter.GetAtPath(MusicTrack) is not AudioImporter importer)
            {
                return;
            }

            AudioImporterSampleSettings settings = importer.defaultSampleSettings;

            if (settings.loadType == AudioClipLoadType.Streaming && settings.compressionFormat == AudioCompressionFormat.Vorbis)
            {
                return;
            }

            settings.loadType = AudioClipLoadType.Streaming;
            settings.compressionFormat = AudioCompressionFormat.Vorbis;
            settings.quality = 0.7f;
            importer.defaultSampleSettings = settings;
            importer.SaveAndReimport();
        }

        private static void Edit(Object target, System.Action<SerializedObject> fill)
        {
            var so = new SerializedObject(target);
            fill(so);
            so.ApplyModifiedProperties();
        }

        private static bool IsTemp(Object clip) =>
            clip != null && AssetDatabase.GetAssetPath(clip).StartsWith(Root + "Temp/");

        /// <summary>
        /// A finished sound into its slot, unless the slot holds some other non-TEMP clip.
        /// <paramref name="displace"/> lists finished clips that are in this slot by mistake.
        /// </summary>
        private static void FinishedOne(SerializedObject so, string field, string path, params string[] displace)
        {
            SerializedProperty prop = so.FindProperty(field);

            if (prop == null)
            {
                return;
            }

            Object current = prop.objectReferenceValue;
            string currentPath = current != null ? AssetDatabase.GetAssetPath(current) : null;

            if (current != null && !IsTemp(current) && !displace.Contains(currentPath))
            {
                return;
            }

            AudioClip clip = Load(path);

            if (clip != null && clip != current)
            {
                prop.objectReferenceValue = clip;
                _filled++;
            }
        }

        /// <summary>Finished sounds into a set that is empty or holds only TEMP clips.</summary>
        private static void FinishedMany(SerializedObject so, string field, params string[] paths)
        {
            SerializedProperty prop = so.FindProperty(field);

            if (prop == null)
            {
                return;
            }

            for (int i = 0; i < prop.arraySize; i++)
            {
                Object clip = prop.GetArrayElementAtIndex(i).objectReferenceValue;

                if (clip != null && !IsTemp(clip))
                {
                    return;
                }
            }

            prop.arraySize = 0;
            Many(so, field, paths);
        }

        /// <summary>Every clip in a folder, by path, in name order.</summary>
        private static string[] Folder(string folder) =>
            AssetDatabase.FindAssets("t:AudioClip", new[] { folder })
                .Select(AssetDatabase.GUIDToAssetPath)
                .OrderBy(p => p)
                .ToArray();

        private static void One(SerializedObject so, string field, string path)
        {
            SerializedProperty prop = so.FindProperty(field);

            if (prop == null || prop.objectReferenceValue != null)
            {
                return;
            }

            AudioClip clip = Load(path);

            if (clip != null)
            {
                prop.objectReferenceValue = clip;
                _filled++;
            }
        }

        private static void Many(SerializedObject so, string field, params string[] paths)
        {
            SerializedProperty prop = so.FindProperty(field);

            if (prop == null || !IsPlaceholder(so, prop))
            {
                return;
            }

            AudioClip[] clips = paths.Select(Load).Where(c => c != null).ToArray();

            if (clips.Length == 0)
            {
                return;
            }

            prop.arraySize = clips.Length;

            for (int i = 0; i < clips.Length; i++)
            {
                prop.GetArrayElementAtIndex(i).objectReferenceValue = clips[i];
            }

            _filled++;
        }

        /// <summary>Empty, or every element left blank.</summary>
        private static bool IsPlaceholder(SerializedObject so, SerializedProperty prop)
        {
            for (int i = 0; i < prop.arraySize; i++)
            {
                if (prop.GetArrayElementAtIndex(i).objectReferenceValue != null)
                {
                    return false;
                }
            }

            return true;
        }

        private static AudioClip Load(string path)
        {
            var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);

            if (clip == null)
            {
                Debug.LogWarning($"[50-50] Temp sounds: no clip at {path}.");
                _missing++;
            }

            return clip;
        }
    }
}
