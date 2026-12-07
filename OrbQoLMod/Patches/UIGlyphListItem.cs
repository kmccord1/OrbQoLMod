using HarmonyLib;
using Stacked;

namespace OrbQoLMod.Patches
{
    internal static class UIGlyphListItem_Helpers
    {
        public static string FormatQuantity(int quantity, int max)
        {
            return Utils.FractionStr(
                Utils.BeautifyNumber(quantity), Utils.BeautifyNumber(max));
        }
    }

    [HarmonyPatch(typeof(UIGlyphListItem), "GetRenderQuantityStr")]
    internal static class UIGlyphListItem_GetRenderQuantityStr
    {
        [HarmonyPrefix]
        private static bool Prefix(
            UIGlyphListItem __instance, int quantity, ref string __result)
        {
            if (__instance.stackEntryMode == StackEntryMode.Remove)
            {
                return true;
            }

            __result = UIGlyphListItem_Helpers.FormatQuantity(
                quantity, __instance.item.GetMaxUsages());
            return false;
        }
    }
}
