using FiftyFifty.Ball;
using UnityEngine;

namespace FiftyFifty.Board
{
    /// <summary>
    /// Plays the punch swing on the rider whenever the punch button swings: a punch, a whiff, a
    /// shot from a carry, or an item fired. Sits on the character model next to RiderAnimator.
    ///
    /// The swing plays on its own Animator layer laid over whatever RiderAnimator is playing, so
    /// riding, airs and grinds carry on underneath. Two layers are built into the controller by
    /// 50-50 > Add Punch Feedback To Open Scene: "Swing Arms" (upper body only, the legs keep
    /// the skate pose) and "Swing Body" (the whole model). Each move's Arms Only picks one.
    ///
    /// Each layer has SlotCount swing states playing placeholder clips; at start each move's
    /// clip replaces one placeholder through an override controller, so the moves list is
    /// Inspector-only. Changes to the list take effect the next time play starts.
    ///
    /// Looks only. The hit happens the moment punch is pressed, whatever this is doing.
    /// </summary>
    [RequireComponent(typeof(Animator))]
    public class RiderSwing : MonoBehaviour
    {
        public const string ArmsLayer = "Swing Arms";
        public const string BodyLayer = "Swing Body";
        /// <summary>How many moves the controller has room for.</summary>
        public const int SlotCount = 4;

        /// <summary>State "swing 1" plays the placeholder clip "Swing Slot 1", and so on.</summary>
        public static string SlotState(int i) => $"swing {i + 1}";
        public static string SlotClip(int i) => $"Swing Slot {i + 1}";

        [System.Serializable]
        public struct Move
        {
            [Tooltip("The animation. Any clip from the same character model works.")]
            public AnimationClip Clip;

            [Tooltip("On: only the arms, torso and head move, and the legs stay on the board " +
                     "(right for a punch). Off: the whole body plays it (needed for a kick).")]
            public bool ArmsOnly;
        }

        public enum PickOrder
        {
            [Tooltip("A random move each swing, never the same one twice in a row.")]
            Random,
            [Tooltip("Each move in turn, top to bottom, then round again.")]
            InTurn,
        }

        [Tooltip("The moves a swing can play. Up to 4. Kenney's attack-melee-right (punch) and " +
                 "attack-kick-right (kick) are the defaults.")]
        public Move[] Moves = new Move[0];

        [Tooltip("How the next move is chosen when there is more than one.")]
        public PickOrder Pick = PickOrder.Random;

        [Tooltip("Seconds the swing takes to fade back into riding once it has played.")]
        public float BlendOutSeconds = 0.1f;

        private Animator _animator;
        private BallHandler _handler;
        private int _armsLayer = -1;
        private int _bodyLayer = -1;
        private int _playingLayer = -1;
        private float _elapsed;
        private float _length;
        private int _last = -1;

        private void Awake()
        {
            _animator = GetComponent<Animator>();
            _handler = GetComponentInParent<BallHandler>();
            _armsLayer = _animator.GetLayerIndex(ArmsLayer);
            _bodyLayer = _animator.GetLayerIndex(BodyLayer);

            if (_armsLayer < 0 || _bodyLayer < 0)
            {
                Debug.LogWarning($"[50-50] {name}: the Animator has no swing layers; run 50-50 > Add Punch Feedback To Open Scene.", this);
            }

            if (Moves.Length > SlotCount)
            {
                Debug.LogWarning($"[50-50] {name}: only the first {SlotCount} swing moves are used.", this);
            }

            UseMoveClips();
        }

        private void OnEnable()
        {
            if (_handler != null)
            {
                _handler.Swung += Swing;
            }
        }

        private void OnDisable()
        {
            if (_handler != null)
            {
                _handler.Swung -= Swing;
            }

            _playingLayer = -1;
            SetWeights(0f);
        }

        /// <summary>
        /// Put each move's clip in place of a placeholder, once, through an override controller,
        /// so the moves are an Inspector list and never a controller edit.
        /// </summary>
        private void UseMoveClips()
        {
            if (_animator.runtimeAnimatorController == null || _armsLayer < 0)
            {
                return;
            }

            var overrides = new AnimatorOverrideController(_animator.runtimeAnimatorController);

            for (int i = 0; i < Mathf.Min(Moves.Length, SlotCount); i++)
            {
                if (Moves[i].Clip != null)
                {
                    overrides[SlotClip(i)] = Moves[i].Clip;
                }
            }

            _animator.runtimeAnimatorController = overrides;
        }

        private int NextMove()
        {
            int count = Mathf.Min(Moves.Length, SlotCount);

            if (count <= 1)
            {
                return count - 1;
            }

            if (Pick == PickOrder.InTurn)
            {
                return (_last + 1) % count;
            }

            // Random, but never the same move twice running: pick from the others.
            int pick = UnityEngine.Random.Range(0, count - 1);
            return _last >= 0 && pick >= _last ? pick + 1 : pick;
        }

        private void Swing()
        {
            // The handler swings on every punch, whichever rider model is showing; only the
            // visible one animates.
            if (!isActiveAndEnabled)
            {
                return;
            }

            int move = NextMove();

            if (move < 0 || Moves[move].Clip == null)
            {
                return;
            }

            int layer = Moves[move].ArmsOnly ? _armsLayer : _bodyLayer;

            if (layer < 0)
            {
                return;
            }

            SetWeights(0f);
            _animator.SetLayerWeight(layer, 1f);
            _animator.Play(SlotState(move), layer, 0f);
            _playingLayer = layer;
            _last = move;
            _elapsed = 0f;
            _length = Moves[move].Clip.length;
        }

        private void Update()
        {
            if (_playingLayer < 0)
            {
                return;
            }

            _elapsed += Time.deltaTime;

            float fade = Mathf.Max(0.0001f, BlendOutSeconds);
            float weight = Mathf.Clamp01(1f - ((_elapsed - _length) / fade));
            _animator.SetLayerWeight(_playingLayer, weight);

            if (weight <= 0f)
            {
                _playingLayer = -1;
            }
        }

        private void SetWeights(float weight)
        {
            if (_animator == null)
            {
                return;
            }

            if (_armsLayer >= 0) _animator.SetLayerWeight(_armsLayer, weight);
            if (_bodyLayer >= 0) _animator.SetLayerWeight(_bodyLayer, weight);
        }
    }
}
