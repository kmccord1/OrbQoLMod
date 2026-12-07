using HarmonyLib;

namespace OrbQoLMod.Patches
{
    using BigDouble = BreakEternity.BigDouble;

    [HarmonyPatch(typeof(UIActionableListItem), nameof(UIActionableListItem.RenderContent))]
    internal static class UIActionableListItem_RenderContent
    {
        [HarmonyPrefix]
        private static bool Prefix(UIActionableListItem __instance)
        {
            if (__instance == null || __instance.capacityText == null)
            {
                return true;
            }

            BigDouble total = ActionableListVariable_Helpers.GetTotal(__instance.item);
            BigDouble max = ActionableListVariable_Helpers.GetMaxQueued(__instance.item);
            string totalText = Utils.BeautifyNumber(BigDoubleBridge.ToOld(total));
            string fraction = total < max
                ? totalText
                : Utils.Colorize(totalText, GlobalVariables.GetWarningColor());
            __instance.capacityText.text = Utils.FractionStr(
                fraction, Utils.BeautifyNumber(BigDoubleBridge.ToOld(max)));
            return false;
        }
    }
}
