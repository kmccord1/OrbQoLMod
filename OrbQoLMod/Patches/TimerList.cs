using System.Runtime.CompilerServices;
using HarmonyLib;

namespace OrbQoLMod.Patches
{
    using BigDouble = BreakEternity.BigDouble;

    internal static class TimerList_Helpers
    {
        public const int MaxParallelTimers = 4096;

        private sealed class Box
        {
            public BigDouble Value;
        }

        private static readonly ConditionalWeakTable<TimerList, Box> Expired = new();
        private static readonly ConditionalWeakTable<TimerList, Box> QuantityHints = new();

        public static BigDouble GetExpiredBig(TimerList timers)
        {
            return timers != null && Expired.TryGetValue(timers, out Box box)
                ? box.Value
                : BigDouble.Zero;
        }

        private static void SetExpiredBig(TimerList timers, BigDouble value)
        {
            if (timers == null)
            {
                return;
            }
            Expired.GetValue(timers, static _ => new Box()).Value = value;
        }

        public static void SetQuantityHint(TimerList timers, BigDouble quantity)
        {
            if (timers == null)
            {
                return;
            }
            QuantityHints.GetValue(timers, static _ => new Box()).Value = quantity;
        }

        private static BigDouble GetQuantityHint(TimerList timers, int mirror)
        {
            if (timers != null
                && QuantityHints.TryGetValue(timers, out Box box)
                && box.Value > 0)
            {
                return box.Value;
            }
            return mirror > 0 ? mirror : BigDouble.Zero;
        }

        public static int SaturateQuantity(BigDouble quantity)
        {
            if (BigDouble.IsNaN(quantity))
            {
                return 0;
            }

            int value = quantity.ToInt();
            return value < 0 ? 0 : value;
        }

        public static void ApplyQuantityMirror(TimerList timers, BigDouble quantity)
        {
            if (timers == null)
            {
                return;
            }

            int mirror = SaturateQuantity(quantity);
            TimerList.TimerType type = timers.GetTimerType();
            if (type == TimerList.TimerType.Idle)
            {
                timers.q = mirror;
                return;
            }

            if (mirror <= 0)
            {
                timers.q = 0;
                timers.ds.Clear();
                return;
            }

            timers.q = mirror;
            if (timers.ds.Count == 0)
            {
                if (BigDoubleBridge.ToNew(timers.max) > 0)
                {
                    timers.ds.Add(timers.max);
                }
                return;
            }

            if (type == TimerList.TimerType.Single)
            {
                if (timers.ds.Count > 1)
                {
                    timers.ds.RemoveRange(1, timers.ds.Count - 1);
                }
                return;
            }

            int keep = mirror > MaxParallelTimers
                ? 1
                : System.Math.Min(mirror, MaxParallelTimers);
            if (timers.ds.Count > keep)
            {
                timers.ds.RemoveRange(keep, timers.ds.Count - keep);
            }
        }

        public static void SetQuantityBig(TimerList timers, BigDouble quantity)
        {
            if (timers == null)
            {
                return;
            }

            int mirror = SaturateQuantity(quantity);
            TimerList.TimerType type = timers.GetTimerType();
            if (type == TimerList.TimerType.Idle)
            {
                timers.q = mirror;
                return;
            }

            if (mirror <= 0)
            {
                timers.q = 0;
                timers.ds.Clear();
                return;
            }

            if (mirror > MaxParallelTimers)
            {
                ApplyQuantityMirror(timers, quantity);
                return;
            }

            SetQuantityBulk(timers, mirror);
        }

        public static bool SetQuantityBulk(TimerList timers, int nextQuantity)
        {
            if (timers == null)
            {
                return true;
            }

            TimerList.TimerType type = timers.GetTimerType();
            if (type == TimerList.TimerType.Idle)
            {
                return false;
            }

            int next = System.Math.Max(0, nextQuantity);
            if (type == TimerList.TimerType.Single)
            {
                int current = timers.GetCount();
                if (next > 0 && timers.ds.Count == 0)
                {
                    timers.ds.Add(timers.max);
                }

                timers.q = next;
                if (next > 0 && timers.ds.Count > 0)
                {
                    if (next < current)
                    {
                        timers.ds[0] = timers.max;
                    }
                    else if (timers.ds.Count > 1)
                    {
                        timers.ds.RemoveRange(1, timers.ds.Count - 1);
                    }
                }
                else if (next <= 0)
                {
                    timers.ds.Clear();
                }
                return true;
            }

            if (type != TimerList.TimerType.Parallel)
            {
                return false;
            }

            if (next <= 0)
            {
                timers.q = 0;
                timers.ds.Clear();
                return true;
            }

            if (next > MaxParallelTimers)
            {
                if (timers.ds.Count == 0)
                {
                    timers.ds.Add(timers.max);
                }
                else if (timers.ds.Count > 1)
                {
                    timers.ds.RemoveRange(1, timers.ds.Count - 1);
                }

                timers.q = next;
                return true;
            }

            int count = timers.ds.Count;
            if (next < count)
            {
                timers.ds.RemoveRange(next, count - next);
            }
            else
            {
                for (int i = count; i < next; i++)
                {
                    timers.ds.Add(timers.max);
                }
            }

            timers.q = next;
            return true;
        }

