using System;
using System.Collections.Generic;
using HarmonyLib;

namespace OrbQoLMod.Patches
{
    using BigDouble = BreakEternity.BigDouble;

    // make rating calculations O(1), and remove the x100 hardcap
    [HarmonyPatch(typeof(RatingReport), "GetNumberOfFires", [typeof(float)])]
    public static class RatingReport_GetNumberOfFires
    {
        [HarmonyPrefix]
        public static bool Prefix(ref RatingReport __instance, float randPerc, ref int __result)
        {
            __result = RatingReport_Helpers.CalculateNumberOfFires(__instance, randPerc);
            return false;
        }
    }
    // make rating calculations O(1)
    [HarmonyPatch(typeof(RatingReport), "CalcTriggerChances", [])]
    public static class RatingReport_CalcTriggerChances
    {
        [HarmonyPrefix]
        public static bool Prefix(ref RatingReport __instance, ref List<global::BigDouble> __result)
        {
            BigDouble bigCount = RatingReport_Helpers.CalculateNumberOfFiresBig(__instance, 0.05f);
            int count = bigCount.ToInt();
            if (count <= 0)
            {
                __result = new List<global::BigDouble>();
                return false;
            }

            List<global::BigDouble> list = new List<global::BigDouble>(Math.Min(count, 11));
            for (int i = 0; i < Math.Min(count, 9); i++)
            {
                list.Add(RatingReport_Helpers.GetBaseChanceAtTrigger(__instance, i + 1));
            }

            if (count >= 10)
            {
                list.Add(RatingReport_Helpers.GetBaseChanceAtTrigger(__instance, count));
                list.Add(bigCount);
            }

            __result = list;
            return false;
        }
    }
    [HarmonyPatch(typeof(RatingReport), nameof(RatingReport.CreateChanceNode))]
    public static class RatingReport_CreateChanceNode
    {
        [HarmonyPrefix]
        public static bool Prefix(ref RatingReport __instance, ref TooltipNode __result)
        {
            __result = TooltipNode.ValueText(
                "Chance:",
                TooltipNode.Prefix(
                    Utils.BeautifyNumber(RatingReport_Helpers.GetBaseChanceAtTrigger(__instance, 1)) + "%",
                    ("(/ " + Utils.BeautifyNumber(__instance.maxValue) + "%)",
                        new UnityEngine.Color(1f, 1f, 1f, 0.5f))));
            return false;
        }
    }

    [HarmonyPatch(typeof(RatingReport), nameof(RatingReport.CreateRatingString))]
    public static class RatingReport_CreateRatingString
    {
        [HarmonyPrefix]
        public static bool Prefix(
            ref RatingReport __instance, global::BigDouble powerPercent, ref string __result)
        {
            string forText = Utils.Colorize(" for ", GlobalVariables.GetSubColor());
            string ratingText = Utils.Colorize(
                "(" + Utils.BeautifyNumber(__instance.rating) + ")",
                GlobalVariables.GetSubColor());
            __result = ratingText + " "
                + Utils.BeautifyNumber(RatingReport_Helpers.GetBaseChanceAtTrigger(__instance, 1))
                + "%" + forText + Utils.BeautifyPercent(powerPercent * 100);
            return false;
        }
    }

