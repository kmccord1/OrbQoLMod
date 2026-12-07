using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Newtonsoft.Json.Linq;
using System.Diagnostics;
using System.Linq;
using HarmonyLib;
using Reaction;

using OrbQoLMod.Helpers;

namespace OrbQoLMod.Patches
{
    using BigDouble = BreakEternity.BigDouble;

    internal static class StructureSO_LevelHelpers
    {
        private sealed class Box
        {
            public BigDouble Quantity;
            public BigDouble QueuedQuantity;
            public BigDouble SelfBonusLevels;
            public BigDouble AppliedRanks;
            public bool HasAppliedRanks;
            public int MirrorQuantity;
            public int MirrorQueued;
            public int MirrorSelfBonus;
        }

        private static readonly ConditionalWeakTable<StructureSO, Box> Levels = new();

        private static Box GetBox(StructureSO structure)
        {
            Box box = Levels.GetValue(structure, static s => new Box
            {
                Quantity = s.quantity,
                QueuedQuantity = s.queuedQuantity,
                SelfBonusLevels = s.selfBonusLevels,
                MirrorQuantity = s.quantity,
                MirrorQueued = s.queuedQuantity,
                MirrorSelfBonus = s.selfBonusLevels
            });

            if (structure.quantity != box.MirrorQuantity)
            {
                box.Quantity = structure.quantity;
                box.MirrorQuantity = structure.quantity;
            }
            if (structure.queuedQuantity != box.MirrorQueued)
            {
                box.QueuedQuantity = structure.queuedQuantity;
                box.MirrorQueued = structure.queuedQuantity;
            }
            if (structure.selfBonusLevels != box.MirrorSelfBonus)
            {
                box.SelfBonusLevels = structure.selfBonusLevels;
                box.MirrorSelfBonus = structure.selfBonusLevels;
            }
            return box;
        }

        public static BigDouble GetQuantity(StructureSO structure)
        {
            return structure == null ? BigDouble.Zero : GetBox(structure).Quantity;
        }

        public static BigDouble GetQueuedQuantity(StructureSO structure)
        {
            return structure == null ? BigDouble.Zero : GetBox(structure).QueuedQuantity;
        }

        public static BigDouble GetSelfBonusLevels(StructureSO structure)
        {
            return structure == null ? BigDouble.Zero : GetBox(structure).SelfBonusLevels;
        }

        public static void SetQuantity(StructureSO structure, BigDouble value)
        {
            if (structure == null)
            {
                return;
            }

            value = Sanitize(value);
            Box box = GetBox(structure);
            box.Quantity = value;
            structure.quantity = value.ToInt();
            box.MirrorQuantity = structure.quantity;
            EnsureRankCostMods(structure);
        }

        public static void SetQueuedQuantity(StructureSO structure, BigDouble value)
        {
            if (structure == null)
            {
                return;
            }

            value = Sanitize(value);
            Box box = GetBox(structure);
            box.QueuedQuantity = value;
            structure.queuedQuantity = value.ToInt();
            box.MirrorQueued = structure.queuedQuantity;
            EnsureRankCostMods(structure);
        }

        public static void SetSelfBonusLevels(StructureSO structure, BigDouble value)
        {
            if (structure == null)
            {
                return;
            }

            value = Sanitize(value);
            Box box = GetBox(structure);
            box.SelfBonusLevels = value;
            structure.selfBonusLevels = value.ToInt();
            box.MirrorSelfBonus = structure.selfBonusLevels;
        }

        public static void AddQuantity(StructureSO structure, BigDouble amount)
        {
            SetQuantity(structure, GetQuantity(structure) + amount);
        }

        public static void AddQueuedQuantity(StructureSO structure, BigDouble amount)
        {
            SetQueuedQuantity(structure, GetQueuedQuantity(structure) + amount);
        }

        public static void AddSelfBonusLevels(StructureSO structure, BigDouble amount)
        {
            SetSelfBonusLevels(structure, GetSelfBonusLevels(structure) + amount);
        }

        public static BigDouble GetRanks(StructureSO structure, BigDouble level)
        {
            int rankSize = structure.structureType.overrideRankDefault
                ? structure.structureType.overrideRank
                : GlobalValues.instance.structureLevelsPerRank;
            return (level / Math.Max(1, rankSize)).floor();
        }

        public static ValueModifier CalculateEffectLevelsRank(StructureSO structure, BigDouble ranks)
        {
            return GlobalValues.instance.structureEffectLevelsPerRank
                .MultiplyScalar(BigDoubleBridge.ToOld(
                    BigDoubleBridge.ToNew(structure.attributeRankEffectMod.AsPercent()) * ranks));
        }

        public static ValueModifier CalculateCostModRank(StructureSO structure, BigDouble ranks)
        {
            return GlobalValues.instance.structureCostModPerRank
                .MultiplyScalar(BigDoubleBridge.ToOld(
                    BigDoubleBridge.ToNew(structure.attributeRankEffectMod.AsPercent()) * ranks));
        }

        public static ValueModifierList CalculateCostScalingModRank(StructureSO structure, BigDouble ranks)
        {
            return GlobalValues.instance.structureCostScalingPerRank
                .MultiplyScalar(BigDoubleBridge.ToOld(
                    BigDoubleBridge.ToNew(structure.attributeRankEffectMod.AsPercent()) * ranks));
        }

        private sealed class RankModEntry
        {
            public BigDouble Ranks;
            public ValueModifier Cost;
            public ValueModifierList Scaling;
        }

        private sealed class RankModCache
        {
            public BigDouble AsPercent;
            public readonly List<RankModEntry> Entries = new List<RankModEntry>();
        }

        private static readonly ConditionalWeakTable<StructureSO, RankModCache> RankModCaches = new();

        private static RankModEntry GetRankModEntry(StructureSO structure, BigDouble ranks)
        {
            RankModCache cache = RankModCaches.GetValue(
                structure, static _ => new RankModCache());
            BigDouble asPercent = BigDoubleBridge.ToNew(
                structure.attributeRankEffectMod.AsPercent());
            if (cache.AsPercent != asPercent)
            {
                cache.AsPercent = asPercent;
                cache.Entries.Clear();
            }

            for (int i = 0; i < cache.Entries.Count; i++)
            {
                if (cache.Entries[i].Ranks == ranks)
                {
                    return cache.Entries[i];
                }
            }

            RankModEntry entry = new RankModEntry
            {
                Ranks = ranks,
                Cost = CalculateCostModRank(structure, ranks),
                Scaling = CalculateCostScalingModRank(structure, ranks)
            };
            if (cache.Entries.Count >= 4)
            {
                cache.Entries.RemoveAt(0);
            }
            cache.Entries.Add(entry);
            return entry;
        }

        public static ValueModifier GetCostModRankCached(StructureSO structure, BigDouble ranks)
        {
            return GetRankModEntry(structure, ranks).Cost;
        }

        public static ValueModifierList GetCostScalingModRankCached(
            StructureSO structure, BigDouble ranks)
        {
            return GetRankModEntry(structure, ranks).Scaling;
        }

        public static void ApplyRankEffectsBig(StructureSO structure)
        {
            if (structure == null)
            {
                return;
            }

            BigDouble ranks = GetRanks(structure, GetQuantity(structure));
            if (ranks < 0)
            {
                structure.effectLevels.Remove(GlobalValues.instance.structureEffectLevelsPerRank);
            }
            else
            {
                structure.effectLevels.Add(
                    CalculateEffectLevelsRank(structure, ranks)
                        .SetReference(GlobalVariables.GetStructureRankAttr()));
            }
        }

        public static void ApplyRankCostModsBig(StructureSO structure)
        {
            if (structure == null)
            {
                return;
            }

            BigDouble totalLevel = GetQuantity(structure) + GetQueuedQuantity(structure);
            BigDouble ranks = GetRanks(structure, totalLevel);
            Box box = GetBox(structure);
            box.AppliedRanks = ranks;
            box.HasAppliedRanks = true;
            if (ranks < 0)
            {
                structure.passiveCostMod.Remove(GlobalValues.instance.structureCostModPerRank);
                structure.costScalingMod.Remove(GlobalValues.instance.structureCostScalingPerRank);
            }
            else
            {
                AttributeSO rankAttr = GlobalVariables.GetStructureRankAttr();
                structure.passiveCostMod.Remove(GlobalValues.instance.structureCostModPerRank);
                structure.costScalingMod.Remove(GlobalValues.instance.structureCostScalingPerRank);
                structure.passiveCostMod.Add(
                    GetCostModRankCached(structure, ranks)
                        .SetReference(rankAttr));
                structure.costScalingMod.Add(
                    GetCostScalingModRankCached(structure, ranks)
                        .SetReference(rankAttr));
            }
        }

        public static void EnsureRankCostMods(StructureSO structure)
        {
            if (structure == null)
            {
                return;
            }

            Box box = GetBox(structure);
            BigDouble ranks = GetRanks(
                structure, GetQuantity(structure) + GetQueuedQuantity(structure));
            if (!box.HasAppliedRanks || box.AppliedRanks != ranks)
            {
                ApplyRankCostModsBig(structure);
                return;
            }

            if (ranks >= 0 && !HasRankCostMods(structure, ranks))
            {
                ApplyRankCostModsBig(structure);
            }
        }

