using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Newtonsoft.Json.Linq;
using OrbQoLMod.CostModels;
using Requirements;

using OrbQoLMod.Helpers;

namespace OrbQoLMod.Patches
{
    using BigDouble = BreakEternity.BigDouble;

    internal static class UpgradeSO_LevelHelpers
    {
        private sealed class Box
        {
            public BigDouble Level;
            public BigDouble QueuedLevels;
            public int MirrorLevel;
            public int MirrorQueued;
        }

        private static readonly ConditionalWeakTable<UpgradeSO, Box> Levels = new();

        private static Box GetBox(UpgradeSO upgrade)
        {
            Box box = Levels.GetValue(upgrade, static u => new Box
            {
                Level = u.level,
                QueuedLevels = u.queuedLevels,
                MirrorLevel = u.level,
                MirrorQueued = u.queuedLevels
            });

            if (upgrade.level != box.MirrorLevel)
            {
                box.Level = upgrade.level;
                box.MirrorLevel = upgrade.level;
            }
            if (upgrade.queuedLevels != box.MirrorQueued)
            {
                box.QueuedLevels = upgrade.queuedLevels;
                box.MirrorQueued = upgrade.queuedLevels;
            }
            return box;
        }

        public static BigDouble GetLevel(UpgradeSO upgrade)
        {
            return upgrade == null ? BigDouble.Zero : GetBox(upgrade).Level;
        }

        public static BigDouble GetQueuedLevels(UpgradeSO upgrade)
        {
            return upgrade == null ? BigDouble.Zero : GetBox(upgrade).QueuedLevels;
        }

        public static BigDouble GetTotalLevel(UpgradeSO upgrade)
        {
            return upgrade == null ? BigDouble.Zero : Add(GetLevel(upgrade), GetQueuedLevels(upgrade));
        }

        public static void SetLevel(UpgradeSO upgrade, BigDouble value)
        {
            if (upgrade == null)
            {
                return;
            }

            value = SanitizeLevel(value);
            Box box = GetBox(upgrade);
            box.Level = value;
            upgrade.level = value.ToInt();
            box.MirrorLevel = upgrade.level;
        }

        public static void SetQueuedLevels(UpgradeSO upgrade, BigDouble value)
        {
            if (upgrade == null)
            {
                return;
            }

            value = SanitizeLevel(value).floor();
            Box box = GetBox(upgrade);
            box.QueuedLevels = value;
            upgrade.queuedLevels = value.ToInt();
            box.MirrorQueued = upgrade.queuedLevels;
        }

        public static void AddLevel(UpgradeSO upgrade, BigDouble amount)
        {
            SetLevel(upgrade, GetLevel(upgrade) + amount);
        }

        public static void AddQueuedLevels(UpgradeSO upgrade, BigDouble amount)
        {
            SetQueuedLevels(upgrade, GetQueuedLevels(upgrade) + amount);
        }

        public static BigDouble Add(BigDouble left, BigDouble right)
        {
            if (left <= 0)
            {
                return right;
            }
            if (right <= 0)
            {
                return left;
            }
            if (BigDoubleMath.IsNegligible(left, right))
            {
                return right;
            }
            if (BigDoubleMath.IsNegligible(right, left))
            {
                return left;
            }
            return left + right;
        }

        public static void ReadMirrors(UpgradeSO upgrade)
        {
            if (upgrade == null)
            {
                return;
            }

            Box box = GetBox(upgrade);
            box.Level = upgrade.level;
            box.QueuedLevels = upgrade.queuedLevels;
            box.MirrorLevel = upgrade.level;
            box.MirrorQueued = upgrade.queuedLevels;
        }

        public static void SyncMirrors(UpgradeSO upgrade)
        {
            if (upgrade == null)
            {
                return;
            }

            Box box = GetBox(upgrade);
            upgrade.level = box.Level.ToInt();
            upgrade.queuedLevels = box.QueuedLevels.ToInt();
            box.MirrorLevel = upgrade.level;
            box.MirrorQueued = upgrade.queuedLevels;
        }

