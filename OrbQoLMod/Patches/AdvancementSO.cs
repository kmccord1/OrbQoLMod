using System.Collections.Generic;
using System.Linq;
using HarmonyLib;

namespace OrbQoLMod.Patches
{
    using BigDouble = BreakEternity.BigDouble;

    internal static class AdvancementSO_Helpers
    {
        public static BigDouble GetLevel(AdvancementSO advancement)
        {
            if (advancement == null)
            {
                return BigDouble.Zero;
            }

            return advancement.xpContainer != null
                ? ExperienceContainer_Helpers.Get(advancement.xpContainer)
                : BigDoubleBridge.ToNew(advancement.levels);
        }

        public static BigDouble GetPotentialNewLevels(
            AdvancementSO advancement, BigDouble xpAmount)
        {
            if (advancement?.xpContainer == null)
            {
                return BigDouble.Zero;
            }

            ExperienceContainer clone = advancement.xpContainer.Clone();
            clone.GainExperience(BigDoubleBridge.ToOld(xpAmount));
            return ExperienceContainer_Helpers.GainBigLevels(clone);
        }

        public static void Reconcile(AdvancementSO advancement)
        {
            if (advancement?.xpContainer == null)
            {
                return;
            }

            BigDouble gained = ExperienceContainer_Helpers.GainBigLevels(
                advancement.xpContainer);
            advancement.levels = BigDoubleBridge.ToOld(
                ExperienceContainer_Helpers.Get(advancement.xpContainer));
            advancement.xp = BigDoubleBridge.ToOld(
                advancement.xpContainer.GetExperience());
            if (gained > 0)
            {
                advancement.ApplyEffects();
            }
        }
    }

    [HarmonyPatch(
        typeof(AdvancementSO.AdvancementSaveData),
        nameof(AdvancementSO.AdvancementSaveData.ApplyTo))]
    internal static class AdvancementSO_AdvancementSaveData_ApplyTo
    {
        [HarmonyPostfix]
        private static void Postfix(AdvancementSO.AdvancementSaveData __instance, AdvancementSO advancement)
        {
            ExperienceContainer_Helpers.SetLevel(
                advancement.xpContainer, BigDoubleBridge.ToNew(advancement.levels), true);
            if (advancement.xpContainer != null)
            {
                advancement.xpContainer.experience = advancement.xp;
                advancement.xpContainer.CacheRequiredXp();
                AdvancementSO_Helpers.Reconcile(advancement);
            }
        }
    }

    [HarmonyPatch(typeof(AdvancementSO), nameof(AdvancementSO.ResetData))]
    internal static class AdvancementSO_ResetData
    {
        [HarmonyPostfix]
        private static void Postfix(AdvancementSO __instance)
        {
            ExperienceContainer_Helpers.SetLevel(
                __instance.xpContainer, BigDouble.Zero, true);
            if (__instance.xpContainer != null)
            {
                __instance.xpContainer.experience = BigDouble.Zero;
                __instance.xpContainer.CacheRequiredXp();
            }
        }
    }

    [HarmonyPatch(typeof(AdvancementSO), nameof(AdvancementSO.Initialize))]
    internal static class AdvancementSO_Initialize
    {
        [HarmonyPostfix]
        private static void Postfix(AdvancementSO __instance)
        {
            ExperienceContainer_Helpers.SetLevel(
                __instance.xpContainer, BigDoubleBridge.ToNew(__instance.levels), true);
        }
    }

    [HarmonyPatch(typeof(AdvancementSO), nameof(AdvancementSO.GainLevels))]
    internal static class AdvancementSO_GainLevels
    {
        [HarmonyPrefix]
        private static bool Prefix(AdvancementSO __instance, BigDouble levelsN)
        {
            if (levelsN <= 0)
            {
                return false;
            }

            BigDouble before = BigDoubleBridge.ToNew(__instance.levels);
            BigDouble containerLevel = ExperienceContainer_Helpers.Get(
                __instance.xpContainer);
            BigDouble target = BigDouble.Max(
                containerLevel, before + levelsN);
            __instance.levels = BigDoubleBridge.ToOld(target);
            ExperienceContainer_Helpers.SetLevel(__instance.xpContainer, target, true);
            __instance.ApplyEffects();

            EventLog eventLog = EventLogManager.CreateLog("Leveled up", __instance);
            eventLog.SetExtra("Level " + Utils.BeautifyNumber(BigDoubleBridge.ToOld(before))
                + " -> " + Utils.BeautifyNumber(BigDoubleBridge.ToOld(
                    BigDoubleBridge.ToNew(__instance.levels))));
            EventLogManager.CreateLogPopup(TooltipNode.ListNode(
                __instance.CreateTooltipNode(),
                $"leveled up! ({Utils.BeautifyNumber(BigDoubleBridge.ToOld(before))} -> "
                + $"{Utils.BeautifyNumber(BigDoubleBridge.ToOld(BigDoubleBridge.ToNew(__instance.levels)))})"));
            GlobalVariables.GetAdvancementLevelSfx().Play();
            return false;
        }
    }

    [HarmonyPatch(typeof(AdvancementSO), nameof(AdvancementSO.GainXp))]
    internal static class AdvancementSO_GainXp
    {
        [HarmonyPrefix]
        private static bool Prefix(AdvancementSO __instance, BigDouble xpN)
        {
            if (xpN <= 0)
            {
                return false;
            }

            __instance.xpContainer.GainExperience(xpN);
            BigDouble gained = ExperienceContainer_Helpers.GainBigLevels(
                __instance.xpContainer);
            if (gained > 0)
            {
                __instance.GainLevels(gained);
            }
            __instance.xp = BigDoubleBridge.ToOld(__instance.xpContainer.GetExperience());
            return false;
        }
    }

