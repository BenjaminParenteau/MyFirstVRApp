using NUnit.Framework;

namespace HighStakes.Environment.Audio.Tests
{
    public class FootstepLogicTests
    {
        /// <summary>Walk a distance in small frames and count the steps that land.</summary>
        static int StepsOver(float distance, float perFrame = 0.02f, float stride = FootstepLogic.Stride)
        {
            float accumulated = 0f;
            int steps = 0;
            for (float gone = 0f; gone < distance; gone += perFrame)
                if (FootstepLogic.Advance(ref accumulated, perFrame, true, stride)) steps++;
            return steps;
        }

        [Test]
        public void StepsArePacedByDistanceNotFrames()
        {
            // The same walk in very different frame sizes must produce the same number of steps, or footsteps
            // change rate with the framerate — which is exactly what a timer-based version gets wrong.
            // 7.35 m is 10.5 strides on purpose: an exact multiple would put the last step on the boundary,
            // where float summation error alone decides whether it lands.
            Assert.AreEqual(StepsOver(7.35f, 0.01f), StepsOver(7.35f, 0.05f), "frame size changed the step count");
            Assert.AreEqual(10, StepsOver(7.35f, 0.01f), "7.35 m at a 0.7 m stride is 10 steps");
        }

        [Test]
        public void LongerStrideMeansFewerSteps()
        {
            Assert.Greater(StepsOver(10f, 0.02f, 0.5f), StepsOver(10f, 0.02f, 1.0f));
        }

        [Test]
        public void StandingStillNeverSteps()
        {
            float accumulated = 0f;
            for (int i = 0; i < 500; i++)
                Assert.IsFalse(FootstepLogic.Advance(ref accumulated, 0f, false),
                    "a stationary player took a step");
        }

        [Test]
        public void DriftBelowTheDeadzoneNeverSteps()
        {
            float accumulated = 0f;
            for (int i = 0; i < 100_000; i++)
                Assert.IsFalse(FootstepLogic.Advance(ref accumulated, FootstepLogic.MinMovement * 0.5f, true),
                    "joystick drift accumulated into a step");
        }

        [Test]
        public void FirstStepAfterStoppingComesEarly()
        {
            // Stop, then move off: the first step should land well inside a full stride, so starting to walk
            // is audible immediately rather than 0.7 m later.
            float accumulated = 0f;
            FootstepLogic.Advance(ref accumulated, 0f, false);

            float gone = 0f;
            while (!FootstepLogic.Advance(ref accumulated, 0.02f, true) && gone < 2f) gone += 0.02f;
            Assert.Less(gone, FootstepLogic.Stride, "the first step after standing still took a full stride");
        }

        [Test]
        public void AHitchDoesNotBankABurstOfSteps()
        {
            // One frame covering five strides must not pay out five steps over the following frames.
            float accumulated = 0f;
            Assert.IsTrue(FootstepLogic.Advance(ref accumulated, FootstepLogic.Stride * 5f, true));

            int extra = 0;
            for (int i = 0; i < 10; i++)
                if (FootstepLogic.Advance(ref accumulated, 0f, true)) extra++;
            Assert.AreEqual(0, extra, "a long frame machine-gunned its banked steps");
            Assert.LessOrEqual(accumulated, FootstepLogic.Stride, "the accumulator kept a backlog");
        }

        [Test]
        public void TeleportSizedMovesAreJumpsNotStrides()
        {
            Assert.IsTrue(FootstepLogic.IsJump(12f), "a teleport across a room read as walking");
            Assert.IsTrue(FootstepLogic.IsJump(FootstepLogic.JumpDistance));

            // The rig's top speed is a few m/s, so even a very long frame of real walking stays under the bar.
            Assert.IsFalse(FootstepLogic.IsJump(3.5f * 0.2f), "a slow frame of real walking read as a teleport");
        }

        [Test]
        public void FeetAlternate()
        {
            Assert.AreEqual(FootstepLogic.FootOffset(0), FootstepLogic.FootOffset(2), "same foot twice running");
            Assert.AreEqual(-FootstepLogic.FootOffset(0), FootstepLogic.FootOffset(1), "feet did not alternate");
            Assert.AreNotEqual(0f, FootstepLogic.FootOffset(0), "steps all land on the player's centre line");
        }

        [Test]
        public void StepVolumeRisesWithSpeedButNeverReachesSilence()
        {
            Assert.Less(FootstepLogic.StepVolume(0.5f, 3f), FootstepLogic.StepVolume(3f, 3f));
            Assert.AreEqual(1f, FootstepLogic.StepVolume(3f, 3f), 0.001f, "full speed should be full volume");
            Assert.Greater(FootstepLogic.StepVolume(0f, 3f), 0.5f,
                "a crawling step must still be audible — in the dark it is the only navigation there is");
            Assert.AreEqual(1f, FootstepLogic.StepVolume(1f, 0f), "no top speed set must not silence footsteps");
        }

        [Test]
        public void AmbienceIsTheOnlyNamespaceThatCannotDecideItsOwnSpatialisation()
        {
            // A room tone is a 2D bed; the street through the entrance glass is a 3D emitter. Both are correct,
            // so the validator must not have an opinion about amb. — otherwise it warns on all six room tones
            // and can never reach zero, which is how a check stops being read.
            Assert.IsTrue(SoundscapeLogic.SpatialIsAmbiguous("amb.casino_floor"));
            Assert.IsTrue(SoundscapeLogic.SpatialIsAmbiguous("amb.street"));

            foreach (string id in new[] { "mus.floor", "ui.press", "vo.guide.intro", "env.step.carpet",
                                          "dark.sonar.ping", "table.chip.bet", "sec.bolt.unlock" })
                Assert.IsFalse(SoundscapeLogic.SpatialIsAmbiguous(id),
                    $"'{id}' should have a definite answer about whether it is positioned");

            Assert.IsFalse(SoundscapeLogic.SpatialIsAmbiguous(null));
            Assert.IsFalse(SoundscapeLogic.SpatialIsAmbiguous(""));
        }

        [Test]
        public void TheSonarClickStays2DAcrossItsVariants()
        {
            // The click the player makes themselves must not pan when they turn their head — and it now has
            // three variants, so the check must not depend on the cue id being exactly one string.
            Assert.IsFalse(SoundscapeLogic.ShouldBeSpatial("dark.sonar.ping"));
            Assert.IsTrue(SoundscapeLogic.ShouldBeSpatial("dark.sonar.return.hard"),
                "an echo off the room is the one thing in the mode that must be locatable");
        }

        [Test]
        public void EverySurfaceHasItsOwnFootstepCue()
        {
            var cues = new System.Collections.Generic.HashSet<string>();
            foreach (SurfaceKind kind in System.Enum.GetValues(typeof(SurfaceKind)))
            {
                string cue = SurfaceLogic.FootstepCue(kind);
                Assert.IsTrue(cue.StartsWith("env.step."), $"{kind} returned {cue}, outside Slot D's namespace");
                Assert.IsTrue(cues.Add(cue), $"{kind} shares a footstep cue with another surface — you would "
                                             + "not be able to tell them apart blind");
            }
        }
    }
}
