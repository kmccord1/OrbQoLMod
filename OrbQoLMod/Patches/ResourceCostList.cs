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
}