        private static bool HasRankCostMods(StructureSO structure, BigDouble ranks)
        {
            AttributeSO rankAttr = GlobalVariables.GetStructureRankAttr();
            ValueModifier expectedCost = GetCostModRankCached(structure, ranks);
            if (!expectedCost.IsEmpty())
            {
                bool found = false;
                foreach (ValueModifier modifier in structure.passiveCostMod.GetAllModifiers())
                {
                    if ((object)modifier.GetReference() == rankAttr)
                    {
                        found = true;
                        break;
                    }
                }
                if (!found)
                {
                    return false;
                }
            }

            int expectedScaling = 0;
            foreach (ValueModifier modifier in GetCostScalingModRankCached(structure, ranks).ComputeModifiers())
            {
                if (!modifier.IsEmpty())
                {
                    expectedScaling++;
                }
            }
            if (expectedScaling == 0)
            {
                return true;
            }
            int foundScaling = 0;
            foreach (ValueModifier modifier in structure.costScalingMod.GetAllModifiers())
            {
                if ((object)modifier.GetReference() == rankAttr)
                {
                    foundScaling++;
                }
            }
            return foundScaling >= expectedScaling;
        }
        public static void ReadMirrors(StructureSO structure)
        {
            if (structure == null)
            {
                return;
            }

            Box box = GetBox(structure);
            box.Quantity = structure.quantity;
            box.QueuedQuantity = structure.queuedQuantity;
            box.SelfBonusLevels = structure.selfBonusLevels;
            box.MirrorQuantity = structure.quantity;
            box.MirrorQueued = structure.queuedQuantity;
            box.MirrorSelfBonus = structure.selfBonusLevels;
        }

        public static void SyncMirrors(StructureSO structure)
        {
            if (structure == null)
            {
                return;
            }

            Box box = GetBox(structure);
            structure.quantity = box.Quantity.ToInt();
            structure.queuedQuantity = box.QueuedQuantity.ToInt();
            structure.selfBonusLevels = box.SelfBonusLevels.ToInt();
            box.MirrorQuantity = structure.quantity;
            box.MirrorQueued = structure.queuedQuantity;
            box.MirrorSelfBonus = structure.selfBonusLevels;
        }

        private static BigDouble Sanitize(BigDouble value)
        {
            if (BigDouble.IsNaN(value))
            {
                return BigDouble.Zero;
            }
            return BigDouble.IsInfinity(value) ? (value > 0 ? BigDouble.MaxValue : BigDouble.MinValue) : value;
        }
    }

    internal static class StructureSO_Helpers
    {
        private sealed class BufferBox
        {
            public BigDouble Value;
            public int Mirror;
        }

        private static readonly ConditionalWeakTable<StructureSO, BufferBox> Buffers = new();

        private static BufferBox GetBufferBox(StructureSO structure)
        {
            BufferBox box = Buffers.GetValue(structure, static s => new BufferBox
            {
                Value = s.bufferDevelopedQuantity,
                Mirror = s.bufferDevelopedQuantity
            });
            if (structure.bufferDevelopedQuantity != box.Mirror)
            {
                box.Value = structure.bufferDevelopedQuantity;
                box.Mirror = structure.bufferDevelopedQuantity;
            }
            return box;
        }

        public static BigDouble GetBuffer(StructureSO structure)
        {
            return structure == null ? BigDouble.Zero : GetBufferBox(structure).Value;
        }

        public static void SetBuffer(StructureSO structure, BigDouble value)
        {
            if (structure == null)
            {
                return;
            }
            value = BigDouble.Max(value, BigDouble.Zero);
            BufferBox box = GetBufferBox(structure);
            box.Value = value;
            structure.bufferDevelopedQuantity = value.ToInt();
            box.Mirror = structure.bufferDevelopedQuantity;
        }

        public static void AddBuffer(StructureSO structure, BigDouble amount)
        {
            if (structure == null || amount <= 0)
            {
                return;
            }
            SetBuffer(structure, GetBuffer(structure) + amount);
        }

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
            public BigDouble CurrentLevel;
            public int RankSize;
            public BigDouble ActivePercent;
            public ResourceCostList BaseCost;
            public ValueModifier QuantityModifier;
            public BigDouble QuantityAdjust;
            public bool HasScalingPerRank;
            public bool SupportsScalarFactor;
            public BigDouble MaxBaseToResource;
            public Dictionary<BigDouble, BigDouble> PassiveByRank = new Dictionary<BigDouble, BigDouble>();
            public Dictionary<BigDouble, BigDouble> ScalingByRank = new Dictionary<BigDouble, BigDouble>();
        }

        private static RankContext CreateRankContext(StructureSO structure)
        {
            StructureSO_LevelHelpers.EnsureRankCostMods(structure);
            ValueModifier quantityModifier = structure.costPerQuantity.GetModifier();
            ValueModifierList scalingPerRank = GlobalValues.instance.structureCostScalingPerRank;
            ResourceCostList baseCost = structure.baseCost.AdjustAsAttribute();
            return new RankContext
            {
                Structure = structure,
                CurrentLevel = StructureSO_LevelHelpers.GetQuantity(structure)
                    + StructureSO_LevelHelpers.GetQueuedQuantity(structure),
                RankSize = GetRankSize(structure),
                ActivePercent = structure.GetActiveCostMod().AsPercent(),
                BaseCost = baseCost,
                QuantityModifier = quantityModifier,
                QuantityAdjust = BigDoubleBridge.ToNew(quantityModifier.adjustReal),
                SupportsScalarFactor = quantityModifier.type
                    == ValueModifier.ValueModifierType.MultiStacking,
                MaxBaseToResource = GetMaxBaseToResource(baseCost),
                HasScalingPerRank = scalingPerRank != null
                    && scalingPerRank.ComputeModifiers()
                        .Any(modifier => !modifier.IsEmpty())
            };
        }

        private static BigDouble GetMaxBaseToResource(ResourceCostList baseCost)
        {
            BigDouble max = BigDouble.Zero;
            bool hasCost = false;
            foreach (ResourceTuple tuple in baseCost.costs)
            {
                if (tuple.resource == null)
                {
                    continue;
                }
                BigDouble baseValue = BigDoubleBridge.ToNew(tuple.GetValue());
                if (baseValue <= 0)
                {
                    continue;
                }
                BigDouble quantity = BigDoubleBridge.ToNew(tuple.resource.quantity);
                if (!(quantity > 0))
                {
                    return BigDouble.PositiveInfinity;
                }
                BigDouble ratio = baseValue / quantity;
                max = hasCost ? BigDouble.Max(max, ratio) : ratio;
                hasCost = true;
            }
            return hasCost ? max : BigDouble.Zero;
        }

        private static BigDouble GetPassiveCostModAt(RankContext context, BigDouble level)
        {
            BigDouble currentRanks = StructureSO_LevelHelpers.GetRanks(
                context.Structure, context.CurrentLevel);
            BigDouble targetRanks = StructureSO_LevelHelpers.GetRanks(context.Structure, level);
            if (currentRanks == targetRanks && targetRanks >= 0)
            {
                return context.Structure.passiveCostMod.GetValue();
            }
            if (context.PassiveByRank.TryGetValue(targetRanks, out BigDouble cached))
            {
                return cached;
            }

            ValueModifierRecord copy = new ValueModifierRecord(context.Structure.passiveCostMod.baseValue);
            copy.Add(context.Structure.passiveCostMod);
            copy.Remove(GlobalValues.instance.structureCostModPerRank);
            if (targetRanks >= 0)
            {
                copy.Add(StructureSO_LevelHelpers.GetCostModRankCached(
                    context.Structure, targetRanks));
            }
            BigDouble value = copy.GetValue();
            context.PassiveByRank[targetRanks] = value;
            return value;
        }

        private static BigDouble GetCostScalingAt(RankContext context, BigDouble level)
        {
            if (!context.HasScalingPerRank)
            {
                return context.Structure.costScalingMod.GetValue();
            }

            BigDouble currentRanks = StructureSO_LevelHelpers.GetRanks(
                context.Structure, context.CurrentLevel);
            BigDouble targetRanks = StructureSO_LevelHelpers.GetRanks(context.Structure, level);
            if (currentRanks == targetRanks && targetRanks >= 0)
            {
                return context.Structure.costScalingMod.GetValue();
            }
            if (context.ScalingByRank.TryGetValue(targetRanks, out BigDouble cached))
            {
                return cached;
            }

            ValueModifierRecord copy = new ValueModifierRecord(context.Structure.costScalingMod.baseValue);
            copy.Add(context.Structure.costScalingMod);
            copy.Remove(GlobalValues.instance.structureCostScalingPerRank);
            if (targetRanks >= 0)
            {
                copy.Add(StructureSO_LevelHelpers.GetCostScalingModRankCached(
                    context.Structure, targetRanks));
            }
            BigDouble value = copy.GetValue();
            context.ScalingByRank[targetRanks] = value;
            return value;
        }

