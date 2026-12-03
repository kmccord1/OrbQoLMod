using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using HarmonyLib;
using Reaction;

namespace OrbQoLMod.Patches
{
    using BigDouble = BreakEternity.BigDouble;

    internal static class StructureSO_Helpers
    {
        private static int GetRankSize(StructureSO structure)
        {
            int rankSize = structure.structureType.overrideRankDefault
                ? structure.structureType.overrideRank
                : GlobalValues.instance.structureLevelsPerRank;
            return Math.Max(1, rankSize);
        }

        private sealed class RankContext
        {
            public StructureSO Structure;
            public int CurrentLevel;
            public int RankSize;
            public BigDouble ActivePercent;
        }

        private static RankContext CreateRankContext(StructureSO structure)
        {
            return new RankContext
            {
                Structure = structure,
                CurrentLevel = structure.quantity + structure.queuedQuantity,
                RankSize = GetRankSize(structure),
                ActivePercent = structure.GetActiveCostMod().AsPercent()
            };
        }

        private static BigDouble GetPassiveCostModAt(RankContext context, int level)
        {
            ValueModifierRecord copy = new ValueModifierRecord(context.Structure.passiveCostMod.baseValue);
            copy.Add(context.Structure.passiveCostMod);
            copy.Remove(context.Structure.CalculateCostModRank(context.CurrentLevel));
            copy.Add(context.Structure.CalculateCostModRank(level));
            return copy.GetValue();
        }

        private static BigDouble GetCostScalingAt(RankContext context, int level)
        {
            ValueModifierList scalingPerRank = GlobalValues.instance.structureCostScalingPerRank;
            if (scalingPerRank == null
                || !scalingPerRank.ComputeModifiers().Any(modifier => !modifier.IsEmpty()))
            {
                return context.Structure.costScalingMod.GetValue();
            }

            ValueModifierRecord copy = new ValueModifierRecord(context.Structure.costScalingMod.baseValue);
            copy.Add(context.Structure.costScalingMod);
            copy.Remove(context.Structure.CalculateCostScalingModRank(context.CurrentLevel));
            copy.Add(context.Structure.CalculateCostScalingModRank(level));
            return copy.GetValue();
        }

        private static ValueModifier GetCostRatioAt(RankContext context, int level)
        {
            return context.Structure.costPerQuantity.GetModifier()
                .MultiplyScalar(GetCostScalingAt(context, level).AsPercent());
        }

        private static BigDouble GetCostFactorAt(
            RankContext context, int level, ValueModifier secondRatio, BigDouble passive)
        {
            BigDouble ratioAtLevel = secondRatio.MultiplyScalar(level).Adjust(1);
            return BigDouble.Max(passive, 100 / ratioAtLevel) * context.ActivePercent / 100;
        }

        public static ResourceCostList GetNextCostAt(StructureSO structure, int level)
        {
            RankContext context = CreateRankContext(structure);
            ValueModifier ratio = GetCostRatioAt(context, level);
            BigDouble passive = GetPassiveCostModAt(context, level);
            return structure.baseCost.AdjustAsAttribute()
                .AdjustWith(ratio.MultiplyScalar(level))
                .Multiply(GetCostFactorAt(context, level, context.Structure.costPerQuantity.GetModifier(), passive))
                .RoundToTwoSigsEarly();
        }


        private sealed class FastCostModel
        {
            public BigDouble Ratio;
            public BigDouble Growth;
            public BigDouble PassiveStart;
            public BigDouble ActiveFactor;
            public int RankSize;
            public int StartRank;
        }

        private static BigDouble SumPowers(BigDouble ratio, int count)
        {
            if (count <= 0)
            {
                return BigDouble.Zero;
            }

            if (ratio == 1)
            {
                return count;
            }

            return Utils.SumGeometricSequence(1, ratio, count - 1);
        }

