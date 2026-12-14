using NUnit.Framework;

namespace HighStakes.Environment.Blackout.Tests
{
    public class BlackoutRunLogicTests
    {
        [Test]
        public void ArrivingIsStricterThanBeingCloseButNeitherDemandsPrecision()
        {
            Assert.Less(BlackoutRunLogic.ArriveRadius, BlackoutRunLogic.CloseRadius,
                "the Guide's 'you're close' must trigger further out than the objective itself");

            Assert.IsTrue(BlackoutRunLogic.HasArrived(0f));
            Assert.IsTrue(BlackoutRunLogic.HasArrived(BlackoutRunLogic.ArriveRadius));
            Assert.IsFalse(BlackoutRunLogic.HasArrived(BlackoutRunLogic.ArriveRadius + 0.1f));

            Assert.IsTrue(BlackoutRunLogic.IsClose(BlackoutRunLogic.ArriveRadius),
                "anything close enough to have arrived is certainly close");

            // A player navigating by ear cannot be asked to hit a point: a radius under a metre would be
            // frustrating rather than difficult.
            Assert.GreaterOrEqual(BlackoutRunLogic.ArriveRadius, 1f);
        }

        [Test]
        public void ANegativeOrUnknownDistanceIsNeverAnArrival()
        {
            // An unresolved objective reports -1 rather than 0, and 0 would otherwise mean "arrived".
            Assert.IsFalse(BlackoutRunLogic.HasArrived(-1f));
            Assert.IsFalse(BlackoutRunLogic.IsClose(-1f));
        }

        [Test]
        public void TheRunCompletesWhenTheObjectivesRunOut()
        {
            Assert.AreEqual(RunState.Complete, BlackoutRunLogic.Next(RunState.Running, 0, 12f));
            Assert.AreEqual(RunState.Running, BlackoutRunLogic.Next(RunState.Running, 1, 12f));
        }

        [Test]
        public void TheRunFailsOnTheClockButOnlyIfThereIsOne()
        {
            Assert.AreEqual(RunState.Failed, BlackoutRunLogic.Next(RunState.Running, 2, 301f));
            Assert.AreEqual(RunState.Running, BlackoutRunLogic.Next(RunState.Running, 2, 301f, 0f),
                "limit 0 means untimed");
        }

        [Test]
        public void FinishingBeatsTheClockInTheSameFrame()
        {
            // Arriving at the last objective exactly as time runs out should be a win, not a loss.
            Assert.AreEqual(RunState.Complete, BlackoutRunLogic.Next(RunState.Running, 0, 999f, 300f));
        }

        [Test]
        public void TerminalStatesAreTerminal()
        {
            // Next() is called every frame, so a finished run must not restart or re-finish — that would fire
            // the end-of-run line and the score report repeatedly.
            foreach (var done in new[] { RunState.Idle, RunState.Complete, RunState.Failed })
            {
                Assert.AreEqual(done, BlackoutRunLogic.Next(done, 0, 10f));
                Assert.AreEqual(done, BlackoutRunLogic.Next(done, 3, 9999f));
            }
        }

        [Test]
        public void TheGuideSaysNothingDuringTheOpeningSeconds()
        {
            // The power-down alone is 1.2 s, and the first moment of real blindness is the point of the mode.
            Assert.IsFalse(BlackoutRunLogic.ShouldNudge(999f, 0, 0f),
                "the Guide nudged before the lights had even finished going out");
            Assert.IsFalse(BlackoutRunLogic.ShouldNudge(999f, 0, BlackoutRunLogic.StartGraceSeconds - 0.1f));
            Assert.Greater(BlackoutRunLogic.StartGraceSeconds, BlackoutLogic.PowerDownSeconds);
        }

        [Test]
        public void NudgesEscalate()
        {
            // Each successive silence is shorter: he gets more insistent rather than nagging on a fixed timer.
            float first = BlackoutLogic.NudgeAfterSeconds(0);
            float second = BlackoutLogic.NudgeAfterSeconds(1);
            Assert.Greater(first, second, "the second nudge should come sooner than the first");

            Assert.IsFalse(BlackoutRunLogic.ShouldNudge(first - 1f, 0, 60f));
            Assert.IsTrue(BlackoutRunLogic.ShouldNudge(first, 0, 60f));
            Assert.IsTrue(BlackoutRunLogic.ShouldNudge(second, 1, 60f));
        }

        [Test]
        public void NudgeLinesEscalateAndThenHoldAtTheLastRecordedOne()
        {
            Assert.AreEqual("vo.guide.blackout.nudge1", BlackoutRunLogic.NudgeLine(0));
            Assert.AreEqual("vo.guide.blackout.nudge2", BlackoutRunLogic.NudgeLine(1));
            Assert.AreEqual("vo.guide.blackout.nudge3", BlackoutRunLogic.NudgeLine(2));

            // Never ask Slot C for a line she was never told to record.
            Assert.AreEqual("vo.guide.blackout.nudge3", BlackoutRunLogic.NudgeLine(7));
            Assert.AreEqual("vo.guide.blackout.nudge1", BlackoutRunLogic.NudgeLine(-3));
        }