        public static ResourceCostList GetNextCostAt(StructureSO structure, BigDouble level)
        {
            RankContext context = CreateRankContext(structure);
            return GetNextCostAt(context, level);
        }

        private static ResourceCostList MultiplyCost(ResourceCostList cost, BigDouble factor)
        {
            ResourceCostList result = new ResourceCostList();
            if (cost?.costs == null)
            {
                return result;
            }
            foreach (ResourceTuple tuple in cost.costs)
            {
                BigDouble value = BigDoubleBridge.ToNew(tuple.GetValue()) * factor;
                result.costs.Add(new ResourceTuple(tuple.resource, BigDoubleBridge.ToOld(value)));
            }
            return result;
        }

        private static ResourceCostList AddCosts(ResourceCostList left, ResourceCostList right)
        {
            Dictionary<ResourceSO, BigDouble> values = new Dictionary<ResourceSO, BigDouble>();
            foreach (ResourceCostList cost in new[] { left, right })
            {
                if (cost?.costs == null)
                {
                    continue;
                }
                foreach (ResourceTuple tuple in cost.costs)
                {
                    if (tuple.resource == null)
                    {
                        continue;
                    }
                    BigDouble value = BigDoubleBridge.ToNew(tuple.GetValue());
                    values[tuple.resource] = values.TryGetValue(tuple.resource, out BigDouble current)
                        ? current + value
                        : value;
                }
            }

            ResourceCostList result = new ResourceCostList();
            foreach (KeyValuePair<ResourceSO, BigDouble> pair in values)
            {
                result.costs.Add(new ResourceTuple(pair.Key, BigDoubleBridge.ToOld(pair.Value)));
            }
            return result;
        }

        private static ResourceCostList GetNextCostAt(RankContext context, BigDouble level)
        {
            return GetNextCostAtCore(context, level, round: true);
        }

        private static ResourceCostList GetNextCostAtCore(RankContext context, BigDouble level, bool round)
        {
            ValueModifier quantityModifier = context.QuantityModifier;
            BigDouble quantityAdjust = context.QuantityAdjust;
            BigDouble scalingPercent = GetCostScalingAt(context, level).AsPercent();
            BigDouble ratioAdjust = quantityModifier.type == ValueModifier.ValueModifierType.MultiStacking
                || quantityModifier.type == ValueModifier.ValueModifierType.Exponent
                ? BigDouble.Pow(quantityAdjust, scalingPercent)
                : quantityAdjust * scalingPercent;
            BigDouble levelAdjust = quantityModifier.type == ValueModifier.ValueModifierType.MultiStacking
                || quantityModifier.type == ValueModifier.ValueModifierType.Exponent
                ? BigDouble.Pow(ratioAdjust, level)
                : ratioAdjust * level;
            BigDouble second = quantityModifier.type switch
            {
                ValueModifier.ValueModifierType.Raw =>
                    BigDouble.One + quantityAdjust * level,
                ValueModifier.ValueModifierType.MultiDiminishing =>
                    BigDouble.One + quantityAdjust * level,
                ValueModifier.ValueModifierType.MultiStacking =>
                    BigDouble.Pow(quantityAdjust, level),
                ValueModifier.ValueModifierType.Reduction =>
                    BigDouble.One / (BigDouble.One + quantityAdjust * level),
                _ => BigDouble.One
            };
            BigDouble passive = GetPassiveCostModAt(context, level);
            BigDouble factor = BigDouble.Max(passive, 100 / second)
                * context.ActivePercent / 100;

            ResourceCostList result = new ResourceCostList();
            foreach (ResourceTuple tuple in context.BaseCost.costs)
            {
                BigDouble baseValue = BigDoubleBridge.ToNew(tuple.GetValue());
                BigDouble value = quantityModifier.type switch
                {
                    ValueModifier.ValueModifierType.Raw => baseValue + levelAdjust,
                    ValueModifier.ValueModifierType.MultiDiminishing =>
                        baseValue * (BigDouble.One + levelAdjust),
                    ValueModifier.ValueModifierType.MultiStacking => baseValue * levelAdjust,
                    ValueModifier.ValueModifierType.Reduction =>
                        baseValue / (BigDouble.One + levelAdjust),
                    ValueModifier.ValueModifierType.Exponent => BigDouble.Pow(baseValue, levelAdjust),
                    _ => baseValue
                };
                result.costs.Add(new ResourceTuple(
                    tuple.resource, BigDoubleBridge.ToOld(value * factor)));
            }
            return round ? result.RoundToTwoSigsEarly() : result;
        }

        private static BigDouble GetCostFactorAt(RankContext context, BigDouble level)
        {
            if (!context.SupportsScalarFactor)
            {
                return BigDouble.NaN;
            }

            BigDouble scalingPercent = GetCostScalingAt(context, level).AsPercent();
            BigDouble ratioAdjust = BigDouble.Pow(context.QuantityAdjust, scalingPercent);
            BigDouble levelAdjust = BigDouble.Pow(ratioAdjust, level);
            BigDouble second = BigDouble.Pow(context.QuantityAdjust, level);
            BigDouble passive = GetPassiveCostModAt(context, level);
            BigDouble factor = BigDouble.Max(passive, 100 / second)
                * context.ActivePercent / 100;
            return levelAdjust * factor;
        }

        private static BigDouble GetBatchCostFactorSegments(
            RankContext context, BigDouble startLevel, int count)
        {
            if (count <= 0)
            {
                return BigDouble.Zero;
            }
            if (count == 1)
            {
                return GetCostFactorAt(context, startLevel);
            }
            if (!context.SupportsScalarFactor)
            {
                return BigDouble.NaN;
            }

            BigDouble total = BigDouble.Zero;
            int segments = Math.Min(FastCostSegments, count);
            for (int i = 0; i < segments; i++)
            {
                int segmentStart = (int)((long)count * i / segments);
                int segmentEnd = (int)((long)count * (i + 1) / segments);
                int segmentCount = segmentEnd - segmentStart;
                if (segmentCount <= 0)
                {
                    continue;
                }

                BigDouble segmentStartLevel = startLevel + segmentStart;
                BigDouble startFactor = GetCostFactorAt(context, segmentStartLevel);
                BigDouble endFactor = segmentCount == 1
                    ? startFactor
                    : GetCostFactorAt(context, segmentStartLevel + segmentCount - 1);
                if (!(startFactor > 0) || !(endFactor > 0)
                    || BigDouble.IsInfinity(startFactor)
                    || BigDouble.IsInfinity(endFactor)
                    || BigDouble.IsNaN(startFactor)
                    || BigDouble.IsNaN(endFactor))
                {
                    return BigDouble.NaN;
                }

                BigDouble ratio = segmentCount == 1
                    ? BigDouble.One
                    : BigDouble.Pow(
                        endFactor / startFactor,
                        BigDouble.One / (segmentCount - 1));
                if (!(ratio > 0)
                    || BigDouble.IsInfinity(ratio)
                    || BigDouble.IsNaN(ratio))
                {
                    return BigDouble.NaN;
                }
                total += ratio == BigDouble.One
                    ? startFactor * segmentCount
                    : startFactor
                        * (BigDouble.Pow(ratio, segmentCount) - BigDouble.One)
                        / (ratio - BigDouble.One);
            }
            return total;
        }

        private static BigDouble GetBatchLogCostRatio(
            StructureSO structure,
            RankContext context,
            BigDouble startLevel,
            int count)
        {
            if (context.SupportsScalarFactor
                && context.MaxBaseToResource > 0
                && !BigDouble.IsInfinity(context.MaxBaseToResource)
                && !BigDouble.IsNaN(context.MaxBaseToResource))
            {
                BigDouble factor = GetBatchCostFactorSegments(
                    context, startLevel, count);
                if (factor >= 0
                    && !BigDouble.IsInfinity(factor)
                    && !BigDouble.IsNaN(factor))
                {
                    return (context.MaxBaseToResource * factor).log10();
                }
            }
            return GetLogCostRatio(GetBatchCost(
                structure, context, startLevel, count, allowFastModel: true));
        }

        private static ResourceCostList SumLevelsBig(
            ResourceCostList source, BigDouble ratio, BigDouble start, BigDouble endExclusive)
        {
            ResourceCostList result = new ResourceCostList();
            if (!(endExclusive > start))
            {
                return result;
            }

            BigDouble count = endExclusive - start;
            BigDouble sum = ratio == 1
                ? count
                : BigDouble.Pow(ratio, start)
                    * (BigDouble.Pow(ratio, count) - BigDouble.One)
                    / (ratio - BigDouble.One);
            foreach (ResourceTuple cost in source.costs)
            {
                BigDouble value = BigDoubleBridge.ToNew(cost.GetValue()) * sum;
                result.costs.Add(new ResourceTuple(cost.resource, BigDoubleBridge.ToOld(value)));
            }
            return result;
        }


        private const int FastCostSegments = 8;

