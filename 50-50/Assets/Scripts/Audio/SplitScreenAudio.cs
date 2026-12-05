using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;

namespace FiftyFifty.Audio
{
    /// <summary>
    /// Every game sound, heard from every player's view at once.
    ///
    /// Unity allows one AudioListener, and split screen has two cameras. So the one real
    /// listener sits alone at <see cref="ListenerOrigin"/>, facing world forward, and each sound
    /// is played once per camera ("ear"). Each copy is placed where the sound sits relative to
    /// that camera: a ball two metres to player two's left is two metres to the listener's left,
    /// in player two's copy. The mixer sums the copies, so each player hears their own view's
    /// distance and pan, and both hear the other's.
    ///
    /// Summed copies would make a sound near both players twice as loud as one near either, so
    /// each copy is divided by the number of ears by default. One player, one copy, full volume.
    ///
    /// Cameras register themselves (<see cref="AddEar"/>). With none registered, the main camera
    /// is the ear, so test scenes and the menu need no setup. Sounds with no place in the world —
    /// the countdown, the menu — skip the copying and play once, flat.
    ///
    /// Presentation only: nothing simulated reads anything here. Copies are re-placed in
    /// LateUpdate, after the cameras have moved, so the pan follows the view frame by frame.
    /// </summary>
    [DefaultExecutionOrder(1000)]
    public class SplitScreenAudio : MonoBehaviour
    {
        /// <summary>Far from the arena, so no reverb zone placed in it ever wraps the listener.</summary>
        private static readonly Vector3 ListenerOrigin = new(0f, -10000f, 0f);

        [Header("Mix")]
        [Tooltip("Master volume for every game sound.")]
        [Range(0f, 1f)] public float Volume = 1f;

        [Tooltip("Divide each player's copy by the number of players, so a sound is as loud in a " +
                 "two-player match as alone. Off: a sound near both players is up to twice as loud.")]
        public bool DivideByPlayerCount = true;

        [Tooltip("Mixer group for any sound whose component names none of its own. Empty plays " +
                 "straight to the listener.")]
        public AudioMixerGroup Output;

        [Header("Placement")]
        [Tooltip("How wide each player's left and right are. 1: full pan from that player's camera. " +
                 "0: no pan, distance only. Lower it if the two views panning differently smear " +
                 "together.")]
        [Range(0f, 1f)] public float StereoWidth = 1f;

        [Tooltip("Metres from a camera inside which a sound is at full volume. The chase camera " +
                 "sits a few metres behind its board, so keep this past that or your own board " +
                 "is quieter than you expect.")]
        public float MinDistance = 6f;

        [Tooltip("Metres from a camera beyond which a sound gets no quieter.")]
        public float MaxDistance = 80f;

        [Tooltip("How volume falls between the two. Logarithmic is natural; Linear reaches silence " +
                 "at Max Distance.")]
        public AudioRolloffMode Rolloff = AudioRolloffMode.Logarithmic;

        [Header("Variety")]
        [Tooltip("Random pitch spread on one-shots, so a sound repeated quickly does not machine-gun. " +
                 "0.05 is plus or minus 5%.")]
        [Range(0f, 0.3f)] public float PitchJitter = 0.05f;

        [Header("Debug (read-only)")]
        [SerializeField] private int _earCount;
        [SerializeField] private int _voiceCount;
        [SerializeField] private int _sourceCount;

        /// <summary>
        /// A sound being played. One-shots release themselves; a loop plays until stopped, and its
        /// volume, pitch and place may be changed every frame.
        /// </summary>
        public sealed class Voice
        {
            public float Volume = 1f;
            public float Pitch = 1f;

            /// <summary>Where the sound is. Overwritten every frame while <see cref="Follow"/> lives.</summary>
            public Vector3 Position;

            /// <summary>Moves with this, if set. A destroyed target leaves the sound where it last was.</summary>
            public Transform Follow;

            internal AudioClip Clip;
            internal AudioMixerGroup Group;
            internal bool Spatial;
            internal bool Looping;
            internal bool Stopped;
            internal int StartFrame;
            internal readonly List<AudioSource> Copies = new();

