using System;
using System.Diagnostics;
using System.Linq;
using HarmonyLib;

using OrbQoLMod.Helpers;

namespace OrbQoLMod.Patches
{
    using BigDouble = BreakEternity.BigDouble;

    [HarmonyPatch(typeof(AlchemyInstanceListVariable), nameof(AlchemyInstanceListVariable.EngageAlchemy))]
    internal static class AlchemyInstanceListVariable_EngageAlchemy
    {
        [HarmonyPrefix]
        private static bool Prefix(AlchemyInstanceListVariable __instance, AlchemyRecipeSO alchemyRecipe)
        {
            long start = Stopwatch.GetTimestamp();
            int selection = MultiBuy_Helpers.Selection;

            if (!__instance.HasEmptySpot() && __instance.All(instance => instance.reference != alchemyRecipe))
            {
                MultiBuy_Helpers.Record("Alchemy.Engage", selection, 0, start);
                return false;
            }

            AlchemyInstance instance = __instance.FindInstance(alchemyRecipe);
            int freeSlots = instance?.GetRemainingFreeUsageSlots() ?? alchemyRecipe.GetFreeUsageSlots();
            int maxSlots = instance?.GetRemainingMaxUsageSlots() ?? alchemyRecipe.GetMaxUsageSlots();
            ResourceCostList usageCost = alchemyRecipe.GetUsageCost();
            int maxAffordable;
            if (usageCost.IsEmpty())
            {
                maxAffordable = Math.Max(0, maxSlots);
            }
            else
            {
                BigDouble affordable =
                    BigDoubleBridge.ToNew(usageCost.MaximumCostTimes()) + freeSlots;
                maxAffordable = Math.Max(0, Math.Min(maxSlots, affordable.ToInt()));
            }
            int count = MultiBuy_Helpers.Resolve(maxAffordable);

            if (count > 0)
            {
                __instance.AddAlchemyInstances(alchemyRecipe, count);
                GlobalVariables.GetMagicEquipSfx().Play();
            }

            MultiBuy_Helpers.Record("Alchemy.Engage", selection, count, start);
            return false;
        }
    }

    [HarmonyPatch(typeof(AlchemyInstanceListVariable), nameof(AlchemyInstanceListVariable.DisengageAlchemy))]
    internal static class AlchemyInstanceListVariable_DisengageAlchemy
    {
        [HarmonyPrefix]
        private static bool Prefix(AlchemyInstanceListVariable __instance, AlchemyRecipeSO alchemyRecipe)
        {
            long start = Stopwatch.GetTimestamp();
            int selection = MultiBuy_Helpers.Selection;
            AlchemyInstance instance = __instance.FindInstance(alchemyRecipe);
            int maxAffordable = instance == null ? 0 : instance.GetQueuedQuantity();
            int count = MultiBuy_Helpers.Resolve(maxAffordable);

            if (count > 0)
            {
                __instance.RemoveAlchemyInstances(alchemyRecipe, count);
            }

            GlobalVariables.GetCancelSfx().Play();
            MultiBuy_Helpers.Record("Alchemy.Disengage", selection, count, start);
            return false;
        }
    }
}