        private static ResourceCostList GetBatchCostSegments(
            StructureSO structure,
            RankContext context,
            ResourceCostList baseCost,
            BigDouble startLevel,
            int count)
        {
            if (count <= 0)
            {
                return new ResourceCostList();
            }
            if (count <= 128)
            {
                ResourceCostList exact = new ResourceCostList();
                for (int i = 0; i < count; i++)
                {
                    exact = AddCosts(exact, GetNextCostAtCore(
                        context, startLevel + i, round: false));
                }
                return exact;
            }

            if (context.SupportsScalarFactor)
            {
                BigDouble factor = GetBatchCostFactorSegments(
                    context, startLevel, count);
                if (factor >= 0
                    && !BigDouble.IsInfinity(factor)
                    && !BigDouble.IsNaN(factor))
                {
                    return MultiplyCost(baseCost, factor);
                }
            }

            ResourceCostList total = new ResourceCostList();
            int segments = Math.Min(FastCostSegments, count);
            for (int i = 0; i < segments; i++)
            {
                int segmentStart = (int)((long)count * i / segments);
                int segmentEnd = (int)((long)count * (i + 1) / segments);
                int segmentCount = segmentEnd - segmentStart;
                if (segmentCount <= 0)
                {
                    continue;
                }

                BigDouble segmentStartLevel = startLevel + segmentStart;
                ResourceCostList exactStart = GetNextCostAtCore(
                    context, segmentStartLevel, round: false);
                ResourceCostList exactEnd = segmentCount == 1
                    ? exactStart
                    : GetNextCostAtCore(
                        context,
                        segmentStartLevel + segmentCount - 1,
                        round: false);
                if (!TryGetCostFactors(
                        baseCost,
                        exactStart,
                        exactEnd,
                        out BigDouble startFactor,
                        out BigDouble endFactor))
                {
                    return GetUpperBoundCost(
                        context, startLevel, startLevel + count, count);
                }

                BigDouble ratio = segmentCount == 1
                    ? BigDouble.One
                    : BigDouble.Pow(
                        endFactor / startFactor,
                        BigDouble.One / (segmentCount - 1));
                if (!(ratio > 0)
                    || BigDouble.IsInfinity(ratio)
                    || BigDouble.IsNaN(ratio))
                {
                    return GetUpperBoundCost(
                        context, startLevel, startLevel + count, count);
                }
                BigDouble sum = ratio == BigDouble.One
                    ? startFactor * segmentCount
                    : startFactor
                        * (BigDouble.Pow(ratio, segmentCount) - BigDouble.One)
                        / (ratio - BigDouble.One);
                total = AddCosts(total, MultiplyCost(baseCost, sum));
            }
            return total;
        }

        private static bool TryGetCostFactors(
            ResourceCostList baseCost,
            ResourceCostList exactStart,
            ResourceCostList exactEnd,
            out BigDouble startFactor,
            out BigDouble endFactor)
        {
            startFactor = BigDouble.Zero;
            endFactor = BigDouble.Zero;
            if (baseCost?.costs == null
                || exactStart?.costs == null
                || exactEnd?.costs == null)
            {
                return false;
            }
            foreach (ResourceTuple tuple in baseCost.costs)
            {
                if (tuple.resource == null)
                {
                    continue;
                }
                BigDouble baseValue = BigDoubleBridge.ToNew(tuple.GetValue());
                if (!(baseValue > 0))
                {
                    continue;
                }
                BigDouble startValue = BigDouble.Zero;
                BigDouble endValue = BigDouble.Zero;
                foreach (ResourceTuple exactTuple in exactStart.costs)
                {
                    if (exactTuple.resource == tuple.resource)
                    {
                        startValue = BigDoubleBridge.ToNew(exactTuple.GetValue());
                        break;
                    }
                }
                foreach (ResourceTuple exactTuple in exactEnd.costs)
                {
                    if (exactTuple.resource == tuple.resource)
                    {
                        endValue = BigDoubleBridge.ToNew(exactTuple.GetValue());
                        break;
                    }
                }
                if (!(startValue > 0) || !(endValue > 0)
                    || BigDouble.IsInfinity(startValue)
                    || BigDouble.IsInfinity(endValue)
                    || BigDouble.IsNaN(startValue)
                    || BigDouble.IsNaN(endValue))
                {
                    continue;
                }

                startFactor = startValue / baseValue;
                endFactor = endValue / baseValue;
                return startFactor > 0 && endFactor > 0
                    && !BigDouble.IsInfinity(startFactor)
                    && !BigDouble.IsInfinity(endFactor)
                    && !BigDouble.IsNaN(startFactor)
                    && !BigDouble.IsNaN(endFactor);
            }
            return false;
        }

        private const int EchoPowerSamples = 8;

        private static int EstimateEchoBuilds(RatingReport report, int items)
        {
            double expected = 0.0;
            for (int i = 0; i < EchoPowerSamples; i++)
            {
                float percent = (i + 0.5f) * 100f / EchoPowerSamples;
                int fires = RatingReport_Helpers.CalculateNumberOfFires(report, percent);
                if (fires > 0)
                {
                    expected += fires / (fires + 1.0);
                }
            }

            expected *= items / (double)EchoPowerSamples;
            return expected <= 0.0 ? 0 : (int)Math.Min(expected, int.MaxValue);
        }

        private static int EstimatePowerBuilds(RatingReport report, int items)
        {
            double expected = 0.0;
            for (int i = 0; i < EchoPowerSamples; i++)
            {
                float percent = (i + 0.5f) * 100f / EchoPowerSamples;
                expected += RatingReport_Helpers.CalculateNumberOfFires(report, percent);
            }

            expected *= items / (double)EchoPowerSamples;
            return expected <= 0.0 ? 0 : (int)Math.Min(expected, int.MaxValue);
        }
        private sealed class ProcChanceCache
        {
            public global::BigDouble EchoRating;
            public global::BigDouble EchoMax;
            public global::BigDouble EchoPenalty;
            public System.Collections.Generic.List<global::BigDouble> EchoChances;
            public global::BigDouble PowerRating;
            public global::BigDouble PowerMax;
            public global::BigDouble PowerPenalty;
            public System.Collections.Generic.List<global::BigDouble> PowerChances;
        }

        private static readonly ConditionalWeakTable<StructureSO, ProcChanceCache> ProcCaches = new();

        private static System.Collections.Generic.List<global::BigDouble> GetChances(
            StructureSO structure, RatingReport report, bool echo)
        {
            ProcChanceCache cache = ProcCaches.GetValue(structure, static _ => new ProcChanceCache());
            if (echo)
            {
                if (cache.EchoChances == null
                    || cache.EchoRating != report.rating
                    || cache.EchoMax != report.maxValue
                    || cache.EchoPenalty != report.penalty)
                {
                    cache.EchoRating = report.rating;
                    cache.EchoMax = report.maxValue;
                    cache.EchoPenalty = report.penalty;
                    cache.EchoChances = report.CalcTriggerChances();
                }
                return cache.EchoChances;
            }

            if (cache.PowerChances == null
                || cache.PowerRating != report.rating
                || cache.PowerMax != report.maxValue
                || cache.PowerPenalty != report.penalty)
            {
                cache.PowerRating = report.rating;
                cache.PowerMax = report.maxValue;
                cache.PowerPenalty = report.penalty;
                cache.PowerChances = report.CalcTriggerChances();
            }
            return cache.PowerChances;
        }

        private static int SampleFires(System.Collections.Generic.List<global::BigDouble> chances, float randomPercent)
        {
            for (int i = chances.Count - 1; i >= 0; i--)
            {
                if (randomPercent <= chances[i].ToDouble())
                {
                    return i + 1;
                }
            }
            return 0;
        }
        private static void GenerateEchoPower(
            StructureSO structure, int items, bool exact, out BigDouble echoBuilds, out BigDouble powerBuilds)
        {
            GenerateEchoPower(structure, BigDoubleBridge.ToNew(items), exact,
                out echoBuilds, out powerBuilds);
        }

        private static void GenerateEchoPower(
            StructureSO structure, BigDouble items, bool exact, out BigDouble echoBuilds, out BigDouble powerBuilds)
        {
            echoBuilds = BigDouble.Zero;
            powerBuilds = BigDouble.Zero;
            RatingReport echoReport = structure.GetEchoRatingReport();
            RatingReport powerReport = structure.GetPowerBuildRatingReport();

            if (!exact)
            {
                int samples = Math.Min(items.ToInt(), 16);
                if (samples <= 0)
                {
                    return;
                }

                BigDouble echoSum = BigDouble.Zero;
                BigDouble powerSum = BigDouble.Zero;
                for (int i = 0; i < samples; i++)
                {
                    echoSum += RatingReport_Helpers.CalculateNumberOfFiresBig(
                        echoReport, UnityEngine.Random.Range(0f, 100f));
                    powerSum += RatingReport_Helpers.CalculateNumberOfFiresBig(
                        powerReport, UnityEngine.Random.Range(0f, 100f));
                }

                echoBuilds = (echoSum * items / samples).ceil();
                powerBuilds = (powerSum * items / samples).floor();
                structure.completedEchos = 0;
                structure.queuedEchos = 0;
                return;
            }

            BigDouble completed = structure.completedEchos;
            BigDouble queued = structure.queuedEchos;
            int exactItems = items.ToInt();
            for (int i = 0; i < exactItems; i++)
            {
                if (completed < queued)
                {
                    completed += BigDouble.One;
                }
                if (queued <= 0)
                {
                    queued = RatingReport_Helpers.CalculateNumberOfFiresBig(
                        echoReport, UnityEngine.Random.Range(0f, 100f));
                    completed = BigDouble.Zero;
                }
                bool echo = completed < queued;
                if (echo)
                {
                    echoBuilds += BigDouble.One;
                }
                else if (completed >= queued)
                {
                    queued = BigDouble.Zero;
                    completed = BigDouble.Zero;
                }
                powerBuilds += RatingReport_Helpers.CalculateNumberOfFiresBig(
                    powerReport, UnityEngine.Random.Range(0f, 100f));
            }
            structure.completedEchos = completed.ToInt();
            structure.queuedEchos = queued.ToInt();
        }

