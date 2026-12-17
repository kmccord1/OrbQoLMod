using HarmonyLib;

namespace OrbQoLMod.Patches
{
    using BigDouble = BreakEternity.BigDouble;

    [HarmonyPatch(typeof(HarvestTypeSO), nameof(HarvestTypeSO.ApplyLevels))]
    internal static class HarvestTypeSO_ApplyLevels
    {
        [HarmonyPrefix]
        private static bool Prefix(HarvestTypeSO __instance)
        {
            BigDouble level = BigDoubleBridge.ToNew(__instance.level.GetValue());
            if (level < 1)
            {
                return false;
            }

            if (__instance.harvestSpeedPerLevel)
            {
                __instance.harvestSpeedMod.Add(
                    __instance.harvestSpeedPerLevel.MultiplyScalar(level)
                        .SetReference(__instance));
            }
            if (__instance.growthSpeedPerLevel)
            {
                __instance.growthSpeedMod.Add(
                    __instance.growthSpeedPerLevel.MultiplyScalar(level)
                        .SetReference(__instance));
            }
            return false;
        }
    }
}
