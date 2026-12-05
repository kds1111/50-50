using UnityEngine;

namespace FiftyFifty.Board
{
    /// <summary>
    /// Which character model rides this board: one per player, picked by the player's index.
    /// Sits on the board. Player two is a clone of player one, models and all, and only learns
    /// it is player two after it is made, so the pick is checked every frame and swaps the
    /// moment the index changes.
    ///
    /// Presentation only: the rider's collider is the board's own, untouched by this.
    /// </summary>
    public class RiderSkin : MonoBehaviour
    {
        [Tooltip("One model per player, in player order: element 0 is player one. A player past " +
                 "the end wraps round to the start.")]
        public GameObject[] Models;

        private PlayerBoardInput _input;
        private int _shown = -1;

        private void Awake()
        {
            _input = GetComponent<PlayerBoardInput>();
        }

        private void LateUpdate()
        {
            if (Models == null || Models.Length == 0)
            {
                return;
            }

            int index = (_input != null ? _input.PlayerIndex : 0) % Models.Length;

            if (index == _shown)
            {
                return;
            }

            for (int i = 0; i < Models.Length; i++)
            {
                if (Models[i] != null)
                {
                    Models[i].SetActive(i == index);
                }
            }

            _shown = index;
        }
    }
}
