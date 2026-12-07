using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Newtonsoft.Json.Linq;
using OrbQoLMod.Helpers;

namespace OrbQoLMod.Patches
{
    using BigDouble = BreakEternity.BigDouble;

    internal static class TimeRuneSO_LevelHelpers
    {
        private sealed class LevelBox
        {
            public BigDouble Value;
        }

        private sealed class RuneLevelBox
        {
            public BigDouble Value;
        }

        private static readonly ConditionalWeakTable<TimeRuneSO, LevelBox> Levels = new();
        private static readonly ConditionalWeakTable<TimeRuneSO, RuneLevelBox> RuneLevels = new();

        public static BigDouble GetMasteryLevel(TimeRuneSO rune)
        {
            if (rune == null)
            {
                return BigDouble.Zero;
            }

            LevelBox box = Levels.GetValue(
                rune, static r => new LevelBox { Value = r.masteryLevel });
            return box.Value;
        }

        public static void SetMasteryLevelRaw(TimeRuneSO rune, BigDouble value)
        {
            if (rune == null)
            {
                return;
            }

            if (BigDouble.IsNaN(value))
            {
                value = BigDouble.Zero;
            }
            else if (BigDouble.IsInfinity(value))
            {
                value = value > 0 ? BigDouble.MaxValue : BigDouble.MinValue;
            }

            LevelBox box = Levels.GetValue(rune, static _ => new LevelBox());
            box.Value = value;
            rune.masteryLevel = value.ToInt();
        }

        public static void SyncFromContainer(TimeRuneSO rune)
        {
            if (rune?.xpContainer != null)
            {
                SetMasteryLevelRaw(rune, ExperienceContainer_Helpers.Get(rune.xpContainer));
            }
        }

        public static BigDouble GetRuneLevel(TimeRuneSO rune)
        {
            if (rune == null)
            {
                return BigDouble.Zero;
            }

            RuneLevelBox box = RuneLevels.GetValue(
                rune, static r => new RuneLevelBox { Value = r.level });
            int mirror = rune.level;
            if (mirror >= 0
                && box.Value >= BigDouble.Zero
                && box.Value < int.MaxValue
                && mirror > box.Value.ToInt())
            {
                box.Value = mirror;
            }
            return box.Value;
        }

        public static void SetRuneLevelRaw(TimeRuneSO rune, BigDouble value)
        {
            if (rune == null)
            {
                return;
            }
            if (BigDouble.IsNaN(value) || value < 0)
            {
                value = BigDouble.Zero;
            }
            RuneLevels.GetValue(rune, static _ => new RuneLevelBox()).Value = value;
            rune.level = value.ToInt();
        }

        public static BigDouble GetFreeUsagesBig(TimeRuneSO rune)
        {
            return rune == null
                ? BigDouble.Zero
                : BigDoubleBridge.ToNew(rune.freeUsages.GetValue()) + BigDouble.One;
        }

        public static ResourceCostList GetResourceCostAt(TimeRuneSO rune, BigDouble currentLevel)
        {
            BigDouble free = GetFreeUsagesBig(rune);
            if (free <= currentLevel)
            {
                return LevelableCost_Helpers.AtLevel(
                    rune.levelingCost, rune.levelingCostPerLevel, currentLevel + BigDouble.One - free);
            }
            return LevelableCost_Helpers.Zero(rune.levelingCost);
        }

        public static ResourceCostList GetTotalUsageCostBig(TimeRuneSO rune)
        {
            BigDouble level = GetRuneLevel(rune);
            BigDouble free = GetFreeUsagesBig(rune);
            BigDouble last = level - BigDouble.One - free;
            return last >= 0
                ? LevelableCost_Helpers.SumToLevel(rune.levelingCost, rune.levelingCostPerLevel, last)
                : new ResourceCostList();
        }

        public static void ApplyUsageCost(TimeRuneSO rune)
        {
            GetTotalUsageCostBig(rune).PerformUsage(rune.GetGuid());
        }