            public AudioClip PlayingClip => Clip;

            /// <summary>The mixer group it plays through: its own, or the master Output.</summary>
            public AudioMixerGroup MixerGroup => Group;

            public bool IsLoop => Looping;

            /// <summary>Flat (menu, countdown), not placed in the world.</summary>
            public bool Is2D => !Spatial;

            public void Stop() => Stopped = true;
        }

        /// <summary>Raised as any sound starts. For debugging what plays when.</summary>
        public static event Action<Voice> Started;

        /// <summary>Every sound playing now, loops included (a loop at volume 0 is still here).</summary>
        public static IReadOnlyList<Voice> ActiveVoices =>
            _instance != null ? _instance._active : (IReadOnlyList<Voice>)Array.Empty<Voice>();

        private static readonly List<Transform> Ears = new();
        private static SplitScreenAudio _instance;
        private static bool _quitting;

        private readonly List<Voice> _active = new();
        private readonly Stack<AudioSource> _pool = new();
        private readonly List<Transform> _ears = new();
        private Transform _sourceRoot;
        private AudioListener _listener;
        private int _earsSwept = -1;

        // Domain reload is off in this project, so statics outlive play mode without this.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Ears.Clear();
            _instance = null;
            Started = null;
            _quitting = false;
            Application.quitting -= OnQuitting;
            Application.quitting += OnQuitting;
        }

        private static void OnQuitting() => _quitting = true;

        /// <summary>
        /// The scene's instance, made with default settings if the scene has none. Null while
        /// quitting, so a sound played from a teardown never builds a new one.
        /// </summary>
        public static SplitScreenAudio Instance
        {
            get
            {
                if (_instance != null || _quitting || !Application.isPlaying)
                {
                    return _instance;
                }

                _instance = FindFirstObjectByType<SplitScreenAudio>();

                if (_instance == null)
                {
                    _instance = new GameObject("Split Screen Audio").AddComponent<SplitScreenAudio>();
                }

                return _instance;
            }
        }

        /// <summary>A camera a player sees through. Registration order is player order.</summary>
        public static void AddEar(Transform ear)
        {
            if (ear != null && !Ears.Contains(ear))
            {
                Ears.Add(ear);
            }
        }

        public static void RemoveEar(Transform ear) => Ears.Remove(ear);

        /// <summary>
        /// A one-shot at a place in the world, heard from every player's view. Through
        /// <paramref name="group"/>, or the master Output when null.
        /// </summary>
        public static void PlayAt(AudioClip clip, Vector3 position, float volume = 1f, float pitch = 1f, AudioMixerGroup group = null)
        {
            SplitScreenAudio audio = clip != null ? Instance : null;

            if (audio != null)
            {
                float jitter = audio.PitchJitter;
                audio.Begin(clip, position, null, volume, pitch * UnityEngine.Random.Range(1f - jitter, 1f + jitter), spatial: true, looping: false, group);
            }
        }

        /// <summary>
        /// A one-shot at a place in the world, one clip picked at random from the variations.
        /// </summary>
        public static void PlayAt(AudioClip[] clips, Vector3 position, float volume = 1f, float pitch = 1f, AudioMixerGroup group = null)
        {
            PlayAt(Pick(clips), position, volume, pitch, group);
        }

        /// <summary>
        /// One clip at random from a set of variations, never the same one twice in a row while
        /// there is another to choose. Null for an empty set, and an empty slot plays nothing.
        /// </summary>
        public static AudioClip Pick(AudioClip[] clips)
        {
            if (clips == null || clips.Length == 0)
            {
                return null;
            }

            int count = clips.Length;
            int index = UnityEngine.Random.Range(0, count);

            // Remembered per array, so each sound has its own no-repeat and player two's copy of a
            // board (a cloned array) does not steer player one's.
            if (count > 1 && LastPicked.TryGetValue(clips, out int last) && index == last)
            {
                index = (last + 1 + UnityEngine.Random.Range(0, count - 1)) % count;
            }

            LastPicked[clips] = index;
            return clips[index];
        }