        private static BigDouble SanitizeLevel(BigDouble value)
        {
            if (BigDouble.IsNaN(value))
            {
                return BigDouble.Zero;
            }
            if (BigDouble.IsInfinity(value))
            {
                return value > 0 ? BigDouble.MaxValue : BigDouble.Zero;
            }
            return BigDouble.Max(value, BigDouble.Zero);
        }
    }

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

        private static ValueModifierList GetPerLevel(UpgradeSO upgrade)
        {
            return upgrade.resourceCostModPerLevel.GetValue();
        }

        private static bool IsTrivialPerLevel(ValueModifierList perLevel)
        {
            return perLevel == null || perLevel.ComputeModifiers().All(modifier => modifier.IsEmpty());
        }

        public static ResourceCostList GetCostAtLevelBig(UpgradeSO upgrade, BigDouble costIndex)
        {
            if (upgrade == null || upgrade.resourceCost == null)
            {
                return new ResourceCostList();
            }

            ValueModifierList perLevel = GetPerLevel(upgrade);
            if (IsTrivialPerLevel(perLevel))
            {
                return new ResourceCostList(
                    upgrade.resourceCost.costs.Select(cost => cost.NewValue(cost.GetValue())));
            }

            ValueModifierList scaled = perLevel.MultiplyScalar(BigDoubleBridge.ToOld(costIndex));
            return new ResourceCostList(
                upgrade.resourceCost.costs.Select(cost => cost.NewValue(scaled.Adjust(cost.GetValue()))));
        }

        public static ResourceCostList GetBatchCost(
            UpgradeSO upgrade, BigDouble startLevel, BigDouble count)
        {
            if (upgrade == null || count <= 0)
            {
                return new ResourceCostList();
            }

            ValueModifierList perLevel = GetPerLevel(upgrade);
            if (IsTrivialPerLevel(perLevel))
            {
                return GetCostAtLevelBig(upgrade, startLevel).Multiply(count).RoundToTwoSigs();
            }

            ScalingModel model = ScalingModel.TryCreateForTests(
                perLevel, BigDouble.One, BigDouble.Zero, upgrade.GetName(), logUnknown: false);
            if (model != null)
            {
                List<ResourceTuple> costs = new();
                bool modelOk = true;
                foreach (ResourceTuple cost in upgrade.resourceCost.costs)
                {
                    ScalingModel tupleModel = ScalingModel.TryCreateForTests(
                        perLevel, BigDoubleBridge.ToNew(cost.GetValue()), BigDouble.Zero,
                        upgrade.GetName(), logUnknown: false);
                    if (tupleModel == null)
                    {
                        modelOk = false;
                        break;
                    }
                    costs.Add(cost.NewValue(tupleModel.CumulativeCost(startLevel, count)));
                }
                if (modelOk)
                {
                    return new ResourceCostList(costs).RoundToTwoSigs();
                }
            }

            if (TryGetSingleLevelModifier(perLevel, out ValueModifier modifier))
            {
                BigDouble last = startLevel + count - BigDouble.One;
                return new ResourceCostList(upgrade.resourceCost.costs.Select(cost =>
                {
                    BigDouble value = BigDoubleBridge.ToNew(cost.GetValue());
                    BigDouble total = modifier.SumSequenceAdjust(value, last)
                        - modifier.SumSequenceAdjust(value, startLevel - BigDouble.One);
                    return cost.NewValue(total);
                })).RoundToTwoSigs();
            }

            int start = startLevel.ToInt();
            int integerCount = count.ToInt();
            if (integerCount > 0 && integerCount <= 1000)
            {
                return upgrade.resourceCost
                    .SetToLevelSumExpensive(perLevel, start + integerCount, start)
                    .RoundToTwoSigs();
            }

            return GetCostAtLevelBig(upgrade, startLevel).Multiply(count).RoundToTwoSigs();
        }

