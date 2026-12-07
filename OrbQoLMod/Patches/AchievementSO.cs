using HarmonyLib;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using OrbQoLMod.CostModels;
using Requirements;
using UnityEngine;

namespace OrbQoLMod.Patches
{
    using BigDouble = BreakEternity.BigDouble;

    internal static class AchievementSO_LevelHelpers
    {
        private sealed class Box
        {
            public BigDouble Level;
            public int Mirror;
        }

        private static readonly ConditionalWeakTable<AchievementSO, Box> Levels = new();

        private static Box GetBox(AchievementSO achievement)
        {
            Box box = Levels.GetValue(achievement, static a => new Box
            {
                Level = a.level,
                Mirror = a.level
            });
            if (achievement.level != box.Mirror)
            {
                box.Level = achievement.level;
                box.Mirror = achievement.level;
            }
            return box;
        }

        public static BigDouble GetLevel(AchievementSO achievement)
        {
            return achievement == null ? BigDouble.Zero : GetBox(achievement).Level;
        }

        public static void SetLevel(AchievementSO achievement, BigDouble level)
        {
            if (achievement == null)
            {
                return;
            }
            Box box = GetBox(achievement);
            box.Level = BigDouble.Max(level, BigDouble.Zero).floor();
            achievement.level = box.Level.ToInt();
            box.Mirror = achievement.level;
        }

        public static BigDouble GetTotalStrength(AchievementSO achievement)
        {
            if (achievement == null)
            {
                return BigDouble.Zero;
            }
            return BigDoubleBridge.ToNew(achievement.achievementStrengthPerLevel
                .SumSequenceAdjust(
                    achievement.achievementStrength,
                    BigDoubleBridge.ToOld(GetLevel(achievement) - BigDouble.One)))
                .round();
        }

        public static BigDouble GetNextStrength(AchievementSO achievement)
        {
            if (achievement == null)
            {
                return BigDouble.Zero;
            }
            return BigDoubleBridge.ToNew(achievement.achievementStrengthPerLevel
                .MultiplyScalar(BigDoubleBridge.ToOld(GetLevel(achievement)))
                .Adjust(achievement.achievementStrength))
                .round();
        }

        public static bool ReplaceTextPart(
            List<TooltipNode> nodes, string oldText, string newText)
        {
            if (nodes == null || oldText == newText)
            {
                return false;
            }
            foreach (TooltipNode node in nodes)
            {
                if (node == null)
                {
                    continue;
                }
                if (node.text != null && node.text.Contains(oldText))
                {
                    node.text = node.text.Replace(oldText, newText);
                    return true;
                }
                if (ReplaceTextPart(node.children, oldText, newText))
                {
                    return true;
                }
            }
            return false;
        }

        public static bool ReplaceStrengthText(
            List<TooltipNode> nodes, string oldText, string newText)
        {
            if (nodes == null || oldText == newText)
            {
                return false;
            }
            foreach (TooltipNode node in nodes)
            {
                if (node == null)
                {
                    continue;
                }
                if (node.text == oldText)
                {
                    node.text = newText;
                    return true;
                }
                if (node.text != null
                    && node.text.StartsWith(oldText + " ", StringComparison.Ordinal))
                {
                    node.text = newText + node.text.Substring(oldText.Length);
                    return true;
                }
                if (ReplaceStrengthText(node.children, oldText, newText))
                {
                    return true;
                }
            }
            return false;
        }
    }

    internal static class AchievementSO_Helpers
    {
        private enum TargetKind
        {
            Unknown,
            LevelIndependent,
            Value
        }

        private static FieldInfo goalConditionField;

        public static ChallengeCondition GetGoalCondition(AchievementSO achievement)
        {
            if (achievement == null || achievement.goal == null)
            {
                return null;
            }
            goalConditionField ??= achievement.goal.GetType().GetField(
                "condition", BindingFlags.Instance | BindingFlags.NonPublic);
            return goalConditionField?.GetValue(achievement.goal) as ChallengeCondition;
        }

