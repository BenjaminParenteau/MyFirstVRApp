using System;

namespace HighStakes.Environment.Audio
{
    /// <summary>
    /// The stride accumulator behind <c>FootstepAudio</c>: how far the player has travelled since the last step,
    /// and whether the next one lands. No Unity in it, so the pacing can be tested without a rig.
    /// <para>
    /// Footsteps are paced by <b>distance, not time</b>. Tying them to a timer makes them keep running when the
    /// player stops against a wall and makes them wrong at every speed but one; distance is self-correcting and
    /// costs nothing. <see cref="SurfaceLogic"/> answers the other half of the question — what the step lands on.
    /// </para>
    /// </summary>
    public static class FootstepLogic
    {
        /// <summary>Metres between steps at a walk. Roughly an adult stride, and the brief's figure.</summary>
        public const float Stride = 0.7f;

        /// <summary>
        /// The first step after standing still lands at a fraction of a full stride. Without this, moving off
        /// is silent for 0.7 m and the start of every movement feels weightless.
        /// </summary>
        public const float FirstStepFraction = 0.45f;

        /// <summary>
        /// A single frame moving further than this is a teleport, a door swap or a fast travel — not a stride.
        /// Walking at the rig's top speed covers nowhere near this in a frame, so there is no overlap to tune.
        /// Jumps get the one <c>env.teleport.arrive</c> cue instead of a burst of steps.
        /// </summary>
        public const float JumpDistance = 1.5f;

        /// <summary>How far to one side of the player's centre a step sounds (m), alternating left and right.</summary>
        public const float FootWidth = 0.11f;

        /// <summary>A frame's movement this small is drift or a joystick deadzone, not walking.</summary>
        public const float MinMovement = 0.0005f;

        /// <summary>True when a frame's movement is a jump rather than walking.</summary>
        public static bool IsJump(float distance) => distance >= JumpDistance;

        /// <summary>
        /// Add a frame's travel to <paramref name="accumulated"/> and report whether a step lands this frame.
        /// <para>
        /// At most one step per call, and the carried remainder is capped: if a long frame (or a hitch) banks
        /// several strides, the player would otherwise hear them machine-gun out over the following frames,
        /// which is worse than losing a step nobody can count.
        /// </para>
        /// </summary>
        /// <param name="accumulated">Distance banked since the last step. Caller owns it; reset it on a jump.</param>
        /// <param name="distance">Horizontal distance travelled this frame (m).</param>
        /// <param name="moving">False when the player has stopped, which arms the shorter first step.</param>
        /// <param name="stride">Metres per step; defaults to <see cref="Stride"/>.</param>
        public static bool Advance(ref float accumulated, float distance, bool moving, float stride = Stride)
        {
            if (stride <= 0f) return false;

            if (distance < MinMovement)
            {
                // Standing still re-arms the short first step, but only once the player has actually settled —
                // easing off the stick mid-stride shouldn't hand out a free step when they move again.
                if (!moving) accumulated = Math.Min(accumulated, stride * FirstStepFraction);
                return false;
            }

            accumulated += distance;
            if (accumulated < stride) return false;

            accumulated = Math.Min(accumulated - stride, stride * 0.5f);
            return true;
        }

        /// <summary>
        /// Where the step sounds relative to the player's centre, as a multiple of the travel direction's right
        /// vector. Alternating feet is most of what stops footsteps reading as a metronome in headphones.
        /// </summary>
        public static float FootOffset(int stepIndex) => (stepIndex & 1) == 0 ? -FootWidth : FootWidth;

        /// <summary>
        /// How loud a step is for the speed it was taken at: a slow walk is quieter than a run. Clamped so a
        /// crawl is still audible, because in the blackout a step the player can't hear is a step that didn't
        /// happen.
        /// </summary>
        public static float StepVolume(float speed, float topSpeed)
        {
            if (topSpeed <= 0f) return 1f;
            float t = speed / topSpeed;
            if (t < 0f) t = 0f;
            if (t > 1f) t = 1f;
            return 0.65f + 0.35f * t;
        }
    }
}