        public static BigDouble GetMaxAffordable(
            UpgradeSO upgrade, BigDouble startLevel, BigDouble maxLevels)
        {
            if (upgrade == null || maxLevels <= 0)
            {
                return BigDouble.Zero;
            }
            if (upgrade.HasFiniteLevels())
            {
                maxLevels = BigDouble.Min(
                    maxLevels, BigDouble.Max(upgrade.maxLevel - startLevel, BigDouble.Zero));
            }
            if (maxLevels <= 0)
            {
                return BigDouble.Zero;
            }

            ResourceCostList first = GetCostAtLevelBig(upgrade, startLevel);
            if (first.costs.Count == 0 || first.costs.All(cost => cost.GetValue() <= 0))
            {
                return maxLevels;
            }

            ValueModifierList perLevel = GetPerLevel(upgrade);
            if (IsTrivialPerLevel(perLevel))
            {
                return BigDouble.Min(first.MaximumCostTimes(), maxLevels);
            }

            BigDouble min = maxLevels;
            foreach (ResourceTuple cost in upgrade.resourceCost.costs)
            {
                if (cost.resource == null || cost.GetValue() <= 0)
                {
                    continue;
                }

                ScalingModel model = ScalingModel.TryCreateForTests(
                    perLevel, BigDoubleBridge.ToNew(cost.GetValue()), BigDouble.Zero,
                    upgrade.GetName(), logUnknown: false);
                if (model == null)
                {
                    return LevelableCost_Helpers.ClampToAffordable(
                        BigDouble.Min(
                            GetCostAtLevelBig(upgrade, startLevel).MaximumCostTimes(),
                            maxLevels),
                        count => GetBatchCost(upgrade, startLevel, count));
                }

                BigDouble available = cost.resource.bandwidthResource
                    ? BigDoubleBridge.ToNew(cost.resource.GetMissing())
                    : BigDoubleBridge.ToNew(cost.resource.quantity)
                        * BigDoubleBridge.ToNew(cost.resource.quality.AsPercent());
                BigDouble count = model.FindAffordable(startLevel, available, min).Count;
                min = BigDouble.Min(min, count);
                if (!(min > 0))
                {
                    return BigDouble.Zero;
                }
            }

            return LevelableCost_Helpers.ClampToAffordable(
                BigDouble.Max(min, BigDouble.Zero),
                count => GetBatchCost(upgrade, startLevel, count));
        }

        public static BigDouble GetMaxWithinLevelRequirements(
            UpgradeSO upgrade, BigDouble startLevel, BigDouble cap)
        {
            if (cap <= 0)
            {
                return BigDouble.Zero;
            }
            if (upgrade.prerequisitesPerLevel == null
                || upgrade.prerequisitesPerLevel.prerequisites.Count == 0)
            {
                return cap;
            }

            int start = startLevel > int.MaxValue
                ? int.MaxValue
                : startLevel.ToInt();
            int integerCap = cap > int.MaxValue
                ? int.MaxValue
                : cap.ToInt();
            if (start >= int.MaxValue)
            {
                return upgrade.HasMetLevelRequirementsAt(int.MaxValue)
                    ? cap
                    : BigDouble.Zero;
            }
            if (integerCap >= int.MaxValue - start
                && upgrade.HasMetLevelRequirementsAt(int.MaxValue))
            {
                return cap;
            }
            if (TryGetOneShotRequirementCap(upgrade, start, integerCap, out int oneShot))
            {
                return BigDouble.Min(cap, oneShot);
            }

            int low = 0;
            int high = integerCap;
            while (low < high)
            {
                int mid = low + (high - low + 1) / 2;
                long target = (long)start + mid - 1;
                if (target > int.MaxValue)
                {
                    target = int.MaxValue;
                }
                if (upgrade.HasMetLevelRequirementsAt((int)target))
                {
                    low = mid;
                }
                else
                {
                    high = mid - 1;
                }
            }
            return BigDouble.Min(cap, low);
        }

        private static bool TryGetOneShotRequirementCap(
            UpgradeSO upgrade, int start, int cap, out int result)
        {
            result = cap;
            foreach (IRequirementCondition requirement in
                upgrade.prerequisitesPerLevel.prerequisites)
            {
                if (!TryGetConditionCap(requirement, start, cap, out int conditionCap))
                {
                    return false;
                }
                if (conditionCap < result)
                {
                    result = conditionCap;
                }
            }

            int maxMid = Math.Min(result, cap);
            if (maxMid > 0
                && !upgrade.HasMetLevelRequirementsAt(start + maxMid - 1))
            {
                return false;
            }
            if (maxMid < cap
                && upgrade.HasMetLevelRequirementsAt(start + maxMid))
            {
                return false;
            }
            result = maxMid;
            return true;
        }

