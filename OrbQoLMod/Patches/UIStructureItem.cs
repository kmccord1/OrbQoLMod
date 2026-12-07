using HarmonyLib;

namespace OrbQoLMod.Patches
{
    using BigDouble = BreakEternity.BigDouble;
    [HarmonyPatch(typeof(UIStructureItem), nameof(UIStructureItem.RenderContent))]
    internal static class UIStructureItem_RenderContent
    {
        [HarmonyPostfix]
        private static void Postfix(UIStructureItem __instance)
        {
            if (__instance.quantityElement == null)
            {
                return;
            }

            BigDouble queued = StructureSO_LevelHelpers.GetQueuedQuantity(__instance.item);
            BigDouble quantity = StructureSO_LevelHelpers.GetQuantity(__instance.item);
            __instance.quantityElement.text = queued > 0
                ? "+" + Utils.BeautifyNumber(queued)
                : (__instance.item.IsDisabled() ? "--" : Utils.BeautifyNumber(quantity));
        }
    }
}
