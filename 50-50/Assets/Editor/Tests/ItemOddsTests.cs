using FiftyFifty.Items;
using NUnit.Framework;

namespace FiftyFifty.Tests
{
    /// <summary>The item box's roll, pinned: weights in order, zero weights never picked, catch-up only when strictly behind.</summary>
    public class ItemOddsTests
    {
        [Test]
        public void The_items_added_later_are_picked_from_a_longer_array()
        {
            float[] w = { 0f, 0f, 0f, 0f, 1f, 1f, 1f, 1f };
            Assert.AreEqual(ItemKind.Goalie, ItemOdds.Pick(w, 0.1f));
            Assert.AreEqual(ItemKind.Shockwave, ItemOdds.Pick(w, 0.3f));
            Assert.AreEqual(ItemKind.Magnet, ItemOdds.Pick(w, 0.6f));
            Assert.AreEqual(ItemKind.Rocket, ItemOdds.Pick(w, 0.9f));
            Assert.AreEqual(ItemKind.Rocket, ItemOdds.Pick(w, 1f));
        }

        [Test]
        public void Rolls_walk_the_weights_in_item_order()
        {
            float[] w = { 1f, 1f, 1f, 1f };
            Assert.AreEqual(ItemKind.FreezeGun, ItemOdds.Pick(w, 0.0f));
            Assert.AreEqual(ItemKind.Landmine, ItemOdds.Pick(w, 0.3f));
            Assert.AreEqual(ItemKind.Helmet, ItemOdds.Pick(w, 0.6f));
            Assert.AreEqual(ItemKind.HomingBall, ItemOdds.Pick(w, 0.9f));
        }

        [Test]
        public void A_zero_weight_is_never_picked_even_at_the_top_of_the_roll()
        {
            float[] w = { 2f, 1f, 1f, 0f };
            Assert.AreEqual(ItemKind.Helmet, ItemOdds.Pick(w, 0.9999f));
            Assert.AreEqual(ItemKind.Helmet, ItemOdds.Pick(w, 1f));
        }

        [Test]
        public void No_weights_gives_nothing()
        {
            Assert.AreEqual(ItemKind.None, ItemOdds.Pick(new[] { 0f, 0f, -1f, 0f }, 0.5f));
            Assert.AreEqual(ItemKind.None, ItemOdds.Pick(null, 0.5f));
        }

        [Test]
        public void Only_strictly_behind_counts_as_trailing()
        {
            Assert.IsTrue(ItemOdds.IsTrailing(1f, 2f));
            Assert.IsFalse(ItemOdds.IsTrailing(2f, 2f));
            Assert.IsFalse(ItemOdds.IsTrailing(3f, 2f));
        }
    }
}