        public static ResourceCostList GetBatchUsageCost(TimeRuneSO rune, BigDouble count)
        {
            if (rune == null || count <= 0)
            {
                return new ResourceCostList();
            }
            BigDouble free = GetFreeUsagesBig(rune);
            BigDouble current = GetRuneLevel(rune);
            BigDouble newLevel = current + count;
            BigDouble paidStart = BigDouble.Max(current - free, BigDouble.Zero);
            BigDouble newPaidCount = BigDouble.Max(newLevel - free, BigDouble.Zero);
            BigDouble batchCount = BigDouble.Max(newPaidCount - paidStart, BigDouble.Zero);
            if (batchCount <= 0)
            {
                return LevelableCost_Helpers.Zero(rune.levelingCost);
            }
            return LevelableCost_Helpers.BatchCost(
                rune.levelingCost, rune.levelingCostPerLevel, paidStart, batchCount);
        }

        public static BigDouble GetTotalQuantityRatioAt(TimeRuneSO rune, BigDouble level)
        {
            if (rune == null || level <= 0)
            {
                return BigDouble.Zero;
            }
            return BigDoubleBridge.ToNew(
                rune.GetSelfScalingMod().SumSequenceAdjust(
                    1, BigDoubleBridge.ToOld(level - BigDouble.One)));
        }

        private static EffectExecutionInfo ApplyBlockMods(
            InstantEffectBlock block, EffectExecutionInfo info)
        {
            if (block.effectMods.Count == 0)
            {
                return info;
            }
            EffectContext context = info.GetContext().Clone().LoadMods(block.effectMods);
            foreach (IEffectMod mod in block.effectMods)
            {
                context = mod.ModifyContext(context);
            }
            return info.WithContext(context);
        }

        public static BigDouble GetOnLevelXpAmount(
            TimeRuneSO rune, AdvancementSO.AdvancementInstantEffect effect)
        {
            if (rune == null || effect == null)
            {
                return BigDouble.Zero;
            }
            EffectExecutionInfo info = rune.GetInstantExecInfo(rune.GetInstanceInfo());
            foreach (InstantEffectBlock block in rune.onLevelEffects)
            {
                if (block.effectScripts.Any(script => ReferenceEquals(script, effect)))
                {
                    return BigDoubleBridge.ToNew(
                        ApplyBlockMods(block, info).Adjust(effect.effectValue));
                }
            }
            return BigDouble.Zero;
        }

        public static BigDouble GetPaidMax(TimeRuneSO rune)
        {
            if (rune == null)
            {
                return BigDouble.Zero;
            }

            BigDouble level = GetRuneLevel(rune);
            BigDouble free = GetFreeUsagesBig(rune);
            BigDouble freeRemaining = BigDouble.Max(free - level, BigDouble.Zero);
            BigDouble paidStart = BigDouble.Max(level - free, BigDouble.Zero);
            int start = LevelableBulk_Helpers.ToIntClamped(paidStart);
            BigDouble paid = BigDoubleBridge.ToNew(rune.levelingCost.MaximumCostTimes(
                rune.levelingCostPerLevel, start));
            return (freeRemaining + paid).floor();
        }

        public static void AddRuneLevels(TimeRuneSO rune, BigDouble count)
        {
            AddRuneLevels(rune, count, 64);
        }

        internal static void AddRuneLevels(TimeRuneSO rune, BigDouble count, int maxSegments)
        {
            if (rune == null || count <= 0)
            {
                return;
            }

            BigDouble remaining = count;
            for (int segment = 0; segment < maxSegments && remaining > 0; segment++)
            {
                BigDouble step = GetNextSegmentCount(rune, remaining);
                if (step <= 0)
                {
                    step = remaining;
                }
                AddRuneLevelsStep(rune, step);
                remaining -= step;
            }
            if (remaining > 0)
            {
                AddRuneLevelsStep(rune, remaining);
            }
            ApplyUsageCost(rune);
        }

