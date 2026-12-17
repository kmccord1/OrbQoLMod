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
            BigDouble count = BigDouble.Zero;
            if ((bool)__instance.actionListVariable)
            {
                PlotNodeActionInstance target =
                    __instance.actionListVariable.FindInstance(instance) ?? instance;
                BigDouble current = PlotNodeActionInstance_Helpers.GetQuantity(target);
                BigDouble byCost = PlotNodeActionInstance_Helpers.GetMaximumRemInstancesBig(target);
                BigDouble byLevel = BigDouble.Max(
                    target.GetMaximumInstances() - current, BigDouble.Zero);
                BigDouble maxAffordable = BigDouble.Min(byCost, byLevel);
                count = MultiBuy_Helpers.Resolve(maxAffordable);
                if (current < target.GetMaximumInstances() && count > 0)
                {
                    PlotNodeActionInstance_Helpers.AddInstance(
                        __instance.actionListVariable, instance, count);
                    instance.GetAction().GetEquipSound().Play();
                    if (!MultiBuyTestLog.Enabled)
                    {
                        ((UIPlotNodeAction)__instance.GetRenderedItem(instance))?.Flash();
                    }
                }
                MultiBuy_Helpers.Record(
                    "PlotNodeAction.OnActionClick", selection, count.ToInt(), start);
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
                BigDouble removable = BigDouble.Max(
                    PlotNodeActionInstance_Helpers.GetQuantity(instance)
                        - instance.GetMinimumInstances(),
                    BigDouble.Zero);
                count = MultiBuy_Helpers.Resolve(removable);
                if (count > 0)
                {
                    PlotNodeActionInstance_Helpers.RemoveInstance(
                        __instance.listVariable, instance, count);
                    GlobalVariables.GetCloseSfx().Play();
                }
            }

            MultiBuy_Helpers.Record(
                "PlotNodeAction.OnActionClick", selection, count.ToInt(), start);
            return false;
        }
    }
}
