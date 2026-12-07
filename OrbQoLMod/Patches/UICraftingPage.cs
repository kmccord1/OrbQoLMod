using System;
using System.Diagnostics;
using HarmonyLib;

using OrbQoLMod.Helpers;

namespace OrbQoLMod.Patches
{
    using BigDouble = BreakEternity.BigDouble;

    [HarmonyPatch(typeof(UICraftingPage), nameof(UICraftingPage.UIStart))]
    internal static class UICraftingPage_UIStart
    {
        [HarmonyPostfix]
        private static void Postfix(UICraftingPage __instance)
        {
            UIValueSelectButton_Helpers.SetBigOnChange(
                __instance.startingLevelSelector,
                level =>
                {
                    CraftingRecipeTypeSO_LevelHelpers.SetStartingLevel(
                        __instance.mainCraftType, level);
                    __instance.craftingRecipeList.ForceRender();
                });
        }
    }

    [HarmonyPatch(typeof(UICraftingPage), nameof(UICraftingPage.UIUpdate))]
    internal static class UICraftingPage_UIUpdate
    {
        [HarmonyPostfix]
        private static void Postfix(UICraftingPage __instance)
        {
            CraftingRecipeTypeSO mainType = __instance.mainCraftType;
            BigDouble max = CraftingRecipeTypeSO_LevelHelpers.GetMaxStartingLevel(mainType);
            UIValueSelectButton_Helpers.SetClamp(
                __instance.startingLevelSelector, BigDouble.One, max);
            UIValueSelectButton_Helpers.SetValue(
                __instance.startingLevelSelector,
                BigDouble.Min(
                    CraftingRecipeTypeSO_LevelHelpers.GetStartingLevel(mainType), max));
        }
    }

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
