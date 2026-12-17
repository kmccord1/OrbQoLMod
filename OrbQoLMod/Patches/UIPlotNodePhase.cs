using HarmonyLib;

namespace OrbQoLMod.Patches
{
    using BigDouble = BreakEternity.BigDouble;

    [HarmonyPatch(typeof(UIPlotNodePhase), nameof(UIPlotNodePhase.RenderContent))]
    internal static class UIPlotNodePhase_RenderContent
    {
        [HarmonyPostfix]
        private static void Postfix(UIPlotNodePhase __instance)
        {
            if (__instance?.item == null || __instance.quantityText == null)
            {
                return;
            }

            BigDouble quantity = PlotNodeSO_QuantityHelpers.GetQuantity(__instance.item);
            __instance.quantityText.text =
                Utils.BeautifyNumber(BigDoubleBridge.ToOld(quantity));
        }
    }
}