    [HarmonyPatch(typeof(AdvancementSO), nameof(AdvancementSO.GetTooltipNodes))]
    internal static class AdvancementSO_GetTooltipNodes
    {
        [HarmonyPostfix]
        private static void Postfix(AdvancementSO __instance, List<TooltipNode> __result)
        {
            if (__result == null || __result.Count == 0 || __result[0] == null)
            {
                return;
            }

            BigDouble level = AdvancementSO_Helpers.GetLevel(__instance);
            if (level <= int.MaxValue)
            {
                return;
            }

            string text = __result[0].text ?? string.Empty;
            if (!text.StartsWith("Lv ", System.StringComparison.Ordinal))
            {
                return;
            }

            int end = text.IndexOf(" (", System.StringComparison.Ordinal);
            if (end < 0)
            {
                return;
            }

            __result[0].text = "Lv " + Utils.BeautifyNumber(BigDoubleBridge.ToOld(level))
                + text.Substring(end);
        }
    }

    [HarmonyPatch(
        typeof(AdvancementSO.AdvancementInstantEffect),
        "ExecuteGainXp")]
    internal static class AdvancementInstantEffect_ExecuteGainXp
    {
        [HarmonyPrefix]
        private static bool Prefix(
            AdvancementSO.AdvancementInstantEffect __instance,
            EffectExecutionInfo executionInfo)
        {
            BigDouble amount = BigDoubleBridge.ToNew(
                executionInfo.Adjust(__instance.effectValue));
            if (executionInfo.GetReference() is PlotNodeActionInstance)
            {
                BigDouble power = executionInfo.GetScalingInfo().GetPower().AsPercent();
                if (power > 1)
                {
                    amount *= power;
                }
            }
            if (!(amount > 0))
            {
                amount = __instance.effectValue > 0
                    ? __instance.effectValue
                    : BigDouble.One;
            }
            __instance.advancement.GainXp(BigDoubleBridge.ToOld(amount));
            return false;
        }
    }

    [HarmonyPatch(
        typeof(AdvancementSO.AdvancementInstantEffect),
        nameof(AdvancementSO.AdvancementInstantEffect.GetTooltipNodes))]
    internal static class AdvancementInstantEffect_GetTooltipNodes
    {
        [HarmonyPrefix]
        private static bool Prefix(
            AdvancementSO.AdvancementInstantEffect __instance,
            EffectExecutionInfo executionInfo,
            ref List<TooltipNode> __result)
        {
            if (__instance.effectType != "GainXp" || __instance.advancement == null)
            {
                return true;
            }

            AdvancementSO advancement = __instance.advancement;
            BigDouble amount = BigDoubleBridge.ToNew(
                executionInfo.Adjust(__instance.effectValue));
            if (executionInfo.GetReference() is PlotNodeActionInstance)
            {
                BigDouble power = executionInfo.GetScalingInfo().GetPower().AsPercent();
                if (power > 1)
                {
                    amount *= power;
                }
            }
            if (!(amount > 0))
            {
                amount = __instance.effectValue > 0
                    ? __instance.effectValue
                    : BigDouble.One;
            }
            List<TooltipNode> list = new()
            {
                TooltipNode.ListNode(
                    ("Gain", GlobalVariables.GetSubColor()),
                    (executionInfo.ModifyText(
                        Utils.BeautifyNumber(BigDoubleBridge.ToOld(amount))) ?? string.Empty,
                        GlobalVariables.GetEmphasisColor()),
                    advancement.CreateTooltipNode(),
                    ("xp ", GlobalVariables.GetSubColor()))
            };

            if (!executionInfo.IsConcise())
            {
                BigDouble potential = AdvancementSO_Helpers.GetPotentialNewLevels(
                    advancement, amount);
                BigDouble level = AdvancementSO_Helpers.GetLevel(advancement);
                BigDouble next = level + potential;
                string current = Utils.BeautifyNumber(BigDoubleBridge.ToOld(level));
                string nextText = Utils.BeautifyNumber(BigDoubleBridge.ToOld(next));
                string text = advancement.WouldLevelWithXp(BigDoubleBridge.ToOld(amount))
                    ? $"{current} {Utils.Colorize("->", GlobalVariables.GetSubColor())} "
                        + $"{Utils.Colorize(nextText, GlobalVariables.GetPositiveColor())}"
                    : current;
                string frac = Utils.BeautifyNumber(advancement.GetCurrentXp()) + " -> "
                    + Utils.Colorize(
                        Utils.BeautifyNumber(BigDoubleBridge.ToOld(
                            BigDoubleBridge.ToNew(advancement.GetCurrentXp()) + amount)),
                        GlobalVariables.GetPositiveColor());
                BigDouble required = advancement.GetRequiredXp();
                if (potential > 0 && advancement.xpContainer != null)
                {
                    // The preview shows the level after the whole gain, so the
                    // requirement must be the cost at that max level, not the
                    // cached cost at the current level.
                    required = ExperienceContainer_Helpers.ComputeRequiredXpAt(
                        advancement.xpContainer, next);
                }

                TooltipNode element = TooltipNode.ListNode(
                    "Level " + text,
                    ("(" + Utils.FractionStr(
                        frac, Utils.BeautifyNumber(BigDoubleBridge.ToOld(required))) + " xp)",
                        GlobalVariables.GetSubColor()));
                list.Add(TooltipNode.BoxedNode(
                    advancement.GetInstanceTooltipNodes(
                        BigDoubleBridge.ToOld(potential <= 1 ? BigDouble.One : potential))
                        .Prepend(element).ToList()));
            }

            __result = list;
            return false;
        }
    }
}