        [Test]
        public void EveryGuideLineIsInSlotCsVoiceNamespace()
        {
            string[] lines =
            {
                BlackoutRunLogic.LineStart, BlackoutRunLogic.LineTeachPing, BlackoutRunLogic.LineOrient,
                BlackoutRunLogic.LineClose, BlackoutRunLogic.LineDone, BlackoutRunLogic.LineFailed,
                BlackoutRunLogic.NudgeLine(0), BlackoutRunLogic.NudgeLine(1), BlackoutRunLogic.NudgeLine(2),
            };
            var seen = new System.Collections.Generic.HashSet<string>();
            foreach (string line in lines)
            {
                Assert.IsTrue(line.StartsWith("vo.guide.blackout."),
                    $"'{line}' is outside the blackout set Slot C was asked to record");
                Assert.IsTrue(seen.Add(line), $"'{line}' is used for two different moments");
            }
        }

        [Test]
        public void ScoringMatchesTheTestedCurveRatherThanACopyOfIt()
        {
            Assert.AreEqual(BlackoutLogic.Score(42f, 2, 9), BlackoutRunLogic.Score(42f, 2, 9));
            Assert.AreEqual(BlackoutLogic.Rank(777), BlackoutRunLogic.Rank(777));
        }

        [Test]
        public void TheSummaryNamesTheOutcomeAndFailedRunsAreNotRanked()
        {
            string won = BlackoutRunLogic.Summary(RunState.Complete, 40f, 0, 4);
            Assert.IsTrue(won.Contains(BlackoutRunLogic.Rank(BlackoutRunLogic.Score(40f, 0, 4))), won);

            string lost = BlackoutRunLogic.Summary(RunState.Failed, 300f, 9, 40);
            Assert.IsTrue(lost.Contains("FAILED"), lost);
            Assert.IsTrue(lost.Contains("300"), "the summary should record how long it took");
        }

        [Test]
        public void AGeneratedCourseHasToMakeThePlayerOrient()
        {
            // Three objectives one metre apart is not a course; it is one spot.
            Assert.GreaterOrEqual(BlackoutRunLogic.MinObjectiveSpacing, 5f);
        }

        [Test]
        public void AWholeRunCanBeSimulated()
        {
            // Walk a three-objective course at 1.2 m/s from 14 m out, pinging now and then, and check the run
            // ends Complete with a plausible rank — the end-to-end behaviour, with no Unity involved.
            var state = RunState.Running;
            int left = 3, pings = 0, nudges = 0;
            float elapsed = 0f, sinceProgress = 0f, distance = 14f;
            const float dt = 0.05f;

            while (state == RunState.Running && elapsed < 600f)
            {
                elapsed += dt;
                sinceProgress += dt;
                distance -= 1.2f * dt;

                if (BlackoutRunLogic.ShouldNudge(sinceProgress, nudges, elapsed))
                {
                    nudges++;
                    sinceProgress = 0f;     // he has said his piece; the clock on silence restarts
                }

                if (BlackoutRunLogic.HasArrived(distance))
                {
                    left--;
                    pings += 3;
                    sinceProgress = 0f;
                    distance = 14f;         // next objective, same walk
                }

                state = BlackoutRunLogic.Next(state, left, elapsed);
            }

            Assert.AreEqual(RunState.Complete, state, "a steadily walked course should finish");
            Assert.AreEqual(0, left);
            int score = BlackoutRunLogic.Score(elapsed, 0, pings);
            Assert.Greater(score, 0, $"a clean run scored nothing: {BlackoutRunLogic.Summary(state, elapsed, 0, pings)}");
        }

        [Test]
        public void StandingStillRunsOutOfTimeAndIsNudgedRepeatedlyFirst()
        {
            var state = RunState.Running;
            int nudges = 0;
            float elapsed = 0f, sinceProgress = 0f;
            const float dt = 0.1f;

            while (state == RunState.Running && elapsed < 600f)
            {
                elapsed += dt;
                sinceProgress += dt;
                if (BlackoutRunLogic.ShouldNudge(sinceProgress, nudges, elapsed))
                {
                    nudges++;
                    sinceProgress = 0f;
                }
                state = BlackoutRunLogic.Next(state, 3, elapsed);
            }

            Assert.AreEqual(RunState.Failed, state, "a player who never moves should eventually run out of time");
            Assert.Greater(nudges, 3, "the Guide should have escalated several times before the clock ran out");
        }
    }
}
