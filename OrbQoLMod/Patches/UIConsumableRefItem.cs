using HarmonyLib;
using UnityEngine;

namespace OrbQoLMod.Patches
{
    using BigDouble = BreakEternity.BigDouble;

    [HarmonyPatch(typeof(UIConsumableRefItem), nameof(UIConsumableRefItem.RenderContent))]
    internal static class UIConsumableRefItem_RenderContent
    {
        [HarmonyPostfix]
        private static void Postfix(UIConsumableRefItem __instance)
        {
            if (__instance?.item == null || __instance.quantityElement == null)
            {
                return;
            }

            __instance.quantityElement.text = Utils.BeautifyNumber(
                BigDoubleBridge.ToOld(
                    ConsumableSO_Helpers.GetQuantity(__instance.item)));
            if (__instance.cooldownTextElement != null
                && ConsumableSO_Helpers.GetQueued(__instance.item) > BigDouble.Zero)
            {
                __instance.cooldownTextElement.text = Utils.BeautifyNumber(
                    BigDoubleBridge.ToOld(
                        ConsumableSO_Helpers.GetQueued(__instance.item)));
            }
        }
    }

    [HarmonyPatch(typeof(UIConsumableRefItem), "GetQuantityColor")]
    internal static class UIConsumableRefItem_GetQuantityColor
    {
        [HarmonyPrefix]
        private static bool Prefix(UIConsumableRefItem __instance, ref Color __result)
        {
            if (__instance?.item == null)
            {
                return true;
            }

            BigDouble quantity = ConsumableSO_Helpers.GetQuantity(__instance.item);
            if (!(quantity > 0))
            {
                __result = GlobalVariables.GetNegativeColor();
                return false;
            }

            BigDouble maximum = ConsumableSO_Helpers.GetMaximumCarryLoadBig(__instance.item);
            __result = maximum > 0 && quantity >= maximum
                ? GlobalVariables.GetWarningColor()
                : Color.white;
            return false;
        }
    }
}
