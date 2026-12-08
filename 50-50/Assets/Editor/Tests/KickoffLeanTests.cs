using FiftyFifty.Match;
using FiftyFifty.Scoring;
using NUnit.Framework;

namespace FiftyFifty.Tests
{
    /// <summary>The kickoff push: off means none, trailing wins, level scores and coin-flip mode use the coin.</summary>
    public class KickoffLeanTests
    {
        [Test]
        public void Off_never_pushes()
        {
            Assert.IsNull(KickoffLean.Favoured(KickoffLeanMode.Off, 0f, 5f, 0.2f));
        }

        [Test]
        public void Toward_trailing_picks_the_lower_score_whatever_the_coin()
        {
            Assert.AreEqual(Side.A, KickoffLean.Favoured(KickoffLeanMode.TowardTrailing, 1f, 3f, 0.9f));
            Assert.AreEqual(Side.B, KickoffLean.Favoured(KickoffLeanMode.TowardTrailing, 3f, 1f, 0.1f));
        }

        [Test]
        public void Level_scores_fall_back_to_the_coin()
        {
            Assert.AreEqual(Side.A, KickoffLean.Favoured(KickoffLeanMode.TowardTrailing, 2f, 2f, 0.1f));
            Assert.AreEqual(Side.B, KickoffLean.Favoured(KickoffLeanMode.TowardTrailing, 2f, 2f, 0.9f));
        }

        [Test]
        public void Coin_flip_ignores_the_score()
        {
            Assert.AreEqual(Side.A, KickoffLean.Favoured(KickoffLeanMode.CoinFlip, 0f, 9f, 0.49f));
            Assert.AreEqual(Side.B, KickoffLean.Favoured(KickoffLeanMode.CoinFlip, 0f, 9f, 0.5f));
        }
    }
}