        private static BigDouble SumRanked(
            BigDouble ratio, BigDouble growth, int rankSize, int startLevel, int count, int baseRank)
        {
            if (count <= 0)
            {
                return BigDouble.Zero;
            }

            int endLevel = startLevel + count;
            int firstRank = startLevel / rankSize;
            int lastRank = (endLevel - 1) / rankSize;
            BigDouble total = BigDouble.Zero;

            if (firstRank == lastRank)
            {
                return BigDouble.Pow(ratio, startLevel)
                    * BigDouble.Pow(growth, firstRank - baseRank)
                    * SumPowers(ratio, count);
            }

            int firstRankEnd = (firstRank + 1) * rankSize;
            int firstCount = firstRankEnd - startLevel;
            total += BigDouble.Pow(ratio, startLevel)
                * BigDouble.Pow(growth, firstRank - baseRank)
                * SumPowers(ratio, firstCount);

            int firstFullRank = firstRank + 1;
            int fullRankCount = lastRank - firstFullRank;
            if (fullRankCount > 0)
            {
                BigDouble rankSum = SumPowers(ratio, rankSize);
                BigDouble groupRatio = BigDouble.Pow(ratio, rankSize) * growth;
                total += rankSum
                    * BigDouble.Pow(groupRatio, firstFullRank - baseRank)
                    * SumPowers(groupRatio, fullRankCount);
            }

            int lastRankStart = lastRank * rankSize;
            int lastCount = endLevel - lastRankStart;
            total += BigDouble.Pow(ratio, lastRankStart)
                * BigDouble.Pow(growth, lastRank - baseRank)
                * SumPowers(ratio, lastCount);

            return total;
        }

        private static bool TryGetFastCostModel(StructureSO structure, RankContext context, bool allowApproximate, out FastCostModel model)
        {
            model = null;
            ValueModifierList scalingPerRank = GlobalValues.instance.structureCostScalingPerRank;
            if (!allowApproximate && scalingPerRank != null && scalingPerRank.ComputeModifiers().Any(modifier => !modifier.IsEmpty()))
            {
                return false;
            }

            ValueModifier rankModifier = GlobalValues.instance.structureCostModPerRank;
            if (!rankModifier.IsEmpty() && rankModifier.type != ValueModifier.ValueModifierType.MultiStacking)
            {
                return false;
            }

            BigDouble growth = rankModifier.IsEmpty()
                ? BigDouble.One
                : rankModifier.MultiplyScalar(structure.attributeRankEffectMod.AsPercent()).Adjust(1);
            if (!(growth > 0))
            {
                return false;
            }

            BigDouble ratioCost = structure.GetCostScaling().Adjust(1);
            BigDouble ratioSecond = structure.costPerQuantity.GetMod().Adjust(1);
            if (!(ratioCost >= 0) || !(ratioSecond > 0))
            {
                return false;
            }

            BigDouble passive = structure.GetPassiveCostMod();
            int startLevel = structure.quantity + structure.queuedQuantity;
            BigDouble secondTerm = 100 / BigDouble.Pow(ratioSecond, startLevel);

            if (!(passive > 0) || passive < BigDouble.Pow(10, -50))
            {
                model = new FastCostModel
                {
                    Ratio = ratioCost / ratioSecond,
                    Growth = BigDouble.One,
                    PassiveStart = 100,
                    ActiveFactor = context.ActivePercent / 100,
                    RankSize = context.RankSize,
                    StartRank = 0
                };
                return true;
            }

            if (passive < secondTerm || growth < 1 || ratioSecond < 1)
            {
                return false;
            }

            model = new FastCostModel
            {
                Ratio = ratioCost,
                Growth = growth,
                PassiveStart = passive,
                ActiveFactor = context.ActivePercent / 100,
                RankSize = context.RankSize,
                StartRank = startLevel / context.RankSize
            };
            return true;
        }

