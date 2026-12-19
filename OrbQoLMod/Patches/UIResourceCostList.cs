using HarmonyLib;

namespace OrbQoLMod.Patches
{
    [HarmonyPatch(typeof(UIResourceCostList), nameof(UIResourceCostList.Setup))]
    internal static class UIResourceCostList_Setup
    {
        [HarmonyPrefix]
        private static bool Prefix(UIResourceCostList __instance, ResourceCostList costListN, string prefix)
        {
            ResourceCostList current = __instance.costList;
            if (ReferenceEquals(current, costListN))
            {
                return true;
            }
            if (current == null || costListN == null || __instance.uiResourceCosts == null
                || !string.Equals(__instance.costPrefix, prefix))
            {
                return true;
            }
            var oldCosts = current.costs;
            var newCosts = costListN.costs;
            if (oldCosts == null || newCosts == null || oldCosts.Count != newCosts.Count
                || __instance.uiResourceCosts.Count != newCosts.Count)
            {
                return true;
            }
            for (int i = 0; i < newCosts.Count; i++)
            {
                if (!ReferenceEquals(oldCosts[i].resource, newCosts[i].resource))
                {
                    return true;
                }
            }
            __instance.costList = costListN;
            return false;
        }
    }
}