        public static BigDouble GetMaxUnlockLevelBig(AchievementSO achievement)
        {
            if (achievement == null || achievement.goal == null)
            {
                return AchievementSO_LevelHelpers.GetLevel(achievement);
            }

            BigDouble current = AchievementSO_LevelHelpers.GetLevel(achievement);
            if (!IsCompleteAt(achievement, current))
            {
                return current;
            }

            ChallengeCondition condition = GetGoalCondition(achievement);
            if (condition?.prerequisites == null)
            {
                return current;
            }

            if (achievement.maxLevels <= 0)
            {
                BigDouble uncappedMax = MaxForContainerUncapped(
                    condition.prerequisites, current);
                BigDouble uncappedCandidate = uncappedMax <= 0
                    ? BigDouble.Zero
                    : uncappedMax.floor();
                uncappedCandidate = BigDouble.Max(uncappedCandidate, current);
                for (int i = 0; i < 8 && uncappedCandidate > current
                    && !IsCompleteAt(achievement, uncappedCandidate); i++)
                {
                    uncappedCandidate -= BigDouble.One;
                }
                for (int i = 0; i < 8
                    && IsCompleteAt(achievement, uncappedCandidate + BigDouble.One); i++)
                {
                    uncappedCandidate += BigDouble.One;
                }
                if (uncappedCandidate > current
                    && IsCompleteAt(achievement, uncappedCandidate))
                {
                    return uncappedCandidate + BigDouble.One;
                }
                return current + BigDouble.One;
            }

            BigDouble cap = achievement.maxLevels;
            BigDouble nextLevel = BigDouble.Min(current + BigDouble.One, cap);
            BigDouble max = MaxForContainer(condition.prerequisites, cap, current);
            BigDouble candidate;
            if (max >= cap)
            {
                candidate = cap;
            }
            else if (max <= 0)
            {
                candidate = BigDouble.Zero;
            }
            else
            {
                candidate = max.floor();
            }

            candidate = BigDouble.Max(candidate, current);
            candidate = BigDouble.Min(candidate, cap);
            for (int i = 0; i < 8 && candidate > current
                && !IsCompleteAt(achievement, candidate); i++)
            {
                candidate -= BigDouble.One;
            }
            for (int i = 0; i < 8 && candidate < cap
                && IsCompleteAt(achievement, candidate + BigDouble.One); i++)
            {
                candidate += BigDouble.One;
            }
            if (candidate > current && IsCompleteAt(achievement, candidate))
            {
                return BigDouble.Min(candidate + BigDouble.One, cap);
            }
            return nextLevel;
        }

        public static int GetMaxUnlockLevel(AchievementSO achievement)
        {
            return GetMaxUnlockLevelBig(achievement).ToInt();
        }

        public static BigDouble GetMaxLevelForConditionBig(
            IRequirementCondition condition, BigDouble cap, BigDouble currentLevel)
        {
            BigDouble max = MaxForCondition(condition, cap, currentLevel);
            if (max >= cap)
            {
                return cap;
            }
            return max <= 0 ? BigDouble.Zero : max.floor();
        }

        public static int GetMaxLevelForCondition(
            IRequirementCondition condition, int cap, int currentLevel)
        {
            return GetMaxLevelForConditionBig(
                condition, cap, currentLevel).ToInt();
        }

        public static bool IsCompleteAt(AchievementSO achievement, BigDouble level)
        {
            ChallengeCondition condition = GetGoalCondition(achievement);
            return condition != null && HasPassedAt(condition, level);
        }

        public static bool IsFailedAt(AchievementSO achievement, BigDouble level)
        {
            ChallengeCondition condition = GetGoalCondition(achievement);
            if (condition == null)
            {
                return false;
            }
            bool passed = HasPassedAt(condition, level);
            return !passed && HasFailedAt(condition, level);
        }

        public static ChallengeCondition.Result GetResultAt(
            AchievementSO achievement, BigDouble level)
        {
            ChallengeCondition condition = GetGoalCondition(achievement);
            if (condition == null)
            {
                return default;
            }
            bool passed = HasPassedAt(condition, level);
            bool failed = !passed && HasFailedAt(condition, level);
            return new ChallengeCondition.Result
            {
                passed = passed,
                failed = failed
            };
        }

        private static bool HasPassedAt(
            ChallengeCondition condition, BigDouble level)
        {
            if (condition.prerequisites == null || condition.prerequisites.IsEmpty())
            {
                return false;
            }
            return ContainerPassedAt(condition.prerequisites, level);
        }

        private static bool HasFailedAt(
            ChallengeCondition condition, BigDouble level)
        {
            switch (condition.beforeType)
            {
                case ChallengeCondition.BeforeType.None:
                    return false;
                case ChallengeCondition.BeforeType.Time:
                    BigDouble limit = BigDoubleBridge.ToNew(
                        condition.timeLimitScaling
                            .MultiplyScalar(BigDoubleBridge.ToOld(level))
                            .Adjust(condition.timeLimit.AsBigDouble()));
                    return BigDoubleBridge.ToNew(Player.GetResetTimePassed()) > limit;
                case ChallengeCondition.BeforeType.Prereq:
                    return condition.beforePrereq != null
                        && ContainerPassedAt(condition.beforePrereq, level);
                default:
                    return false;
            }
        }

