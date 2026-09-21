using System;
using FiftyFifty.Board.Tricks;
using NUnit.Framework;

namespace FiftyFifty.Tests
{
    /// <summary>
    /// Where a bail puts you back (#25): the fall point first, then rings fanning outward, and
    /// which way you face when you get there. Geometry and rule only — the probing of actual
    /// ground is Unity's job and is judged by playing.
    /// </summary>
    public class RespawnPlacementTests
    {
        private const float Tolerance = 0.0005f;

        private static void AssertSpot((float X, float Z) spot, float x, float z, string what)
        {
            Assert.AreEqual(x, spot.X, Tolerance, what + " (x)");
            Assert.AreEqual(z, spot.Z, Tolerance, what + " (z)");
        }

        [Test]
        public void Where_you_fell_is_tried_before_anywhere_else()
        {
            (float X, float Z)[] spots = RespawnPlacement.Offsets(new[] { 1f }, new[] { 4 });

            AssertSpot(spots[0], 0f, 0f, "the fall point itself comes first");
        }

        [Test]
        public void A_ring_is_evenly_spaced_around_its_radius()
        {
            // One ring of four at 2 m: north, east, south, west, in that turn order.
            (float X, float Z)[] spots = RespawnPlacement.Offsets(new[] { 2f }, new[] { 4 });

            Assert.AreEqual(5, spots.Length, "the fall point plus four");
            AssertSpot(spots[1], 0f, 2f, "first sample is straight ahead");
            AssertSpot(spots[2], 2f, 0f, "quarter turn");
            AssertSpot(spots[3], 0f, -2f, "half turn");
            AssertSpot(spots[4], -2f, 0f, "three quarter turn");
        }

        [Test]
        public void Rings_are_searched_nearest_first_however_they_were_typed()
        {
            // The radii are a live-editable Inspector array, so nothing stops them arriving out
            // of order. "Nearest first" has to be the rule's guarantee rather than the dev's.
            (float X, float Z)[] spots = RespawnPlacement.Offsets(new[] { 6f, 1f }, new[] { 2, 2 });

            float first = (float)Math.Sqrt((spots[1].X * spots[1].X) + (spots[1].Z * spots[1].Z));

            Assert.AreEqual(1f, first, Tolerance, "the 1 m ring is tried before the 6 m one");
        }

        [Test]
        public void A_ring_keeps_its_own_sample_count_when_radii_are_reordered()
        {
            // Sorting pairs radius with sample count. If it sorted the radii alone, the 1 m ring
            // would inherit the 6 m ring's count and the spacing would be wrong.
            (float X, float Z)[] spots = RespawnPlacement.Offsets(new[] { 6f, 1f }, new[] { 4, 2 });

            Assert.AreEqual(7, spots.Length, "the fall point, two at 1 m, then four at 6 m");

            float second = (float)Math.Sqrt((spots[2].X * spots[2].X) + (spots[2].Z * spots[2].Z));
            Assert.AreEqual(1f, second, Tolerance, "both 1 m samples come before any 6 m one");

            float third = (float)Math.Sqrt((spots[3].X * spots[3].X) + (spots[3].Z * spots[3].Z));
            Assert.AreEqual(6f, third, Tolerance, "the 6 m ring follows, with its own four");
        }

        [Test]
        public void A_nonsense_radius_never_sorts_ahead_of_a_real_ring()
        {
            // SearchRadii is a live public float[] with no validation, and a signed compare puts
            // a negative value ahead of every real ring — so the one guarantee the sort exists
            // to give would be broken by a typo. Samples are already clamped; radii are not.
            (float X, float Z)[] spots = RespawnPlacement.Offsets(new[] { -6f, 1f }, new[] { 1, 1 });

            float first = (float)Math.Sqrt((spots[1].X * spots[1].X) + (spots[1].Z * spots[1].Z));

            Assert.AreEqual(0f, first, Tolerance, "a negative radius collapses to the fall point");

            float second = (float)Math.Sqrt((spots[2].X * spots[2].X) + (spots[2].Z * spots[2].Z));

            Assert.AreEqual(1f, second, Tolerance, "the real 1 m ring still follows it");
        }

        [Test]
        public void A_NaN_radius_does_not_reach_the_respawn_pose()
        {
            (float X, float Z)[] spots = RespawnPlacement.Offsets(new[] { float.NaN, 2f }, new[] { 1, 1 });

            foreach ((float X, float Z) spot in spots)
            {
                Assert.IsFalse(float.IsNaN(spot.X), "no NaN reaches a spot (x)");
                Assert.IsFalse(float.IsNaN(spot.Z), "no NaN reaches a spot (z)");
            }
        }

        [Test]
        public void An_infinite_radius_does_not_reach_the_respawn_pose()
        {
            // Infinity passes a NaN check and survives a Max clamp, and Sin(0) * Infinity is
            // NaN — so an unfinite radius reaches a spot by a different door than NaN does.
            (float X, float Z)[] spots = RespawnPlacement.Offsets(
                new[] { float.PositiveInfinity, 2f }, new[] { 1, 1 });

            foreach ((float X, float Z) spot in spots)
            {
                Assert.IsTrue(IsFinite(spot.X), "no unfinite value reaches a spot (x)");
                Assert.IsTrue(IsFinite(spot.Z), "no unfinite value reaches a spot (z)");
            }
        }

        private static bool IsFinite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);

        [Test]
        public void Rings_are_searched_nearest_first()
        {
            (float X, float Z)[] spots = RespawnPlacement.Offsets(new[] { 1f, 4f }, new[] { 2, 2 });

            float previous = -1f;

            foreach ((float X, float Z) spot in spots)
            {
                float distance = (float)Math.Sqrt((spot.X * spot.X) + (spot.Z * spot.Z));
                Assert.GreaterOrEqual(distance + Tolerance, previous, "spots never step back inward");
                previous = distance;
            }

            Assert.AreEqual(5, spots.Length, "the fall point plus two rings of two");
        }

        [Test]
        public void You_face_the_way_you_were_travelling()
        {
            float facing = RespawnPlacement.Facing(speed: 8f, travelHeading: 30f, boardHeading: 200f, travelSpeedFloor: 2f);

            Assert.AreEqual(30f, facing, Tolerance);
        }

        [Test]
        public void Too_slow_to_say_where_you_were_going_uses_the_board()
        {
            // Below the floor, travel direction is a slide or a shove rather than an intention,
            // so the board's own heading is the better answer. The floor is this rule's own; no
            // other system shares it.
            float facing = RespawnPlacement.Facing(speed: 0.4f, travelHeading: 30f, boardHeading: 200f, travelSpeedFloor: 2f);

            Assert.AreEqual(200f, facing, Tolerance);
        }
    }
}