        private static readonly Dictionary<AudioClip[], int> LastPicked = new Dictionary<AudioClip[], int>();

        /// <summary>A one-shot with no place: menus, the countdown, the horn. Played once, centred.</summary>
        public static void Play2D(AudioClip clip, float volume = 1f, AudioMixerGroup group = null)
        {
            SplitScreenAudio audio = clip != null ? Instance : null;

            if (audio != null)
            {
                audio.Begin(clip, Vector3.zero, null, volume, 1f, spatial: false, looping: false, group);
            }
        }

        /// <summary>A loop that rides along with <paramref name="follow"/>. Null without a clip.</summary>
        public static Voice StartLoop(AudioClip clip, Transform follow, float volume = 0f, AudioMixerGroup group = null)
        {
            SplitScreenAudio audio = clip != null ? Instance : null;

            return audio != null
                ? audio.Begin(clip, follow != null ? follow.position : Vector3.zero, follow, volume, 1f, spatial: true, looping: true, group)
                : null;
        }

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Debug.LogWarning("[50-50] SplitScreenAudio: a second one in the scene. Removed.");
                Destroy(this);
                return;
            }

            _instance = this;

            var listenerGo = new GameObject("Split Screen Listener");
            listenerGo.transform.SetParent(transform, worldPositionStays: false);
            listenerGo.transform.SetPositionAndRotation(ListenerOrigin, Quaternion.identity);
            _listener = listenerGo.AddComponent<AudioListener>();

            _sourceRoot = new GameObject("Split Screen Voices").transform;
            _sourceRoot.SetParent(transform, worldPositionStays: false);

            SilenceOtherListeners();
        }

        private void OnDestroy()
        {
            if (_instance == this)
            {
                _instance = null;
            }
        }

        private Voice Begin(AudioClip clip, Vector3 position, Transform follow, float volume, float pitch, bool spatial, bool looping, AudioMixerGroup group)
        {
            var voice = new Voice
            {
                Clip = clip,
                Group = group,
                Position = position,
                Follow = follow,
                Volume = volume,
                Pitch = pitch,
                Spatial = spatial,
                Looping = looping,
                StartFrame = Time.frameCount,
            };

            CollectEars();
            Sync(voice, Share());
            _active.Add(voice);
            Started?.Invoke(voice);
            return voice;
        }

        private void LateUpdate()
        {
            // Pinned every frame: the copies are placed in world space around this point, so
            // dragging this object in the scene must not drag the listener away from them.
            _listener.transform.SetPositionAndRotation(ListenerOrigin, Quaternion.identity);

            CollectEars();
            float share = Share();

            for (int i = _active.Count - 1; i >= 0; i--)
            {
                Voice voice = _active[i];

                if (Finished(voice))
                {
                    Release(voice);
                    _active.RemoveAt(i);
                    continue;
                }

                Sync(voice, share);
            }

            _earCount = _ears.Count;
            _voiceCount = _active.Count;
            _sourceCount = _sourceRoot.childCount;
        }

        /// <summary>What each copy is scaled by: the master volume, split between the ears.</summary>
        private float Share()
        {
            return DivideByPlayerCount && _ears.Count > 1 ? Volume / _ears.Count : Volume;
        }

        private static bool Finished(Voice voice)
        {
            if (voice.Stopped)
            {
                return true;
            }

            // A one-shot is done when no copy is still sounding. Not judged on its first frame,
            // before the mixer has had a chance to start it.
            if (voice.Looping || voice.StartFrame == Time.frameCount)
            {
                return false;
            }

            foreach (AudioSource copy in voice.Copies)
            {
                if (copy.isPlaying)
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>One copy per ear for a placed sound, exactly one for a flat one; then place them.</summary>
        private void Sync(Voice voice, float share)
        {
            if (voice.Follow != null)
            {
                voice.Position = voice.Follow.position;
            }

            int wanted = voice.Spatial ? Mathf.Max(1, _ears.Count) : 1;

            // A one-shot keeps the copies it started with: one joining halfway through a pop
            // would only be heard as a late, clipped second pop.
            bool grow = voice.Copies.Count == 0 || voice.Looping;

            while (grow && voice.Copies.Count < wanted)
            {
                AudioSource copy = Rent();
                Configure(copy, voice);
                copy.clip = voice.Clip;

                if (voice.Copies.Count > 0)
                {
                    // A new ear joined a running loop: start in step with the copies already playing.
                    copy.timeSamples = voice.Copies[0].timeSamples;
                }

                copy.Play();
                voice.Copies.Add(copy);
            }

            while (voice.Copies.Count > wanted)
            {
                int last = voice.Copies.Count - 1;
                Return(voice.Copies[last]);
                voice.Copies.RemoveAt(last);
            }

            for (int i = 0; i < voice.Copies.Count; i++)
            {
                AudioSource copy = voice.Copies[i];
                Configure(copy, voice);
                copy.volume = voice.Volume * (voice.Spatial ? share : Volume);
                copy.pitch = voice.Pitch;

                if (voice.Spatial && i < _ears.Count)
                {
                    Transform ear = _ears[i];
                    Vector3 local = Quaternion.Inverse(ear.rotation) * (voice.Position - ear.position);
                    copy.transform.position = ListenerOrigin + local;
                }
                else
                {
                    copy.transform.position = ListenerOrigin;
                }
            }
        }

        /// <summary>Every frame, so the Inspector settings are live.</summary>
        private void Configure(AudioSource copy, Voice voice)
        {
            copy.outputAudioMixerGroup = voice.Group != null ? voice.Group : Output;
            copy.loop = voice.Looping;
            copy.spatialBlend = voice.Spatial ? 1f : 0f;
            copy.minDistance = MinDistance;
            copy.maxDistance = Mathf.Max(MinDistance + 0.01f, MaxDistance);
            copy.rolloffMode = Rolloff;

            // Spread 0 is a point, panned fully; 180 sits in both speakers equally.
            copy.spread = (1f - StereoWidth) * 180f;
        }

        private AudioSource Rent()
        {
            if (_pool.Count > 0)
            {
                AudioSource pooled = _pool.Pop();
                pooled.gameObject.SetActive(true);
                return pooled;
            }

            var go = new GameObject("Voice");
            go.transform.SetParent(_sourceRoot, worldPositionStays: false);
            AudioSource source = go.AddComponent<AudioSource>();
            source.playOnAwake = false;

            // Copies are moved every frame as the cameras turn. Doppler would hear that as speed.
            source.dopplerLevel = 0f;
            return source;
        }

        private void Return(AudioSource source)
        {
            if (source == null)
            {
                return;
            }

            source.Stop();
            source.clip = null;
            source.gameObject.SetActive(false);
            _pool.Push(source);
        }

        private void Release(Voice voice)
        {
            foreach (AudioSource copy in voice.Copies)
            {
                Return(copy);
            }

            voice.Copies.Clear();
        }

        /// <summary>The registered cameras that still exist, or the main camera if there are none.</summary>
        private void CollectEars()
        {
            _ears.Clear();

            for (int i = Ears.Count - 1; i >= 0; i--)
            {
                if (Ears[i] == null)
                {
                    Ears.RemoveAt(i);
                }
            }

            foreach (Transform ear in Ears)
            {
                if (ear.gameObject.activeInHierarchy)
                {
                    _ears.Add(ear);
                }
            }

            if (_ears.Count == 0 && UnityEngine.Camera.main != null)
            {
                _ears.Add(UnityEngine.Camera.main.transform);
            }

            // A camera that joined brought its own listener with it: two live listeners is a
            // console warning every frame, and the wrong one would win.
            if (_ears.Count != _earsSwept)
            {
                SilenceOtherListeners();
                _earsSwept = _ears.Count;
            }
        }

        private void SilenceOtherListeners()
        {
            foreach (AudioListener other in FindObjectsByType<AudioListener>(FindObjectsSortMode.None))
            {
                if (other != _listener)
                {
                    other.enabled = false;
                }
            }
        }
    }
}