        private static bool ContainerPassedAt(
            Prerequisites.Container container, BigDouble level)
        {
            ResearchSO_Helpers.PushRequirementLevel(level);
            try
            {
                return container.Check(new ConditionInfo(level.ToLong()));
            }
            finally
            {
                ResearchSO_Helpers.PopRequirementLevel();
            }
        }

        private static bool ConditionValidAt(
            IRequirementCondition condition, BigDouble level)
        {
            if (!(condition is BaseCondition baseCondition))
            {
                return false;
            }
            ResearchSO_Helpers.PushRequirementLevel(level);
            try
            {
                return baseCondition.IsValid(new ConditionInfo(level.ToLong()));
            }
            finally
            {
                ResearchSO_Helpers.PopRequirementLevel();
            }
        }

        private static BigDouble MaxForContainerUncapped(
            Prerequisites.Container container, BigDouble currentLevel)
        {
            BigDouble max = BigDouble.PositiveInfinity;
            if (container?.prerequisites == null)
            {
                return max;
            }

            foreach (IRequirementCondition prerequisite in container.prerequisites)
            {
                max = BigDouble.Min(
                    max, MaxForConditionUncapped(prerequisite, currentLevel));
            }
            return max;
        }

        private static BigDouble MaxForConditionUncapped(
            IRequirementCondition prerequisite, BigDouble currentLevel)
        {
            if (prerequisite is OrRequirement orRequirement)
            {
                BigDouble max = BigDouble.Zero;
                foreach (IRequirementCondition child in orRequirement.orConditions)
                {
                    max = BigDouble.Max(
                        max, MaxForConditionUncapped(child, currentLevel));
                }
                return max;
            }
            if (prerequisite is AndRequirement andRequirement)
            {
                BigDouble max = BigDouble.PositiveInfinity;
                foreach (IRequirementCondition child in andRequirement.andConditions)
                {
                    max = BigDouble.Min(
                        max, MaxForConditionUncapped(child, currentLevel));
                }
                return max;
            }
            if (!(prerequisite is BaseCondition condition))
            {
                return currentLevel;
            }

            TargetKind kind = GetTarget(condition, out BigDouble target, out bool rounded);
            if (kind == TargetKind.LevelIndependent)
            {
                return ConditionValidAt(condition, currentLevel)
                    ? BigDouble.PositiveInfinity
                    : BigDouble.Zero;
            }
            if (kind == TargetKind.Unknown)
            {
                return currentLevel;
            }

            BigDouble maxLevel = AchievementTierModel.MaxLevel(
                GetLeveledValue(condition), rounded ? target + 0.5 : target);
            if (BigDouble.IsNaN(maxLevel))
            {
                return currentLevel;
            }
            return BigDouble.Max(maxLevel, BigDouble.Zero);
        }

        private static BigDouble MaxForContainer(
            Prerequisites.Container container, BigDouble cap, BigDouble currentLevel)
        {
            BigDouble max = cap;
            if (container?.prerequisites == null)
            {
                return max;
            }

            foreach (IRequirementCondition prerequisite in container.prerequisites)
            {
                max = BigDouble.Min(max, MaxForCondition(prerequisite, cap, currentLevel));
            }
            return max;
        }

        private static BigDouble MaxForCondition(
            IRequirementCondition prerequisite, BigDouble cap, BigDouble currentLevel)
        {
            if (prerequisite is OrRequirement orRequirement)
            {
                BigDouble max = BigDouble.Zero;
                foreach (IRequirementCondition child in orRequirement.orConditions)
                {
                    max = BigDouble.Max(max, MaxForCondition(child, cap, currentLevel));
                }
                return max;
            }
            if (prerequisite is AndRequirement andRequirement)
            {
                BigDouble max = cap;
                foreach (IRequirementCondition child in andRequirement.andConditions)
                {
                    max = BigDouble.Min(max, MaxForCondition(child, cap, currentLevel));
                }
                return max;
            }
            if (!(prerequisite is BaseCondition condition))
            {
                return currentLevel;
            }

            TargetKind kind = GetTarget(condition, out BigDouble target, out bool rounded);
            if (kind == TargetKind.LevelIndependent)
            {
                return ConditionValidAt(condition, currentLevel) ? cap : BigDouble.Zero;
            }
            if (kind == TargetKind.Unknown)
            {
                return currentLevel;
            }

            BigDouble maxLevel = AchievementTierModel.MaxLevel(
                GetLeveledValue(condition), rounded ? target + 0.5 : target);
            if (BigDouble.IsNaN(maxLevel))
            {
                return currentLevel;
            }
            return BigDouble.Min(BigDouble.Max(maxLevel, BigDouble.Zero), cap);
        }

