using NUnit.Framework;

namespace HighStakes.UI.Tests
{
    public class SettingsLogicTests
    {
        [Test]
        public void Default_IsSmoothMoveSnapTurnStanding()
        {
            var c = SettingsLogic.Default;

            Assert.AreEqual("MOVE: SMOOTH", SettingsLogic.Label(c, SettingsLogic.Move));
            Assert.AreEqual("TURN: SNAP", SettingsLogic.Label(c, SettingsLogic.Turn));
            Assert.AreEqual("VIGNETTE: OFF", SettingsLogic.Label(c, SettingsLogic.Vignette));
            Assert.AreEqual("SEATED: OFF", SettingsLogic.Label(c, SettingsLogic.Seated));
        }

        [Test]
        public void Toggle_SwitchesOnlyThatRow()
        {
            var before = SettingsLogic.Default;

            var after = SettingsLogic.Toggle(before, SettingsLogic.Move);

            Assert.AreEqual("MOVE: TELEPORT", SettingsLogic.Label(after, SettingsLogic.Move));
            Assert.IsTrue(SettingsLogic.IsOn(after, SettingsLogic.Move));
            for (int row = 1; row < SettingsLogic.Rows; row++)
                Assert.AreEqual(SettingsLogic.Label(before, row), SettingsLogic.Label(after, row));
            Assert.AreEqual(before, SettingsLogic.Toggle(after, SettingsLogic.Move));
        }

        [Test]
        public void Bits_RoundTripEveryCombination()
        {
            for (int bits = 0; bits < 16; bits++)
                Assert.AreEqual(bits, SettingsLogic.ToBits(SettingsLogic.FromBits(bits)));
        }

        [Test]
        public void HowToMove_Default_LeftStickWalksRightStickTeleportsAndTurns()
        {
            var line = SettingsLogic.HowToMove(SettingsLogic.Default, headset: true);

            StringAssert.Contains("LEFT STICK: WALK", line);
            StringAssert.Contains("RIGHT STICK", line);
            StringAssert.Contains("TELEPORT", line);
            StringAssert.Contains("TURN", line);
        }

        [Test]
        public void HowToMove_Teleport_NeverSaysWalk()
        {
            var teleport = SettingsLogic.Toggle(SettingsLogic.Default, SettingsLogic.Move);

            foreach (bool headset in new[] { true, false })
            {
                var line = SettingsLogic.HowToMove(teleport, headset);
                StringAssert.DoesNotContain("WALK", line);
                StringAssert.Contains("TELEPORT", line);
                Assert.AreNotEqual(SettingsLogic.HowToMove(SettingsLogic.Default, headset), line);
            }
        }

        [Test]
        public void HowToMove_IgnoresTurnVignetteAndSeated()
        {
            var c = SettingsLogic.Default;
            var others = SettingsLogic.Toggle(SettingsLogic.Toggle(SettingsLogic.Toggle(c, SettingsLogic.Turn), SettingsLogic.Vignette), SettingsLogic.Seated);

            Assert.AreEqual(SettingsLogic.HowToMove(c, true), SettingsLogic.HowToMove(others, true));
        }

        [Test]
        public void HowToMove_Simulator_NamesKeysNotSticks()
        {
            foreach (var c in new[] { SettingsLogic.Default, SettingsLogic.Toggle(SettingsLogic.Default, SettingsLogic.Move) })
            {
                var line = SettingsLogic.HowToMove(c, headset: false);
                StringAssert.DoesNotContain("STICK", line);
                StringAssert.Contains("I", line);
                StringAssert.Contains("J / L", line);
            }
        }

        [Test]
        public void EveryRow_HasALabelAndADescription()
        {
            for (int row = 0; row < SettingsLogic.Rows; row++)
            {
                Assert.IsNotEmpty(SettingsLogic.Label(SettingsLogic.Default, row));
                Assert.IsNotEmpty(SettingsLogic.Describe(SettingsLogic.Default, row));
            }
            Assert.Throws<System.ArgumentOutOfRangeException>(() => SettingsLogic.Label(SettingsLogic.Default, SettingsLogic.Rows));
        }
    }
}