    // clean up rating display
    [HarmonyPatch(typeof(RatingReport), "CreateChanceNodes", [])]
    public static class RatingReport_CreateChanceNodes
    {
        [HarmonyPrefix]
        public static bool Prefix(ref RatingReport __instance, ref List<TooltipNode> __result)
        {
            List<TooltipNode> list = new List<TooltipNode>();
            List<global::BigDouble> list2 = __instance.CalcTriggerChances();

            if (__instance.limitTooltip != null)
            {
                list.Add(TooltipNode.CreateIconReference(__instance.limitTooltip, "Max Chance: " + Utils.BeautifyNumber(__instance.maxValue) + "%"));
            }
            else
            {
                TooltipNode node = ("Max Chance: " + Utils.BeautifyNumber(__instance.maxValue) + "%", GlobalVariables.GetSubColor());
                list.Add(node);
            }

            int count = list2.Count;
            if (count > 0)
            {
                int num = Math.Min(count, 9);
                for (int i = 0; i < num; i++)
                {
                    TooltipNode node = (string.Format("{0} for at least (x{1})", Utils.Colorize(Utils.BeautifyNumber(list2[i]) + "%", GlobalVariables.GetWarningColor()), i + 1), GlobalVariables.GetSubColor());
                    list.Add(node);
                }

                if (count == 11)
                {
                    TooltipNode node = (string.Format("{0} for at least (x{1})", Utils.Colorize(Utils.BeautifyNumber(list2[9]) + "%", GlobalVariables.GetWarningColor()), list2[10]), GlobalVariables.GetSubColor());
                    list.Add(node);
                }
            }
            else
            {
                TooltipNode node = ("(No rating)", GlobalVariables.GetSubColor());
                list.Add(node);
            }

            __result = list;
            return false;
        }
    }
    // clean up rating upgrade display
    [HarmonyPatch(typeof(RatingReport), "CreateRatingUpgradeNodes", [typeof(global::BigDouble), typeof(global::BigDouble)])]
    public static class RatingReport_CreateRatingUpgradeNodes
    {
        [HarmonyPrefix]
        public static bool Prefix(ref RatingReport __instance, global::BigDouble initialRating, global::BigDouble upgradeRating, ref List<TooltipNode> __result)
        {
            BigDouble initial = initialRating;
            BigDouble upgrade = upgradeRating;
            List<TooltipNode> list = new List<TooltipNode>();
            BigDouble bigDouble = initial + upgrade;
            RatingReport ratingReport = __instance.Clone().SetRating(bigDouble);
            List<global::BigDouble> list2 = __instance.CalcTriggerChances();
            List<global::BigDouble> list3 = ratingReport.CalcTriggerChances();
            string text = Utils.Colorize("->", GlobalVariables.GetSubColor());
            list.Add(TooltipNode.ValueText("Rating:", Utils.BeautifyNumber(initialRating) + " " + text + " " + Utils.Colorize(Utils.BeautifyNumber(bigDouble), GlobalVariables.GetPositiveColor())));

            int count = list3.Count;
            if (count > 0)
            {
                int num = Math.Min(count, 9);
                for (int i = 0; i < num; i++)
                {
                    BigDouble oldVal = (list2.Count > i) ? (BigDouble)list2[i] : BigDouble.Zero;
                    string text2 = Utils.Colorize(Utils.BeautifyNumber(list3[i]) + "%", GlobalVariables.GetPositiveColor());
                    list.Add(TooltipNode.ValueText("(" + Utils.Colorize($"x{i + 1}", GlobalVariables.GetWarningColor()) + ") Chance:", Utils.BeautifyNumber(oldVal) + "% " + text + " " + text2));
                }

                if (count == 11)
                {
                    BigDouble oldVal = BigDouble.Zero;
                    if (list2.Count == 11)
                    {
                        oldVal = (list2[10] > list3[10]) ? (BigDouble)list2[9] : BigDouble.Zero;
                    }
                    string text2 = Utils.Colorize(Utils.BeautifyNumber(list3[9]) + "%", GlobalVariables.GetPositiveColor());
                    list.Add(TooltipNode.ValueText("(" + Utils.Colorize($"x{list3[10]}", GlobalVariables.GetWarningColor()) + ") Chance:", Utils.BeautifyNumber(oldVal) + "% " + text + " " + text2));
                }
            }

            if (bigDouble > 0)
            {
                int nextTrigger = list3.Count + 1;
                if (list3.Count == 11)
                {
                    nextTrigger = list3[10].ToInt() + 1;
                }
                BigDouble cutoffForNext = ratingReport.GetBaseCutoffAtTrigger(nextTrigger);
                string text3 = Utils.Colorize("x" + nextTrigger, GlobalVariables.GetWarningColor());

                BigDouble maxValue = ratingReport.maxValue;
                BigDouble maxPossibleChance = maxValue * RatingReport_Helpers.GetPenaltyFactor(
                    ratingReport.penalty, nextTrigger);
                if (maxPossibleChance < 0.05)
                {
                    double maxVal = maxValue.ToDouble();
                    double exponent = 1.0 / (nextTrigger - 1);
                    double reqPenaltyPercent = (maxVal > 0) ? Math.Pow(0.05 / maxVal, exponent) : 0;
                    double reqPenalty = (1.0 - reqPenaltyPercent) * 100.0;
                    if (reqPenalty > 0)
                    {
                        string text4 = Utils.Colorize(Utils.BeautifyNumber(reqPenalty) + "%", GlobalVariables.GetEmphasisColor());
                        list.Add(("(" + text3 + ") unlocked at " + text4 + " penalty", GlobalVariables.GetSubColor()));
                    }
                    else
                    {
                        list.Add(("(No penalty can unlock " + text3 + ")", GlobalVariables.GetSubColor()));
                    }
                }
                else
                {
                    BigDouble foldedRatingValue = RatingReport.GetFoldedRatingValue(cutoffForNext);
                    string text4 = Utils.Colorize(Utils.BeautifyNumber(foldedRatingValue), GlobalVariables.GetEmphasisColor());
                    list.Add(("(" + text3 + ") unlocked at " + text4 + " rating", GlobalVariables.GetSubColor()));
                }
            }
            else
            {
                list.Add(("(No rating value means no chance)", GlobalVariables.GetSubColor()));
            }

            __result = list;
            return false;
        }
    }
    public static class RatingReport_Helpers
    {
        public static BigDouble GetPenaltyPercent(BigDouble penalty)
        {
            return penalty.AsPenaltyPercent();
        }

        public static BigDouble GetPenaltyLog(BigDouble penalty)
        {
            BigDouble epsilon = penalty.AsPercent();
            if (epsilon <= 0)
            {
                return BigDouble.Zero;
            }
            BigDouble multiplier = BigDouble.One - epsilon;
            if (multiplier <= 0)
            {
                return BigDouble.NegativeInfinity;
            }
            if (epsilon < 0.5)
            {
                return -epsilon - epsilon * epsilon / 2;
            }
            return multiplier.ln();
        }