        private static LeveledValue GetLeveledValue(BaseCondition condition)
        {
            return condition?.GetType().GetField("value")?.GetValue(condition) as LeveledValue;
        }

        private static BigDouble GetGenericLevel(UpgradeableObject item)
        {
            return item switch
            {
                ResearchSO research => ResearchSO_LevelHelpers.GetLevel(research),
                StructureSO structure => StructureSO_LevelHelpers.GetQuantity(structure),
                _ => BigDoubleBridge.ToNew(item.GetLevel())
            };
        }

        private static TargetKind GetTarget(
            BaseCondition condition, out BigDouble target, out bool rounded)
        {
            target = BigDouble.Zero;
            rounded = false;
            switch (condition)
            {
                case NumberRequirement number:
                    if (number.item == null)
                    {
                        return TargetKind.Unknown;
                    }
                    target = BigDoubleBridge.ToNew((global::BigDouble)number.item);
                    return TargetKind.Value;

                case ResourceRequirement resource:
                    if (resource.item == null)
                    {
                        return TargetKind.Unknown;
                    }
                    if (resource.reqType == ResourceRequirementType.Quantity)
                    {
                        target = BigDoubleBridge.ToNew(resource.item.lifetimeQuantity);
                        return TargetKind.Value;
                    }
                    if (resource.reqType == ResourceRequirementType.MaxQuantity)
                    {
                        target = BigDoubleBridge.ToNew((global::BigDouble)resource.item.maxQuantity);
                        return TargetKind.Value;
                    }
                    return TargetKind.LevelIndependent;

                case GenericRequirement generic:
                    if (generic.item == null)
                    {
                        return TargetKind.Unknown;
                    }
                    if (generic.reqType == GenericRequirementType.Level)
                    {
                        target = GetGenericLevel(generic.item);
                        rounded = true;
                        return TargetKind.Value;
                    }
                    return TargetKind.LevelIndependent;

                case ResearchRequirement research:
                    if (research.item == null)
                    {
                        return TargetKind.Unknown;
                    }
                    if (research.reqType == UpgradeRequirementType.AtLeast)
                    {
                        target = ResearchSO_LevelHelpers.GetLevel(research.item);
                        rounded = true;
                        return TargetKind.Value;
                    }
                    return TargetKind.LevelIndependent;

                case ResearchTypeRequirement researchType:
                    if (researchType.item == null)
                    {
                        return TargetKind.Unknown;
                    }
                    target = ResearchTypeRequirement_InternalIsValid.GetStat(researchType);
                    rounded = true;
                    return TargetKind.Value;

                case RitualRequirement ritual:
                    if (ritual.item == null)
                    {
                        return TargetKind.Unknown;
                    }
                    if (ritual.reqType == RitualRequirementType.ReachedLevel)
                    {
                        target = ritual.item.reachedLevel;
                        rounded = true;
                        return TargetKind.Value;
                    }
                    return TargetKind.LevelIndependent;

                case ChallengeRequirement challenge:
                    if (challenge.item == null)
                    {
                        return TargetKind.Unknown;
                    }
                    if (challenge.reqType == ChallengeRequirementType.ReachLevel)
                    {
                        target = challenge.item.GetLevel();
                        rounded = true;
                        return TargetKind.Value;
                    }
                    return TargetKind.LevelIndependent;

                case AlchemyRecipeRequirement alchemy:
                    if (alchemy.item == null)
                    {
                        return TargetKind.Unknown;
                    }
                    if (alchemy.reqType == AlchemyRecipeType.RecipeLevel)
                    {
                        target = alchemy.item.maxLevel;
                        rounded = true;
                        return TargetKind.Value;
                    }
                    if (alchemy.reqType == AlchemyRecipeType.MasteryLevel)
                    {
                        target = alchemy.item.masteryLevel;
                        rounded = true;
                        return TargetKind.Value;
                    }
                    if (alchemy.reqType == AlchemyRecipeType.AdvLevel)
                    {
                        target = alchemy.item.advancementLevel;
                        rounded = true;
                        return TargetKind.Value;
                    }
                    return TargetKind.LevelIndependent;

                case EquipmentRequirement equipment:
                    if (equipment.item == null)
                    {
                        return TargetKind.Unknown;
                    }
                    if (equipment.reqType == EquipmentRequirementType.MasteryLv)
                    {
                        target = equipment.item.masteryLevel;
                        rounded = true;
                        return TargetKind.Value;
                    }
                    return TargetKind.LevelIndependent;

                case ListRequirement list:
                    if (list.item == null)
                    {
                        return TargetKind.Unknown;
                    }
                    if (list.reqType == ListRequirementType.Count)
                    {
                        target = list.item.GetCount();
                        rounded = true;
                        return TargetKind.Value;
                    }
                    return TargetKind.LevelIndependent;

                case SpellRequirement spell:
                    if (spell.item == null)
                    {
                        return TargetKind.Unknown;
                    }
                    if (spell.reqType == SpellRequirementType.MasteryLevelReady)
                    {
                        target = spell.item.GetMasteryReadyLevel();
                        rounded = true;
                        return TargetKind.Value;
                    }
                    if (spell.reqType == SpellRequirementType.SpellLevel
                        || spell.reqType == SpellRequirementType.MasteryLevel)
                    {
                        target = spell.item.masteryLevel;
                        rounded = true;
                        return TargetKind.Value;
                    }
                    return TargetKind.LevelIndependent;

                case StructureRequirement structure:
                    if (structure.item == null)
                    {
                        return TargetKind.Unknown;
                    }
                    if (structure.reqType == StructureRequirementType.Quantity)
                    {
                        target = StructureSO_LevelHelpers.GetQuantity(structure.item);
                        rounded = true;
                        return TargetKind.Value;
                    }
                    return TargetKind.LevelIndependent;

                case UpgradeRequirement upgrade:
                    if (upgrade.item == null)
                    {
                        return TargetKind.Unknown;
                    }
                    if (upgrade.reqType == UpgradeRequirementType.AtLeast)
                    {
                        target = UpgradeSO_LevelHelpers.GetLevel(upgrade.item);
                        rounded = true;
                        return TargetKind.Value;
                    }
                    return TargetKind.LevelIndependent;

                case UpgradeableValueRequirement value:
                    if (value.item == null)
                    {
                        return TargetKind.Unknown;
                    }
                    if (value.reqType == UpgradeableValueRequirementType.AtLeast)
                    {
                        target = BigDoubleBridge.ToNew(value.item.GetValue());
                        rounded = true;
                        return TargetKind.Value;
                    }
                    return TargetKind.Unknown;

                case PrerequisiteLinkRequirement:
                    return TargetKind.Unknown;

                case ViewRequirement:
                    return TargetKind.LevelIndependent;

                default:
                    return TargetKind.Unknown;
            }
        }
    }

