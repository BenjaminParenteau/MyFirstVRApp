using System;

namespace HighStakes.Environment.Blackout
{
    /// <summary>How a scored blackout run is going.</summary>
    public enum RunState
    {
        /// <summary>No run in progress.</summary>
        Idle,

        /// <summary>The lights are out and the clock is going.</summary>
        Running,

        /// <summary>Every objective reached.</summary>
        Complete,

        /// <summary>Ran out of time.</summary>
        Failed,
    }

    /// <summary>
    /// The rules of the replayable blackout challenge: when an objective counts as reached, when the run ends,
    /// when the Guide is allowed to help, and what the result is called. No Unity in it, so a whole run can be
    /// simulated in a test.
    /// <para>
    /// Scoring and nudge timing are **not** redefined here — they live in <see cref="BlackoutLogic"/>, already
    /// tested, and this delegates to them. Two copies of a scoring curve is how the displayed score and the
    /// recorded score drift apart.
    /// </para>
    /// </summary>
    public static class BlackoutRunLogic
    {
        /// <summary>
        /// How close counts as arrived (m). Generous on purpose: the player cannot see the objective, and
        /// demanding precision from someone navigating by ear is frustrating rather than difficult.
        /// </summary>
        public const float ArriveRadius = 1.8f;

        /// <summary>Within this (m) the Guide may confirm they are close — a reward, not a direction.</summary>
        public const float CloseRadius = 5f;

        /// <summary>Default time for a whole run (s). 0 means untimed.</summary>
        public const float TimeLimit = 300f;

        /// <summary>
        /// The Guide teaches the ping this far into the run. Late enough that the player has had a moment of
        /// genuine blindness first — that moment is the mode — and early enough that they aren't stuck in it.
        /// </summary>
        public const float TeachPingAfterSeconds = 10f;

        /// <summary>
        /// No nudging for this long after the lights go (s). The power-down alone is 1.2 s, and being lost at
        /// the start is the intended experience rather than a failure to be rescued from.
        /// </summary>
        public const float StartGraceSeconds = 3f;

        // The Guide's blackout set. Ids live here so there is exactly one list of them, and Slot C's brief and
        // this file cannot disagree about what to record.
        public const string LineStart = "vo.guide.blackout.start";
        public const string LineTeachPing = "vo.guide.blackout.ping";
        public const string LineOrient = "vo.guide.blackout.orient";
        public const string LineClose = "vo.guide.blackout.close";
        public const string LineDone = "vo.guide.blackout.done";
        public const string LineFailed = "vo.guide.blackout.failed";

        /// <summary>How many distinct nudge lines the set has; further nudges reuse the last one.</summary>
        public const int NudgeLineCount = 3;

        /// <summary>True when the player is near enough for the objective to count as reached.</summary>
        public static bool HasArrived(float distance) => distance >= 0f && distance <= ArriveRadius;

        /// <summary>True when the player is near enough for the Guide to say so.</summary>
        public static bool IsClose(float distance) => distance >= 0f && distance <= CloseRadius;

        /// <summary>
        /// Where the run goes next. Terminal states stay put, so calling this every frame after the run has
        /// ended cannot restart it or fire the end-of-run line twice.
        /// </summary>
        public static RunState Next(RunState state, int objectivesLeft, float elapsed, float limit = TimeLimit)
        {
            if (state != RunState.Running) return state;
            if (objectivesLeft <= 0) return RunState.Complete;
            if (limit > 0f && elapsed >= limit) return RunState.Failed;
            return RunState.Running;
        }

        /// <summary>
        /// Is the Guide allowed to offer a nudge yet? Measured from the last bit of *progress*, not from the
        /// start, so a player who is moving between objectives is left alone.
        /// </summary>
        public static bool ShouldNudge(float secondsSinceProgress, int nudgesAlready, float elapsed)
        {
            if (elapsed < StartGraceSeconds) return false;
            return secondsSinceProgress >= BlackoutLogic.NudgeAfterSeconds(nudgesAlready);
        }

        /// <summary>
        /// Which nudge line to play, escalating and then holding at the last one rather than running off the
        /// end of the recorded set.
        /// </summary>
        public static string NudgeLine(int nudgesAlready)
        {
            int index = nudgesAlready < 0 ? 0 : nudgesAlready;
            if (index >= NudgeLineCount) index = NudgeLineCount - 1;
            return "vo.guide.blackout.nudge" + (index + 1).ToString();
        }

        /// <summary>Score for a finished run. Delegates to <see cref="BlackoutLogic.Score"/>.</summary>
        public static int Score(float seconds, int bumps, int pings) => BlackoutLogic.Score(seconds, bumps, pings);

        /// <summary>The word for a score. Delegates to <see cref="BlackoutLogic.Rank"/>.</summary>
        public static string Rank(int score) => BlackoutLogic.Rank(score);

        /// <summary>
        /// One line describing a finished run, for the Guide's payoff, the log and the play check's record.
        /// </summary>
        public static string Summary(RunState state, float seconds, int bumps, int pings)
        {
            int score = Score(seconds, bumps, pings);
            string outcome = state == RunState.Complete ? Rank(score) : "FAILED";
            return string.Format("{0} · {1} pts · {2:F1}s · {3} bump(s) · {4} ping(s)",
                outcome, score, seconds, bumps, pings);
        }

        /// <summary>
        /// How far apart two generated objectives must be (m) for a course to be worth running. Below this the
        /// "course" is one spot and the player never has to orient.
        /// </summary>
        public const float MinObjectiveSpacing = 6f;
    }
}