        private static BigDouble GetNextSegmentCount(TimeRuneSO rune, BigDouble remaining)
        {
            List<AdvancementSO.AdvancementInstantEffect> effects = new List<AdvancementSO.AdvancementInstantEffect>();
            foreach (InstantEffectBlock block in rune.onLevelEffects)
            {
                foreach (AdvancementSO.AdvancementInstantEffect effect in
                    block.effectScripts.OfType<AdvancementSO.AdvancementInstantEffect>())
                {
                    if (effect.effectType == "GainXp" && effect.advancement != null)
                    {
                        effects.Add(effect);
                    }
                }
            }
            if (effects.Count == 0)
            {
                return remaining;
            }
            if (effects.Any(effect => effect.advancement.GetCurrentXp()
                >= effect.advancement.GetRequiredXp()))
            {
                return BigDouble.One;
            }

            long high = System.Math.Min(remaining.ToLong(), int.MaxValue);
            if (high <= 1)
            {
                return remaining;
            }

            long low = 1;
            while (low < high)
            {
                long mid = low + (high - low) / 2;
                bool levels = false;
                foreach (AdvancementSO.AdvancementInstantEffect effect in effects)
                {
                    BigDouble need = BigDoubleBridge.ToNew(effect.advancement.GetRequiredXp())
                        - BigDoubleBridge.ToNew(effect.advancement.GetCurrentXp());
                    if (GetEffectXpForLevels(rune, effect, mid) >= need)
                    {
                        levels = true;
                        break;
                    }
                }
                if (levels)
                {
                    high = mid;
                }
                else
                {
                    low = mid + 1;
                }
            }

            bool found = false;
            foreach (AdvancementSO.AdvancementInstantEffect effect in effects)
            {
                BigDouble need = BigDoubleBridge.ToNew(effect.advancement.GetRequiredXp())
                    - BigDoubleBridge.ToNew(effect.advancement.GetCurrentXp());
                if (GetEffectXpForLevels(rune, effect, low) >= need)
                {
                    found = true;
                    break;
                }
            }
            return found ? low : remaining;
        }

        private static BigDouble GetEffectXpForLevels(
            TimeRuneSO rune, AdvancementSO.AdvancementInstantEffect effect, BigDouble levels)
        {
            BigDouble nextRatio = BigDoubleBridge.ToNew(rune.GetNextQuantityRatio());
            if (nextRatio <= 0)
            {
                return BigDouble.Zero;
            }
            BigDouble oldLevel = GetRuneLevel(rune);
            BigDouble ratioSum = GetTotalQuantityRatioAt(rune, oldLevel + levels)
                - GetTotalQuantityRatioAt(rune, oldLevel);
            return GetOnLevelXpAmount(rune, effect) * ratioSum / nextRatio;
        }

