using System.Collections;
using UnityEngine;

namespace FiftyFifty.Ball
{
    /// <summary>
    /// A freeze-frame: the whole game stops for a few hundredths of a second so a hit lands.
    /// Used on a strip and a clash. Only acts when the game runs at normal speed, so it never
    /// fights a pause or a slow-motion; a second freeze during one is ignored.
    /// </summary>
    public class HitStop : MonoBehaviour
    {
        private static HitStop _instance;
        private bool _frozen;

        public static void Freeze(float seconds)
        {
            if (seconds <= 0f || !Application.isPlaying)
            {
                return;
            }

            if (_instance == null)
            {
                var go = new GameObject("Hit Stop") { hideFlags = HideFlags.HideInHierarchy };
                _instance = go.AddComponent<HitStop>();
            }

            if (_instance._frozen || !Mathf.Approximately(Time.timeScale, 1f))
            {
                return;
            }

            _instance.StartCoroutine(_instance.Hold(seconds));
        }

        private IEnumerator Hold(float seconds)
        {
            _frozen = true;
            Time.timeScale = 0f;
            yield return new WaitForSecondsRealtime(seconds);
            Time.timeScale = 1f;
            _frozen = false;
        }

        private void OnDestroy()
        {
            if (_frozen)
            {
                Time.timeScale = 1f;
            }
        }
    }
}
