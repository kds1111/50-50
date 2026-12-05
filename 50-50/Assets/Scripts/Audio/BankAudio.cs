using FiftyFifty.Scoring;
using UnityEngine;
using UnityEngine.Audio;

namespace FiftyFifty.Audio
{
    /// <summary>
    /// What the bank sounds like: points going in, a goal cashing it, and losing it. Sits on the
    /// board next to the PlayerBank, and is cloned with it for player two.
    ///
    /// Placed at the board, so each player hears their own bank closest. Events that moved no
    /// points (an empty bank lost, a goal with nothing banked) are silent.
    /// </summary>
    [RequireComponent(typeof(PlayerBank))]
    public class BankAudio : MonoBehaviour
    {
        [Tooltip("Mixer group these sounds play through. Empty uses Split Screen Audio's Output.")]
        public AudioMixerGroup Output;

        [Tooltip("Points added to the bank: a trick or a grind credited. One picked at random.")]
        public AudioClip[] CreditedClips;

        [Range(0f, 1f)] public float CreditedVolume = 0.6f;

        [Tooltip("A goal for this side cashed the bank into the score. One picked at random.")]
        public AudioClip[] CementedClips;

        [Range(0f, 1f)] public float CementedVolume = 0.8f;

        [Tooltip("The bank was lost: a bail, or the other side scored. One picked at random.")]
        public AudioClip[] ForfeitedClips;

        [Range(0f, 1f)] public float ForfeitedVolume = 0.8f;

        private PlayerBank _bank;

        private void Awake()
        {
            _bank = GetComponent<PlayerBank>();
        }

        private void OnEnable()
        {
            _bank.Credited += OnCredited;
            _bank.Cemented += OnCemented;
            _bank.Forfeited += OnForfeited;
        }

        private void OnDisable()
        {
            _bank.Credited -= OnCredited;
            _bank.Cemented -= OnCemented;
            _bank.Forfeited -= OnForfeited;
        }

        private void OnCredited(BankCredit credit)
        {
            if (credit.Added > 0.0001f)
            {
                SplitScreenAudio.PlayAt(CreditedClips, transform.position, CreditedVolume, group: Output);
            }
        }

        private void OnCemented(float paid)
        {
            if (paid > 0.0001f)
            {
                SplitScreenAudio.PlayAt(CementedClips, transform.position, CementedVolume, group: Output);
            }
        }

        private void OnForfeited(ForfeitReason reason, float lost)
        {
            if (lost > 0.0001f)
            {
                SplitScreenAudio.PlayAt(ForfeitedClips, transform.position, ForfeitedVolume, group: Output);
            }
        }
    }
}
