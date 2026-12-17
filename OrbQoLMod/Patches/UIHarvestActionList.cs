using System;
using System.Diagnostics;
using HarmonyLib;

using OrbQoLMod.Helpers;

namespace OrbQoLMod.Patches
{
    using BigDouble = BreakEternity.BigDouble;

    [HarmonyPatch(typeof(UIHarvestActionList), nameof(UIHarvestActionList.OnActionClick))]
    internal static class UIHarvestActionList_OnActionClick
    {
        [HarmonyPrefix]
        private static bool Prefix(UIHarvestActionList __instance, HarvestActionInstance instance)
        {
            long start = Stopwatch.GetTimestamp();
            int selection = MultiBuy_Helpers.Selection;
            if ((bool)__instance.actionListVariable)
            {
                BigDouble current = HarvestActionInstance_Helpers.Get(instance);
                BigDouble maximum = HarvestActionInstance_Helpers.GetMaximum(instance);
                BigDouble remaining = BigDouble.Max(maximum - current, BigDouble.Zero);
                BigDouble count = MultiBuy_Helpers.Resolve(remaining);
                if (count > 0)
                {
                    HarvestActionInstance_Helpers.AddInstance(
                        __instance.actionListVariable, instance, count);
                    instance.GetAction().equipSound.Play();
                    if (!MultiBuyTestLog.Enabled)
                    {
                        ((UIHarvestAction)__instance.GetRenderedItem(instance))?.Flash();
                    }
                }
                MultiBuy_Helpers.Record(
                    "HarvestAction.OnActionClick", selection, count.ToInt(), start);
                return false;
            }

            if ((bool)__instance.listVariable)
            {
                BigDouble count = MultiBuy_Helpers.Resolve(
                    HarvestActionInstance_Helpers.Get(instance));
                if (count > 0)
                {
                    HarvestActionInstance_Helpers.RemoveInstance(
                        __instance.listVariable, instance, count);
                    GlobalVariables.GetCancelSfx().Play();
                }
                MultiBuy_Helpers.Record(
                    "HarvestAction.OnActionClick", selection, count.ToInt(), start);
                return false;
            }

            MultiBuy_Helpers.Record("HarvestAction.OnActionClick", selection, 0, start);
            return false;
        }
    }

    [HarmonyPatch(typeof(UIHarvestAction), nameof(UIHarvestAction.RenderContent))]
    internal static class UIHarvestAction_RenderContent
    {
        [HarmonyPostfix]
        private static void Postfix(UIHarvestAction __instance)
        {
            if (__instance?.item == null || __instance.quantityEl == null)
            {
                return;
            }

            BigDouble quantity = HarvestActionInstance_Helpers.Get(__instance.item);
            __instance.quantityEl.text =
                Utils.BeautifyNumber(BigDoubleBridge.ToOld(quantity));
        }
    }
}