        public static void EstimateEchoPowerForTest(StructureSO structure, int items, out int echoBuilds, out int powerBuilds)
        {
            echoBuilds = EstimateEchoBuilds(structure.GetEchoRatingReport(), items);
            powerBuilds = EstimatePowerBuilds(structure.GetPowerBuildRatingReport(), items);
        }

        public static void SampleEchoPowerForTest(StructureSO structure, int items, out BigDouble echoBuilds, out BigDouble powerBuilds)
        {
            GenerateEchoPower(structure, items, items <= 16, out echoBuilds, out powerBuilds);
        }

        public static void SimulateEchoPowerForTest(StructureSO structure, int items, out BigDouble echoBuilds, out BigDouble powerBuilds)
        {
            echoBuilds = BigDouble.Zero;
            powerBuilds = BigDouble.Zero;
            RatingReport echoReport = structure.GetEchoRatingReport();
            RatingReport powerReport = structure.GetPowerBuildRatingReport();
            for (int i = 0; i < items; i++)
            {
                echoBuilds += RatingReport_Helpers.CalculateNumberOfFiresBig(
                    echoReport, UnityEngine.Random.Range(0f, 100f));
                powerBuilds += RatingReport_Helpers.CalculateNumberOfFiresBig(
                    powerReport, UnityEngine.Random.Range(0f, 100f));
            }
        }
        public static void QueueBuildBig(StructureSO structure, BigDouble times)
        {
            if (structure == null || times <= 0)
            {
                return;
            }
            StructureSO_LevelHelpers.AddQueuedQuantity(structure, times);
            structure.ApplyRankCostMods();
            ActionManager_Helpers.LoadActionBig(structure, times);
            structure.PerformStateUpdate();
        }

        public static string FormatBuildTime(BigDouble seconds)
        {
            if (!BigDouble.IsNaN(seconds) && seconds >= 0 && seconds < 0.1)
            {
                BigDouble perSecond = seconds > 0
                    ? BigDouble.One / seconds
                    : BigDouble.PositiveInfinity;
                return Utils.BeautifyNumber(BigDoubleBridge.ToOld(perSecond)) + "/s";
            }
            return Utils.BeautifyTimeAccurate(BigDoubleBridge.ToOld(seconds));
        }

        public static string GetBuildSpeedText(StructureSO structure)
        {
            BigDouble seconds = BigDoubleBridge.ToNew(structure.ComputeBaseBuildTime())
                / BigDoubleBridge.ToNew(structure.GetBuildSpeed().AsPercent());
            return FormatBuildTime(seconds);
        }

        public static void IncrementQuantityBig(StructureSO structure, BigDouble times)
        {            if (structure == null || times <= 0)
            {
                return;
            }

            StructureSO_LevelHelpers.AddQuantity(structure, times);
            NumberVariable_Helpers.AddBig(Player.GetAttributesDeveloped(), times);
            structure.effectChannel.Update("complete");
            structure.ApplyDrain();
            structure.ApplyRankEffects();
            AddBuffer(structure, times);
            if (StructureSO_LevelHelpers.GetQueuedQuantity(structure) == 0
                || BigDoubleBridge.ToNew(structure.currentBuildTime)
                    / BigDoubleBridge.ToNew(structure.GetBuildSpeed().AsPercent()) > 0.2)
            {
                structure.ClearBufferDevelopedQuantity();
            }
        }
        public static int CompleteBatch(StructureSO structure, int completions, bool manageQueue)
        {
            return CompleteBatchBig(structure, completions, manageQueue).ToInt();
        }

        public static BigDouble CompleteBatchBig(
            StructureSO structure, BigDouble completions, bool manageQueue)
        {
            if (structure == null || completions <= 0)
            {
                return BigDouble.Zero;
            }

            BigDouble queued = StructureSO_LevelHelpers.GetQueuedQuantity(structure);
            BigDouble bulk = Math.Max(1, Player.GetBulkDevelopment().AsInt());
            BigDouble levels = BigDouble.Min(completions * bulk, queued);
            if (levels <= 0)
            {
                return BigDouble.Zero;
            }

            GenerateEchoPower(structure, levels, false, out BigDouble echoBuilds, out BigDouble powerBuilds);
            StructureSO_LevelHelpers.SetQueuedQuantity(structure, queued - levels);
            if (powerBuilds > 0)
            {
                StructureSO_LevelHelpers.AddSelfBonusLevels(structure, powerBuilds);
                structure.ApplySelfBonusLevels();
            }

            IncrementQuantityBig(structure, levels + echoBuilds);
            if (StructureSO_LevelHelpers.GetQueuedQuantity(structure) > 0)
            {
                structure.currentBuildTime = structure.ComputeBuildTime();
                structure.queueTimeLeft = structure.currentBuildTime;
            }
            else
            {
                structure.queueTimeLeft = -1;
            }

            if (manageQueue && levels > 1)
            {
                ActionManager_Helpers.UnloadActionBig(structure, levels - 1);
            }

            if (!MultiBuyTestLog.Enabled)
            {
                (echoBuilds > 0 ? GlobalVariables.GetEchoBuildSfx() : structure.GetDevelopedSound()).Play();
                if (powerBuilds > 0)
                {
                    GlobalVariables.GetPowerBuildSfx().Play();
                }
            }

            List<TooltipNode> list = TooltipNode.List(TooltipNode.Suffix(
                structure.CreateTooltipNode(), LocalizationManager.GetString("Structure", 0, Utils.BeautifyNumber(StructureSO_LevelHelpers.GetQuantity(structure)))));
            if (echoBuilds > 0)
            {
                list.Add((LocalizationManager.GetString("Structure", 1) + $" (x{Utils.BeautifyNumber(echoBuilds + 1)})", Player.GetEchoBuildRating().GetColor()));
            }
            if (powerBuilds > 0)
            {
                list.Add((LocalizationManager.GetString("Structure", "PowerBuild") + $" (x{Utils.BeautifyNumber(powerBuilds)})", Player.GetPowerBuildRating().GetColor()));
            }
            UIPopupText.Create(list);

            return levels;
        }
        private const int MaxBatchSegments = 4096;