        private static void AddRuneLevelsStep(TimeRuneSO rune, BigDouble count)
        {
            if (rune == null || count <= 0)
            {
                return;
            }

            BigDouble oldLevel = GetRuneLevel(rune);
            BigDouble newLevel = oldLevel + count;
            BigDouble oldTotalRatio = GetTotalQuantityRatioAt(rune, oldLevel);
            BigDouble newTotalRatio = GetTotalQuantityRatioAt(rune, newLevel);
            BigDouble ratioSum = newTotalRatio - oldTotalRatio;
            BigDouble nextRatio = BigDoubleBridge.ToNew(rune.GetNextQuantityRatio());
            EffectExecutionInfo levelInfo = rune.GetInstantExecInfo(rune.GetInstanceInfo());
            SetRuneLevelRaw(rune, newLevel);

            List<(AdvancementSO.AdvancementInstantEffect Effect, double Value, BigDouble PerLevel)> xpEffects =
                new List<(AdvancementSO.AdvancementInstantEffect, double, BigDouble)>();
            foreach (InstantEffectBlock block in rune.onLevelEffects)
            {
                EffectExecutionInfo blockInfo = ApplyBlockMods(block, levelInfo);
                foreach (AdvancementSO.AdvancementInstantEffect effect in
                    block.effectScripts.OfType<AdvancementSO.AdvancementInstantEffect>())
                {
                    if (effect.effectType == "GainXp" && effect.advancement != null)
                    {
                        xpEffects.Add((
                            effect,
                            effect.effectValue,
                            BigDoubleBridge.ToNew(blockInfo.Adjust(effect.effectValue))));
                        effect.effectValue = 0.0;
                    }
                }
            }

            ScalingInfo onLevelScaling = ScalingInfo.Basic(
                    BigDouble.One, BigDoubleBridge.ToOld(rune.GetPower()))
                .SetTotalEffectLevel(BigDoubleBridge.ToOld(oldLevel))
                .SetRatio(BigDoubleBridge.ToOld(ratioSum));
            InstantEffectBlock.Execute(
                rune.onLevelEffects,
                rune.GetInstantExecInfo(onLevelScaling));

            BigDouble ratioFactor = nextRatio > 0
                ? ratioSum / nextRatio
                : BigDouble.One;
            foreach ((AdvancementSO.AdvancementInstantEffect effect, double value, BigDouble perLevel)
                in xpEffects)
            {
                effect.effectValue = value;
                effect.advancement.GainXp(BigDoubleBridge.ToOld(
                    perLevel * ratioFactor));
            }
            if (rune.xpContainer != null)
            {
                rune.xpContainer.GainExperience(
                    BigDoubleBridge.ToOld(
                        count * BigDoubleBridge.ToNew(rune.masteryXpMod.AsPercent())));
                if (rune.xpContainer.IsReadyToLevel())
                {
                    rune.GainMasteryLevels(rune.xpContainer.GetGainedLevels());
                }
                rune.masteryXp = rune.xpContainer.GetExperience();
            }
            rune.ApplyEffects();
        }
    }

    [HarmonyPatch(typeof(TimeRuneSO), nameof(TimeRuneSO.Initialize))]
    internal static class TimeRuneSO_Initialize
    {
        [HarmonyPostfix]
        private static void Postfix(TimeRuneSO __instance)
        {
            if (__instance.xpContainer != null)
            {
                ExperienceContainer_Helpers.SetLevel(
                    __instance.xpContainer, TimeRuneSO_LevelHelpers.GetMasteryLevel(__instance), true);
            }

            TimeRuneSO_LevelHelpers.SyncFromContainer(__instance);
        }
    }

    [HarmonyPatch(typeof(TimeRuneSO), "GainMasteryLevels")]
    internal static class TimeRuneSO_GainMasteryLevels
    {
        [HarmonyPrefix]
        private static bool Prefix(TimeRuneSO __instance, int levels)
        {
            BigDouble level = __instance.xpContainer != null
                ? ExperienceContainer_Helpers.Get(__instance.xpContainer)
                : TimeRuneSO_LevelHelpers.GetMasteryLevel(__instance) + levels;

            TimeRuneSO_LevelHelpers.SetMasteryLevelRaw(__instance, level);
            GlobalVariables.GetLevelSfx().Play();
            EventLogManager.CreateLogPopup(TooltipNode.ListNode(
                TooltipNode.CreateReference(__instance), "mastery leveled up!"));
            EventLogManager.CreateLog("Mastered", __instance)
                .SetExtra("Stage " + Utils.BeautifyNumber(level - levels) + " -> " + Utils.BeautifyNumber(level));
            __instance.ApplyMasteryLevels();
            return false;
        }
    }

