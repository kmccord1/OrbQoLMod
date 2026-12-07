using System;
using System.Diagnostics;
using HarmonyLib;

using OrbQoLMod.Helpers;

namespace OrbQoLMod.Patches
{
    [HarmonyPatch(typeof(UIPlotNodeActionList), nameof(UIPlotNodeActionList.OnActionClick))]
    internal static class UIPlotNodeActionList_OnActionClick
    {
        [HarmonyPrefix]
        private static bool Prefix(UIPlotNodeActionList __instance, PlotNodeActionInstance instance)
        {
            long start = Stopwatch.GetTimestamp();
            int selection = MultiBuy_Helpers.Selection;
            int count = 0;
            if ((bool)__instance.actionListVariable)
            {
                int byCost = instance.GetMaximumRemInstances();
                int byLevel = instance.GetMaximumInstances() - instance.quantity;
                int maxAffordable = Math.Max(0, Math.Min(byCost, byLevel));
                count = MultiBuy_Helpers.Resolve(maxAffordable);
                if (instance.quantity < instance.GetMaximumInstances() && count > 0)
                {
                    __instance.actionListVariable.AddInstance(instance, count);
                    instance.GetAction().GetEquipSound().Play();
                    if (!MultiBuyTestLog.Enabled)
                    {
                        ((UIPlotNodeAction)__instance.GetRenderedItem(instance))?.Flash();
                    }
                }
                MultiBuy_Helpers.Record("PlotNodeAction.OnActionClick", selection, count, start);
                return false;
            }

            if (!__instance.listVariable)
            {
                MultiBuy_Helpers.Record("PlotNodeAction.OnActionClick", selection, 0, start);
                return false;
            }

            if (instance.IsAtMinimumQuantity())
            {
                instance.Cancel();
                if (!instance.CanBeRefunded())
                {
                    GlobalVariables.GetCancelSfx().Play();
                }
                else
                {
                    GlobalVariables.GetCloseSfx().Play();
                }
            }
            else
            {
                int maxRemovable = Math.Max(0, instance.quantity - instance.GetMinimumInstances());
                count = MultiBuy_Helpers.Resolve(maxRemovable);
                if (count > 0)
                {
                    __instance.listVariable.RemoveInstance(instance, count);
                    GlobalVariables.GetCloseSfx().Play();
                }
            }

            MultiBuy_Helpers.Record("PlotNodeAction.OnActionClick", selection, count, start);
            return false;
        }
    }
}
