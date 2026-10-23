#if RW17
using System;
namespace TorannMagic.Reforge
{
    /// <summary>Reference curve, in thousandths of XP. Storage exhaustion saturates explicitly.</summary>
    public static class CareerCurve
    {
        const int SearchLimit = 2000000;
        static long Bound(decimal value) => value >= long.MaxValue ? long.MaxValue : (long)value;
        public static long IncrementalUnits(int level)
        {
            if (level < 1)
                throw new ArgumentOutOfRangeException(nameof(level));
            decimal n = level - 1m;
            return Bound((100m + 25m * n + 5m * n * n) * 1000m);
        }
        static decimal ExactCumulative(int level)
        {
            decimal n = level - 1m;
            return (100m * n + 25m * n * (n - 1m) / 2m + 5m * n * (n - 1m) * (2m * n - 1m) / 6m) * 1000m;
        }
        public static long CumulativeUnits(int level)
        {
            if (level < 1)
                throw new ArgumentOutOfRangeException(nameof(level));
            return level > SearchLimit ? long.MaxValue : Bound(ExactCumulative(level));
        }
        public static int LevelForUnits(long units)
        {
            if (units < 0)
                throw new ArgumentOutOfRangeException(nameof(units));
            int low = 1, high = SearchLimit;
            while (low + 1 < high)
            {
                int mid = low + (high - low) / 2;
                if (ExactCumulative(mid) <= units)
                    low = mid;
                else
                    high = mid;
            }
            return low;
        }
        public static long AwardedPoints(int level)
        {
            if (level < 1)
                throw new ArgumentOutOfRangeException(nameof(level));
            return Math.Min(level - 1, 39);
        }
    }
}
#endif