        public static BigDouble GetPenaltyFactor(BigDouble penalty, int triggerCount)
        {
            if (triggerCount <= 1)
            {
                return BigDouble.One;
            }
            BigDouble logMultiplier = GetPenaltyLog(penalty);
            if (logMultiplier == 0)
            {
                return BigDouble.One;
            }
            if (BigDouble.IsInfinity(logMultiplier))
            {
                return BigDouble.Zero;
            }
            return (logMultiplier * (triggerCount - 1)).exp();
        }

        public static BigDouble GetExpandedRatingValue(BigDouble val)
        {
            if (val == 0)
            {
                return BigDouble.Zero;
            }

            BigDouble sequence = 1 + val * (1.08 - 1) / 12;
            BigDouble n = sequence.log10() / Math.Log10(1.08) - 1;
            BigDouble expanded = BigDouble.Pow(2, n + 1) * 20;
            if (val < 12)
            {
                expanded *= val / 12;
            }
            return expanded;
        }

        public static BigDouble GetBaseCutoffAtTrigger(RatingReport report, int triggerCount)
        {
            if (triggerCount <= 1)
            {
                return BigDouble.Zero;
            }

            BigDouble cutoff = report.cutoff;
            return cutoff * BigDouble.Pow(8f, triggerCount - 2);
        }

        public static BigDouble GetBaseChanceAtTrigger(RatingReport report, int triggerCount)
        {
            if (triggerCount <= 0)
            {
                return BigDouble.Zero;
            }

            BigDouble expandedRating = GetExpandedRatingValue(report.rating);

            if (triggerCount == 1)
            {
                return Utils.DiminishingReturn(expandedRating, report.difficulty, report.maxValue);
            }

            BigDouble value = BigDouble.Max(expandedRating - GetBaseCutoffAtTrigger(report, triggerCount), BigDouble.Zero);
            if (value <= 0)
            {
                return BigDouble.Zero;
            }

            BigDouble difficulty = report.difficulty;
            BigDouble maxValue = report.maxValue;
            BigDouble triggerScale = BigDouble.Pow(8f, triggerCount - 1);
            BigDouble chance = Utils.DiminishingReturn(
                value, difficulty * triggerScale,
                maxValue * GetPenaltyFactor(report.penalty, triggerCount));

            return chance < 0.01 ? BigDouble.Zero : chance;
        }

        public static int CalculateNumberOfFires(RatingReport report, float randPerc)
        {
            BigDouble fires = CalculateNumberOfFiresBig(report, randPerc);
            if (fires >= int.MaxValue)
            {
                return int.MaxValue;
            }
            return fires.ToInt();
        }

        public static BigDouble CalculateNumberOfFiresBig(RatingReport report, float randPerc)
        {
            if (report.rating <= 0)
            {
                return BigDouble.Zero;
            }

            BigDouble baseChanceAtTrigger = GetBaseChanceAtTrigger(report, 1);
            if (randPerc > baseChanceAtTrigger)
            {
                return BigDouble.Zero;
            }

            BigDouble expandedRatingValue = GetExpandedRatingValue(report.rating);
            BigDouble penaltyLog = GetPenaltyLog(report.penalty);
            BigDouble maxValue = BigDoubleBridge.ToNew(report.maxValue);
            BigDouble penaltyLimit = BigDouble.PositiveInfinity;

            if (penaltyLog < 0 && maxValue > 0)
            {
                BigDouble ratio = BigDoubleBridge.ToNew((double)randPerc) / maxValue;
                if (ratio > 0 && ratio < 1)
                {
                    if (BigDouble.IsInfinity(penaltyLog))
                    {
                        penaltyLimit = BigDouble.One;
                    }
                    else
                    {
                        penaltyLimit = BigDouble.One + ratio.ln() / penaltyLog;
                    }
                }
            }

            BigDouble ratingLimit = BigDouble.PositiveInfinity;
            BigDouble difficulty = BigDoubleBridge.ToNew(report.difficulty);
            BigDouble cutoff = BigDoubleBridge.ToNew(report.cutoff);
            BigDouble denominator = BigDoubleBridge.ToNew((double)randPerc) * difficulty
                + cutoff * 0.125;

            if (denominator > 0)
            {
                BigDouble scaled = expandedRatingValue / denominator;
                if (scaled > 1)
                {
                    ratingLimit = BigDouble.One
                        + scaled.log10() / Math.Log10(8);
                }
            }

            BigDouble ratingCap = BigDouble.One;
            if (expandedRatingValue > cutoff)
            {
                BigDouble logValue = (expandedRatingValue / cutoff).log10()
                    / Math.Log10(8);
                ratingCap = logValue.ceil() + 1;
            }

            BigDouble result = penaltyLimit;
            if (ratingLimit < result)
            {
                result = ratingLimit;
            }
            if (ratingCap < result)
            {
                result = ratingCap;
            }
            if (BigDouble.IsNaN(result) || result < 1)
            {
                return BigDouble.One;
            }
            if (BigDouble.IsInfinity(result))
            {
                return BigDouble.One;
            }
            return result.floor();
        }
    }
}