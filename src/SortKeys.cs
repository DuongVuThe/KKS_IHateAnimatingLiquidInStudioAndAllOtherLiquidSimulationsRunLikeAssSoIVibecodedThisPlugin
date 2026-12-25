// Open source under the GNU GPL, version 3, with extra permissions: see LICENSE and LICENSE-EXTRA.md
namespace IHateAnimatingLiquidInStudioAndAllOtherLiquidSimulationsRunLikeAssSoIVibecodedThisPlugin
{
    /// <summary>
    /// 0.20.1: sorts numbers and what belongs to them, smallest first. KK's old runtime packs both numbers of every
    /// comparison into objects, some 130 KB a frame while a burst flies. This is its own way of sorting, step by step,
    /// so that equal numbers end in the same order as before, for plain numbers.
    /// </summary>
    internal static class SortKeys
    {
        public static void Sort(float[] keys, int[] items, int count)
        {
#if KKS
            System.Array.Sort(keys, items, 0, count);
#else
            if (count > 1) Part(keys, items, 0, count - 1);
#endif
        }

#if !KKS
        private static void Part(float[] keys, int[] items, int low0, int high0)
        {
            if (low0 >= high0) return;
            int low = low0, high = high0;
            float mid = keys[low + (high - low) / 2];
            while (true)
            {
                while (low < high0 && keys[low] < mid) low++;
                while (high > low0 && mid < keys[high]) high--;
                if (low > high) break;
                float k = keys[low]; keys[low] = keys[high]; keys[high] = k;
                int v = items[low]; items[low] = items[high]; items[high] = v;
                low++;
                high--;
            }
            if (low0 < high) Part(keys, items, low0, high);
            if (low < high0) Part(keys, items, low, high0);
        }
#endif
    }
}