    [HarmonyPatch(typeof(AchievementSO), nameof(AchievementSO.ApplyEffects))]
    internal static class AchievementSO_ApplyEffects
    {
        [HarmonyPrefix]
        private static bool Prefix(AchievementSO __instance)
        {
            BigDouble total = AchievementSO_LevelHelpers.GetTotalStrength(__instance);
            if (total > 0)
            {
                Player.GetAchievementLevel().Add(
                    ValueModifier.Raw(__instance.GetGuid(), BigDoubleBridge.ToOld(total))
                        .SetReference(__instance));
            }
            PersistentEffectBlock.ApplyEffects(
                __instance.completionEffects, __instance.GetExecInfo());
            return false;
        }
    }

    [HarmonyPatch(typeof(AchievementSO), nameof(AchievementSO.GetTooltipNodes))]
    internal static class AchievementSO_GetTooltipNodes
    {
        [HarmonyPostfix]
        private static void Postfix(AchievementSO __instance, List<TooltipNode> __result)
        {
            string oldText = "+" + __instance.GetNextAchievementStrength();
            string newText = "+" + Utils.BeautifyNumber(
                BigDoubleBridge.ToOld(AchievementSO_LevelHelpers.GetNextStrength(__instance)));
            AchievementSO_LevelHelpers.ReplaceStrengthText(__result, oldText, newText);

            if (__instance.HasMultipleLevels())
            {
                string maxText = __instance.HasMaxLevel()
                    ? __instance.MaxLevel().ToString()
                    : "-";
                string oldTier = Utils.FractionStr(
                    __instance.GetCompletedLevels().ToString(), maxText);
                string newTier = Utils.FractionStr(
                    Utils.BeautifyNumber(BigDoubleBridge.ToOld(
                        AchievementSO_LevelHelpers.GetLevel(__instance))),
                    maxText);
                AchievementSO_LevelHelpers.ReplaceTextPart(
                    __result, oldTier, newTier);
            }
        }
    }