        public static int GetMaxAffordableCountOneShot(
            StructureSO structure, BigDouble startLevel, BigDouble cap)
        {
            if (structure == null || cap <= 0)
            {
                return 0;
            }

            int maxCap = cap.ToInt();
            if (maxCap <= 0)
            {
                return 0;
            }

            RankContext context = CreateRankContext(structure);
            ResourceCostList firstCost = GetNextCostAt(context, startLevel);
            if (firstCost.costs.Count == 0)
            {
                return maxCap;
            }
            if (!firstCost.HasEnough())
            {
                return 0;
            }

            bool hasPositiveCost = false;
            foreach (ResourceTuple tuple in firstCost.costs)
            {
                if (tuple.resource != null
                    && BigDoubleBridge.ToNew(tuple.GetValue()) > 0)
                {
                    hasPositiveCost = true;
                    break;
                }
            }
            if (!hasPositiveCost)
            {
                return maxCap;
            }

            BigDouble maxLog = GetBatchLogCostRatio(
                structure, context, startLevel, maxCap);
            if (maxLog <= 0)
            {
                return maxCap;
            }
            if (maxCap <= 1)
            {
                return 1;
            }

            BigDouble maxConstant = GetMaxConstant(firstCost);
            if (!(maxConstant > 0))
            {
                return 0;
            }

            int hi = Math.Min(
                maxCap,
                Math.Max(2, maxConstant.ToInt()));
            BigDouble hiLog = hi == maxCap
                ? maxLog
                : GetBatchLogCostRatio(structure, context, startLevel, hi);
            while (hiLog <= 0 && hi < maxCap)
            {
                hi = hi > int.MaxValue / 2
                    ? maxCap
                    : Math.Min(maxCap, hi * 2);
                hiLog = hi == maxCap
                    ? maxLog
                    : GetBatchLogCostRatio(structure, context, startLevel, hi);
            }
            if (hiLog <= 0)
            {
                return maxCap;
            }

            int lo = 1;
            BigDouble loLog = GetLogCostRatio(firstCost);
            while (hi > 1)
            {
                int next = hi / 2;
                if (next <= 0)
                {
                    break;
                }
                BigDouble nextLog = GetBatchLogCostRatio(
                    structure, context, startLevel, next);
                if (nextLog <= 0)
                {
                    lo = next;
                    loLog = nextLog;
                    break;
                }
                hi = next;
                hiLog = nextLog;
            }
            if (hi <= lo)
            {
                return Math.Max(lo, 1);
            }

            bool lastLo = false;
            bool lastHi = false;
            for (int iteration = 0; iteration < 12 && hi - lo > 1; iteration++)
            {
                int guess;
                BigDouble denominator = hiLog - loLog;
                if (!(denominator > 0)
                    || BigDouble.IsInfinity(denominator)
                    || BigDouble.IsNaN(denominator))
                {
                    guess = lo + (hi - lo) / 2;
                }
                else
                {
                    BigDouble fraction = hiLog / denominator;
                    if (!(fraction > 0))
                    {
                        fraction = BigDouble.Zero;
                    }
                    if (fraction > BigDouble.One)
                    {
                        fraction = BigDouble.One;
                    }
                    guess = (hi - fraction * (hi - lo)).floor().ToInt();
                    if (guess <= lo)
                    {
                        guess = lo + 1;
                    }
                    if (guess >= hi)
                    {
                        guess = hi - 1;
                    }
                }

                BigDouble logRatio = GetBatchLogCostRatio(
                    structure, context, startLevel, guess);
                if (logRatio <= 0)
                {
                    lo = guess;
                    loLog = logRatio;
                    if (lastHi)
                    {
                        hiLog *= 0.5;
                    }
                    lastLo = true;
                    lastHi = false;
                }
                else
                {
                    hi = guess;
                    hiLog = logRatio;
                    if (lastLo)
                    {
                        loLog *= 0.5;
                    }
                    lastLo = false;
                    lastHi = true;
                }
            }
            return Math.Max(lo, 1);
        }

        private static BigDouble GetMaxConstant(ResourceCostList cost)
        {
            BigDouble max = BigDouble.Zero;
            bool hasCost = false;
            foreach (ResourceTuple tuple in cost.costs)
            {
                if (tuple.resource == null)
                {
                    continue;
                }
                BigDouble value = BigDoubleBridge.ToNew(tuple.GetValue());
                if (value <= 0)
                {
                    continue;
                }
                BigDouble quantity = BigDoubleBridge.ToNew(tuple.resource.quantity);
                if (!(quantity > 0))
                {
                    return BigDouble.Zero;
                }
                BigDouble available = quantity / value;
                max = hasCost ? BigDouble.Min(max, available) : available;
                hasCost = true;
            }
            return hasCost ? max : BigDouble.MaxValue;
        }

        private static BigDouble GetLogCostRatio(ResourceCostList cost)
        {
            BigDouble max = BigDouble.Zero;
            bool hasCost = false;
            foreach (ResourceTuple tuple in cost.costs)
            {
                if (tuple.resource == null)
                {
                    continue;
                }
                BigDouble value = BigDoubleBridge.ToNew(tuple.GetValue());
                if (value <= 0)
                {
                    continue;
                }
                BigDouble quantity = BigDoubleBridge.ToNew(tuple.resource.quantity);
                if (!(quantity > 0))
                {
                    return BigDouble.PositiveInfinity;
                }
                BigDouble ratio = value / quantity;
                max = hasCost ? BigDouble.Max(max, ratio) : ratio;
                hasCost = true;
            }
            return hasCost ? max.log10() : BigDouble.NegativeInfinity;
        }

        private static BigDouble GetCostRatioValueAt(RankContext context, BigDouble level)
        {
            ValueModifier quantityModifier = context.QuantityModifier;
            BigDouble quantityAdjust = context.QuantityAdjust;
            BigDouble scalingPercent = GetCostScalingAt(context, level).AsPercent();
            return quantityModifier.type == ValueModifier.ValueModifierType.MultiStacking
                || quantityModifier.type == ValueModifier.ValueModifierType.Exponent
                ? BigDouble.Pow(quantityAdjust, scalingPercent)
                : quantityAdjust * scalingPercent;
        }

        private static ResourceCostList GetSegmentCost(
            RankContext context, ResourceCostList baseCost, BigDouble start, BigDouble end)
        {
            ValueModifier secondModifier = context.QuantityModifier;
            if (secondModifier.type != ValueModifier.ValueModifierType.MultiStacking)
            {
                ResourceCostList direct = new ResourceCostList();
                BigDouble level = start;
                while (level < end)
                {
                    direct = AddCosts(direct, GetNextCostAtCore(context, level, round: false));
                    level += BigDouble.One;
                }
                return direct;
            }

            BigDouble ratioValue = GetCostRatioValueAt(context, start);
            BigDouble secondRatio = context.QuantityAdjust;
            BigDouble passive = GetPassiveCostModAt(context, start);
            BigDouble active = context.ActivePercent;
            BigDouble secondStart = 100 / BigDouble.Pow(secondRatio, start);
            BigDouble secondEnd = 100 / BigDouble.Pow(secondRatio, end - BigDouble.One);

            if (passive <= secondEnd)
            {
                BigDouble effective = secondRatio > 0 ? ratioValue / secondRatio : ratioValue;
                ResourceCostList result = MultiplyCost(
                    SumLevelsBig(baseCost, effective, start, end),
                    active);
                return result;
            }

            if (passive >= secondStart)
            {
                ResourceCostList result = MultiplyCost(
                    SumLevelsBig(baseCost, ratioValue, start, end),
                    passive * active / 100);
                return result;
            }

            BigDouble crossover = (100 / passive).log(secondRatio).floor() + BigDouble.One;
            BigDouble secondBranchEnd = BigDouble.Min(end, BigDouble.Max(start, crossover));
            BigDouble passiveBranchStart = BigDouble.Max(start, BigDouble.Min(end, crossover));
            ResourceCostList total = new ResourceCostList();
            if (secondBranchEnd > start)
            {
                total = AddCosts(total, MultiplyCost(
                    SumLevelsBig(baseCost, ratioValue / secondRatio, start, secondBranchEnd),
                    active));
            }
            if (end > passiveBranchStart)
            {
                total = AddCosts(total, MultiplyCost(
                    SumLevelsBig(baseCost, ratioValue, passiveBranchStart, end),
                    passive * active / 100));
            }
            return total;
        }

        private static ResourceCostList GetUpperBoundCost(
            RankContext context, BigDouble startLevel, BigDouble endLevel, int count)
        {
            ResourceCostList first = GetNextCostAtCore(context, startLevel, round: false);
            ResourceCostList last = endLevel > startLevel + BigDouble.One
                ? GetNextCostAtCore(context, endLevel - BigDouble.One, round: false)
                : first;
            Dictionary<ResourceSO, BigDouble> firstValues = new Dictionary<ResourceSO, BigDouble>();
            foreach (ResourceTuple tuple in first.costs)
            {
                if (tuple.resource != null)
                {
                    firstValues[tuple.resource] = BigDoubleBridge.ToNew(tuple.GetValue());
                }
            }

            ResourceCostList result = new ResourceCostList();
            foreach (ResourceTuple tuple in last.costs)
            {
                if (tuple.resource == null)
                {
                    continue;
                }
                BigDouble lastValue = BigDoubleBridge.ToNew(tuple.GetValue());
                BigDouble firstValue = firstValues.TryGetValue(tuple.resource, out BigDouble value)
                    ? value
                    : lastValue;
                BigDouble upper = BigDouble.Max(firstValue, lastValue) * count;
                result.costs.Add(new ResourceTuple(tuple.resource, BigDoubleBridge.ToOld(upper)));
            }
            return result;
        }

        public static ResourceCostList GetUpperBoundCost(
            StructureSO structure, BigDouble startLevel, int count)
        {
            RankContext context = CreateRankContext(structure);
            BigDouble endLevel = startLevel + count;
            return GetUpperBoundCost(context, startLevel, endLevel, count);
        }

        public static ResourceCostList GetBatchCost(
            StructureSO structure, BigDouble startLevel, int count, bool allowFastModel = true)
        {
            if (count <= 0)
            {
                return new ResourceCostList();
            }

            RankContext context = CreateRankContext(structure);
            return GetBatchCost(structure, context, startLevel, count, allowFastModel);
        }

