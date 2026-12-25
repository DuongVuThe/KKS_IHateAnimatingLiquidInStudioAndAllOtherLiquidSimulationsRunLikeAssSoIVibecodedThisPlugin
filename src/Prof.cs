// Open source under the GNU GPL, version 3, with extra permissions: see LICENSE and LICENSE-EXTRA.md
using System.Diagnostics;

namespace IHateAnimatingLiquidInStudioAndAllOtherLiquidSimulationsRunLikeAssSoIVibecodedThisPlugin
{
    /// <summary>
    /// Time spent in each part of a frame, added up until read. Two timestamps a part: cheap enough to stay in.
    /// 1-13 the steps of the strings (StrandSolver.Phase), 14 pools, 15 emitters, then the parts of a frame.
    /// </summary>
    internal static class Prof
    {
        // 13: bone matrices of skinned meshes (inside bake and refresh), 27: moving their shapes (inside bake)
        public const int Matrices = 13, SkinWork = 27;
        public const int Pools = 14, Emitters = 15, Bake = 16, FollowFirst = 17, After = 18, Present = 19,
            Refresh = 20, Places = 21, FollowStrands = 22, FollowPools = 23, Splats = 24, Upload = 25, Surfaces = 26, Rain = 28, Puddles = 29,
            Window = 30, Brush = 31, Record = 32, Count = 33;

        public static readonly long[] T = new long[Count];
        public static int Frames, Steps;

        /// <summary>For the tests: also counts the memory each part asks for (its rises, summed), on the main thread.</summary>
        public static bool Mem;
        public static readonly long[] M = new long[Count];
        private static long _m;

        public static long Now
        {
            get
            {
                // part 0: whatever is asked for outside the parts (also by the game and other plugins)
                if (Mem) { long m = System.GC.GetTotalMemory(false); if (m > _m) M[0] += m - _m; _m = m; }
                return Stopwatch.GetTimestamp();
            }
        }

        /// <summary>Adds the time since `since` to a part; gives the time now, for the next part.</summary>
        public static long Lap(int part, long since)
        {
            long now = Stopwatch.GetTimestamp();
            T[part] += now - since;
            if (Mem) { long m = System.GC.GetTotalMemory(false); if (m > _m) M[part] += m - _m; _m = m; }
            return now;
        }

        public static double Ms(int part) => T[part] * 1000.0 / Stopwatch.Frequency;

        public static void Reset()
        {
            for (int i = 0; i < Count; i++) { T[i] = 0; M[i] = 0; }
            Frames = 0; Steps = 0;
            _m = System.GC.GetTotalMemory(false);
        }
    }
}
