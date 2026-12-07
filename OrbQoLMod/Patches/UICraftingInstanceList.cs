using System;
using System.Diagnostics;
using HarmonyLib;

using OrbQoLMod.Helpers;

namespace OrbQoLMod.Patches
{
    [HarmonyPatch(typeof(UICraftingInstanceList), nameof(UICraftingInstanceList.OnClickInstance))]
    internal static class UICraftingInstanceList_OnClickInstance
    {
        [HarmonyPrefix]
        private static bool Prefix(UICraftingInstanceList __instance, CraftingInstance instance)
        {
            long start = Stopwatch.GetTimestamp();
            int selection = MultiBuy_Helpers.Selection;
            if (!__instance.isAutoList)
            {
                return true;
            }

            int maxAffordable = instance.GetAutomationQuantity();
            int count = MultiBuy_Helpers.Resolve(maxAffordable);
            if (count > 0)
            {
                __instance.listVariable.RemoveAutomation(instance, -count);
            }
            MultiBuy_Helpers.Record("Crafting.RemoveAutomation", selection, count, start);
            return false;
        }
    }
}