        private static bool TryGetConditionCap(
            IRequirementCondition requirement, int start, int cap, out int result)
        {
            if (requirement is AndRequirement andRequirement)
            {
                result = cap;
                foreach (IRequirementCondition condition in andRequirement.andConditions)
                {
                    if (!TryGetConditionCap(condition, start, cap, out int conditionCap))
                    {
                        return false;
                    }
                    if (conditionCap < result)
                    {
                        result = conditionCap;
                    }
                }
                return true;
            }
            if (requirement is OrRequirement orRequirement)
            {
                result = 0;
                foreach (IRequirementCondition condition in orRequirement.orConditions)
                {
                    if (!TryGetConditionCap(condition, start, cap, out int conditionCap))
                    {
                        return false;
                    }
                    if (conditionCap > result)
                    {
                        result = conditionCap;
                    }
                }
                return true;
            }

            PrerequisiteProgress progress0 = requirement.GetProgressInfo(
                new ConditionInfo(0));
            if (progress0.IsBoolean())
            {
                result = requirement.IsValid(new ConditionInfo(start)) ? cap : 0;
                return true;
            }

            PrerequisiteProgress progress1 = requirement.GetProgressInfo(
                new ConditionInfo(1));
            PrerequisiteProgress progress2 = requirement.GetProgressInfo(
                new ConditionInfo(2));
            BigDouble current = progress0.GetCurrent();
            BigDouble goal0 = progress0.GetGoal();
            BigDouble goal1 = progress1.GetGoal();
            BigDouble goal2 = progress2.GetGoal();
            BigDouble slope = goal1 - goal0;
            if (goal1 == goal0)
            {
                result = current >= goal0 ? cap : 0;
                return true;
            }
            if (!(slope > 0) || goal2 != goal1 + slope)
            {
                BigDouble ratio = goal0 > 0 ? goal1 / goal0 : BigDouble.Zero;
                if (!(ratio > 1) || goal2 != goal1 * ratio)
                {
                    result = 0;
                    return false;
                }
                if (current < goal0)
                {
                    result = 0;
                    return true;
                }
                BigDouble levels = (current / goal0).log(ratio);
                BigDouble geometricMid = levels.floor() - start;
                result = Math.Max(0, Math.Min(
                    BigDouble.Max(geometricMid, BigDouble.Zero).ToInt(), cap));
                return true;
            }

            BigDouble linearLevels = (current - goal0) / slope;
            BigDouble linearMid = linearLevels.floor() - start;
            result = Math.Max(0, Math.Min(
                BigDouble.Max(linearMid, BigDouble.Zero).ToInt(), cap));
            return true;
        }
    }

    internal static class UpgradeSO_QueueHelpers
    {
        public static int CompleteBatch(UpgradeSO upgrade, int completions)
        {
            return CompleteBatchBig(upgrade, completions).ToInt();
        }

        public static BigDouble CompleteBatchBig(
            UpgradeSO upgrade, BigDouble completions)
        {
            if (upgrade == null || completions <= 0)
            {
                return BigDouble.Zero;
            }
            BigDouble queued = UpgradeSO_LevelHelpers.GetQueuedLevels(upgrade);
            if (queued <= 0)
            {
                return BigDouble.Zero;
            }

            BigDouble items = BigDouble.Min(completions, queued);
            if (items <= 0)
            {
                return BigDouble.Zero;
            }

            BigDouble before = UpgradeSO_LevelHelpers.GetLevel(upgrade);
            UpgradeSO_LevelHelpers.AddQueuedLevels(upgrade, -items);
            UpgradeSO_LevelHelpers.AddLevel(upgrade, items);
            upgrade.TriggerOnPurchase();
            PrerequisiteLinkSO.LinkReference.EnableAll(upgrade.prerequisiteLinks, upgrade.level >= 1);
            upgrade.ApplyPermanentEffects();
            upgrade.effectChannel.Update("complete");

            if (upgrade.customDevelopSound)
            {
                upgrade.customDevelopSound.Play();
            }
            else
            {
                GlobalVariables.GetDevelopSfx().Play();
            }

            EventLogManager.CreateMousePopup(new TooltipNode(LocalizationManager.GetString("Upgrade", 4, upgrade.GetName())));
            EventLogManager.CreateLog(LocalizationManager.GetString("Upgrade", 5), upgrade)
                .SetExtra("Lv " + Utils.BeautifyNumber(BigDoubleBridge.ToOld(before))
                    + " -> " + Utils.BeautifyNumber(BigDoubleBridge.ToOld(
                        UpgradeSO_LevelHelpers.GetLevel(upgrade))));

            if (UpgradeSO_LevelHelpers.GetQueuedLevels(upgrade) > 0)
            {
                upgrade.buildTime = upgrade.GetActionTime();
            }
            else
            {
                upgrade.CancelProcessSound();
            }

            return items;
        }

        public static void QueueActionBig(UpgradeSO upgrade, BigDouble times)
        {
            if (upgrade == null || times <= 0)
            {
                return;
            }
            if (UpgradeSO_LevelHelpers.GetQueuedLevels(upgrade) <= 0)
            {
                upgrade.buildTime = upgrade.GetActionTime();
            }
            UpgradeSO_LevelHelpers.AddQueuedLevels(upgrade, times);
            ActionManager_Helpers.LoadActionBig(upgrade, times);
            upgrade.PlayProcessSound();
        }
    }

    [HarmonyPatch(typeof(UpgradeSO), nameof(UpgradeSO.Initialize))]
    internal static class UpgradeSO_Initialize
    {
        [HarmonyPostfix]
        private static void Postfix(UpgradeSO __instance)
        {
            UpgradeSO_LevelHelpers.SyncMirrors(__instance);
        }
    }

    [HarmonyPatch(typeof(UpgradeSO), nameof(UpgradeSO.CompleteAction))]
    internal static class UpgradeSO_CompleteAction
    {
        [HarmonyPrefix]
        private static bool Prefix(UpgradeSO __instance)
        {
            if (QueueBatchTestHooks.UseVanilla)
            {
                return true;
            }

            UpgradeSO_QueueHelpers.CompleteBatch(__instance, 1);
            return false;
        }
    }

    [HarmonyPatch(typeof(UpgradeSO), nameof(UpgradeSO.IncrementLevel))]
    internal static class UpgradeSO_IncrementLevel
    {
        [HarmonyPrefix]
        private static bool Prefix(UpgradeSO __instance, int change)
        {
            UpgradeSO_LevelHelpers.AddLevel(__instance, change);
            if (UpgradeSO_LevelHelpers.GetLevel(__instance) > 0)
            {
                __instance.ApplyListAdditions();
            }
            return false;
        }
    }

    [HarmonyPatch(typeof(UpgradeSO), nameof(UpgradeSO.SetLevel))]
    internal static class UpgradeSO_SetLevel
    {
        [HarmonyPrefix]
        private static bool Prefix(UpgradeSO __instance, int levelN)
        {
            BigDouble target = levelN;
            if (__instance.HasFiniteLevels())
            {
                target = BigDouble.Min(__instance.maxLevel, target);
            }
            UpgradeSO_LevelHelpers.SetLevel(__instance, target);
            __instance.ApplyPermanentEffects();
            return false;
        }
    }

    [HarmonyPatch(typeof(UpgradeSO), nameof(UpgradeSO.QueueAction))]
    internal static class UpgradeSO_QueueAction
    {
        [HarmonyPrefix]
        private static bool Prefix(UpgradeSO __instance, int times)
        {
            UpgradeSO_QueueHelpers.QueueActionBig(__instance, times);
            return false;
        }
    }

    [HarmonyPatch(typeof(UpgradeSO), nameof(UpgradeSO.GetLeveledCostList))]
    internal static class UpgradeSO_GetLeveledCostList
    {
        [HarmonyPrefix]
        private static bool Prefix(UpgradeSO __instance, int additionalLevels, ref ResourceCostList __result)
        {
            BigDouble level = UpgradeSO_LevelHelpers.GetTotalLevel(__instance) + additionalLevels;
            if (__instance.HasFiniteLevels())
            {
                level = BigDouble.Min(level, __instance.maxLevel - BigDouble.One);
            }
            __result = UpgradeSO_Helpers.GetCostAtLevelBig(
                __instance, BigDouble.Max(level, BigDouble.Zero));
            return false;
        }
    }

    [HarmonyPatch(typeof(UpgradeSO), nameof(UpgradeSO.ApplyPermanentEffects))]
    internal static class UpgradeSO_ApplyPermanentEffects
    {
        [HarmonyPrefix]
        private static bool Prefix(UpgradeSO __instance)
        {
            BigDouble level = UpgradeSO_LevelHelpers.GetLevel(__instance);
            if (level <= 0)
            {
                __instance.permanentEffects.RemoveEffects();
            }
            else
            {
                __instance.permanentEffects.ApplyEffects(BigDoubleBridge.ToOld(level));
            }
            return false;
        }
    }

    [HarmonyPatch(typeof(UpgradeSO), nameof(UpgradeSO.GetExecInfo))]
    internal static class UpgradeSO_GetExecInfo
    {
        [HarmonyPrefix]
        private static bool Prefix(UpgradeSO __instance, ref EffectExecutionInfo __result)
        {
            __result = EffectExecutionInfo.CreateInstant(
                ScalingInfo.Basic(BigDoubleBridge.ToOld(UpgradeSO_LevelHelpers.GetLevel(__instance)), 100))
                .SetOwner(__instance);
            return false;
        }
    }

    [HarmonyPatch(typeof(UpgradeSO), nameof(UpgradeSO.GetAltTooltipNodes))]
    internal static class UpgradeSO_GetAltTooltipNodes
    {
        [HarmonyPrefix]
        private static bool Prefix(UpgradeSO __instance, ref List<TooltipNode> __result)
        {
            __result = new List<TooltipNode>();
            __result.Add(LocalizationManager.GetString("Upgrade", 1));
            __result.AddRange(__instance.permanentEffects.GetTooltipNodes(
                BigDoubleBridge.ToOld(UpgradeSO_LevelHelpers.GetLevel(__instance))));
            return false;
        }
    }

    [HarmonyPatch(typeof(UpgradeSO), nameof(UpgradeSO.GetPurchaseLevel))]
    internal static class UpgradeSO_GetPurchaseLevel
    {
        [HarmonyPrefix]
        private static bool Prefix(UpgradeSO __instance, ref int __result)
        {
            __result = UpgradeSO_LevelHelpers.GetLevel(__instance).ToInt();
            return false;
        }
    }

    [HarmonyPatch(typeof(UpgradeSO), nameof(UpgradeSO.GetQueuedPurchaseLevel))]
    internal static class UpgradeSO_GetQueuedPurchaseLevel
    {
        [HarmonyPrefix]
        private static bool Prefix(UpgradeSO __instance, ref int __result)
        {
            __result = UpgradeSO_LevelHelpers.GetTotalLevel(__instance).ToInt();
            return false;
        }
    }

    [HarmonyPatch(typeof(UpgradeSO), nameof(UpgradeSO.GetObservableId))]
    internal static class UpgradeSO_GetObservableId
    {
        [HarmonyPrefix]
        private static bool Prefix(UpgradeSO __instance, ref int __result)
        {
            __result = UpgradeSO_LevelHelpers.GetTotalLevel(__instance).ToInt();
            return false;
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

            BigDouble startLevel = UpgradeSO_LevelHelpers.GetTotalLevel(__instance);
            BigDouble room = ActionableListVariable_Helpers.GetRemainingRoom(
                ActionManager.instance?.actionableItems);
            if (room <= 0)
            {
                MultiBuy_Helpers.Record("Upgrade.Purchase", selection, 0, start);
                return false;
            }

            BigDouble cap = room;
            if (__instance.HasFiniteLevels())
            {
                cap = BigDouble.Min(
                    cap, BigDouble.Max(__instance.maxLevel - startLevel, BigDouble.Zero));
            }
            if (!(cap > 0))
            {
                MultiBuy_Helpers.Record("Upgrade.Purchase", selection, 0, start);
                return false;
            }

            BigDouble maxAffordable = UpgradeSO_Helpers.GetMaxAffordable(__instance, startLevel, cap);
            BigDouble wanted = MultiBuy_Helpers.Resolve(maxAffordable);
            BigDouble count = BigDouble.Min(
                BigDouble.Min(wanted.floor(), cap), BigDouble.Max(maxAffordable, BigDouble.Zero));
            count = UpgradeSO_Helpers.GetMaxWithinLevelRequirements(__instance, startLevel, count);

            int integerCount = count.ToInt();
            if (integerCount <= 0)
            {
                MultiBuy_Helpers.Record("Upgrade.Purchase", selection, 0, start);
                return false;
            }

            UpgradeSO_Helpers.GetBatchCost(__instance, startLevel, count).PerformCost();
            __instance.effectChannel.Update("purchase");
            UpgradeSO_QueueHelpers.QueueActionBig(__instance, count);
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

            MultiBuy_Helpers.Record("Upgrade.Purchase", selection, integerCount, start);
            return false;
        }
    }

    [HarmonyPatch(typeof(UpgradeSO), nameof(UpgradeSO.CollectSaveData))]
    internal static class UpgradeSO_CollectSaveData
    {
        [HarmonyPostfix]
        private static void Postfix(UpgradeSO __instance, JsonSaveData __result)
        {
            ExperienceContainer_Helpers.WriteSaveLevel(
                __result, "level", UpgradeSO_LevelHelpers.GetLevel(__instance));
            ExperienceContainer_Helpers.WriteSaveLevel(
                __result, "queuedLevels", UpgradeSO_LevelHelpers.GetQueuedLevels(__instance));
        }
    }

    [HarmonyPatch(typeof(UpgradeSO), nameof(UpgradeSO.LoadSaveData), new[] { typeof(JObject) })]
    internal static class UpgradeSO_LoadSaveData
    {
        public sealed class Pending
        {
            public BigDouble Level;
            public BigDouble QueuedLevels;
            public bool HasLevel;
            public bool HasQueuedLevels;
        }

        [HarmonyPrefix]
        private static void Prefix(JObject data, out Pending __state)
        {
            __state = new Pending();
            if (data == null)
            {
                return;
            }

            __state.HasLevel = ExperienceContainer_Helpers.TryReadSaveLevel(
                data, "level", out __state.Level);
            __state.HasQueuedLevels = ExperienceContainer_Helpers.TryReadSaveLevel(
                data, "queuedLevels", out __state.QueuedLevels);
            data.Remove("level");
            data.Remove("queuedLevels");
        }

        [HarmonyPostfix]
        private static void Postfix(UpgradeSO __instance, Pending __state)
        {
            if (__state == null)
            {
                UpgradeSO_LevelHelpers.ReadMirrors(__instance);
                return;
            }

            if (__state.HasLevel)
            {
                UpgradeSO_LevelHelpers.SetLevel(__instance, __state.Level);
            }
            if (__state.HasQueuedLevels)
            {
                UpgradeSO_LevelHelpers.SetQueuedLevels(__instance, __state.QueuedLevels);
            }
            if (!__state.HasLevel && !__state.HasQueuedLevels)
            {
                UpgradeSO_LevelHelpers.ReadMirrors(__instance);
            }
            UpgradeSO_LevelHelpers.SyncMirrors(__instance);
            __instance.ApplyPermanentEffects();
        }
    }

    [HarmonyPatch(typeof(UpgradeSO), nameof(UpgradeSO.ResetData))]
    internal static class UpgradeSO_ResetData
    {
        [HarmonyPostfix]
        private static void Postfix(UpgradeSO __instance)
        {
            UpgradeSO_LevelHelpers.ReadMirrors(__instance);
        }
    }
}