    [HarmonyPatch(typeof(TimeRuneSO), "ApplyMasteryLevels")]
    internal static class TimeRuneSO_ApplyMasteryLevels
    {
        [HarmonyPrefix]
        private static bool Prefix(TimeRuneSO __instance)
        {
            BigDouble level = __instance.xpContainer != null
                ? ExperienceContainer_Helpers.Get(__instance.xpContainer)
                : TimeRuneSO_LevelHelpers.GetMasteryLevel(__instance);

            if (level <= 0)
            {
                return false;
            }

            ValueModifier masteryMod = ValueModifier.Raw(
                __instance.GetGuid(), BigDoubleBridge.ToOld(level)).SetReference(__instance);
            Player.GetTimeRuneTotalMastery().Add(masteryMod);
            foreach (TimeRuneTypeSO type in __instance.timeRuneTypes)
            {
                type.ApplyMastery(masteryMod);
            }

            return false;
        }
    }

    [HarmonyPatch(typeof(TimeRuneSO), nameof(TimeRuneSO.GetLevel))]
    internal static class TimeRuneSO_GetLevel
    {
        [HarmonyPrefix]
        private static bool Prefix(TimeRuneSO __instance, ref int __result)
        {
            __result = TimeRuneSO_LevelHelpers.GetRuneLevel(__instance).ToInt();
            return false;
        }
    }

    [HarmonyPatch(typeof(TimeRuneSO), nameof(TimeRuneSO.GetEffectLevel))]
    internal static class TimeRuneSO_GetEffectLevel
    {
        [HarmonyPrefix]
        private static bool Prefix(TimeRuneSO __instance, ref int __result)
        {
            __result = TimeRuneSO_LevelHelpers.GetRuneLevel(__instance).ToInt();
            return false;
        }
    }

    [HarmonyPatch(typeof(TimeRuneSO), nameof(TimeRuneSO.LevelUp))]
    internal static class TimeRuneSO_LevelUp
    {
        [HarmonyPrefix]
        private static bool Prefix(TimeRuneSO __instance)
        {
            TimeRuneSO_LevelHelpers.AddRuneLevels(__instance, BigDouble.One);
            return false;
        }
    }

    [HarmonyPatch(typeof(TimeRuneSO), nameof(TimeRuneSO.SetLevel))]
    internal static class TimeRuneSO_SetLevel
    {
        [HarmonyPrefix]
        private static void Prefix(TimeRuneSO __instance, int levelN)
        {
            TimeRuneSO_LevelHelpers.SetRuneLevelRaw(
                __instance, BigDoubleBridge.ToNew(levelN));
        }
    }

    [HarmonyPatch(typeof(TimeRuneSO), nameof(TimeRuneSO.GetResourceCost))]
    internal static class TimeRuneSO_GetResourceCost
    {
        [HarmonyPrefix]
        private static bool Prefix(TimeRuneSO __instance, ref ResourceCostList __result)
        {
            __result = TimeRuneSO_LevelHelpers.GetResourceCostAt(
                __instance, TimeRuneSO_LevelHelpers.GetRuneLevel(__instance));
            return false;
        }
    }

    [HarmonyPatch(typeof(TimeRuneSO), nameof(TimeRuneSO.GetTotalUsageCost))]
    internal static class TimeRuneSO_GetTotalUsageCost
    {
        [HarmonyPrefix]
        private static bool Prefix(TimeRuneSO __instance, ref ResourceCostList __result)
        {
            __result = TimeRuneSO_LevelHelpers.GetTotalUsageCostBig(__instance);
            return false;
        }
    }

    [HarmonyPatch(typeof(TimeRuneSO), nameof(TimeRuneSO.GetFreeUsages))]
    internal static class TimeRuneSO_GetFreeUsages
    {
        [HarmonyPrefix]
        private static bool Prefix(TimeRuneSO __instance, ref int __result)
        {
            __result = TimeRuneSO_LevelHelpers.GetFreeUsagesBig(__instance).ToInt();
            return false;
        }
    }

    [HarmonyPatch(typeof(TimeRuneSO), "ApplyUsageCost")]
    internal static class TimeRuneSO_ApplyUsageCost
    {
        [HarmonyPrefix]
        private static bool Prefix(TimeRuneSO __instance)
        {
            TimeRuneSO_LevelHelpers.ApplyUsageCost(__instance);
            return false;
        }
    }

