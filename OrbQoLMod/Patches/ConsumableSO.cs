using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

using OrbQoLMod.Helpers;

namespace OrbQoLMod.Patches
{
    using BigDouble = BreakEternity.BigDouble;

    internal static class ConsumableSO_Helpers
    {
        private sealed class Box
        {
            public BigDouble MaxCreatedLevel;
        }

        private static readonly ConditionalWeakTable<ConsumableSO, Box> MaxCreatedLevels = new();

        public static BigDouble GetLevel(ConsumableCount count)
        {
            return count == null ? BigDouble.Zero : BigDoubleBridge.ToNew(count.si.GetLevel());
        }

        public static BigDouble GetStrongestLevel(ConsumableSO consumable)
        {
            if (consumable == null)
            {
                return BigDouble.One;
            }

            if (consumable.GetQuantity() > 0)
            {
                ConsumableCount strongest = GetStrongest(consumable.consumableCounts);
                if (strongest != null)
                {
                    return GetLevel(strongest);
                }
            }

            return GetMaxCreatedLevel(consumable);
        }

        public static BigDouble GetMaxCreatedLevel(ConsumableSO consumable)
        {
            Box box = MaxCreatedLevels.GetValue(consumable, static c => new Box { MaxCreatedLevel = c.maxCreatedLv });
            return box.MaxCreatedLevel;
        }

        public static void SyncMaxLevel(ConsumableSO consumable)
        {
            if (consumable == null)
            {
                return;
            }

            BigDouble max = consumable.maxCreatedLv;
            foreach (ConsumableCount count in consumable.consumableCounts ?? new List<ConsumableCount>())
            {
                BigDouble level = GetLevel(count);
                if (level > max)
                {
                    max = level;
                }
            }

            Box box = MaxCreatedLevels.GetValue(consumable, static _ => new Box());
            box.MaxCreatedLevel = max;
            consumable.maxCreatedLv = max.ToInt();
        }

        public static ConsumableCount GetStrongest(List<ConsumableCount> counts)
        {
            ConsumableCount best = null;
            BigDouble bestLevel = BigDouble.MinValue;
            foreach (ConsumableCount count in counts)
            {
                BigDouble level = GetLevel(count);
                if (best == null || level > bestLevel)
                {
                    best = count;
                    bestLevel = level;
                }
            }
            return best;
        }

        public static ConsumableCount GetWeakest(List<ConsumableCount> counts)
        {
            ConsumableCount worst = null;
            BigDouble worstLevel = BigDouble.MaxValue;
            foreach (ConsumableCount count in counts)
            {
                BigDouble level = GetLevel(count);
                if (worst == null || level < worstLevel)
                {
                    worst = count;
                    worstLevel = level;
                }
            }
            return worst;
        }

        public static int GetMaxFireQuantity(ConsumableSO consumable)
        {
            if (consumable == null || consumable.IsOnCooldown() || !consumable.HasEnoughUsage() || !consumable.HasEnoughCost())
            {
                return 0;
            }

            int remaining = consumable.GetRemainingQuantity();
            if (remaining <= 0)
            {
                return 0;
            }

            BigDouble byCost = consumable.consumeCost.IsEmpty()
                ? BigDouble.MaxValue
                : BigDoubleBridge.ToNew(consumable.consumeCost.MaximumCostTimes());
            return Math.Min(remaining, byCost.ToInt());
        }

        public static int RemoveWeakest(ConsumableSO consumable, int amount)
        {
            if (consumable == null || amount <= 0 || consumable.quantity <= 0)
            {
                return 0;
            }

            int remaining = Math.Min(amount, consumable.quantity);
            int removed = 0;
            List<ConsumableCount> ordered = consumable.consumableCounts
                .OrderBy(GetLevel)
                .ToList();

            foreach (ConsumableCount count in ordered)
            {
                if (remaining <= 0)
                {
                    break;
                }

                int take = Math.Min(remaining, count.qa);
                if (take <= 0)
                {
                    continue;
                }

                count.qa -= take;
                count.fr = Math.Max(0, count.fr - take);
                remaining -= take;
                removed += take;
                if (count.qa <= 0)
                {
                    consumable.consumableCounts.Remove(count);
                }
            }

            if (removed > 0)
            {
                consumable.quantity = Math.Max(0, consumable.quantity - removed);
            }

            return removed;
        }