        public static bool IncrementParallelAggregate(
            TimerList timers, global::BigDouble deltaTime)
        {
            timers.expiredThisFrame = 0;
            SetExpiredBig(timers, BigDouble.Zero);
            int quantity = timers.GetCount();
            if (quantity <= 0 || timers.ds.Count == 0)
            {
                return false;
            }

            BigDouble timeLeft = BigDoubleBridge.ToNew(timers.ds[0])
                - BigDoubleBridge.ToNew(deltaTime);
            if (timeLeft > 0)
            {
                timers.ds[0] = BigDoubleBridge.ToOld(timeLeft);
                return false;
            }

            BigDouble total = GetQuantityHint(timers, quantity);
            timers.q = 0;
            timers.ds.Clear();
            timers.expiredThisFrame = SaturateQuantity(total);
            SetExpiredBig(timers, total);
            ApplyQuantityMirror(timers, BigDouble.Zero);
            return false;
        }

        public static void Sanitize(TimerList timers, TimerList.TimerType type)
        {
            if (timers == null)
            {
                return;
            }

            if (timers.q < 0)
            {
                timers.q = 0;
                timers.ds.Clear();
                return;
            }

            if (type == TimerList.TimerType.Single)
            {
                if (timers.q > 0 && timers.ds.Count == 0
                    && BigDoubleBridge.ToNew(timers.max) > 0)
                {
                    timers.ds.Add(timers.max);
                }
                else if (timers.ds.Count > 1)
                {
                    timers.ds.RemoveRange(1, timers.ds.Count - 1);
                }
                else if (timers.q <= 0)
                {
                    timers.ds.Clear();
                }
                return;
            }

            if (type != TimerList.TimerType.Parallel)
            {
                return;
            }

            if (timers.q <= 0)
            {
                timers.q = 0;
                timers.ds.Clear();
                return;
            }

            if (timers.ds.Count == 0)
            {
                if (BigDoubleBridge.ToNew(timers.max) <= 0)
                {
                    return;
                }
                timers.ds.Add(timers.max);
            }

            int keep = timers.q > MaxParallelTimers
                ? 1
                : System.Math.Min(timers.q, MaxParallelTimers);
            if (timers.ds.Count > keep)
            {
                timers.ds.RemoveRange(keep, timers.ds.Count - keep);
            }
        }

        public static bool IncrementSingle(TimerList timers, global::BigDouble deltaTime)
        {
            timers.expiredThisFrame = 0;
            SetExpiredBig(timers, BigDouble.Zero);
            int quantity = timers.GetCount();
            if (quantity <= 0 || timers.ds.Count == 0)
            {
                return false;
            }

            BigDouble timeLeft = BigDoubleBridge.ToNew(timers.ds[0])
                - BigDoubleBridge.ToNew(deltaTime);
            if (timeLeft > 0)
            {
                timers.ds[0] = BigDoubleBridge.ToOld(timeLeft);
                return false;
            }

            BigDouble total = GetQuantityHint(timers, quantity);
            if (!(total > 0))
            {
                return false;
            }

            BigDouble max = BigDoubleBridge.ToNew(timers.max);
            BigDouble expiredBig;
            if (!(max > 0))
            {
                expiredBig = BigDouble.Min(total, BigDouble.One);
            }
            else
            {
                BigDouble overshoot = -timeLeft;
                BigDouble intervals = (overshoot / max).floor();
                expiredBig = intervals + BigDouble.One;
                if (expiredBig > total)
                {
                    expiredBig = total;
                }
            }

            BigDouble remaining = expiredBig >= total
                ? BigDouble.Zero
                : BigDoubleMath.SubtractOrKeep(total, expiredBig);
            timers.expiredThisFrame = SaturateQuantity(expiredBig);
            SetExpiredBig(timers, expiredBig);
            ApplyQuantityMirror(timers, remaining);
            if (remaining > 0)
            {
                BigDouble remainder = max > 0
                    ? (-timeLeft) - ((expiredBig - BigDouble.One) * max)
                    : BigDouble.Zero;
                BigDouble next = max - remainder;
                if (timers.ds.Count == 0)
                {
                    timers.ds.Add(timers.max);
                }
                else
                {
                    timers.ds[0] = BigDoubleBridge.ToOld(next > 0 ? next : timers.max);
                }
            }
            return false;
        }
    }

    [HarmonyPatch(typeof(TimerList), nameof(TimerList.SetQuantity))]
    internal static class TimerList_SetQuantity
    {
        [HarmonyPrefix]
        private static bool Prefix(TimerList __instance, int nextQ)
        {
            return !TimerList_Helpers.SetQuantityBulk(__instance, nextQ);
        }
    }

    [HarmonyPatch(typeof(TimerList), nameof(TimerList.Increment))]
    internal static class TimerList_Increment
    {
        [HarmonyPrefix]
        private static bool Prefix(TimerList __instance, global::BigDouble deltaTime)
        {
            if (__instance.GetTimerType() == TimerList.TimerType.Single)
            {
                TimerList_Helpers.IncrementSingle(__instance, deltaTime);
                return false;
            }

            if (__instance.GetTimerType() == TimerList.TimerType.Parallel
                && __instance.GetCount() > __instance.ds.Count)
            {
                TimerList_Helpers.IncrementParallelAggregate(__instance, deltaTime);
                return false;
            }

            return true;
        }
    }
}
