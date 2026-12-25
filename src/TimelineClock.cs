// Open source under the GNU GPL, version 3, with extra permissions: see LICENSE and LICENSE-EXTRA.md
using BepInEx.Bootstrap;

namespace IHateAnimatingLiquidInStudioAndAllOtherLiquidSimulationsRunLikeAssSoIVibecodedThisPlugin
{
    /// <summary>
    /// Timeline's clock, if Timeline is installed.
    ///
    /// Isolated behind reflection-free soft access: the fluid must run with or without Timeline,
    /// and naming the type in the stepping code would make the whole plugin fail to load without
    /// it. Reading playback time rather than frame time is what makes the simulation reproduce
    /// during video export instead of drifting with render speed.
    /// </summary>
    internal static class TimelineClock
    {
        internal const string TimelineGuid = "com.joan6694.illusionplugins.timeline";

        private static bool _checked;
        private static bool _installed;

        public static bool Installed
        {
            get
            {
                if (!_checked)
                {
                    _installed = Chainloader.PluginInfos.ContainsKey(TimelineGuid);
                    _checked = true;
                }
                return _installed;
            }
        }

        public static bool IsPlaying => Installed && Query();

        private static bool Query()
        {
            try { return global::Timeline.Timeline.isPlaying; }
            catch { return false; }
        }

        public static float PlaybackTime
        {
            get
            {
                if (!Installed) return 0f;
                try { return global::Timeline.Timeline.playbackTime; }
                catch { return 0f; }
            }
        }

        public static float Duration
        {
            get
            {
                if (!Installed) return 0f;
                try { return global::Timeline.Timeline.duration; }
                catch { return 0f; }
            }
        }

        /// <summary>From the top, playing.</summary>
        public static void Restart()
        {
            if (!Installed) return;
            try { global::Timeline.Timeline.Seek(0f); if (!global::Timeline.Timeline.isPlaying) global::Timeline.Timeline.Play(); }
            catch { }
        }

        /// <summary>Longest gap across a loop wrap still read as playback rather than a scrub.</summary>
        private const float MaxWrapStep = 0.45f;

        /// <summary>
        /// Playback time that passed between two readings of <see cref="PlaybackTime"/>, or -1 if
        /// the user scrubbed backwards.
        ///
        /// A looping timeline wraps from near its end to near zero. That frame still played one
        /// frame of animation, so it has to spend one frame of time: returning zero there - the
        /// old behaviour - skipped the motion measurement for the frame, and the next frame then
        /// saw two frames of movement over one frame's time. The resulting velocity spike was a
        /// jolt at every loop seam, and made a recorded loop never join itself.
        /// </summary>
        public static float Elapsed(float previous, float now)
        {
            float delta = now - previous;
            if (delta >= 0f) return delta;

            float duration = Duration;
            if (duration > 0f)
            {
                float wrapped = duration - previous + now;
                if (wrapped > 0f && wrapped <= MaxWrapStep) return wrapped;
            }
            return -1f;
        }
    }
}
