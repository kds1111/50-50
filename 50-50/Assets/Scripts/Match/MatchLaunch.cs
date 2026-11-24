using UnityEngine;

namespace FiftyFifty.Match
{
    /// <summary>
    /// What the start menu chose, carried across the scene load to the arena's MatchDirector.
    ///
    /// Static because nothing else survives a scene load without DontDestroyOnLoad, and a
    /// leftover menu object in the arena is worse than a few static fields. The director takes
    /// these once, in Start, and overrides its own Inspector values with them — so pressing Play
    /// in the arena directly still plays exactly as the scene is tuned.
    ///
    /// The project enters Play mode without a domain reload, which means statics outlive the
    /// session that set them. <see cref="Clear"/> runs at the start of every Play so a choice
    /// made in one session never leaks into the next.
    /// </summary>
    public static class MatchLaunch
    {
        /// <summary>True only when the menu loaded the arena. Pressing Play in the arena leaves it false.</summary>
        public static bool FromMenu { get; private set; }

        public static MatchMode Mode { get; private set; }
        public static bool TimerEnabled { get; private set; }
        public static float MatchMinutes { get; private set; }

        /// <summary>The scene to go back to from the full-time screen.</summary>
        public static string MenuScene { get; private set; }

        public static void Set(MatchMode mode, bool timerEnabled, float matchMinutes, string menuScene)
        {
            FromMenu = true;
            Mode = mode;
            TimerEnabled = timerEnabled;
            MatchMinutes = matchMinutes;
            MenuScene = menuScene;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        public static void Clear()
        {
            FromMenu = false;
            MenuScene = null;
        }
    }
}
