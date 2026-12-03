using HarmonyLib;

namespace OrbQoLMod.Patches
{
    using BigDouble = BreakEternity.BigDouble;

    [HarmonyPatch(typeof(EnchantmentInstance), nameof(EnchantmentInstance.GetDisplayType))]
    internal static class EnchantmentInstance_GetDisplayType
    {
        [HarmonyPrefix]
        private static bool Prefix(EnchantmentInstance __instance, ref string __result)
        {
            __result = $"Lv {Utils.BeautifyNumber(__instance.scalingInfo.GetLevel())} Enchantment";
            return false;
        }
    }

    [HarmonyPatch(typeof(EnchantmentInstance), nameof(EnchantmentInstance.GetTooltipLabel))]
    internal static class EnchantmentInstance_GetTooltipLabel
    {
        [HarmonyPrefix]
        private static bool Prefix(EnchantmentInstance __instance, ref string __result)
        {
            __result = $"Lv {Utils.BeautifyNumber(__instance.scalingInfo.GetLevel())}";
            return false;
        }
    }

    [HarmonyPatch(typeof(EnchantmentInstance), nameof(EnchantmentInstance.IsStrongerThan))]
    internal static class EnchantmentInstance_IsStrongerThan
    {
        [HarmonyPrefix]
        private static bool Prefix(EnchantmentInstance __instance, EnchantmentInstance other, ref bool __result)
        {
            __result = BigDoubleBridge.ToNew(__instance.scalingInfo.GetLevel())
                > BigDoubleBridge.ToNew(other.scalingInfo.GetLevel());
            return false;
        }
    }
}