    [HarmonyPatch(typeof(TimeRuneSO), nameof(TimeRuneSO.CollectSaveData))]
    internal static class TimeRuneSO_CollectSaveData
    {
        [HarmonyPostfix]
        private static void Postfix(TimeRuneSO __instance, JsonSaveData __result)
        {
            ExperienceContainer_Helpers.WriteSaveLevel(
                __result, "mastLv",
                TimeRuneSO_LevelHelpers.GetMasteryLevel(__instance));
            if (__result?.obj != null)
            {
                __result.obj["level"] = TimeRuneSO_LevelHelpers.GetRuneLevel(__instance).ToString();
                __result.data = __result.obj.ToString(Newtonsoft.Json.Formatting.None);
            }
        }
    }

    [HarmonyPatch(typeof(TimeRuneSO), nameof(TimeRuneSO.LoadSaveData), new[] { typeof(JObject) })]
    internal static class TimeRuneSO_LoadSaveData
    {
        public sealed class Pending
        {
            public BigDouble Level;
            public bool HasValue;
            public BigDouble RuneLevel;
            public bool HasRuneLevel;
        }

        [HarmonyPrefix]
        private static void Prefix(JObject data, out Pending __state)
        {
            __state = null;
            if (ExperienceContainer_Helpers.TryReadSaveLevel(
                    data, "mastLv", out BigDouble level))
            {
                __state = new Pending { Level = level, HasValue = true };
            }
            if (data?["level"] != null)
            {
                try
                {
                    BigDouble runeLevel = BigDouble.Parse(data["level"].ToString());
                    data["level"] = runeLevel.ToInt();
                    __state ??= new Pending();
                    __state.RuneLevel = runeLevel;
                    __state.HasRuneLevel = true;
                }
                catch
                {
                }
            }
        }

        [HarmonyPostfix]
        private static void Postfix(TimeRuneSO __instance, Pending __state)
        {
            if (__state == null)
            {
                return;
            }
            if (__state.HasValue)
            {
                TimeRuneSO_LevelHelpers.SetMasteryLevelRaw(__instance, __state.Level);
                if (__instance.xpContainer != null)
                {
                    ExperienceContainer_Helpers.SetLevel(__instance.xpContainer, __state.Level, true);
                }
            }
            if (__state.HasRuneLevel)
            {
                TimeRuneSO_LevelHelpers.SetRuneLevelRaw(__instance, __state.RuneLevel);
            }
        }
    }

    [HarmonyPatch(typeof(TimeRuneSO.TimeRuneSaveData), nameof(TimeRuneSO.TimeRuneSaveData.ApplyTo))]
    internal static class TimeRuneSaveData_ApplyTo
    {
        [HarmonyPostfix]
        private static void Postfix(TimeRuneSO.TimeRuneSaveData __instance, TimeRuneSO timeRune)
        {
            TimeRuneSO_LevelHelpers.SetMasteryLevelRaw(timeRune, __instance.mastLv);
            TimeRuneSO_LevelHelpers.SetRuneLevelRaw(timeRune, __instance.level);
        }
    }

    [HarmonyPatch(typeof(TimeRuneSO), nameof(TimeRuneSO.ResetData))]
    internal static class TimeRuneSO_ResetData
    {
        [HarmonyPostfix]
        private static void Postfix(TimeRuneSO __instance)
        {
            TimeRuneSO_LevelHelpers.SetMasteryLevelRaw(__instance, BigDouble.Zero);
            TimeRuneSO_LevelHelpers.SetRuneLevelRaw(__instance, BigDouble.Zero);
        }
    }
    [HarmonyPatch(typeof(TimeRuneSO), nameof(TimeRuneSO.Cleanup))]
    internal static class TimeRuneSO_Cleanup
    {
        [HarmonyPostfix]
        private static void Postfix(TimeRuneSO __instance)
        {
            TimeRuneSO_LevelHelpers.SetRuneLevelRaw(__instance, BigDouble.Zero);
        }
    }}



