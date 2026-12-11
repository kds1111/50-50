namespace FiftyFifty.Items
{
    /// <summary>The four power-ups. None is an empty hand.</summary>
    public enum ItemKind
    {
        None,
        FreezeGun,
        Landmine,
        Helmet,
        HomingBall,

        // Added 2026-12-10 for the dev to try. Appended, never inserted: scenes store these as
        // numbers, and the weights arrays are in this order.
        Goalie,
        Shockwave,
        Magnet,
        Rocket,
        WallDash,
    }

    /// <summary>
    /// Which item an item box hands out. Plain C#, so the odds are tested headlessly.
    ///
    /// Weights are in ItemKind order without None: freeze gun, landmine, helmet, homing ball,
    /// goalie, shockwave, magnet, rocket, wall dash. A shorter array simply never hands out the later ones.
    /// A player who is behind rolls on the trailing weights (gentle catch-up); everyone else,
    /// including both players when level, rolls on the normal ones. The homing ball is meant to
    /// be weighted only in the trailing set, but that is the weights' choice, not this code's.
    /// </summary>
    public static class ItemOdds
    {
        /// <summary>True when this side is strictly behind. Level is not behind.</summary>
        public static bool IsTrailing(float ownScore, float opponentScore) => ownScore < opponentScore;

        /// <summary>How many items there are, None not counted.</summary>
        public static readonly int KindCount = System.Enum.GetValues(typeof(ItemKind)).Length - 1;

        /// <summary>
        /// The item for a roll in [0, 1). Negative weights count as zero; all zero gives None.
        /// </summary>
        public static ItemKind Pick(float[] weights, float roll)
        {
            if (weights == null)
            {
                return ItemKind.None;
            }

            int count = weights.Length < KindCount ? weights.Length : KindCount;
            float total = 0f;

            for (int i = 0; i < count; i++)
            {
                total += weights[i] > 0f ? weights[i] : 0f;
            }

            if (total <= 0f)
            {
                return ItemKind.None;
            }

            float target = roll * total;
            float run = 0f;
            int last = -1;

            for (int i = 0; i < count; i++)
            {
                float w = weights[i] > 0f ? weights[i] : 0f;

                if (w <= 0f)
                {
                    continue;
                }

                last = i;
                run += w;

                if (target < run)
                {
                    return (ItemKind)(i + 1);
                }
            }

            // A roll of exactly 1, or float rounding at the top: the last item with any weight.
            return (ItemKind)(last + 1);
        }
    }
}
