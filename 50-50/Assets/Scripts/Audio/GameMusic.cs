using UnityEngine;
using UnityEngine.Audio;

namespace FiftyFifty.Audio
{
    /// <summary>
    /// The music. One track, looping, flat (no place in the world, no split-screen copies), from
    /// the menu through every match.
    ///
    /// Put one in each scene that can be played first. The first to wake carries on across scene
    /// loads; a later one with the same track steps aside, so the menu loading the arena does not
    /// restart the song. A later one with a different track takes over, so a scene can have its
    /// own music.
    ///
    /// Plays through its own AudioSource rather than SplitScreenAudio: music has no position, and
    /// its volume should not move with the game sounds' master.
    /// </summary>
    public class GameMusic : MonoBehaviour
    {
        [Tooltip("The track. Loops for as long as the game runs.")]
        public AudioClip Track;

        [Range(0f, 1f)] public float Volume = 0.5f;

        [Tooltip("Seconds the music takes to fade in when it first starts.")]
        public float FadeInSeconds = 1.5f;

        [Tooltip("Mixer group the music plays through. Empty plays straight to the listener.")]
        public AudioMixerGroup Output;

        private static GameMusic _playing;

        /// <summary>The music playing now, if any. For debugging.</summary>
        public static GameMusic Current => _playing;

        /// <summary>The volume it is playing at this moment, fade included.</summary>
        public float CurrentVolume => _source != null ? _source.volume : 0f;

        private AudioSource _source;

        // Domain reload is off in this project, so statics outlive play mode without this.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => _playing = null;

        private void Awake()
        {
            if (_playing != null && _playing != this)
            {
                if (_playing.Track == Track)
                {
                    Destroy(gameObject);
                    return;
                }

                Destroy(_playing.gameObject);
            }

            _playing = this;

            // DontDestroyOnLoad only takes a root object.
            transform.SetParent(null);
            DontDestroyOnLoad(gameObject);

            _source = gameObject.AddComponent<AudioSource>();
            _source.playOnAwake = false;
            _source.loop = true;
            _source.spatialBlend = 0f;
            _source.priority = 0;
            _source.clip = Track;
            _source.volume = FadeInSeconds > 0f ? 0f : Volume;
            _source.outputAudioMixerGroup = Output;

            if (Track != null)
            {
                _source.Play();
            }
        }

        private void OnDestroy()
        {
            if (_playing == this)
            {
                _playing = null;
            }
        }

        private void Update()
        {
            if (_source == null)
            {
                return;
            }

            // A track dropped in or swapped while playing starts at once.
            if (_source.clip != Track)
            {
                _source.clip = Track;

                if (Track != null)
                {
                    _source.Play();
                }
            }

            _source.outputAudioMixerGroup = Output;

            // Unscaled, so a paused game still fades in and the Volume slider stays live.
            float rate = FadeInSeconds <= 0f ? 1f : Time.unscaledDeltaTime / FadeInSeconds;
            _source.volume = Mathf.MoveTowards(_source.volume, Volume, rate);
        }
    }
}