    [HarmonyPatch(typeof(AchievementSO), nameof(AchievementSO.GetAltTooltipNodes))]
    internal static class AchievementSO_GetAltTooltipNodes
    {
        [HarmonyPostfix]
        private static void Postfix(AchievementSO __instance, List<TooltipNode> __result)
        {
            string oldText = "+" + __instance.GetTotalAchievementStrength();
            string newText = "+" + Utils.BeautifyNumber(
                BigDoubleBridge.ToOld(AchievementSO_LevelHelpers.GetTotalStrength(__instance)));
            AchievementSO_LevelHelpers.ReplaceStrengthText(__result, oldText, newText);
        }
    }

    [HarmonyPatch(typeof(AchievementSO), nameof(AchievementSO.GetTotalAchievementStrength))]
    internal static class AchievementSO_GetTotalAchievementStrength
    {
        [HarmonyPrefix]
        private static bool Prefix(AchievementSO __instance, ref int __result)
        {
            __result = AchievementSO_LevelHelpers.GetTotalStrength(__instance).ToInt();
            return false;
        }
    }

    [HarmonyPatch(typeof(AchievementSO), nameof(AchievementSO.GetNextAchievementStrength))]
    internal static class AchievementSO_GetNextAchievementStrength
    {
        [HarmonyPrefix]
        private static bool Prefix(AchievementSO __instance, ref int __result)
        {
            __result = AchievementSO_LevelHelpers.GetNextStrength(__instance).ToInt();
            return false;
        }
    }

    [HarmonyPatch(typeof(AchievementSO.AchievementSaveData), nameof(AchievementSO.AchievementSaveData.ApplyTo))]
    internal static class AchievementSO_AdvancementSaveData_ApplyTo
    {
        [HarmonyPostfix]
        private static void Postfix(AchievementSO.AchievementSaveData __instance, AchievementSO achievement)
        {
            AchievementSO_LevelHelpers.SetLevel(achievement, __instance.lv);
        }
    }

    [HarmonyPatch(typeof(AchievementSO), nameof(AchievementSO.IsAllLevelsUnlocked))]
    internal static class AchievementSO_IsAllLevelsUnlocked
    {
        [HarmonyPrefix]
        private static bool Prefix(AchievementSO __instance, ref bool __result)
        {
            __result = __instance.HasMaxLevel()
                && AchievementSO_LevelHelpers.GetLevel(__instance)
                    >= __instance.MaxLevel();
            return false;
        }
    }

    [HarmonyPatch(typeof(AchievementSO), nameof(AchievementSO.IsCurrentLevelComplete))]
    internal static class AchievementSO_IsCurrentLevelComplete
    {
        [HarmonyPrefix]
        private static bool Prefix(AchievementSO __instance, ref bool __result)
        {
            __result = AchievementSO_Helpers.IsCompleteAt(
                __instance, AchievementSO_LevelHelpers.GetLevel(__instance));
            return false;
        }
    }

    [HarmonyPatch(typeof(AchievementSO), nameof(AchievementSO.IsCurrentLevelFailed))]
    internal static class AchievementSO_IsCurrentLevelFailed
    {
        [HarmonyPrefix]
        private static bool Prefix(AchievementSO __instance, ref bool __result)
        {
            __result = AchievementSO_Helpers.IsFailedAt(
                __instance, AchievementSO_LevelHelpers.GetLevel(__instance));
            return false;
        }
    }

    [HarmonyPatch(typeof(AchievementSO), nameof(AchievementSO.GetResult))]
    internal static class AchievementSO_GetResult
    {
        [HarmonyPrefix]
        private static bool Prefix(
            AchievementSO __instance, ref ChallengeCondition.Result __result)
        {
            __result = AchievementSO_Helpers.GetResultAt(
                __instance, AchievementSO_LevelHelpers.GetLevel(__instance));
            return false;
        }
    }

