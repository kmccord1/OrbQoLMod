using System;
using System.Diagnostics;

namespace OrbQoLMod.Patches
{
    using BigDouble = BreakEternity.BigDouble;

    internal static class MultiBuy_Helpers
    {
        public const int MaxOption = 1000;
        private const int PercentScale = 100;

        public static int Selection
        {
            get
            {
                try
                {
                    IntVariable variable = GlobalVariables.GetMultiBuy();
                    return variable == null ? 1 : variable.AsInt();
                }
                catch
                {
                    return 1;
                }
            }
        }

        public static BigDouble Resolve(BigDouble maxAffordable)
        {
            if (!(maxAffordable > 0))
            {
                return BigDouble.Zero;
            }

            int selection = Selection;
            if (selection <= 1)
            {
                return BigDouble.One;
            }

            if (selection < MaxOption)
            {
                BigDouble wanted = (maxAffordable * selection / PercentScale).ceil();
                return BigDouble.Min(BigDouble.Max(wanted, BigDouble.One), maxAffordable);
            }

            return maxAffordable;
        }

        public static int Resolve(int maxAffordable)
        {
            if (maxAffordable <= 0)
            {
                return 0;
            }

            int selection = Selection;
            if (selection <= 1)
            {
                return 1;
            }

            if (selection < MaxOption)
            {
                BigDouble wanted = ((BigDouble)maxAffordable * selection / PercentScale).ceil();
                int result = wanted.ToInt();
                if (result < 1)
                {
                    result = 1;
                }
                return Math.Min(result, maxAffordable);
            }

            return maxAffordable;
        }

        public static int ResolveSliderStep(int maxValue)
        {
            int selection = Selection;
            if (selection <= 1)
            {
                return 1;
            }

            if (selection >= MaxOption)
            {
                return Math.Max(1, maxValue);
            }

            double wanted = maxValue * (selection / (double)PercentScale);
            int step = (int)Math.Ceiling(wanted);
            return Math.Max(1, step);
        }

        public static int FindMaxAffordable(int max, Func<int, bool> isAffordable)
        {
            if (max <= 0)
            {
                return 0;
            }

            int low = 0;
            int high = max;
            while (low < high)
            {
                int mid = low + (high - low + 1) / 2;
                if (isAffordable(mid))
                {
                    low = mid;
                }
                else
                {
                    high = mid - 1;
                }
            }
            return low;
        }

        public static int SearchCapForQueueRoom(int queueRoom)
        {
            if (queueRoom <= 0)
            {
                return 1;
            }

            long cap = (long)queueRoom * 20;
            if (cap > int.MaxValue - 1)
            {
                cap = int.MaxValue - 1;
            }
            return (int)Math.Max(cap, queueRoom);
        }

        public static void Record(string site, int selection, int count, long startTimestamp)
        {
            MultiBuyTestLog.Record(site, selection, count, startTimestamp);
        }
    }

    internal static class MultiBuyTestLog
    {
        public sealed class Entry
        {
            public string Site;
            public int Selection;
            public int Count;
            public double Ms;
        }

        public static readonly System.Collections.Generic.List<Entry> Entries = new();

        public static bool Enabled { get; set; }

        public static void Reset()
        {
            Entries.Clear();
        }

        public static void Record(string site, int selection, int count, long startTimestamp)
        {
            if (!Enabled)
            {
                return;
            }

            double elapsedMs = (Stopwatch.GetTimestamp() - startTimestamp) * 1000.0 / Stopwatch.Frequency;
            Entries.Add(new Entry { Site = site, Selection = selection, Count = count, Ms = elapsedMs });
            UnityEngine.Debug.Log($"[MultiBuy] site={site} selection={selection} count={count} ms={elapsedMs:F3}");
        }
    }
}
