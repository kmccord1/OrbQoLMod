using System;
using System.Diagnostics;

namespace OrbQoLMod.Helpers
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
                BigDouble wanted = PercentOfRaw(maxAffordable, selection).ceil();
                return BigDouble.Min(BigDouble.Max(wanted, BigDouble.One), maxAffordable);
            }

            return maxAffordable;
        }

        private static BigDouble PercentOfRaw(BigDouble value, int percent)
        {
            BigDouble scaled = value * percent;
            if (BigDouble.IsInfinity(scaled) && !BigDouble.IsInfinity(value))
            {
                BigDouble logValue = value.log10() + Math.Log10((double)percent / PercentScale);
                scaled = logValue.pow10();
                return BigDouble.IsInfinity(scaled) ? value : scaled;
            }
            return scaled / PercentScale;
        }

        public static BigDouble ResolveFloor(BigDouble maxAffordable)
        {
            if (!(maxAffordable > 0))
            {
                return BigDouble.Zero;
            }

            BigDouble floored = maxAffordable.floor();
            int selection = Selection;
            if (selection <= 1)
            {
                return BigDouble.Min(BigDouble.One, floored);
            }

            if (selection < MaxOption)
            {
                BigDouble wanted = PercentOfRaw(maxAffordable, selection).floor();
                return BigDouble.Min(BigDouble.Max(wanted, BigDouble.Zero), floored);
            }
            return floored;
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
            if (max <= 0 || !isAffordable(1))
            {
                return 0;
            }

            int low = 1;
            int step = 1;
            while (low < max)
            {
                int next = low > max - step ? max : low + step;
                if (next == low)
                {
                    break;
                }

                if (!isAffordable(next))
                {
                    int high = next - 1;
                    while (low < high)
                    {
                        int mid = low + (int)(((long)high - low + 1) / 2);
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

                low = next;
                step = step > max / 2 ? max : step * 2;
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
            return (int)Math.Max(cap, Math.Min(queueRoom, int.MaxValue - 1));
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


