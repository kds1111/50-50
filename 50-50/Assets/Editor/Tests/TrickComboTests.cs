using FiftyFifty.Board.Tricks;
using FiftyFifty.Scoring;
using NUnit.Framework;

namespace FiftyFifty.Tests
{
    /// <summary>
    /// Several tricks per air, and combos (decided on 2026-12-08, replacing #6 rule 3's one trick
    /// per air): a trick cannot start while another runs, tricks chain once one finishes, landing
    /// mid-trick bails, and a combo's pieces are held and paid together with a multiplier.
    /// </summary>
    public class TrickComboTests
    {
        private const float Tolerance = 0.0001f;

        private static readonly TrickDefinition Kickflip = new("Kickflip", TrickAxis.Roll, -1f, 0.45f, 0.05f);
        private static readonly TrickDefinition Heelflip = new("Heelflip", TrickAxis.Roll, 1f, 0.45f, 0.05f);
        private static readonly TrickDefinition Shuvit = new("Shuvit", TrickAxis.Yaw, 0.5f, 0.40f, 0.05f);

        private static TrickLanding Land(TrickDefinition trick) => new(trick, SpinClassifier.GenericAir, 0);

        [Test]
        public void A_second_trick_cannot_start_while_the_first_runs()
        {
            var run = new NamedTrickRun();
            Assert.IsTrue(run.TryCommit(Kickflip));
            run.Tick(0.2f);
            Assert.IsFalse(run.TryCommit(Heelflip));
            Assert.AreEqual("Kickflip", run.Trick.Name);
        }

        [Test]
        public void Tricks_chain_once_the_first_finishes_and_all_land_together()
        {
            var run = new NamedTrickRun();
            run.TryCommit(Kickflip);
            run.Tick(0.5f);
            Assert.IsTrue(run.TryCommit(Heelflip));
            run.Tick(0.5f);

            Assert.AreEqual(TrickLandingOutcome.Landed, run.Land());
            Assert.AreEqual(2, run.LastLanded.Count);
            Assert.AreEqual("Kickflip", run.LastLanded[0].Name);
            Assert.AreEqual("Heelflip", run.LastLanded[1].Name);
        }

        [Test]
        public void Landing_while_the_second_trick_runs_bails()
        {
            var run = new NamedTrickRun();
            run.TryCommit(Kickflip);
            run.Tick(0.5f);
            run.TryCommit(Shuvit);
            run.Tick(0.1f);

            Assert.AreEqual(TrickLandingOutcome.Bailed, run.Land());
            Assert.AreEqual(0, run.LastLanded.Count);
        }

        [Test]
        public void Remaining_counts_down_to_the_end_of_the_running_trick()
        {
            var run = new NamedTrickRun();
            run.TryCommit(Kickflip);
            run.Tick(0.3f);
            Assert.AreEqual(0.15f, run.Remaining, Tolerance);
        }

        [Test]
        public void Held_pieces_do_not_touch_the_bank_until_paid()
        {
            var bank = new PendingBank();
            bank.HoldTrick(Land(Kickflip));
            bank.HoldGrind("50-50", 1f, 0.1f);

            Assert.AreEqual(1f, bank.Value, Tolerance);
            Assert.AreEqual(2, bank.ComboPieces);
        }

        [Test]
        public void Three_pieces_pay_their_total_times_one_and_a_half()
        {
            var bank = new PendingBank();
            bank.HoldTrick(Land(Kickflip));
            bank.HoldTrick(Land(Heelflip));
            bank.HoldTrick(Land(Shuvit));

            float added = bank.PayCombo(withMultiplier: true);

            Assert.AreEqual(0.15f * 1.5f, added, Tolerance);
            Assert.AreEqual(1f + (0.15f * 1.5f), bank.Value, Tolerance);
            Assert.AreEqual(0, bank.ComboPieces);
        }

        [Test]
        public void One_piece_pays_exactly_what_a_plain_credit_would()
        {
            var combo = new PendingBank();
            combo.HoldTrick(Land(Kickflip));
            combo.PayCombo(withMultiplier: true);

            var plain = new PendingBank();
            plain.CreditTrick(Land(Kickflip));

            Assert.AreEqual(plain.Value, combo.Value, Tolerance);
        }

        [Test]
        public void Without_the_multiplier_a_combo_pays_its_plain_total()
        {
            var bank = new PendingBank();
            bank.HoldTrick(Land(Kickflip));
            bank.HoldTrick(Land(Heelflip));

            Assert.AreEqual(0.10f, bank.PayCombo(withMultiplier: false), Tolerance);
        }

        [Test]
        public void A_bail_loses_the_whole_combo()
        {
            var bank = new PendingBank();
            bank.HoldTrick(Land(Kickflip));
            bank.HoldTrick(Land(Heelflip));
            bank.Forfeit(ForfeitReason.Bail);

            Assert.AreEqual(0, bank.ComboPieces);
            Assert.AreEqual(0f, bank.PayCombo(withMultiplier: true), Tolerance);
            Assert.AreEqual(1f, bank.Value, Tolerance);
        }

        [Test]
        public void Repeats_inside_a_combo_still_decay()
        {
            var bank = new PendingBank();
            bank.HoldTrick(Land(Kickflip));
            bank.HoldTrick(Land(Kickflip));

            // 0.05 + 0.05 * 0.75, times 1.25 for two pieces.
            Assert.AreEqual((0.05f + 0.0375f) * 1.25f, bank.PayCombo(withMultiplier: true), Tolerance);
        }

        [Test]
        public void The_combo_multiplier_grows_by_the_step_per_extra_piece()
        {
            var rules = new BankRules { ComboStep = 0.25f };
            Assert.AreEqual(1f, rules.ComboMultiplier(1), Tolerance);
            Assert.AreEqual(1.5f, rules.ComboMultiplier(3), Tolerance);
            Assert.AreEqual(3f, rules.ComboMultiplier(9), Tolerance);
        }
    }
}