        public static bool Gain(ConsumableSO consumable, ScalingInfo scalingInfoIn, int givenAmount, bool isFree)
        {
            if (!ConsumableSO.DebounceGain.IsAvailable())
            {
                return false;
            }

            ConsumableSO.DebounceGain.Trigger();

            ScalingInfo scalingInfo = scalingInfoIn.Clone().Blacklist(ScalingType.Speed, ScalingType.Ratio, ScalingType.CostMod, ScalingType.DrainCostMod);
            BigDouble level = BigDoubleBridge.ToNew(scalingInfo.GetLevel());
            int amount = givenAmount;
            int bonus = 0;

            if (consumable.GetBonusItemRating() > 0)
            {
                int fires = consumable.GetBonusItemRatingReport().GenerateNumFires();
                bonus += fires;
                if (bonus > 0)
                {
                    amount += bonus;
                    EventLogManager.CreateLog("Bonus", consumable).SetExtra($"x{bonus}");
                    consumable.effectObservables.Update("bonus");
                }
            }

            int maximumCarryLoad = consumable.GetMaximumCarryLoad();
            int guard = 100;
            int overflow = 0;
            amount = amount > maximumCarryLoad ? maximumCarryLoad : amount;

            while (maximumCarryLoad > 0 && consumable.quantity + amount > maximumCarryLoad && guard > 0)
            {
                guard--;
                overflow++;
                ConsumableCount weakest = GetWeakest(consumable.consumableCounts);
                if (weakest == null)
                {
                    break;
                }

                if (GetLevel(weakest) > level)
                {
                    amount--;
                }
                else
                {
                    weakest.DecrementQuantity();
                    consumable.quantity--;
                    if (weakest.GetQuantity() <= 0)
                    {
                        consumable.consumableCounts.Remove(weakest);
                    }
                }
            }

            if (amount > 0)
            {
                ConsumableCount count = consumable.consumableCounts.Find(existing => GetLevel(existing) == level);
                if (count == null)
                {
                    count = consumable.Create(scalingInfo);
                    consumable.consumableCounts.Add(count);
                }
                else
                {
                    count.UpdateTo(scalingInfo);
                }

                if (level > GetMaxCreatedLevel(consumable))
                {
                    Box box = MaxCreatedLevels.GetValue(consumable, static _ => new Box());
                    box.MaxCreatedLevel = level;
                }

                consumable.maxCreatedLv = GetMaxCreatedLevel(consumable).ToInt();
                count.AddQuantity(amount);
                if (isFree)
                {
                    count.AddFreeAmount(Mathf.Max(amount - overflow, 0));
                }

                consumable.quantity += amount;
                consumable.gainedSince += amount;
                consumable.visible = true;
                consumable.effectObservables.Update("gain");
                consumable.logBook.Add(TooltipNode.Prefix("Gain", consumable.CreateTooltipNode()));
                if (bonus > 0)
                {
                    consumable.logBook.Add($"(+{bonus} Bonus!)");
                }
            }

            return false;
        }
    }

    [HarmonyPatch(typeof(ConsumableSO), nameof(ConsumableSO.Gain))]
    internal static class ConsumableSO_Gain
    {
        [HarmonyPrefix]
        private static bool Prefix(ConsumableSO __instance, ScalingInfo scalingInfoIn, int givenAmount, bool isFree)
        {
            return ConsumableSO_Helpers.Gain(__instance, scalingInfoIn, givenAmount, isFree);
        }
    }

    [HarmonyPatch(typeof(ConsumableSO), nameof(ConsumableSO.SelectAndFire))]
    internal static class ConsumableSO_SelectAndFire
    {
        [HarmonyPrefix]
        private static bool Prefix(ConsumableSO __instance)
        {
            long start = Stopwatch.GetTimestamp();
            int selection = MultiBuy_Helpers.Selection;
            int maxAffordable = ConsumableSO_Helpers.GetMaxFireQuantity(__instance);
            int count = MultiBuy_Helpers.Resolve(maxAffordable);

            if (count > 0)
            {
                __instance.consumeCost.Multiply(count).PerformCost();
                __instance.queuedQuantity += count;
                Inventory.QueueConsumable(__instance);
            }

            MultiBuy_Helpers.Record("Consumable.SelectAndFire", selection, count, start);
            return false;
        }
    }

    [HarmonyPatch(typeof(ConsumableSO), nameof(ConsumableSO.Discard))]
    internal static class ConsumableSO_Discard
    {
        [HarmonyPrefix]
        private static bool Prefix(ConsumableSO __instance, int amount)
        {
            long start = Stopwatch.GetTimestamp();
            int selection = MultiBuy_Helpers.Selection;
            int count = MultiBuy_Helpers.Resolve(__instance.quantity);
            int removed = ConsumableSO_Helpers.RemoveWeakest(__instance, count);
            MultiBuy_Helpers.Record("Consumable.Discard", selection, removed, start);
            return false;
        }
    }

    [HarmonyPatch(typeof(ConsumableCount), nameof(ConsumableCount.GetStrongest))]
    internal static class ConsumableCount_GetStrongest
    {
        [HarmonyPrefix]
        private static bool Prefix(List<ConsumableCount> counts, ref ConsumableCount __result)
        {
            __result = ConsumableSO_Helpers.GetStrongest(counts);
            return false;
        }
    }

