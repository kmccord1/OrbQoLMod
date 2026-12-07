using System;
using System.Diagnostics;
using HarmonyLib;

using OrbQoLMod.Helpers;

namespace OrbQoLMod.Patches
{
    using BigDouble = BreakEternity.BigDouble;

    [HarmonyPatch(typeof(UIHarvestList), nameof(UIHarvestList.OnHarvestClick))]
    internal static class UIHarvestList_OnHarvestClick
    {
        [HarmonyPrefix]
        private static bool Prefix(UIHarvestList __instance, HarvestElementSO harvestElement)
        {
            long start = Stopwatch.GetTimestamp();
            int selection = MultiBuy_Helpers.Selection;
            if (!harvestElement)
            {
                MultiBuy_Helpers.Record("Harvest.OnHarvestClick", selection, 0, start);
                return false;
            }

            if (__instance.isSelectionList)
            {
                GlobalVariables.GetCancelSfx().Play();
                int maxAffordable = __instance.listVariable.GetStacks(harvestElement);
                int count = MultiBuy_Helpers.Resolve(maxAffordable);
                if (count > 0)
                {
                    __instance.listVariable.RemoveInstance(harvestElement, count);
                }
                MultiBuy_Helpers.Record("Harvest.OnHarvestClick", selection, count, start);
                return false;
            }

            if ((bool)__instance.addSelectionList)
            {
                harvestElement.GetMainType().harvestSound.Play();
                int maxAffordable = BigDoubleBridge.ToNew(harvestElement.MaximumNumberInstances()).ToInt();
                int count = MultiBuy_Helpers.Resolve(maxAffordable);
                if (count > 0)
                {
                    __instance.addSelectionList.AddInstance(harvestElement, count);
                }
                MultiBuy_Helpers.Record("Harvest.OnHarvestClick", selection, count, start);
                return false;
            }

            MultiBuy_Helpers.Record("Harvest.OnHarvestClick", selection, 0, start);
            return false;
        }
    }
}