    [HarmonyPatch(typeof(AchievementSO), nameof(AchievementSO.GetCurrentProgress))]
    internal static class AchievementSO_GetCurrentProgress
    {
        [HarmonyPrefix]
        private static bool Prefix(
            AchievementSO __instance, ref PrerequisiteProgress __result)
        {
            ChallengeCondition condition = AchievementSO_Helpers.GetGoalCondition(__instance);
            if (condition == null)
            {
                __result = default;
                return false;
            }
            BigDouble level = AchievementSO_LevelHelpers.GetLevel(__instance);
            ResearchSO_Helpers.PushRequirementLevel(level);
            try
            {
                __result = condition.GetProgressInfo(level.ToInt());
            }
            finally
            {
                ResearchSO_Helpers.PopRequirementLevel();
            }
            return false;
        }
    }

    [HarmonyPatch(typeof(AchievementSO), nameof(AchievementSO.GetFailureProgress))]
    internal static class AchievementSO_GetFailureProgress
    {
        [HarmonyPrefix]
        private static bool Prefix(
            AchievementSO __instance, ref PrerequisiteProgress __result)
        {
            ChallengeCondition condition = AchievementSO_Helpers.GetGoalCondition(__instance);
            if (condition == null)
            {
                __result = default;
                return false;
            }
            BigDouble level = AchievementSO_LevelHelpers.GetLevel(__instance);
            ResearchSO_Helpers.PushRequirementLevel(level);
            try
            {
                __result = condition.GetFailureProgressInfo(level.ToInt());
            }
            finally
            {
                ResearchSO_Helpers.PopRequirementLevel();
            }
            return false;
        }
    }

    [HarmonyPatch(typeof(AchievementSO), "GetCurrentLevelRequirements")]
    internal static class AchievementSO_GetCurrentLevelRequirements
    {
        [HarmonyPrefix]
        private static bool Prefix(
            AchievementSO __instance, ref List<TooltipNode> __result)
        {
            ChallengeCondition condition = AchievementSO_Helpers.GetGoalCondition(__instance);
            if (condition == null)
            {
                __result = new List<TooltipNode>();
                return false;
            }
            BigDouble level = AchievementSO_LevelHelpers.GetLevel(__instance);
            ResearchSO_Helpers.PushRequirementLevel(level);
            try
            {
                __result = condition.GetTooltipNodes(level.ToInt());
            }
            finally
            {
                ResearchSO_Helpers.PopRequirementLevel();
            }
            return false;
        }
    }

    [HarmonyPatch(typeof(AchievementSO), nameof(AchievementSO.CheckUnlock))]
    internal static class AchievementSO_CheckUnlock
    {
        [HarmonyPrefix]
        private static bool Prefix(AchievementSO __instance)
        {
            if (__instance.IsAllLevelsUnlocked() || !__instance.IsCurrentLevelComplete())
            {
                return false;
            }

            BigDouble current = AchievementSO_LevelHelpers.GetLevel(__instance);
            BigDouble maxLevel = AchievementSO_Helpers.GetMaxUnlockLevelBig(__instance);
            if (!(maxLevel > current))
            {
                return false;
            }

            for (int i = 0; i < 8; i++)
            {
                AchievementSO_LevelHelpers.SetLevel(__instance, maxLevel);
                __instance.ApplyEffects();
                BigDouble nextLevel = AchievementSO_Helpers.GetMaxUnlockLevelBig(__instance);
                if (!(nextLevel > maxLevel))
                {
                    break;
                }
                maxLevel = nextLevel;
            }

            EventLogManager.CreateLogPopup(LocalizationManager.GetNode(
                "Achievement", "UnlockedCelebration", __instance.CreateTooltipNode()));
            EventLogManager.CreateLog(
                LocalizationManager.GetString("Achievement", "Unlocked"), __instance);
            GlobalVariables.GetLevelSfx().Play();
            AchievementManager.UpdateAchievementLevel();
            __instance.CheckUnlockSteam();
            return false;
        }
    }

    [HarmonyPatch(typeof(AchievementSO), "GetExecInfo")]
    internal static class AchievementSO_GetExecInfo
    {
        [HarmonyPrefix]
        private static bool Prefix(AchievementSO __instance, ref EffectExecutionInfo __result)
        {
            __result = EffectExecutionInfo.CreatePersistent(
                ScalingInfo.Basic(BigDoubleBridge.ToOld(
                    AchievementSO_LevelHelpers.GetLevel(__instance)), 100))
                .SetReference(__instance);
            return false;
        }
    }

    [HarmonyPatch(typeof(AchievementSO), nameof(AchievementSO.CollectSaveData))]
    internal static class AchievementSO_CollectSaveData
    {
        [HarmonyPostfix]
        private static void Postfix(AchievementSO __instance, JsonSaveData __result)
        {
            BigDouble level = AchievementSO_LevelHelpers.GetLevel(__instance);
            if (level > int.MaxValue && __result?.obj != null)
            {
                __result.obj["lv"] = level.ToString();
                __result.data = __result.obj.ToString(Formatting.None);
            }
        }
    }

