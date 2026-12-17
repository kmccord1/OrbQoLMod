using HarmonyLib;

namespace OrbQoLMod.Patches
{
    using BigDouble = BreakEternity.BigDouble;

    [HarmonyPatch(typeof(UIPlotNode), nameof(UIPlotNode.RenderContent))]
    internal static class UIPlotNode_RenderContent
    {
        [HarmonyPostfix]
        private static void Postfix(UIPlotNode __instance)
        {
            if (__instance?.item == null || __instance.quantityText == null)
            {
                return;
            }

            BigDouble remaining =
                PlotNodeSO_QuantityHelpers.GetRemainingQuantity(__instance.item);
            __instance.quantityText.text =
                Utils.BeautifyNumber(BigDoubleBridge.ToOld(remaining));
        }
    }
}
