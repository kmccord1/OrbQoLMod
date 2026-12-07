using HarmonyLib;

namespace OrbQoLMod.Patches
{
    using BigDouble = BreakEternity.BigDouble;

    internal static class TimerList_Helpers
    {
        public static bool SetQuantityBulk(TimerList timers, int nextQuantity)
        {
            if (timers == null || timers.GetTimerType() != TimerList.TimerType.Single)
            {
                return false;
            }

            int current = timers.GetCount();
            if (nextQuantity > current)
            {
                if (current <= 0)
                {
                    if (timers.ds.Count == 0)
                    {
                        timers.ds.Add(timers.max);
                    }
                    else
                    {
                        timers.ds[0] = timers.max;
                    }
                }
                timers.q = nextQuantity;
                return true;
            }

            if (nextQuantity < current)
            {
                timers.q = System.Math.Max(0, nextQuantity);
                if (timers.ds.Count > 0)
                {
                    timers.ds[0] = timers.max;
                }
                return true;
            }

            return true;
        }

        public static bool IncrementSingle(TimerList timers, global::BigDouble deltaTime)
        {
            timers.expiredThisFrame = 0;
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

            BigDouble max = BigDoubleBridge.ToNew(timers.max);
            if (!(max > 0))
            {
                timers.q = quantity - 1;
                timers.expiredThisFrame = 1;
                timers.ds[0] = timers.max;
                return false;
            }

            BigDouble overshoot = -timeLeft;
            BigDouble intervals = (overshoot / max).floor();
            BigDouble expiredBig = intervals + BigDouble.One;
            int expired = expiredBig >= quantity ? quantity : expiredBig.ToInt();
            if (expired <= 0)
            {
                expired = 1;
            }

            timers.q = quantity - expired;
            timers.expiredThisFrame = expired;
            if (timers.q > 0)
            {
                BigDouble remainder = overshoot - intervals * max;
                BigDouble next = max - remainder;
                timers.ds[0] = BigDoubleBridge.ToOld(next > 0 ? next : max);
            }
            else
            {
                timers.ds[0] = timers.max;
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
            if (__instance.GetTimerType() != TimerList.TimerType.Single)
            {
                return true;
            }

            TimerList_Helpers.IncrementSingle(__instance, deltaTime);
            return false;
        }
    }
}
