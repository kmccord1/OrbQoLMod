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
            int count = RatingReport_Helpers.CalculateNumberOfFires(__instance, 0.05f);
            if (count <= 0)
            {
                __result = new List<global::BigDouble>();
                return false;
            }

            List<global::BigDouble> list = new List<global::BigDouble>(count);
            for (int i = 0; i < Math.Min(count, 9); i++)
            {
                list.Add(RatingReport_Helpers.GetBaseChanceAtTrigger(__instance, i + 1));
            }

            if (count >= 10)
            {
                list.Add(RatingReport_Helpers.GetBaseChanceAtTrigger(__instance, count));
                list.Add(count);
            }

            __result = list;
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

                BigDouble penaltyPercent = RatingReport_Helpers.GetPenaltyPercent(ratingReport.penalty);
                BigDouble maxValue = ratingReport.maxValue;
                BigDouble maxPossibleChance = maxValue * BigDouble.Pow(penaltyPercent, nextTrigger - 1);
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

        public static BigDouble GetExpandedRatingValue(BigDouble val)
        {
            if (val == 0)
            {
                return BigDouble.Zero;
            }

            return BigDouble.Pow(2, Utils.FindGeometricSequenceN(val, 12f, 1.08f) + 1) * 20f * ((val < 12f) ? ((val + 0f) / 12f) : BigDouble.One);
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
            BigDouble chance = Utils.DiminishingReturn(value, difficulty * triggerScale, maxValue * BigDouble.Pow(GetPenaltyPercent(report.penalty), triggerCount - 1));

            return chance < 0.01 ? BigDouble.Zero : chance;
        }

        public static int CalculateNumberOfFires(RatingReport report, float randPerc)
        {
            if (report.rating <= 0)
            {
                return 0;
            }

            BigDouble baseChanceAtTrigger = report.GetBaseChanceAtTrigger(1);
            if (randPerc > baseChanceAtTrigger)
            {
                return 0;
            }

            BigDouble expandedRatingValue = GetExpandedRatingValue(report.rating);
            double num = GetPenaltyPercent(report.penalty).ToDouble();
            double num2 = report.maxValue.ToDouble();
            double val = double.MaxValue;

            if (num > 0.0 && num < 1.0 && num2 > 0.0)
            {
                double num3 = (double)randPerc / num2;
                if (num3 <= 1.0)
                {
                    val = 1.0 + Math.Log(num3) / Math.Log(num);
                }
            }

            double val2 = double.MaxValue;
            BigDouble difficulty = report.difficulty;
            BigDouble cutoff = report.cutoff;
            BigDouble bigDouble = randPerc * difficulty + cutoff * 0.125f;

            if (bigDouble > 0)
            {
                BigDouble bigDouble2 = expandedRatingValue / bigDouble;
                if (bigDouble2 > 1)
                {
                    val2 = 1.0 + BigDouble.Log(bigDouble2, 8.0);
                }
            }
            double result = Math.Min(val, val2);
            if (result >= double.MaxValue)
            {
                result = 1.0;
            }

            // cap by the number of triggers the rating can actually support;
            // past this the base chance is 0, so no amount of penalty can make it fire
            double ratingCap = 1.0;
            if (expandedRatingValue > cutoff)
            {
                double logVal = BigDouble.Log(expandedRatingValue / cutoff, 8.0);
                ratingCap = Math.Ceiling(logVal) + 1.0;
            }
            result = Math.Min(result, ratingCap);

            if (double.IsNaN(result) || result < 1.0)
            {
                return 1;
            }
            if (result >= int.MaxValue)
            {
                return int.MaxValue;
            }

            return (int)Math.Floor(result); // normally 100 is the hardcap, but thats boring :p
        }
    }
}