using HarmonyLib;

namespace OrbQoLMod.Patches
{
    [HarmonyPatch(typeof(UIDiscoverableItem), "PostSetup")]
    internal static class UIDiscoverableItem_PostSetup
    {
        [HarmonyPostfix]
        private static void Postfix(UIDiscoverableItem __instance)
        {
            if (__instance == null
                || __instance.item == null
                || __instance.enhancedDiscoveryText == null)
            {
                return;
            }

            int rarity = __instance.item.GetDiscoveryRarityLevel();
            if (rarity > 1)
            {
                __instance.enhancedDiscoveryText.text =
                    "x" + Utils.BeautifyNumber(rarity);
            }
        }
    }
}