    [HarmonyPatch(typeof(AchievementSO), "LoadSaveData", new[] { typeof(JObject) })]
    internal static class AchievementSO_LoadSaveData
    {
        [HarmonyPrefix]
        private static void Prefix(JObject data, out BigDouble __state)
        {
            __state = BigDouble.Zero;
            if (data?["lv"] == null)
            {
                return;
            }
            __state = BigDouble.Parse(data["lv"].ToString());
            if (__state > int.MaxValue)
            {
                data["lv"] = __state.ToInt();
            }
        }

        [HarmonyPostfix]
        private static void Postfix(AchievementSO __instance, BigDouble __state)
        {
            if (__state > 0)
            {
                AchievementSO_LevelHelpers.SetLevel(__instance, __state);
            }
        }
    }

    [HarmonyPatch(typeof(AchievementSO), nameof(AchievementSO.GetCompletedLevels))]
    internal static class AchievementSO_GetCompletedLevels
    {
        [HarmonyPrefix]
        private static bool Prefix(AchievementSO __instance, ref int __result)
        {
            __result = AchievementSO_LevelHelpers.GetLevel(__instance).ToInt();
            return false;
        }
    }

    // achievement tweaks
    [HarmonyPatch(typeof(AchievementSO), "Initialize", [])]
    public static class AchievementSO_Initialize
    {
        private static readonly HashSet<AchievementSO> initialized = new HashSet<AchievementSO>();
        public static void Prefix(AchievementSO __instance)
        {
            if (initialized.Contains(__instance))
            {
                return;
            }
            initialized.Add(__instance);
            if (__instance.name == "OrbularGrowth")
            {
                __instance.maxLevels = 60;
                if (__instance.maxLevels != -1 && __instance.level > __instance.maxLevels)
                {
                    __instance.level = __instance.maxLevels;
                }
                return;
            }
            if (__instance.name == "BountyBoard")
            {
                if (__instance.maxLevels != -1 && __instance.level > __instance.maxLevels)
                {
                    __instance.level = __instance.maxLevels;
                }
                return;
            }
            if (__instance.name == "RestoreTheWorld")
            {
                if (__instance.maxLevels != -1 && __instance.level > __instance.maxLevels)
                {
                    __instance.level = __instance.maxLevels;
                }
                return;
            }
            if (__instance.name == "OrbMinimalism")
            {
                if (__instance.maxLevels != -1 && __instance.level > __instance.maxLevels)
                {
                    __instance.level = __instance.maxLevels;
                }
                return;
            }
            if (__instance.name == "ChallengeSavant")
            {
                __instance.maxLevels = 23;
                if (__instance.maxLevels != -1 && __instance.level > __instance.maxLevels)
                {
                    __instance.level = __instance.maxLevels;
                }
                return;
            }
            if (__instance.name == "PerfectLuck")
            {
                __instance.completionEffects[0].effectScripts.Add(new UpgradeableObject.UpgradeEffectModifier
                {
                    upgradeableObject = AttributeGroupSO.All.First(x => x.name == "LuckPenaltyGroup"),
                    propertyType = "MergingRecord",
                    modifier = ValueModifier.Reduction(0.02).SetOrder(-1)
                });
                __instance.completionEffects[0].effectScripts.Add(new UpgradeableObject.UpgradeEffectModifier
                {
                    upgradeableObject = AttributeGroupSO.All.First(x => x.name == "LuckLimitGroup"),
                    propertyType = "MergingRecord",
                    modifier = ValueModifier.Raw(1)
                });
            }
            __instance.maxLevels = -1;
        }
    }
    // fix steam unlock
    [HarmonyPatch(typeof(AchievementSO), "HasCompletedSteamAchievement", [])]
    public static class AchievementSO_HasCompletedSteamAchievement
    {
        public static bool Prefix(AchievementSO __instance, ref bool __result)
        {
            if (__instance.name == "Spellslinger")
            {
                __result = __instance.level >= 5;
                return false;
            }
            if (__instance.name == "OrbularGrowth")
            {
                __result = __instance.level >= 1;
                return false;
            }
            if (__instance.name == "ChallengeSavant")
            {
                __result = __instance.level >= 3;
                return false;
            }
            return true;
        }
    }
}
