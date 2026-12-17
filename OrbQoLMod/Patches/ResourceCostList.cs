using System;
using HarmonyLib;

namespace OrbQoLMod.Patches
{
    using BigDouble = BreakEternity.BigDouble;

    internal static class ResourceCostList_Helpers
    {
        public static bool HasEnough(ResourceCostList list)
        {
            if (list?.costs == null)
            {
                return true;
            }

            foreach (ResourceTuple cost in list.costs)
            {
                if (cost.resource == null)
                {
                    continue;
                }
                if (cost.resource.bandwidthResource)
                {
                    if (!cost.resource.HasUsageMissing(cost.GetValue()))
                    {
                        return false;
                    }
                    continue;
                }
                BigDouble qty = BigDoubleBridge.ToNew(cost.resource.quantity);
                BigDouble spend = BigDoubleBridge.ToNew(cost.resource.GetTrueSpend(cost.GetValue()));
                if (qty < spend)
                {
                    return false;
                }
            }
            return true;
        }
    }

    [HarmonyPatch(typeof(ResourceCostList), nameof(ResourceCostList.HasEnough))]
    internal static class ResourceCostList_HasEnough
    {
        [HarmonyPrefix]
        private static bool Prefix(ResourceCostList __instance, ref bool __result)
        {
            __result = ResourceCostList_Helpers.HasEnough(__instance);
            return false;
        }
    }

    [HarmonyPatch(typeof(ResourceCostList), nameof(ResourceCostList.MaximumCostTimes), new Type[0])]
    internal static class ResourceCostList_MaximumCostTimes
    {
        [HarmonyPrefix]
        private static bool Prefix(
            ResourceCostList __instance, ref global::BigDouble __result)
        {
            if (__instance?.costs == null || __instance.costs.Count == 0)
            {
                __result = BigDoubleBridge.ToOld(BigDouble.PositiveInfinity);
                return false;
            }

            BigDouble left = BigDouble.PositiveInfinity;
            foreach (ResourceTuple cost in __instance.costs)
            {
                if (cost.resource == null)
                {
                    continue;
                }

                left = BigDouble.Min(
                    left,
                    BigDoubleBridge.ToNew(cost.resource.GetMaxSpends(cost.GetValue())));
            }

            __result = BigDoubleBridge.ToOld(BigDouble.Max(left, BigDouble.Zero));
            return false;
        }
    }
}
