using FiftyFifty.Ball;
using FiftyFifty.Match;
using UnityEngine;
using UnityEngine.Audio;

namespace FiftyFifty.Audio
{
    /// <summary>
    /// What the match sounds like: a tick for each number of the countdown, "go", a goal, and
    /// full time. Sits next to the MatchDirector.
    ///
    /// Flat, not placed: these are announcements, heard the same by both players. Read off the
    /// director's phase in Update rather than hooked into it, so the director knows nothing about
    /// sound. The ticks follow the same number the countdown shows.
    /// </summary>
    [RequireComponent(typeof(MatchDirector))]
    public class MatchAudio : MonoBehaviour
    {
        [Tooltip("Mixer group these sounds play through. Empty uses Split Screen Audio's Output.")]
        public AudioMixerGroup Output;

        [Tooltip("Each number of the kickoff countdown.")]
        public AudioClip CountdownTick;

        [Range(0f, 1f)] public float CountdownVolume = 0.8f;

        [Tooltip("The countdown reached zero.")]
        public AudioClip Go;

        [Range(0f, 1f)] public float GoVolume = 1f;

        [Tooltip("A goal that counts.")]
        public AudioClip Goal;

        [Range(0f, 1f)] public float GoalVolume = 1f;

        [Tooltip("The clock ran out.")]
        public AudioClip FullTime;

        [Range(0f, 1f)] public float FullTimeVolume = 1f;

        private MatchDirector _director;
        private MatchPhase? _lastPhase;
        private int _lastNumber;

        private void Awake()
        {
            _director = GetComponent<MatchDirector>();
        }

        // The goal volume only raises Scored for a goal the match lets count (#29).
        private void OnEnable() => GoalTargetVolume.Scored += OnScored;

        private void OnDisable() => GoalTargetVolume.Scored -= OnScored;

        private void OnScored(GoalTargetVolume goal)
        {
            SplitScreenAudio.Play2D(Goal, GoalVolume, group: Output);
        }

        private void Update()
        {
            if (!_director.isActiveAndEnabled)
            {
                _lastPhase = null;
                return;
            }

            MatchPhase phase = _director.Phase;

            if (phase == MatchPhase.Countdown)
            {
                int number = Mathf.CeilToInt(_director.PhaseRemaining);

                if (_lastPhase != MatchPhase.Countdown || number != _lastNumber)
                {
                    SplitScreenAudio.Play2D(CountdownTick, CountdownVolume, group: Output);
                }

                _lastNumber = number;
            }
            else if (_lastPhase == MatchPhase.Countdown && phase == MatchPhase.Playing)
            {
                SplitScreenAudio.Play2D(Go, GoVolume, group: Output);
            }
            else if (_lastPhase.HasValue && _lastPhase != MatchPhase.Over && phase == MatchPhase.Over)
            {
                SplitScreenAudio.Play2D(FullTime, FullTimeVolume, group: Output);
            }

            _lastPhase = phase;
        }
    }
}
