using System.Collections.Generic;
using System.Linq;
using HarmonyLib;

namespace OrbQoLMod.Patches
{
    [HarmonyPatch(typeof(EnchantmentSO.EnchantTable), nameof(EnchantmentSO.EnchantTable.GetEnchantmentNodes))]
    internal static class EnchantTable_GetEnchantmentNodes
    {
        [HarmonyPrefix]
        private static bool Prefix(EnchantmentSO.EnchantTable __instance, ref List<TooltipNode> __result)
        {
            __result = new List<TooltipNode>
            {
                new TooltipNode(__instance.enchantments.Select(en =>
                    TooltipNode.CreateIconReference(en, $"{en.GetName()} {Utils.BeautifyNumber(en.scalingInfo.GetLevel())}")))
            };
            return false;
        }
    }

    [HarmonyPatch(typeof(EnchantmentSO.EnchantTable), nameof(EnchantmentSO.EnchantTable.GetBriefEnchantmentNodes))]
    internal static class EnchantTable_GetBriefEnchantmentNodes
    {
        [HarmonyPrefix]
        private static bool Prefix(EnchantmentSO.EnchantTable __instance, ref List<TooltipNode> __result)
        {
            __result = new List<TooltipNode>
            {
                new TooltipNode(__instance.enchantments.Select(en =>
                    TooltipNode.CreateIconReference(en, Utils.BeautifyNumber(en.scalingInfo.GetLevel()))))
            };
            return false;
        }
    }
}
