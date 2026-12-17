using System;
using System.Collections.Generic;
using HarmonyLib;

namespace OrbQoLMod.Patches
{
    using BigDouble = BreakEternity.BigDouble;

    [HarmonyPatch(typeof(ChanceEffectScript), nameof(ChanceEffectScript.PopulateInfo))]
    internal static class ChanceEffectScript_PopulateInfo
    {
        private const int ExactRollLimit = 64;
        private const int MaxSamples = 16;

        [HarmonyPrefix]
        private static bool Prefix(
            ChanceEffectScript __instance,
            EffectExecutionInfo execInfo,
            EffectResultInfo resultInfo)
        {
            BigDouble ratio = BigDoubleBridge.ToNew(execInfo.GetRatio());
            BigDouble rollTotal = __instance.useRatioMult ? ratio.round() : BigDouble.One;
            BigDouble fires = CalculateTotalFires(__instance, rollTotal);
            if (!(fires > BigDouble.Zero))
            {
                SetInfo(__instance, execInfo, resultInfo, 0, BigDouble.One);
                return false;
            }

            double total = fires.toDouble();
            int sampleSize;
            if (double.IsInfinity(total) || total >= MaxSamples)
            {
                sampleSize = MaxSamples;
            }
            else
            {
                sampleSize = Math.Max(1, (int)Math.Round(total));
                if (sampleSize > MaxSamples)
                {
                    sampleSize = MaxSamples;
                }
            }

            BigDouble scale = fires / sampleSize;
            SetInfo(__instance, execInfo, resultInfo, sampleSize, scale);
            return false;
        }

        private static BigDouble CalculateTotalFires(ChanceEffectScript script, BigDouble rollCount)
        {
            if (!(rollCount > BigDouble.Zero))
            {
                return BigDouble.Zero;
            }

            BigDouble rolls = rollCount;
            switch (script.chanceType)
            {
                case ChanceEffectScript.ChanceType.Raw:
                case ChanceEffectScript.ChanceType.Variable:
                    if (rolls <= ExactRollLimit)
                    {
                        int exactRolls = rolls.ToInt();
                        int exactFires = 0;
                        for (int i = 0; i < exactRolls; i++)
                        {
                            exactFires += script.GetNumTriggers();
                        }
                        return new BigDouble(exactFires);
                    }

                    double chance = BigDoubleBridge.ToNew(script.GetChance()).toDouble();
                    chance = Math.Min(Math.Max(chance / 100.0, 0.0), 1.0);
                    if (chance <= 0)
                    {
                        return BigDouble.Zero;
                    }
                    if (chance >= 1)
                    {
                        return rolls;
                    }
                    return new BigDouble(chance) * rolls;

                case ChanceEffectScript.ChanceType.RatingVariable:
                    RatingReport report = script.GetRatingReport();
                    int rollSamples = rolls >= MaxSamples ? MaxSamples : rolls.ToInt();
                    if (rollSamples <= 0)
                    {
                        return BigDouble.Zero;
                    }
                    BigDouble fireSum = BigDouble.Zero;
                    for (int i = 0; i < rollSamples; i++)
                    {
                        fireSum += RatingReport_Helpers.CalculateNumberOfFiresBig(
                            report,
                            UnityEngine.Random.Range(0f, 100f));
                    }
                    return fireSum * (rolls / rollSamples);

                default:
                    return BigDouble.Zero;
            }
        }

        private static void SetInfo(
            ChanceEffectScript script,
            EffectExecutionInfo execInfo,
            EffectResultInfo resultInfo,
            int numTriggers,
            BigDouble scale)
        {
            ChanceEffectScript.ChanceEffectCustom custom =
                new ChanceEffectScript.ChanceEffectCustom();
            custom.numTriggers = numTriggers;
            resultInfo.SetCustomInfo(script, custom);

            EffectResultInfo subInfo = resultInfo.GetSubInfo(script.GetGuid());
            EffectExecutionInfo subExecInfo = execInfo.Clone().SetActive().SetStacking();
            if (!(scale == BigDouble.One) && scale > BigDouble.Zero)
            {
                subExecInfo.SetRatio(BigDoubleBridge.ToOld(
                    BigDoubleBridge.ToNew(execInfo.GetRatio()) * scale));
            }

            subInfo.PopulateScripts(subExecInfo);
            resultInfo.AddExecution(null, script, subExecInfo);
        }
    }

    [HarmonyPatch(typeof(ChanceEffectScript), nameof(ChanceEffectScript.Execute))]
    internal static class ChanceEffectScript_Execute
    {
        [HarmonyPrefix]
        private static void Prefix()
        {
            TreasurePoolSO_Helpers.BeginSampleScope();
        }

        [HarmonyPostfix]
        private static void Postfix()
        {
            TreasurePoolSO_Helpers.EndSampleScope();
        }
    }
}
