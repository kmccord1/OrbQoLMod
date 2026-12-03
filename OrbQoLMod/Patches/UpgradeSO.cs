using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using HarmonyLib;

namespace OrbQoLMod.Patches
{
    using BigDouble = BreakEternity.BigDouble;

    internal static class UpgradeSO_Helpers
    {
        private static bool TryGetSingleLevelModifier(ValueModifierList perLevel, out ValueModifier modifier)
        {
            modifier = default;
            if (perLevel == null)
            {
                return false;
            }

            List<ValueModifier> modifiers = perLevel
                .ComputeModifiers()
                .Where(candidate => !candidate.IsEmpty())
                .ToList();
            if (modifiers.Count != 1)
            {
                return false;
            }

            modifier = modifiers[0];
            return modifier.type != ValueModifier.ValueModifierType.Reduction
                && modifier.type != ValueModifier.ValueModifierType.Exponent;
        }

        public static ResourceCostList GetBatchCost(UpgradeSO upgrade, int startLevel, int count)
        {
            if (count <= 0)
            {
                return new ResourceCostList();
            }

            ResourceCostList first = upgrade.GetLeveledCostList(0);
            if (first.costs.Count == 0 || first.costs.All(cost => cost.GetValue() <= 0))
            {
                return first.Multiply(count);
            }

            ValueModifierList perLevel = upgrade.resourceCostModPerLevel.GetValue();
            if (perLevel == null || perLevel.modifiers.Count == 0)
            {
                return first.Multiply(count);
            }

            if (TryGetSingleLevelModifier(perLevel, out ValueModifier modifier))
            {
                return upgrade.resourceCost
                    .SetToLevelSum(modifier, startLevel + count, startLevel)
                    .RoundToTwoSigs();
            }

            return upgrade.resourceCost
                .SetToLevelSumExpensive(perLevel, startLevel + count, startLevel)
                .RoundToTwoSigs();
        }

        public static int GetMaxAffordable(UpgradeSO upgrade, int maxLevels)
        {
            ResourceCostList first = upgrade.GetLeveledCostList(0);
            bool trivial = first.costs.Count == 0 || first.costs.All(cost => cost.GetValue() <= 0);
            if (trivial)
            {
                return int.MaxValue;
            }

            ValueModifierList perLevel = upgrade.resourceCostModPerLevel.GetValue();
            if (perLevel == null || perLevel.modifiers.Count == 0)
            {
                BigDouble times = first.MaximumCostTimes();
                return times.ToInt();
            }

            if (!TryGetSingleLevelModifier(perLevel, out ValueModifier modifier))
            {
                int computedCount = perLevel.ComputeModifiers().Count(candidate => !candidate.IsEmpty());
                return computedCount == 0 ? first.MaximumCostTimes().ToInt() : -1;
            }

            BigDouble max = BigDouble.MaxValue;
            foreach (ResourceTuple cost in first.costs)
            {
                if (cost.resource == null || cost.GetValue() <= 0)
                {
                    continue;
                }

                BigDouble affordable = cost.resource.GetMaxSpends(cost.GetValue(), modifier, 0);
                max = BigDouble.Min(max, affordable);
            }

            if (BigDouble.IsInfinity(max) || BigDouble.IsNaN(max))
            {
                return int.MaxValue;
            }

            int result = max.ToInt();
            return Math.Min(result, maxLevels);
        }

        public static int GetMaxWithinLevelRequirements(UpgradeSO upgrade, int startLevel, int cap)
        {
            if (cap <= 0)
            {
                return 0;
            }

            int low = 0;
            int high = cap;
            while (low < high)
            {
                int mid = low + (high - low + 1) / 2;
                if (upgrade.HasMetLevelRequirementsAt(startLevel + mid - 1))
                {
                    low = mid;
                }
                else
                {
                    high = mid - 1;
                }
            }
            return low;
        }
    }

    [HarmonyPatch(typeof(UpgradeSO), nameof(UpgradeSO.Purchase))]
    internal static class UpgradeSO_Purchase
    {
        [HarmonyPrefix]
        private static bool Prefix(UpgradeSO __instance)
        {
            long start = Stopwatch.GetTimestamp();
            int selection = MultiBuy_Helpers.Selection;

            int startLevel = __instance.level + __instance.queuedLevels;
            int room = Math.Max(0, ActionManager.GetRemainingRoom());
            if (room <= 0)
            {
                MultiBuy_Helpers.Record("Upgrade.Purchase", selection, 0, start);
                return false;
            }

            int cap = int.MaxValue - startLevel;
            if (__instance.HasFiniteLevels())
            {
                cap = Math.Min(cap, Math.Max(0, __instance.maxLevel - startLevel));
            }

            int searchCap = Math.Min(cap, MultiBuy_Helpers.SearchCapForQueueRoom(room));
            int maxAffordable = UpgradeSO_Helpers.GetMaxAffordable(__instance, searchCap);
            if (maxAffordable < 0)
            {
                maxAffordable = MultiBuy_Helpers.FindMaxAffordable(searchCap, amount =>
                    amount == 0 || UpgradeSO_Helpers.GetBatchCost(__instance, startLevel, amount).HasEnough());
            }

            cap = Math.Min(cap, maxAffordable);
            cap = Math.Min(cap, room);
            if (cap > 0
                && __instance.prerequisitesPerLevel != null
                && __instance.prerequisitesPerLevel.prerequisites.Count > 0)
            {
                cap = UpgradeSO_Helpers.GetMaxWithinLevelRequirements(__instance, startLevel, cap);
            }

            int count = MultiBuy_Helpers.Resolve(cap);
            if (count <= 0)
            {
                MultiBuy_Helpers.Record("Upgrade.Purchase", selection, 0, start);
                return false;
            }

            if (count > 0)
            {
                UpgradeSO_Helpers.GetBatchCost(__instance, startLevel, count).PerformCost();
                __instance.effectChannel.Update("purchase");
                __instance.QueueAction(count);
                if (count > 1)
                {
                    EventLogManager.CreateMousePopup(new TooltipNode(
                        LocalizationManager.GetString("Upgrade", 2, count.ToString(), __instance.GetName())));
                }
                else
                {
                    EventLogManager.CreateMousePopup(new TooltipNode(
                        LocalizationManager.GetString("Upgrade", 3, __instance.GetName())));
                }
            }

            MultiBuy_Helpers.Record("Upgrade.Purchase", selection, count, start);
            return false;
        }
    }
}
