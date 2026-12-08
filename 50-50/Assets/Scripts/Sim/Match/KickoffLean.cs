using FiftyFifty.Scoring;

namespace FiftyFifty.Match
{
    /// <summary>How the kickoff ball is pushed when play starts.</summary>
    public enum KickoffLeanMode
    {
        /// <summary>No push: the ball drops straight down.</summary>
        Off,

        /// <summary>Toward either side, 50/50.</summary>
        CoinFlip,

        /// <summary>Toward the side with the lower score; a coin flip when level.</summary>
        TowardTrailing,
    }

    /// <summary>
    /// Which side the kickoff ball rolls toward. Plain rules, no Unity: the coin is passed in
    /// (0 to 1) so the choice can be tested.
    /// </summary>
    public static class KickoffLean
    {
        /// <summary>The favoured side, or null for no push.</summary>
        public static Side? Favoured(KickoffLeanMode mode, float scoreA, float scoreB, float coin)
        {
            switch (mode)
            {
                case KickoffLeanMode.CoinFlip:
                    return Flip(coin);

                case KickoffLeanMode.TowardTrailing:
                    if (scoreA < scoreB) return Side.A;
                    if (scoreB < scoreA) return Side.B;
                    return Flip(coin);

                default:
                    return null;
            }
        }

        private static Side Flip(float coin) => coin < 0.5f ? Side.A : Side.B;
    }
}
