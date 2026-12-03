using System;
using System.Diagnostics;
using HarmonyLib;

namespace OrbQoLMod.Patches
{
    [HarmonyPatch(typeof(UICraftingPage), "ContextRecipeClick")]
    internal static class UICraftingPage_ContextRecipeClick
    {
        [HarmonyPrefix]
        private static bool Prefix(UICraftingPage __instance, CraftingRecipeSO recipe)
        {
            long start = Stopwatch.GetTimestamp();
            int selection = MultiBuy_Helpers.Selection;
            if (!__instance.automationView.IsActive())
            {
                return true;
            }

            global::BigDouble maxQuantity = CraftingRecipeSO_Helpers.GetMaxAffordable(
                recipe, __instance.craftingAutomationInstances.GetQuantity(recipe));
            int maxInstances = Math.Max(
                CraftingRecipeSO.CalcAutomatedQuantity(maxQuantity) - __instance.GetAutoCraftingQuantity(recipe),
                1);
            int instances = Math.Min(MultiBuy_Helpers.Resolve(maxInstances), maxInstances);
            if (instances > 0)
            {
                __instance.craftingAutomationInstances.AutomateCraft(recipe, instances);
            }
            MultiBuy_Helpers.Record("Crafting.Automation", selection, instances, start);
            return false;
        }
    }
}