    [HarmonyPatch(typeof(ConsumableCount), nameof(ConsumableCount.GetWeakest))]
    internal static class ConsumableCount_GetWeakest
    {
        [HarmonyPrefix]
        private static bool Prefix(List<ConsumableCount> counts, ref ConsumableCount __result)
        {
            __result = ConsumableSO_Helpers.GetWeakest(counts);
            return false;
        }
    }

    [HarmonyPatch(typeof(ConsumableCount), nameof(ConsumableCount.Clean))]
    internal static class ConsumableCount_Clean
    {
        [HarmonyPrefix]
        private static bool Prefix(List<ConsumableCount> counts, ref List<ConsumableCount> __result)
        {
            List<ConsumableCount> list = ConsumableCount.RemoveEmpty(counts);
            if (list.Count <= ConsumableCount.OptimizedCount)
            {
                __result = list;
                return false;
            }

            List<ConsumableCount> source = list.OrderByDescending(ConsumableSO_Helpers.GetLevel).ToList();
            int quantity = source.Skip(ConsumableCount.OptimizedCount).Aggregate(0, (int total, ConsumableCount count) => total + count.qa);
            List<ConsumableCount> top = source.Take(ConsumableCount.OptimizedCount).ToList();
            top[ConsumableCount.OptimizedCount - 1] = top[ConsumableCount.OptimizedCount - 1].Clone().AddQuantity(quantity);
            __result = top;
            return false;
        }
    }

    [HarmonyPatch(typeof(ConsumableSO), nameof(ConsumableSO.GetStrongestLevel))]
    internal static class ConsumableSO_GetStrongestLevel
    {
        [HarmonyPrefix]
        private static bool Prefix(ConsumableSO __instance, ref int __result)
        {
            __result = ConsumableSO_Helpers.GetStrongestLevel(__instance).ToInt();
            return false;
        }
    }

    [HarmonyPatch(typeof(ConsumableSO), nameof(ConsumableSO.GetDisplayType))]
    internal static class ConsumableSO_GetDisplayType
    {
        [HarmonyPrefix]
        private static bool Prefix(ConsumableSO __instance, ref string __result)
        {
            __result = LocalizationManager.GetString("Consumable", 0, Utils.BeautifyInt(ConsumableSO_Helpers.GetStrongestLevel(__instance)), __instance.GetTypeName());
            return false;
        }
    }

    [HarmonyPatch(typeof(ConsumableSO), nameof(ConsumableSO.GetBaselineTooltipNodes))]
    internal static class ConsumableSO_GetBaselineTooltipNodes
    {
        [HarmonyPrefix]
        private static bool Prefix(ConsumableSO __instance, ref List<TooltipNode> __result)
        {
            __result = __instance.GetTrueTooltipNodes(__instance.Create(ScalingInfo.Basic(ConsumableSO_Helpers.GetStrongestLevel(__instance))));
            return false;
        }
    }

    [HarmonyPatch(typeof(ConsumableSO.ConsumableGainEffect), nameof(ConsumableSO.ConsumableGainEffect.GetTooltipNodes))]
    internal static class ConsumableGainEffect_GetTooltipNodes
    {
        [HarmonyPrefix]
        private static bool Prefix(ConsumableSO.ConsumableGainEffect __instance, EffectExecutionInfo info, ref List<TooltipNode> __result)
        {
            List<TooltipNode> list = new List<TooltipNode>();
            string level = Utils.BeautifyInt(BigDoubleBridge.ToNew(info.GetScalingInfo().GetLevel()));
            TooltipNode node = TooltipNode.Suffix(__instance.consumable.CreateTooltipNode(), ($"(Lv {level})", GlobalVariables.GetSubColor()));
            list.Add(info.IsConcise() ? node : TooltipNode.Prefix("Gain", node));
            if (!info.IsConcise())
            {
                list.Add(TooltipNode.BoxedNode(__instance.consumable.GetTooltipNodeAtScale(__instance.filterScaling.ModifyScalingInfo(info.GetScalingInfo()))));
            }

            __result = list;
            return false;
        }
    }

    [HarmonyPatch(typeof(ConsumableSO), nameof(ConsumableSO.ResetData))]
    internal static class ConsumableSO_ResetData
    {
        [HarmonyPostfix]
        private static void Postfix(ConsumableSO __instance)
        {
            ConsumableSO_Helpers.SyncMaxLevel(__instance);
        }
    }

    [HarmonyPatch(typeof(ConsumableSO.ConsumableSaveData), nameof(ConsumableSO.ConsumableSaveData.ApplyTo))]
    internal static class ConsumableSaveData_ApplyTo
    {
        [HarmonyPostfix]
        private static void Postfix(ConsumableSO consumable)
        {
            ConsumableSO_Helpers.SyncMaxLevel(consumable);
        }
    }
}
