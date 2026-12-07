using System;
using System.Diagnostics;
using HarmonyLib;

using OrbQoLMod.Helpers;

namespace OrbQoLMod.Patches
{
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
                int maxAffordable = Math.Max(0, instance.GetMaximumInstances() - instance.instances);
                int count = MultiBuy_Helpers.Resolve(maxAffordable);
                if (instance.instances < instance.GetMaximumInstances() && count > 0)
                {
                    __instance.actionListVariable.AddInstance(instance, count);
                    instance.GetAction().equipSound.Play();
                    if (!MultiBuyTestLog.Enabled)
                    {
                        ((UIHarvestAction)__instance.GetRenderedItem(instance))?.Flash();
                    }
                }
                MultiBuy_Helpers.Record("HarvestAction.OnActionClick", selection, count, start);
                return false;
            }

            if ((bool)__instance.listVariable)
            {
                int count = MultiBuy_Helpers.Resolve(instance.instances);
                if (count > 0)
                {
                    __instance.listVariable.RemoveInstance(instance, count);
                    GlobalVariables.GetCancelSfx().Play();
                }
                MultiBuy_Helpers.Record("HarvestAction.OnActionClick", selection, count, start);
                return false;
            }

            MultiBuy_Helpers.Record("HarvestAction.OnActionClick", selection, 0, start);
            return false;
        }
    }
}
