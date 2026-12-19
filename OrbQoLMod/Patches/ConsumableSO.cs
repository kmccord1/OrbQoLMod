using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Newtonsoft.Json.Linq;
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

        private sealed class TotalBox
        {
            public BigDouble Quantity;
            public int QuantityMirror;
            public bool Initialized;
        }

        private sealed class QueueBox
        {
            public BigDouble Queued;
            public int Mirror;
            public bool Initialized;
        }

        private static readonly ConditionalWeakTable<ConsumableSO, TotalBox> Totals = new();
        private static readonly ConditionalWeakTable<ConsumableSO, QueueBox> Queues = new();

        public static BigDouble GetQuantity(ConsumableSO consumable)
        {
            if (consumable == null)
            {
                return BigDouble.Zero;
            }

            TotalBox box = Totals.GetValue(consumable, static c => new TotalBox
            {
                Quantity = c.quantity,
                QuantityMirror = c.quantity,
                Initialized = true
            });
            if (!box.Initialized)
            {
                box.Quantity = consumable.quantity;
                box.QuantityMirror = consumable.quantity;
                box.Initialized = true;
            }
            else if (consumable.quantity != box.QuantityMirror)
            {
                box.Quantity = consumable.quantity;
                box.QuantityMirror = consumable.quantity;
            }
            return box.Quantity;
        }

        public static void SetQuantityRaw(ConsumableSO consumable, BigDouble value)
        {
            if (consumable == null)
            {
                return;
            }

            if (BigDouble.IsNaN(value))
            {
                value = BigDouble.Zero;
            }
            value = BigDouble.Max(value, BigDouble.Zero).floor();
            TotalBox box = Totals.GetValue(consumable, static _ => new TotalBox());
            box.Quantity = value;
            box.Initialized = true;
            consumable.quantity = value.ToInt();
            box.QuantityMirror = consumable.quantity;
        }

        public static void AddQuantity(ConsumableSO consumable, BigDouble amount)
        {
            SetQuantityRaw(consumable, GetQuantity(consumable) + amount);
        }

        public static BigDouble CalculateQuantity(ConsumableSO consumable)
        {
            BigDouble total = BigDouble.Zero;
            foreach (ConsumableCount count in consumable.consumableCounts ?? new List<ConsumableCount>())
            {
                total += ConsumableCount_Helpers.GetQuantity(count);
            }
            SetQuantityRaw(consumable, total);
            return total;
        }

        public static BigDouble GetMaximumCarryLoadBig(ConsumableSO consumable)
        {
            IntVariable variable = GlobalVariables.GetGlobalConsumableType()?.maximumCarryLoad;
            return variable == null ? BigDouble.Zero : IntVariable_Helpers.GetValue(variable);
        }

        private static QueueBox GetQueueBox(ConsumableSO consumable)
        {
            QueueBox box = Queues.GetValue(consumable, static _ => new QueueBox());
            if (!box.Initialized)
            {
                box.Queued = consumable.queuedQuantity;
                box.Mirror = consumable.queuedQuantity;
                box.Initialized = true;
            }
            else if (consumable.queuedQuantity != box.Mirror)
            {
                box.Queued = consumable.queuedQuantity;
                box.Mirror = consumable.queuedQuantity;
            }
            return box;
        }

        public static BigDouble GetQueued(ConsumableSO consumable)
        {
            return consumable == null ? BigDouble.Zero : GetQueueBox(consumable).Queued;
        }

        public static void SetQueuedRaw(ConsumableSO consumable, BigDouble value)
        {
            if (consumable == null)
            {
                return;
            }

            if (BigDouble.IsNaN(value) || value < BigDouble.Zero)
            {
                value = BigDouble.Zero;
            }
            value = value.floor();
            QueueBox box = GetQueueBox(consumable);
            box.Queued = value;
            consumable.queuedQuantity = value.ToInt();
            box.Mirror = consumable.queuedQuantity;
        }

        public static void AddQueued(ConsumableSO consumable, BigDouble amount)
        {
            SetQueuedRaw(consumable, GetQueued(consumable) + amount);
        }

        public static BigDouble GetRemainingQuantityBig(ConsumableSO consumable)
        {
            if (consumable == null)
            {
                return BigDouble.Zero;
            }
            return BigDouble.Max(
                GetQuantity(consumable) - GetQueued(consumable),
                BigDouble.Zero);
        }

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

        public static void SetMaxCreatedLevelRaw(ConsumableSO consumable, BigDouble value)
        {
            if (consumable == null)
            {
                return;
            }

            if (BigDouble.IsNaN(value))
            {
                value = BigDouble.One;
            }

            Box box = MaxCreatedLevels.GetValue(consumable, static _ => new Box());
            box.MaxCreatedLevel = value;
            consumable.maxCreatedLv = value.ToInt();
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
            BigDouble bestLevel = BigDouble.Zero;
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
            BigDouble worstLevel = BigDouble.Zero;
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

        public static BigDouble GetMaxFireQuantityBig(ConsumableSO consumable)
        {
            if (consumable == null
                || consumable.IsOnCooldown()
                || !consumable.HasEnoughUsage()
                || !consumable.HasEnoughCost())
            {
                return BigDouble.Zero;
            }

            BigDouble remaining = GetRemainingQuantityBig(consumable);
            if (!(remaining > BigDouble.Zero))
            {
                return BigDouble.Zero;
            }

            if (consumable.consumeCost == null || consumable.consumeCost.IsEmpty())
            {
                return remaining;
            }

            BigDouble byCost = BigDoubleBridge.ToNew(consumable.consumeCost.MaximumCostTimes());
            if (BigDouble.IsNaN(byCost) || !(byCost > BigDouble.Zero))
            {
                return BigDouble.Zero;
            }
            return BigDouble.Min(remaining, byCost.floor());
        }

        public static int GetMaxFireQuantity(ConsumableSO consumable)
        {
            return GetMaxFireQuantityBig(consumable).ToInt();
        }

        public static BigDouble RemoveWeakestBig(ConsumableSO consumable, BigDouble amount)
        {
            if (consumable == null
                || !(amount > BigDouble.Zero)
                || !(GetQuantity(consumable) > BigDouble.Zero))
            {
                return BigDouble.Zero;
            }

            BigDouble remaining = BigDouble.Min(
                amount.floor(), GetQuantity(consumable));
            BigDouble removed = BigDouble.Zero;
            List<ConsumableCount> ordered = consumable.consumableCounts
                .OrderBy(GetLevel)
                .ToList();

            foreach (ConsumableCount count in ordered)
            {
                if (!(remaining > BigDouble.Zero))
                {
                    break;
                }

                BigDouble take = BigDouble.Min(
                    remaining, ConsumableCount_Helpers.GetQuantity(count));
                if (!(take > BigDouble.Zero))
                {
                    continue;
                }

                ConsumableCount_Helpers.AddQuantity(count, -take);
                ConsumableCount_Helpers.SetFreeRaw(count,
                    BigDouble.Max(ConsumableCount_Helpers.GetFree(count) - take, BigDouble.Zero));
                remaining -= take;
                removed += take;
                if (!(ConsumableCount_Helpers.GetQuantity(count) > BigDouble.Zero))
                {
                    consumable.consumableCounts.Remove(count);
                }
            }

            if (removed > BigDouble.Zero)
            {
                AddQuantity(consumable, -removed);
            }

            return removed;
        }

        public static int RemoveWeakest(ConsumableSO consumable, int amount)
        {
            return RemoveWeakestBig(consumable, new BigDouble(amount)).ToInt();
        }

        public static bool Gain(ConsumableSO consumable, ScalingInfo scalingInfoIn, int givenAmount, bool isFree)
        {
            return GainBig(consumable, scalingInfoIn, new BigDouble(givenAmount), isFree, true);
        }

        public static bool GainBig(
            ConsumableSO consumable,
            ScalingInfo scalingInfoIn,
            BigDouble givenAmount,
            bool isFree,
            bool checkDebounce)
        {
            if (consumable == null || scalingInfoIn == null)
            {
                return false;
            }

            if (checkDebounce)
            {
                if (!ConsumableSO.DebounceGain.IsAvailable())
                {
                    return false;
                }

                ConsumableSO.DebounceGain.Trigger();
            }

            ScalingInfo scalingInfo = scalingInfoIn.Clone().Blacklist(ScalingType.Speed, ScalingType.Ratio, ScalingType.CostMod, ScalingType.DrainCostMod);
            BigDouble level = BigDoubleBridge.ToNew(scalingInfo.GetLevel());
            BigDouble amount = BigDouble.Max(givenAmount, BigDouble.Zero);
            BigDouble bonus = BigDouble.Zero;

            BigDouble maximumCarryLoad = GetMaximumCarryLoadBig(consumable);
            bool hasMaximum = maximumCarryLoad > BigDouble.Zero;
            BigDouble currentQuantity = GetQuantity(consumable);
            if (hasMaximum
                && amount >= maximumCarryLoad
                && currentQuantity >= maximumCarryLoad)
            {
                return false;
            }

            bool cappedByMaximum = hasMaximum && amount >= maximumCarryLoad;
            if (!cappedByMaximum && consumable.GetBonusItemRating() > 0)
            {
                int fires = consumable.GetBonusItemRatingReport().GenerateNumFires();
                if (fires > 0)
                {
                    bonus = new BigDouble(fires);
                    amount += bonus;
                    if (hasMaximum && amount > maximumCarryLoad)
                    {
                        amount = maximumCarryLoad;
                    }
                    EventLogManager.CreateLog("Bonus", consumable).SetExtra($"x{fires}");
                    consumable.effectObservables.Update("bonus");
                }
            }

            BigDouble overflow = BigDouble.Zero;
            if (hasMaximum && amount > maximumCarryLoad)
            {
                amount = maximumCarryLoad;
            }

            if (hasMaximum)
            {
                BigDouble current = currentQuantity;
                BigDouble excess = current + amount - maximumCarryLoad;
                if (excess > BigDouble.Zero)
                {
                    if (excess > 100)
                    {
                        BigDouble room = maximumCarryLoad - current;
                        if (room < BigDouble.Zero)
                        {
                            room = BigDouble.Zero;
                        }
                        BigDouble originalAmount = amount;
                        if (amount > room)
                        {
                            amount = room;
                        }
                        BigDouble discarded = originalAmount - amount;
                        if (discarded > 100)
                        {
                            discarded = 100;
                        }
                        overflow = discarded;
                    }
                    else
                    {
                        int guard = 100;
                        while (guard > 0
                            && GetQuantity(consumable) + amount > maximumCarryLoad)
                        {
                            guard--;
                            overflow += BigDouble.One;
                            ConsumableCount weakest = GetWeakest(consumable.consumableCounts);
                            if (weakest == null)
                            {
                                break;
                            }

                            if (GetLevel(weakest) > level)
                            {
                                amount -= BigDouble.One;
                                if (amount < BigDouble.Zero)
                                {
                                    amount = BigDouble.Zero;
                                }
                            }
                            else
                            {
                                ConsumableCount_Helpers.Decrement(weakest);
                                AddQuantity(consumable, -BigDouble.One);
                                if (ConsumableCount_Helpers.GetQuantity(weakest) <= BigDouble.Zero)
                                {
                                    consumable.consumableCounts.Remove(weakest);
                                }
                            }
                        }
                    }
                }
            }

            if (hasMaximum)
            {
                BigDouble room = maximumCarryLoad - GetQuantity(consumable);
                if (room < BigDouble.Zero)
                {
                    room = BigDouble.Zero;
                }
                if (amount > room)
                {
                    amount = room;
                }
            }

            if (amount > BigDouble.Zero)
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
                ConsumableCount_Helpers.AddQuantity(count, amount);
                if (isFree)
                {
                    BigDouble freeAmount = amount - overflow;
                    if (freeAmount > BigDouble.Zero)
                    {
                        ConsumableCount_Helpers.SetFreeRaw(
                            count,
                            ConsumableCount_Helpers.GetFree(count) + freeAmount);
                    }
                }

                AddQuantity(consumable, amount);
                consumable.gainedSince = (BigDoubleBridge.ToNew(consumable.gainedSince) + amount).ToInt();
                consumable.visible = true;
                consumable.effectObservables.Update("gain");
                consumable.logBook.Add(TooltipNode.Prefix("Gain", consumable.CreateTooltipNode()));
                if (bonus > BigDouble.Zero)
                {
                    consumable.logBook.Add($"(+{Utils.BeautifyNumber(BigDoubleBridge.ToOld(bonus))} Bonus!)");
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
            BigDouble maxAffordable = ConsumableSO_Helpers.GetMaxFireQuantityBig(__instance);
            BigDouble count = BigDouble.Min(
                MultiBuy_Helpers.Resolve(maxAffordable).floor(),
                maxAffordable);

            if (count > BigDouble.Zero)
            {
                __instance.consumeCost
                    .Multiply(BigDoubleBridge.ToOld(count))
                    .PerformCost();
                ConsumableSO_Helpers.AddQueued(__instance, count);
                Inventory.QueueConsumable(__instance);
            }

            MultiBuy_Helpers.Record(
                "Consumable.SelectAndFire", selection, count.ToInt(), start);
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
            BigDouble quantity = ConsumableSO_Helpers.GetQuantity(__instance);
            BigDouble count;
            if (amount > 0 && amount == selection)
            {
                count = MultiBuy_Helpers.Resolve(quantity);
            }
            else if (amount >= MultiBuy_Helpers.MaxOption)
            {
                count = quantity;
            }
            else if (amount > 0)
            {
                count = BigDouble.Min(new BigDouble(amount), quantity);
            }
            else
            {
                count = BigDouble.Zero;
            }
            BigDouble removed = ConsumableSO_Helpers.RemoveWeakestBig(__instance, count);
            MultiBuy_Helpers.Record("Consumable.Discard", selection, removed.ToInt(), start);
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
            List<ConsumableCount> list = counts
                .Where(count => ConsumableCount_Helpers.GetQuantity(count) > 0)
                .ToList();
            if (list.Count <= ConsumableCount.OptimizedCount)
            {
                __result = list;
                return false;
            }

            List<ConsumableCount> source = list
                .OrderByDescending(ConsumableSO_Helpers.GetLevel)
                .ToList();
            BigDouble quantity = BigDouble.Zero;
            for (int i = ConsumableCount.OptimizedCount; i < source.Count; i++)
            {
                quantity += ConsumableCount_Helpers.GetQuantity(source[i]);
            }

            List<ConsumableCount> top = source.Take(ConsumableCount.OptimizedCount).ToList();
            ConsumableCount latest = top[ConsumableCount.OptimizedCount - 1];
            ConsumableCount_Helpers.AddQuantity(latest, quantity);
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
            ConsumableSO_Helpers.SetQueuedRaw(__instance, BigDouble.Zero);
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

    [HarmonyPatch(typeof(ConsumableSO), nameof(ConsumableSO.CollectSaveData))]
    internal static class ConsumableSO_CollectSaveData
    {
        [HarmonyPostfix]
        private static void Postfix(ConsumableSO __instance, JsonSaveData __result)
        {
            ExperienceContainer_Helpers.WriteSaveLevel(
                __result, "maxCreatedLv",
                ConsumableSO_Helpers.GetMaxCreatedLevel(__instance));
        }
    }

    [HarmonyPatch(typeof(ConsumableSO), nameof(ConsumableSO.LoadSaveData), new[] { typeof(JObject) })]
    internal static class ConsumableSO_LoadSaveData
    {
        public sealed class Pending
        {
            public BigDouble Level;
            public bool HasValue;
        }

        [HarmonyPrefix]
        private static void Prefix(JObject data, out Pending __state)
        {
            __state = null;
            if (ExperienceContainer_Helpers.TryReadSaveLevel(
                    data, "maxCreatedLv", out BigDouble level))
            {
                __state = new Pending { Level = level, HasValue = true };
            }
        }

        [HarmonyPostfix]
        private static void Postfix(ConsumableSO __instance, Pending __state)
        {
            if (__state != null && __state.HasValue)
            {
                ConsumableSO_Helpers.SetMaxCreatedLevelRaw(__instance, __state.Level);
            }
        }
    }

    [HarmonyPatch(typeof(ConsumableSO), nameof(ConsumableSO.GetQuantity))]
    internal static class ConsumableSO_GetQuantity
    {
        [HarmonyPrefix]
        private static bool Prefix(ConsumableSO __instance, ref int __result)
        {
            __result = ConsumableSO_Helpers.GetQuantity(__instance).ToInt();
            return false;
        }
    }

    [HarmonyPatch(typeof(ConsumableSO), nameof(ConsumableSO.GetRemainingQuantity))]
    internal static class ConsumableSO_GetRemainingQuantity
    {
        [HarmonyPrefix]
        private static bool Prefix(ConsumableSO __instance, ref int __result)
        {
            __result = ConsumableSO_Helpers.GetRemainingQuantityBig(__instance).ToInt();
            return false;
        }
    }

    [HarmonyPatch(typeof(ConsumableSO), nameof(ConsumableSO.GetQueued))]
    internal static class ConsumableSO_GetQueued
    {
        [HarmonyPrefix]
        private static bool Prefix(ConsumableSO __instance, ref int __result)
        {
            __result = ConsumableSO_Helpers.GetQueued(__instance).ToInt();
            return false;
        }
    }

    [HarmonyPatch(typeof(ConsumableSO), nameof(ConsumableSO.IsQueued))]
    internal static class ConsumableSO_IsQueued
    {
        [HarmonyPrefix]
        private static bool Prefix(ConsumableSO __instance, ref bool __result)
        {
            __result = ConsumableSO_Helpers.GetQueued(__instance) > BigDouble.Zero;
            return false;
        }
    }

    [HarmonyPatch(typeof(ConsumableSO), nameof(ConsumableSO.CalculateQueued))]
    internal static class ConsumableSO_CalculateQueued
    {
        [HarmonyPrefix]
        private static bool Prefix(ConsumableSO __instance)
        {
            int count = __instance.consumableUsages == null
                ? 0
                : __instance.consumableUsages.Count(usage => !usage.IsEngaged());
            ConsumableSO_Helpers.SetQueuedRaw(__instance, count);
            return false;
        }
    }

    [HarmonyPatch(typeof(ConsumableSO), nameof(ConsumableSO.CompletePreparation))]
    internal static class ConsumableSO_CompletePreparation
    {
        [HarmonyPrefix]
        private static bool Prefix(ConsumableSO __instance)
        {
            __instance.nextUsage = null;
            ConsumableSO_Helpers.AddQueued(__instance, -BigDouble.One);
            __instance.currentPrepTime = -1;
            if (ConsumableSO_Helpers.GetQueued(__instance) > BigDouble.Zero)
            {
                __instance.PrepNextUsage();
            }
            else
            {
                Inventory.CompleteConsumable(__instance);
            }
            return false;
        }
    }

    [HarmonyPatch(typeof(ConsumableSO), nameof(ConsumableSO.CancelUsage))]
    internal static class ConsumableSO_CancelUsage
    {
        [HarmonyPrefix]
        private static bool Prefix(ConsumableSO __instance)
        {
            ConsumableUsage consumableUsage = __instance.nextUsage
                ?? __instance.consumableUsages.Find(usage => !usage.IsEngaged());
            if (consumableUsage != null)
            {
                ConsumableSO_Helpers.AddQueued(__instance, -BigDouble.One);
                __instance.nextUsage = null;
                consumableUsage.GetResultInfo().Cancel();
                __instance.consumableUsages.Remove(consumableUsage);
                Inventory.RemoveConsumable(__instance);
                if (ConsumableSO_Helpers.GetQueued(__instance) > BigDouble.Zero)
                {
                    __instance.PrepNextUsage();
                }
            }
            return false;
        }
    }

    [HarmonyPatch(typeof(ConsumableSO), nameof(ConsumableSO.SetQuantity))]
    internal static class ConsumableSO_SetQuantity
    {
        [HarmonyPrefix]
        private static bool Prefix(ConsumableSO __instance, int quantityN)
        {
            ConsumableSO_Helpers.SetQuantityRaw(__instance, quantityN);
            return false;
        }
    }

    [HarmonyPatch(typeof(ConsumableSO), nameof(ConsumableSO.CalculateQuantity))]
    internal static class ConsumableSO_CalculateQuantity
    {
        [HarmonyPrefix]
        private static bool Prefix(ConsumableSO __instance)
        {
            ConsumableSO_Helpers.CalculateQuantity(__instance);
            return false;
        }
    }

    [HarmonyPatch(typeof(ConsumableSO), "DecrementQuantity", new[] { typeof(ConsumableCount) })]
    internal static class ConsumableSO_DecrementQuantity
    {
        [HarmonyPrefix]
        private static bool Prefix(ConsumableSO __instance, ConsumableCount count)
        {
            if (count == null)
            {
                return false;
            }

            ConsumableCount_Helpers.Decrement(count);
            ConsumableSO_Helpers.AddQuantity(__instance, -1);
            if (ConsumableCount_Helpers.GetQuantity(count) <= 0)
            {
                __instance.consumableCounts.Remove(count);
            }
            return false;
        }
    }

    [HarmonyPatch(typeof(ConsumableSO), nameof(ConsumableSO.IsAtMaximumCarryLoad))]
    internal static class ConsumableSO_IsAtMaximumCarryLoad
    {
        [HarmonyPrefix]
        private static bool Prefix(ConsumableSO __instance, ref bool __result)
        {
            BigDouble maximum = ConsumableSO_Helpers.GetMaximumCarryLoadBig(__instance);
            __result = maximum > 0
                && ConsumableSO_Helpers.GetQuantity(__instance) >= maximum;
            return false;
        }
    }

    [HarmonyPatch(typeof(ConsumableSO), nameof(ConsumableSO.GetCountScalingInfo))]
    internal static class ConsumableSO_GetCountScalingInfo
    {
        [HarmonyPrefix]
        private static bool Prefix(
            ConsumableSO __instance, ConsumableCount count, ref ScalingInfo __result)
        {
            BigDouble bonusLevels = BigDoubleBridge.ToNew(
                __instance.bonusLevels.AsBigDouble());
            __result = count.GetScaling().Clone()
                .Add(ScalingType.BaseLevel, BigDoubleBridge.ToOld(bonusLevels))
                .MultiplyPower(__instance.GetBasePower().AsPercent())
                .MultiplySpecial(__instance.GetBaseSpecial().AsPercent())
                .MultiplyDurationMod(__instance.GetBaseDurationMod().AsPercent());
            return false;
        }
    }

    [HarmonyPatch(typeof(ConsumableSO), nameof(ConsumableSO.IsUsing))]
    internal static class ConsumableSO_IsUsing
    {
        [HarmonyPrefix]
        private static bool Prefix(ConsumableSO __instance, ref bool __result)
        {
            List<ConsumableUsage> usages = __instance.consumableUsages;
            if (usages != null)
            {
                for (int i = 0; i < usages.Count; i++)
                {
                    ConsumableUsage usage = usages[i];
                    if (usage != null && usage.IsEngaged())
                    {
                        __result = true;
                        return false;
                    }
                }
            }
            __result = false;
            return false;
        }
    }
}
