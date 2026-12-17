using HarmonyLib;

namespace OrbQoLMod.Patches
{
    using BigDouble = BreakEternity.BigDouble;

    [HarmonyPatch(typeof(UIPlotNodeAction), nameof(UIPlotNodeAction.RenderContent))]
    internal static class UIPlotNodeAction_RenderContent
    {
        [HarmonyPostfix]
        private static void Postfix(UIPlotNodeAction __instance)
        {
            if (__instance?.item == null || __instance.quantityEl == null)
            {
                return;
            }

            BigDouble quantity = PlotNodeActionInstance_Helpers.GetQuantity(__instance.item);
            __instance.quantityEl.text =
                Utils.BeautifyNumber(BigDoubleBridge.ToOld(quantity));
        }
    }

    [HarmonyPatch(typeof(UIPlotNodeAction), nameof(UIPlotNodeAction.CanInteract))]
    internal static class UIPlotNodeAction_CanInteract
    {
        [HarmonyPrefix]
        private static bool Prefix(UIPlotNodeAction __instance, ref bool __result)
        {
            if (!__instance.actionListVariable)
            {
                return true;
            }

            PlotNodeActionInstance selected =
                __instance.actionListVariable.FindInstance(__instance.item);
            if (selected == null)
            {
                __result = __instance.actionListVariable.HasEmptySpot()
                    && PlotNodeActionInstance_Helpers.HasEnoughForOneInstance(__instance.item);
                return false;
            }

            __result = PlotNodeActionInstance_Helpers.HasEnoughForOneInstance(selected)
                && PlotNodeActionInstance_Helpers.GetQuantity(selected)
                    < selected.GetMaximumInstances();
            return false;
        }
    }
}