        private static ResourceCostList GetBatchCost(
            StructureSO structure,
            RankContext context,
            BigDouble startLevel,
            int count,
            bool allowFastModel)
        {
            if (count <= 0)
            {
                return new ResourceCostList();
            }

            ResourceCostList baseCost = context.BaseCost;
            if (count == 1)
            {
                return GetNextCostAt(context, startLevel);
            }

            if (count <= 128)
            {
                ResourceCostList exact = new ResourceCostList();
                for (int i = 0; i < count; i++)
                {
                    exact = AddCosts(exact, GetNextCostAtCore(
                        context, startLevel + i, round: false));
                }
                return exact;
            }

            BigDouble endLevel = startLevel + count;
            if (!(endLevel > startLevel))
            {
                return GetUpperBoundCost(context, startLevel, endLevel, count);
            }
            if (allowFastModel)
            {
                return GetBatchCostSegments(
                    structure, context, baseCost, startLevel, count);
            }

            BigDouble startRank = StructureSO_LevelHelpers.GetRanks(structure, startLevel);
            BigDouble endRank = StructureSO_LevelHelpers.GetRanks(
                structure, endLevel - BigDouble.One);
            if (endRank - startRank + BigDouble.One > MaxBatchSegments)
            {
                return GetUpperBoundCost(context, startLevel, endLevel, count);
            }

            ResourceCostList total = new ResourceCostList();
            BigDouble level = startLevel;
            int segments = 0;
            while (level < endLevel)
            {
                if (segments >= MaxBatchSegments)
                {
                    return GetUpperBoundCost(context, startLevel, endLevel, count);
                }
                segments++;

                BigDouble rank = StructureSO_LevelHelpers.GetRanks(structure, level);
                BigDouble segmentEnd = BigDouble.Min(endLevel, (rank + BigDouble.One) * context.RankSize);
                if (!(segmentEnd > level))
                {
                    segmentEnd = BigDouble.Min(endLevel, level + BigDouble.One);
                }

                total = AddCosts(total, GetSegmentCost(context, baseCost, level, segmentEnd));
                level = segmentEnd;
            }

            return total;
        }
    }

    [HarmonyPatch(typeof(StructureSO), nameof(StructureSO.GetStatBonusNodes))]
    internal static class StructureSO_GetStatBonusNodes
    {
        [HarmonyPrefix]
        private static bool Prefix(
            StructureSO __instance, ref List<TooltipNode> __result)
        {
            StructureSO_LevelHelpers.EnsureRankCostMods(__instance);
            string costScalingLabel =
                GlobalVariables.GetAttribute("CostScaling").GetName() + ":";
            BigDouble costScaling = BigDoubleBridge.ToNew(
                __instance.GetCostScaling().GetRealAdjust());
            BigDouble displayScaling = costScaling;
            if (costScaling == BigDouble.One)
            {
                BigDouble rawScaling = BigDoubleBridge.ToNew(
                    __instance.costScalingMod.AsPercent());
                if (rawScaling != BigDouble.One
                    && (rawScaling < 0.001
                        || (rawScaling > 0.999 && rawScaling < 1.001)))
                {
                    displayScaling = rawScaling;
                }
            }
            string formattedScaling = UpgradeableObject_Helpers.FormatCostScalingValue(
                BigDoubleBridge.ToOld(displayScaling));
            TooltipNode scalingNode = formattedScaling != null
                ? TooltipNode.ValueText(costScalingLabel, formattedScaling)
                : TooltipNode.ValueText(costScalingLabel, __instance.GetCostScaling());
            List<TooltipNode> nodes = new List<TooltipNode>
            {
                TooltipNode.ValueText(
                    "Build Speed:", StructureSO_Helpers.GetBuildSpeedText(__instance)),
                scalingNode
            };
            if (__instance.GetPowerBuildRating() > 0)
            {
                nodes.Add(__instance.GetPowerBuildRatingReport()
                    .CreateChanceEffectNode("P. Build", 2));
            }
            if (__instance.GetEchoBuildRating() > 0)
            {
                nodes.Add(__instance.GetEchoRatingReport()
                    .CreateChanceEffectNode("E. Build", 2));
            }
            __result = nodes;
            return false;
        }
    }

    [HarmonyPatch(typeof(StructureSO), nameof(StructureSO.GetNextCost))]
    internal static class StructureSO_GetNextCost
    {
        [HarmonyPrefix]
        private static bool Prefix(StructureSO __instance, ref ResourceCostList __result)
        {
            StructureSO_LevelHelpers.EnsureRankCostMods(__instance);
            BigDouble level = StructureSO_LevelHelpers.GetQuantity(__instance)
                + StructureSO_LevelHelpers.GetQueuedQuantity(__instance);
            __result = __instance.baseCost.AdjustAsAttribute()
                .AdjustWith(__instance.costPerQuantity.GetModifier()
                    .MultiplyScalar(__instance.costScalingMod.AsPercent())
                    .MultiplyScalar(level))
                .Multiply(__instance.GetNextCostMod().AsPercent())
                .RoundToTwoSigsEarly();
            return false;
        }
    }

    [HarmonyPatch(typeof(StructureSO), nameof(StructureSO.Initialize))]
    internal static class StructureSO_Initialize
    {
        [HarmonyPostfix]
        private static void Postfix(StructureSO __instance)
        {
            StructureSO_LevelHelpers.SyncMirrors(__instance);
            StructureSO_LevelHelpers.ApplyRankCostModsBig(__instance);
        }
    }

    [HarmonyPatch(typeof(StructureSO), nameof(StructureSO.GetTotalLevel))]
    internal static class StructureSO_GetTotalLevel
    {
        [HarmonyPrefix]
        private static bool Prefix(StructureSO __instance, ref global::BigDouble __result)
        {
            BigDouble quantity = StructureSO_LevelHelpers.GetQuantity(__instance);
            __result = BigDoubleBridge.ToOld(quantity + BigDouble.Min(quantity, BigDoubleBridge.ToNew(__instance.bonusLevels.GetValue())));
            return false;
        }
    }

    [HarmonyPatch(typeof(StructureSO), nameof(StructureSO.GetBonusLevels))]
    internal static class StructureSO_GetBonusLevels
    {
        [HarmonyPrefix]
        private static bool Prefix(StructureSO __instance, ref global::BigDouble __result)
        {
            __result = BigDoubleBridge.ToOld(BigDouble.Min(
                StructureSO_LevelHelpers.GetQuantity(__instance),
                BigDoubleBridge.ToNew(__instance.bonusLevels.GetValue())));
            return false;
        }
    }

    [HarmonyPatch(typeof(StructureSO), nameof(StructureSO.GetNextQuantity))]
    internal static class StructureSO_GetNextQuantity
    {
        [HarmonyPrefix]
        private static bool Prefix(StructureSO __instance, ref global::BigDouble __result)
        {
            __result = BigDoubleBridge.ToOld(StructureSO_LevelHelpers.GetQuantity(__instance)
                + StructureSO_LevelHelpers.GetQueuedQuantity(__instance));
            return false;
        }
    }

    [HarmonyPatch(typeof(StructureSO), nameof(StructureSO.GetNextTotalQuantity))]
    internal static class StructureSO_GetNextTotalQuantity
    {
        [HarmonyPrefix]
        private static bool Prefix(StructureSO __instance, ref global::BigDouble __result)
        {
            BigDouble quantity = StructureSO_LevelHelpers.GetQuantity(__instance);
            __result = BigDoubleBridge.ToOld(quantity
                + BigDouble.Min(quantity, BigDoubleBridge.ToNew(__instance.bonusLevels.GetValue()))
                + StructureSO_LevelHelpers.GetQueuedQuantity(__instance));
            return false;
        }
    }

    [HarmonyPatch(typeof(StructureSO), nameof(StructureSO.GetPowerBuildBonus))]
    internal static class StructureSO_GetPowerBuildBonus
    {
        [HarmonyPrefix]
        private static bool Prefix(StructureSO __instance, ref ValueModifier __result)
        {
            __result = ValueModifier.Raw(
                __instance.GetGuid(), BigDoubleBridge.ToOld(StructureSO_LevelHelpers.GetSelfBonusLevels(__instance)));
            return false;
        }
    }

    [HarmonyPatch(typeof(StructureSO), nameof(StructureSO.QueueBuild))]
    internal static class StructureSO_QueueBuild
    {
        [HarmonyPrefix]
        private static bool Prefix(StructureSO __instance, int times)
        {
            StructureSO_Helpers.QueueBuildBig(__instance, times);
            return false;
        }
    }

    [HarmonyPatch(typeof(StructureSO), "ClearBufferDevelopedQuantity")]
    internal static class StructureSO_ClearBufferDevelopedQuantity
    {
        [HarmonyPrefix]
        private static bool Prefix(StructureSO __instance)
        {
            BigDouble amount = StructureSO_Helpers.GetBuffer(__instance);
            if (amount > 0)
            {
                if (__instance.structureType)
                {
                    InstantEffectBlock.Execute(
                        __instance.structureType.developEffects,
                        EffectExecutionInfo.CreateInstant(__instance.GetLvScalingInfo())
                            .SetOwner(__instance.structureType)
                            .SetRatio(BigDoubleBridge.ToOld(amount)));
                }

                Reaction.StructureTrigger trigger =
                    Reaction.ReactionTrigger.DevelopStructure(__instance, 1);
                ReactionTrigger_Helpers.SetTimes(trigger, amount);
                Player.CheckPassiveAbilities(trigger);
            }

            StructureSO_Helpers.SetBuffer(__instance, BigDouble.Zero);
            __instance.powerObserver.RefreshCache();
            __instance.ApplyEffects();
            return false;
        }
    }

    [HarmonyPatch(typeof(StructureSO), nameof(StructureSO.IncrementQuantity))]
    internal static class StructureSO_IncrementQuantity
    {
        [HarmonyPrefix]
        private static bool Prefix(StructureSO __instance, int times)
        {
            StructureSO_Helpers.IncrementQuantityBig(__instance, times);
            return false;
        }
    }

    [HarmonyPatch(typeof(StructureSO), nameof(StructureSO.ApplyRankEffects))]
    internal static class StructureSO_ApplyRankEffects
    {
        [HarmonyPrefix]
        private static bool Prefix(StructureSO __instance)
        {
            StructureSO_LevelHelpers.ApplyRankEffectsBig(__instance);
            return false;
        }
    }

    [HarmonyPatch(typeof(StructureSO), nameof(StructureSO.ApplyRankCostMods))]
    internal static class StructureSO_ApplyRankCostMods
    {
        [HarmonyPrefix]
        private static bool Prefix(StructureSO __instance)
        {
            StructureSO_LevelHelpers.ApplyRankCostModsBig(__instance);
            return false;
        }
    }

    [HarmonyPatch(typeof(StructureSO), nameof(StructureSO.Downshift))]
    internal static class StructureSO_Downshift
    {
        [HarmonyPrefix]
        private static bool Prefix(StructureSO __instance, int times)
        {
            StructureSO_LevelHelpers.SetQuantity(
                __instance, BigDouble.Max(0, StructureSO_LevelHelpers.GetQuantity(__instance) - times));
            __instance.ApplyDrain();
            __instance.ApplyRankEffects();
            __instance.ApplyEffects();
            return false;
        }
    }



    [HarmonyPatch(typeof(StructureSO), nameof(StructureSO.GetDisplayType))]
    internal static class StructureSO_GetDisplayType
    {
        [HarmonyPrefix]
        private static bool Prefix(StructureSO __instance, ref string __result)
        {
            __result = string.Format(
                "Lv {0}{1} {2} {3}",
                Utils.BeautifyNumber(StructureSO_LevelHelpers.GetQuantity(__instance)),
                __instance.GetBonusLevelString(),
                string.Join(" ", from type in __instance.GetAllTypes() select type.GetColoredName()),
                __instance.structureType.GetNameSuffix());
            return false;
        }
    }
    [HarmonyPatch(typeof(StructureSO), nameof(StructureSO.CollectSaveData))]
    internal static class StructureSO_CollectSaveData
    {
        [HarmonyPostfix]
        private static void Postfix(StructureSO __instance, JsonSaveData __result)
        {
            ExperienceContainer_Helpers.WriteSaveLevel(
                __result, "quantity", StructureSO_LevelHelpers.GetQuantity(__instance));
            ExperienceContainer_Helpers.WriteSaveLevel(
                __result, "queuedQuantity", StructureSO_LevelHelpers.GetQueuedQuantity(__instance));
            ExperienceContainer_Helpers.WriteSaveLevel(
                __result, "sBL", StructureSO_LevelHelpers.GetSelfBonusLevels(__instance));
        }
    }

    [HarmonyPatch(typeof(StructureSO), nameof(StructureSO.LoadSaveData), new[] { typeof(JObject) })]
    internal static class StructureSO_LoadSaveData
    {
        public sealed class Pending
        {
            public BigDouble Quantity;
            public BigDouble QueuedQuantity;
            public BigDouble SelfBonusLevels;
            public bool HasQuantity;
            public bool HasQueuedQuantity;
            public bool HasSelfBonusLevels;
        }

        [HarmonyPrefix]
        private static void Prefix(JObject data, out Pending __state)
        {
            __state = new Pending();
            if (data == null)
            {
                return;
            }

            TryRead(data, "quantity", out __state.Quantity, out __state.HasQuantity);
            TryRead(data, "queuedQuantity", out __state.QueuedQuantity, out __state.HasQueuedQuantity);
            TryRead(data, "sBL", out __state.SelfBonusLevels, out __state.HasSelfBonusLevels);
        }

        [HarmonyPostfix]
        private static void Postfix(StructureSO __instance, Pending __state)
        {
            if (__state == null)
            {
                StructureSO_LevelHelpers.ReadMirrors(__instance);
                return;
            }

            if (__state.HasQuantity)
            {
                StructureSO_LevelHelpers.SetQuantity(__instance, __state.Quantity);
            }
            if (__state.HasQueuedQuantity)
            {
                StructureSO_LevelHelpers.SetQueuedQuantity(__instance, __state.QueuedQuantity);
            }
            if (__state.HasSelfBonusLevels)
            {
                StructureSO_LevelHelpers.SetSelfBonusLevels(__instance, __state.SelfBonusLevels);
            }
            if (!__state.HasQuantity && !__state.HasQueuedQuantity && !__state.HasSelfBonusLevels)
            {
                StructureSO_LevelHelpers.ReadMirrors(__instance);
            }
            StructureSO_LevelHelpers.SyncMirrors(__instance);
            StructureSO_LevelHelpers.ApplyRankCostModsBig(__instance);
        }

        private static void TryRead(JObject data, string key, out BigDouble value, out bool found)
        {
            found = ExperienceContainer_Helpers.TryReadSaveLevel(data, key, out value);
        }
    }
    [HarmonyPatch(typeof(StructureSO), nameof(StructureSO.CompleteQueuedQuantity))]
    internal static class StructureSO_CompleteQueuedQuantity
    {
        [HarmonyPrefix]
        private static bool Prefix(StructureSO __instance)
        {
            if (QueueBatchTestHooks.UseVanilla)
            {
                return true;
            }

            StructureSO_Helpers.CompleteBatch(__instance, 1, true);
            return false;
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

            BigDouble startLevelBig = StructureSO_LevelHelpers.GetQuantity(__instance)
                + StructureSO_LevelHelpers.GetQueuedQuantity(__instance);
            BigDouble roomBig = ActionableListVariable_Helpers.GetRemainingRoom(
                ActionManager.instance?.actionableItems);
            int room = roomBig.ToInt();
            BigDouble countBig = BigDouble.Zero;

            if (forceOne)
            {
                if (StructureSO_Helpers.GetBatchCost(__instance, startLevelBig, 1).HasEnough())
                {
                    countBig = BigDouble.One;
                }
            }
            else if (roomBig > 0)
            {
                ResourceCostList firstCost = StructureSO_Helpers.GetNextCostAt(__instance, startLevelBig);
                if (firstCost.costs.Count == 0 || firstCost.costs.All(cost => cost.GetValue() <= 0))
                {
                    countBig = MultiBuy_Helpers.Resolve(roomBig);
                }
                else if (!firstCost.HasEnough())
                {
                    countBig = BigDouble.Zero;
                }
                else if (roomBig > int.MaxValue
                    && StructureSO_Helpers.GetBatchCost(
                        __instance, startLevelBig, int.MaxValue).HasEnough())
                {
                    countBig = MultiBuy_Helpers.Resolve(roomBig);
                }
                else
                {
                    int searchCap = Math.Min(
                        MultiBuy_Helpers.SearchCapForQueueRoom(room), room);
                    int maxAffordable = StructureSO_Helpers.GetMaxAffordableCountOneShot(
                        __instance, startLevelBig, Math.Min(searchCap, room));
                    countBig = MultiBuy_Helpers.Resolve(
                        BigDouble.Min(maxAffordable, roomBig));
                }
            }

            BigDouble integerCount = countBig.floor();
            int count = integerCount.ToInt();
            if (count > 0)
            {
                StructureSO_Helpers.GetBatchCost(__instance, startLevelBig, count).PerformCost();
                StructureSO_Helpers.QueueBuildBig(__instance, integerCount);
                __instance.effectChannel.Update("purchase");
                if (__instance.queueTimeLeft <= 0)
                {
                    __instance.queueTimeLeft = __instance.GetActionTime();
                }
                if (count > 1)
                {
                    EventLogManager.CreateMousePopup(LocalizationManager.GetString("Structure", 4, count.ToString(), __instance.GetName()));
                    EventLogManager.CreateLog("Purchased x" + count, __instance)
                        .SetExtra("Lv " + startLevelBig.ToString() + " -> " + (startLevelBig + integerCount).ToString());
                }
                else
                {
                    EventLogManager.CreateMousePopup(LocalizationManager.GetString("Structure", 5, __instance.GetName()));
                    EventLogManager.CreateLog("Purchased", __instance)
                        .SetExtra("Lv " + startLevelBig.ToString() + " -> " + (startLevelBig + integerCount).ToString());
                }
                Reaction.StructureTrigger purchaseTrigger =
                    ReactionTrigger.PurchaseStructure(__instance);
                ReactionTrigger_Helpers.SetTimes(purchaseTrigger, integerCount);
                Player.CheckPassiveAbilities(purchaseTrigger);
            }

            MultiBuy_Helpers.Record("Structure.Purchase", selection, count, start);
            return false;
        }
    }
}