        public static ResourceCostList GetBatchCost(StructureSO structure, int startLevel, int count)
        {
            if (count <= 0)
            {
                return new ResourceCostList();
            }

            RankContext context = CreateRankContext(structure);
            ResourceCostList baseCost = structure.baseCost.AdjustAsAttribute();
            if (TryGetFastCostModel(structure, context, count > 1000, out FastCostModel model))
            {
                BigDouble sum = SumRanked(
                    model.Ratio, model.Growth, model.RankSize, startLevel, count, model.StartRank);
                return baseCost
                    .Multiply(sum * model.PassiveStart * model.ActiveFactor)
                    .RoundToTwoSigsEarly();
            }

            ResourceCostList total = new ResourceCostList();
            int endLevel = startLevel + count;
            int level = startLevel;

            while (level < endLevel)
            {
                int rank = structure.CalculateRanks(level);
                long rankEnd = ((long)rank + 1) * context.RankSize;
                int segmentEnd = (int)Math.Min(endLevel, Math.Min(rankEnd, int.MaxValue));
                if (segmentEnd <= level)
                {
                    segmentEnd = level + 1;
                }

                ValueModifier ratio = GetCostRatioAt(context, level);
                BigDouble ratioValue = ratio.Adjust(1);
                ValueModifier secondRatioModifier = context.Structure.costPerQuantity.GetModifier();
                BigDouble secondRatio = secondRatioModifier.Adjust(1);
                BigDouble passive = GetPassiveCostModAt(context, level);
                BigDouble active = context.ActivePercent;
                BigDouble secondStart = 100 / secondRatioModifier.MultiplyScalar(level).Adjust(1);
                BigDouble secondEnd = 100 / secondRatioModifier.MultiplyScalar(segmentEnd - 1).Adjust(1);

                ResourceCostList segment;
                if (passive <= secondEnd)
                {
                    BigDouble effective = secondRatio > 0 ? ratioValue / secondRatio : ratioValue;
                    segment = baseCost
                        .SetToLevelSum(ValueModifier.StackingRaw(effective), segmentEnd, level)
                        .Multiply(active);
                }
                else if (passive >= secondStart)
                {
                    segment = baseCost
                        .SetToLevelSum(ratio, segmentEnd, level)
                        .Multiply(passive * active / 100);
                }
                else
                {
                    BigDouble factor = GetCostFactorAt(
                        context, level, context.Structure.costPerQuantity.GetModifier(), passive);
                    segment = baseCost.SetToLevelSum(ratio, segmentEnd, level).Multiply(factor);
                }

                total = total.Add(segment);
                level = segmentEnd;
            }

            return total.RoundToTwoSigsEarly();
        }
    }

    [HarmonyPatch(typeof(StructureSO), nameof(StructureSO.Purchase), new[] { typeof(bool) })]
    internal static class StructureSO_Purchase
    {
        [HarmonyPrefix]
        private static bool Prefix(StructureSO __instance, bool forceOne)
        {
            long start = Stopwatch.GetTimestamp();
            int selection = MultiBuy_Helpers.Selection;
            if (__instance.queuedQuantity == 0)
            {
                __instance.currentBuildTime = __instance.ComputeBuildTime();
            }

            int startLevel = __instance.quantity + __instance.queuedQuantity;
            int room = Math.Max(0, ActionManager.GetRemainingRoom());
            int count = 0;

            if (forceOne)
            {
                if (StructureSO_Helpers.GetBatchCost(__instance, startLevel, 1).HasEnough())
                {
                    count = 1;
                }
            }
            else if (room > 0)
            {
                ResourceCostList firstCost = StructureSO_Helpers.GetNextCostAt(__instance, startLevel);
                if (firstCost.costs.Count == 0 || firstCost.costs.All(cost => cost.GetValue() <= 0))
                {
                    count = MultiBuy_Helpers.Resolve(room);
                }
                else
                {
                    int searchCap = MultiBuy_Helpers.SearchCapForQueueRoom(room);
                    int maxAffordable = MultiBuy_Helpers.FindMaxAffordable(searchCap, amount =>
                        amount == 0 || StructureSO_Helpers.GetBatchCost(__instance, startLevel, amount).HasEnough());
                    count = MultiBuy_Helpers.Resolve(Math.Min(maxAffordable, room));
                }
            }

            if (count > 0)
            {
                StructureSO_Helpers.GetBatchCost(__instance, startLevel, count).PerformCost();
                __instance.QueueBuild(count);
                __instance.effectChannel.Update("purchase");
                if (__instance.queueTimeLeft <= 0)
                {
                    __instance.queueTimeLeft = __instance.GetActionTime();
                }
                if (count > 1)
                {
                    EventLogManager.CreateMousePopup(LocalizationManager.GetString("Structure", 4, count.ToString(), __instance.GetName()));
                    EventLogManager.CreateLog("Purchased x" + count, __instance)
                        .SetExtra("Lv " + (__instance.quantity - count) + " -> " + __instance.quantity);
                }
                else
                {
                    EventLogManager.CreateMousePopup(LocalizationManager.GetString("Structure", 5, __instance.GetName()));
                    EventLogManager.CreateLog("Purchased", __instance)
                        .SetExtra("Lv " + (__instance.quantity - count) + " -> " + __instance.quantity);
                }
                Player.CheckPassiveAbilities(ReactionTrigger.PurchaseStructure(__instance));
            }

            MultiBuy_Helpers.Record("Structure.Purchase", selection, count, start);
            return false;
        }
    }
}
