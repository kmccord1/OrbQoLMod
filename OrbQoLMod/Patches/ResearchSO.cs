using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Newtonsoft.Json.Linq;
using Requirements;

using OrbQoLMod.Helpers;

namespace OrbQoLMod.Patches
{
    using BigDouble = BreakEternity.BigDouble;

    internal static class ResearchSO_LevelHelpers
    {
        private sealed class Box
        {
            public BigDouble Level;
            public BigDouble QueuedLevels;
            public BigDouble SelfBonusLevels;
            public int MirrorLevel;
            public int MirrorQueued;
            public int MirrorSelfBonus;
        }

        private static readonly ConditionalWeakTable<ResearchSO, Box> Levels = new();

        private static Box GetBox(ResearchSO research)
        {
            Box box = Levels.GetValue(research, static r => new Box
            {
                Level = r.level,
                QueuedLevels = r.queuedLevels,
                SelfBonusLevels = r.selfBonusLevels,
                MirrorLevel = r.level,
                MirrorQueued = r.queuedLevels,
                MirrorSelfBonus = r.selfBonusLevels
            });

            if (research.level != box.MirrorLevel)
            {
                box.Level = research.level;
                box.MirrorLevel = research.level;
            }
            if (research.queuedLevels != box.MirrorQueued)
            {
                box.QueuedLevels = research.queuedLevels;
                box.MirrorQueued = research.queuedLevels;
            }
            if (research.selfBonusLevels != box.MirrorSelfBonus)
            {
                box.SelfBonusLevels = research.selfBonusLevels;
                box.MirrorSelfBonus = research.selfBonusLevels;
            }
            return box;
        }

        public static BigDouble GetLevel(ResearchSO research)
        {
            return research == null ? BigDouble.Zero : Add(GetBaseLevel(research), GetBonusLevels(research));
        }

        public static BigDouble GetPurchasedLevels(ResearchSO research)
        {
            return research == null ? BigDouble.Zero : GetBox(research).Level;
        }

        public static BigDouble GetBaseLevel(ResearchSO research)
        {
            if (research == null)
            {
                return BigDouble.Zero;
            }
            return Add(GetBox(research).Level, BigDoubleBridge.ToNew(research.baseLevels.GetValue()));
        }

        public static BigDouble GetBonusLevels(ResearchSO research)
        {
            return research == null ? BigDouble.Zero : BigDoubleBridge.ToNew(research.bonusLevels.GetValue());
        }

        public static BigDouble GetQueuedLevels(ResearchSO research)
        {
            if (research == null)
            {
                return BigDouble.Zero;
            }
            return Add(GetQueuedLevelsRaw(research), research.isDeveloping ? BigDouble.One : BigDouble.Zero);
        }

        public static BigDouble GetQueuedLevelsRaw(ResearchSO research)
        {
            return research == null ? BigDouble.Zero : GetBox(research).QueuedLevels;
        }

        public static BigDouble GetQueuedBaseLevel(ResearchSO research)
        {
            return research == null ? BigDouble.Zero : Add(GetBaseLevel(research), GetQueuedLevels(research));
        }

        public static BigDouble GetQueuedTotalLevel(ResearchSO research)
        {
            return research == null ? BigDouble.Zero : Add(GetLevel(research), GetQueuedLevels(research));
        }

        public static BigDouble GetQueuedPurchasedLevel(ResearchSO research)
        {
            return research == null ? BigDouble.Zero : Add(GetPurchasedLevels(research), GetQueuedLevels(research));
        }

        public static BigDouble GetDevelopingLevels(ResearchSO research)
        {
            if (research == null)
            {
                return BigDouble.Zero;
            }
            return Add(GetPurchasedLevels(research), research.isDeveloping ? BigDouble.One : BigDouble.Zero);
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

        private static BigDouble MultiplyByRarity(BigDouble value, ResearchSO research)
        {
            BigDouble rarity = BigDoubleBridge.ToNew(research.researchCost.GetBaseRarityCost());
            return rarity == 1 ? value : value * rarity;
        }

        public static BigDouble GetQueuedPurchasedValue(ResearchSO research)
        {
            if (research == null)
            {
                return BigDouble.Zero;
            }
            return MultiplyByRarity(GetQueuedPurchasedLevel(research), research);
        }

        public static BigDouble GetQueuedBaseValue(ResearchSO research)
        {
            if (research == null)
            {
                return BigDouble.Zero;
            }
            return MultiplyByRarity(GetQueuedBaseLevel(research), research);
        }

        public static BigDouble GetLeewayPoints(ResearchSO research)
        {
            return research == null ? BigDouble.Zero : BigDoubleBridge.ToNew(research.leewayPoints.GetValue());
        }

        public static BigDouble GetMaxLevelCap(ResearchSO research)
        {
            return research == null ? BigDouble.Zero : BigDoubleBridge.ToNew(research.maxLevelCap.GetValue());
        }

        public static bool HasArtificialMaxLevel(ResearchSO research)
        {
            return GetMaxLevelCap(research) > 0;
        }

        public static BigDouble GetArtificialMaxLevel(ResearchSO research)
        {
            return Add(GetMaxLevelCap(research), GetLeewayPoints(research));
        }

        public static BigDouble GetCurrentInvestmentLevel(ResearchSO research)
        {
            if (research == null)
            {
                return BigDouble.Zero;
            }
            return BigDouble.Max(BigDoubleMath.SubtractOrKeep(GetQueuedPurchasedValue(research), GetLeewayPoints(research)), BigDouble.Zero);
        }

        public static BigDouble GetSelfBonusLevels(ResearchSO research)
        {
            return research == null ? BigDouble.Zero : GetBox(research).SelfBonusLevels;
        }

        public static BigDouble GetMaxFreeBonusLevels(ResearchSO research)
        {
            if (research == null)
            {
                return BigDouble.Zero;
            }

            BigDouble max = BigDouble.Zero;
            foreach (ResearchTypeSO type in research.researchTypes)
            {
                if (type != null)
                {
                    max = BigDouble.Max(
                        max, ResearchTypeSO_LevelHelpers.GetRemainingFreeBonusLevels(type));
                }
            }
            return max;
        }

        public static void SetLevel(ResearchSO research, BigDouble value)
        {
            if (research == null)
            {
                return;
            }

            value = SanitizeLevel(value);
            Box box = GetBox(research);
            box.Level = value;
            research.level = value.ToInt();
            box.MirrorLevel = research.level;
        }

        public static void SetQueuedLevels(ResearchSO research, BigDouble value)
        {
            if (research == null)
            {
                return;
            }

            value = SanitizeLevel(value);
            value = value.floor();
            Box box = GetBox(research);
            box.QueuedLevels = value;
            research.queuedLevels = value.ToInt();
            box.MirrorQueued = research.queuedLevels;
        }

        public static void SetSelfBonusLevels(ResearchSO research, BigDouble value)
        {
            if (research == null)
            {
                return;
            }

            value = SanitizeLevel(value);
            Box box = GetBox(research);
            box.SelfBonusLevels = value;
            research.selfBonusLevels = value.ToInt();
            box.MirrorSelfBonus = research.selfBonusLevels;
        }

        public static void AddQueuedLevels(ResearchSO research, BigDouble amount)
        {
            SetQueuedLevels(research, Add(GetBox(research).QueuedLevels, amount));
        }

        public static void AddSelfBonusLevels(ResearchSO research, BigDouble amount)
        {
            SetSelfBonusLevels(research, GetSelfBonusLevels(research) + amount);
        }

        public static void ReadMirrors(ResearchSO research)
        {
            if (research == null)
            {
                return;
            }

            Box box = GetBox(research);
            box.Level = research.level;
            box.QueuedLevels = research.queuedLevels;
            box.SelfBonusLevels = research.selfBonusLevels;
            box.MirrorLevel = research.level;
            box.MirrorQueued = research.queuedLevels;
            box.MirrorSelfBonus = research.selfBonusLevels;
        }

        public static void SyncMirrors(ResearchSO research)
        {
            if (research == null)
            {
                return;
            }

            Box box = GetBox(research);
            research.level = box.Level.ToInt();
            research.queuedLevels = box.QueuedLevels.ToInt();
            research.selfBonusLevels = box.SelfBonusLevels.ToInt();
            box.MirrorLevel = research.level;
            box.MirrorQueued = research.queuedLevels;
            box.MirrorSelfBonus = research.selfBonusLevels;
        }

        private static BigDouble SanitizeLevel(BigDouble value)
        {
            if (BigDouble.IsNaN(value))
            {
                return BigDouble.Zero;
            }
            return BigDouble.Max(value, BigDouble.Zero);
        }
    }

    internal sealed class ResearchSO_CostModel
    {
        private enum ModelKind
        {
            Constant,
            Arithmetic,
            Geometric
        }

        private static readonly HashSet<string> LoggedUnsupported = new();

        private readonly ModelKind kind;
        private readonly BigDouble adjust;
        private readonly bool rawAdditive;
        private readonly string label;

        private ResearchSO_CostModel(ModelKind kind, BigDouble adjust, bool rawAdditive, string label)
        {
            this.kind = kind;
            this.adjust = adjust;
            this.rawAdditive = rawAdditive;
            this.label = label;
        }

        public static ResearchSO_CostModel Create(ValueModifier modifier, string label)
        {
            if ((object)modifier == null || modifier.IsEmpty())
            {
                return new ResearchSO_CostModel(ModelKind.Constant, BigDouble.Zero, false, label + " constant");
            }

            BigDouble value = BigDoubleBridge.ToNew(modifier.GetRealAdjust());
            switch (modifier.type)
            {
                case ValueModifier.ValueModifierType.Raw:
                    if (value == 0)
                    {
                        return new ResearchSO_CostModel(ModelKind.Constant, BigDouble.Zero, false, label + " constant");
                    }
                    return new ResearchSO_CostModel(ModelKind.Arithmetic, value, true, label + " arithmetic");

                case ValueModifier.ValueModifierType.MultiDiminishing:
                    if (value == 0)
                    {
                        return new ResearchSO_CostModel(ModelKind.Constant, BigDouble.Zero, false, label + " constant");
                    }
                    return new ResearchSO_CostModel(ModelKind.Arithmetic, value, false, label + " arithmetic");

                case ValueModifier.ValueModifierType.MultiStacking:
                    if (value == 1)
                    {
                        return new ResearchSO_CostModel(ModelKind.Constant, BigDouble.Zero, false, label + " constant");
                    }
                    return new ResearchSO_CostModel(ModelKind.Geometric, value, false, label + " geometric");

                default:
                    LogUnsupported(label, modifier);
                    return null;
            }
        }

        public bool IsLinear => kind != ModelKind.Geometric || adjust == 1;

        public bool AccruesFromZero => kind == ModelKind.Arithmetic && rawAdditive && adjust > 0;

        public BigDouble Sum(BigDouble priceStart, BigDouble currentOwned, BigDouble count)
        {
            if (count <= 0)
            {
                return BigDouble.Zero;
            }

            switch (kind)
            {
                case ModelKind.Constant:
                    return priceStart == 1 ? count : priceStart * count;

                case ModelKind.Arithmetic:
                    return BigDouble.sumArithmeticSeries(
                        count,
                        priceStart,
                        rawAdditive ? adjust : priceStart * adjust,
                        currentOwned);

                case ModelKind.Geometric:
                    if (adjust == 1)
                    {
                        return priceStart * count;
                    }
                    return BigDouble.sumGeometricSeries(count, priceStart, adjust, currentOwned);

                default:
                    return BigDouble.Zero;
            }
        }

        public bool TryGetLinearCoefficients(
            BigDouble priceStart,
            BigDouble currentOwned,
            out BigDouble first,
            out BigDouble slope)
        {
            first = BigDouble.Zero;
            slope = BigDouble.Zero;
            switch (kind)
            {
                case ModelKind.Constant:
                    first = priceStart;
                    return true;

                case ModelKind.Arithmetic:
                    {
                        BigDouble priceAdd = rawAdditive ? adjust : priceStart * adjust;
                        if (priceAdd < 0)
                        {
                            return false;
                        }
                        first = priceStart + priceAdd * currentOwned;
                        slope = priceAdd;
                        return true;
                    }

                case ModelKind.Geometric:
                    if (adjust == 1)
                    {
                        first = priceStart;
                        return true;
                    }
                    return false;

                default:
                    return false;
            }
        }

        public BigDouble MaxCount(
            BigDouble priceStart, BigDouble currentOwned, BigDouble resources, BigDouble cap)
        {
            if (resources <= 0 || cap <= 0 || BigDouble.IsNaN(resources))
            {
                return BigDouble.Zero;
            }

            if (BigDouble.IsInfinity(resources))
            {
                return cap;
            }

            BigDouble count;
            switch (kind)
            {
                case ModelKind.Constant:
                    if (priceStart <= 0)
                    {
                        return cap;
                    }
                    count = priceStart == 1 ? resources : (resources / priceStart).floor();
                    break;

                case ModelKind.Arithmetic:
                    {
                        BigDouble priceAdd = rawAdditive ? adjust : priceStart * adjust;
                        if (priceAdd <= 0)
                        {
                            return cap;
                        }
                        BigDouble firstPrice = priceStart + priceAdd * currentOwned;
                        count = BigDouble.affordArithmeticSeries(
                            resources, firstPrice, priceAdd, BigDouble.Zero).floor();
                        break;
                    }

                case ModelKind.Geometric:
                    if (priceStart <= 0)
                    {
                        return cap;
                    }
                    if (adjust == 1)
                    {
                        count = (resources / priceStart).floor();
                    }
                    else if (adjust > 1)
                    {
                        count = BigDouble.affordGeometricSeries(
                            resources, priceStart, adjust, currentOwned).floor();
                    }
                    else if (adjust > 0)
                    {
                        BigDouble prefix = priceStart * BigDouble.Pow(adjust, currentOwned);
                        if (!(prefix > 0))
                        {
                            return BigDouble.Zero;
                        }
                        BigDouble limit = prefix / (BigDouble.One - adjust);
                        if (resources >= limit)
                        {
                            return cap;
                        }
                        BigDouble inside = BigDouble.One
                            - resources * (BigDouble.One - adjust) / prefix;
                        if (!(inside > 0))
                        {
                            return cap;
                        }
                        count = inside.log(adjust).floor();
                    }
                    else
                    {
                        return BigDouble.Zero;
                    }
                    break;

                default:
                    return BigDouble.Zero;
            }

            if (BigDouble.IsNaN(count) || BigDouble.IsInfinity(count))
            {
                return BigDouble.Zero;
            }
            return BigDouble.Min(BigDouble.Max(count, BigDouble.Zero), cap);
        }

        public override string ToString()
        {
            return label;
        }

        private static void LogUnsupported(string label, ValueModifier modifier)
        {
            string key = label + "|" + modifier.type + "|" + modifier.GetRealAdjust();
            if (!LoggedUnsupported.Add(key))
            {
                return;
            }
            ModLogger.Warn(
                $"[ResearchCost] Unsupported per-level modifier for {label}: type={modifier.type} adjust={modifier.GetRealAdjust()}");
        }
    }

    internal static class ResearchSO_Helpers
    {
        [System.ThreadStatic]
        private static BigDouble requirementLevelCurrent;
        [System.ThreadStatic]
        private static int requirementLevelDepth;

        public static bool TryGetRequirementLevel(out BigDouble level)
        {
            level = requirementLevelCurrent;
            return requirementLevelDepth > 0;
        }

        public static void PushRequirementLevel(BigDouble level)
        {
            if (requirementLevelDepth == 0)
            {
                requirementLevelCurrent = level;
            }
            requirementLevelDepth++;
        }

        public static void PopRequirementLevel()
        {
            if (requirementLevelDepth <= 0)
            {
                return;
            }
            requirementLevelDepth--;
            if (requirementLevelDepth == 0)
            {
                requirementLevelCurrent = default;
            }
        }

        private static ResearchSO_CostModel GetResearchSO_CostModel(ResearchSO research)
        {
            return ResearchSO_CostModel.Create(research.researchCostPerLevel, research.GetName());
        }

        public static void EnsureFillList(ResearchSO research)
        {
            if (research == null)
            {
                return;
            }

            if (research.resourceFillList == null)
            {
                research.resourceFillList = new ResourceFillList();
                research.resourceFillList.Initialize(research.GetCurrentCost());
                research.resourceFillList.SetReference(research);
                return;
            }

            if (research.resourceFillList.entryDict == null)
            {
                research.resourceFillList.BuildDictionary();
            }
        }

        public static BigDouble GetFreeBonusLevelsLeft(ResearchSO research)
        {
            if (research?.researchTypes == null)
            {
                return BigDouble.Zero;
            }
            BigDouble max = BigDouble.Zero;
            foreach (ResearchTypeSO type in research.researchTypes)
            {
                max = BigDouble.Max(
                    max, ResearchTypeSO_LevelHelpers.GetRemainingFreeBonusLevels(type));
            }
            return max;
        }

        public static BigDouble GetPlannedBonusCount(ResearchSO research)
        {
            return MultiBuy_Helpers.Resolve(GetFreeBonusLevelsLeft(research));
        }

        public static BigDouble GetPlannedQueueCount(ResearchSO research)
        {
            if (research == null)
            {
                return BigDouble.Zero;
            }
            BigDouble startLevel = ResearchSO_LevelHelpers.Add(
                ResearchSO_LevelHelpers.GetPurchasedLevels(research),
                ResearchSO_LevelHelpers.GetQueuedLevels(research));
            return GetQueueCount(
                research, startLevel, GetQueueLevelCap(research, startLevel));
        }

        public static BigDouble GetQueueLevelCap(ResearchSO research, BigDouble startLevel)
        {
            if (research == null)
            {
                return BigDouble.Zero;
            }
            return research.HasMaxLevel()
                ? BigDoubleMath.SubtractOrKeep(research.maxLevel, startLevel)
                : BigDouble.PositiveInfinity;
        }

        public static BigDouble GetQueueCount(
            ResearchSO research, BigDouble startLevel, BigDouble levelCap)
        {
            if (research == null || !(levelCap > 0))
            {
                return BigDouble.Zero;
            }

            BigDouble affordable = BigDouble.Min(
                GetMaxAffordableByCost(research, startLevel, levelCap),
                levelCap).floor();
            BigDouble range = BigDouble.Min(
                GetMaxWithinDevelopRange(research, startLevel, levelCap),
                levelCap).floor();
            if (!(affordable > 0) || !(range > 0))
            {
                return BigDouble.Zero;
            }

            BigDouble selected = MultiBuy_Helpers.ResolveFloor(affordable);
            selected = BigDouble.Max(
                BigDouble.Min(selected, range).floor(), BigDouble.Zero);
            if (!(selected > 0))
            {
                return BigDouble.Zero;
            }

            return selected;
        }

        public static ResourceCostList GetBatchNetCost(
            ResearchSO research, BigDouble currentTotal, BigDouble count)
        {
            if (research == null || count <= 0)
            {
                return new ResourceCostList();
            }
            return GetBatchDevelopmentCostBig(research, currentTotal, count);
        }
        public static BigDouble GetMaxAffordableByCost(
            ResearchSO research, BigDouble startLevel, BigDouble cap)
        {
            if (research == null || cap <= 0)
            {
                return BigDouble.Zero;
            }

            if (research.researchCost == null || research.researchCost.costs.Count == 0)
            {
                if (research.researchCostWedges != null
                    && research.researchCostWedges.Count > 0)
                {
                    BigDouble wedgeResult = TryGetCombinedLinearMax(
                        research, startLevel, cap, out BigDouble combinedWedges)
                        ? combinedWedges
                        : GetWedgeMaxCount(research, startLevel, cap);
                    return ClampAffordable(research, startLevel, cap, wedgeResult);
                }
                return cap;
            }

            ResearchSO_CostModel model = GetResearchSO_CostModel(research);

            if (model == null)
            {
                return BigDouble.Zero;
            }

            if (TryGetCombinedLinearMax(research, startLevel, cap, out BigDouble combinedLinear))
            {
                return ClampAffordable(research, startLevel, cap, combinedLinear);
            }

            BigDouble min = cap;
            foreach (ResourceTuple cost in research.researchCost.costs)
            {
                if (cost.resource == null)
                {
                    continue;
                }
                if (cost.GetValue() <= 0 && !model.AccruesFromZero)
                {
                    continue;
                }

                BigDouble available;
                BigDouble priceStart;
                if (cost.resource.bandwidthResource)
                {
                    available = BigDoubleBridge.ToNew(cost.resource.GetMissing());
                    priceStart = BigDoubleBridge.ToNew(cost.GetValue());
                }
                else
                {
                    available = BigDoubleBridge.ToNew(cost.resource.quantity);
                    priceStart = BigDoubleBridge.ToNew(cost.resource.GetTrueSpend(cost.GetValue()));
                }

                if (!(available > 0))
                {
                    return BigDouble.Zero;
                }

                min = BigDouble.Min(min, model.MaxCount(priceStart, startLevel, available, min));
                if (!(min > 0))
                {
                    return BigDouble.Zero;
                }
            }

            if (research.researchCostWedges != null && research.researchCostWedges.Count > 0)
            {
                min = BigDouble.Min(min, GetWedgeMaxCount(research, startLevel, min));
            }

            return ClampAffordable(
                research, startLevel, cap, BigDouble.Max(min, BigDouble.Zero));
        }

        private sealed class LinearContribution
        {
            public BigDouble First;
            public BigDouble Slope;
            public BigDouble Active;
        }

        private static bool TryGetCombinedLinearMax(
            ResearchSO research, BigDouble startLevel, BigDouble cap, out BigDouble result)
        {
            result = BigDouble.Zero;
            if (research == null || cap <= 0)
            {
                return true;
            }

            ResearchSO_CostModel baseModel = GetResearchSO_CostModel(research);
            if (baseModel == null || !baseModel.IsLinear)
            {
                return false;
            }

            var wedges = new List<(ResourceCostWedge Wedge, ResearchSO_CostModel Model)>();
            if (research.researchCostWedges != null)
            {
                foreach (ResourceCostWedge wedge in research.researchCostWedges)
                {
                    if (wedge == null
                        || wedge.costList == null
                        || wedge.costList.costs.Count == 0)
                    {
                        continue;
                    }
                    ResearchSO_CostModel wedgeModel = ResearchSO_CostModel.Create(
                        wedge.perLevelMod, research.GetName() + " wedge");
                    if (wedgeModel == null || !wedgeModel.IsLinear)
                    {
                        return false;
                    }
                    wedges.Add((wedge, wedgeModel));
                }
            }

            var contributions = new Dictionary<ResourceSO, List<LinearContribution>>();
            if (research.researchCost != null)
            {
                foreach (ResourceTuple cost in research.researchCost.costs)
                {
                    if (cost.resource == null)
                    {
                        continue;
                    }
                    BigDouble value = BigDoubleBridge.ToNew(cost.GetValue());
                    if (!(value > 0) && !baseModel.AccruesFromZero)
                    {
                        continue;
                    }
                    if (!baseModel.TryGetLinearCoefficients(
                        value, startLevel, out BigDouble first, out BigDouble slope))
                    {
                        return false;
                    }
                    if (first < 0 || slope < 0
                        || BigDouble.IsNaN(first) || BigDouble.IsNaN(slope))
                    {
                        return false;
                    }
                    if (!(first > 0) && !(slope > 0))
                    {
                        continue;
                    }
                    AddLinearContribution(
                        contributions, cost.resource, first, slope, BigDouble.PositiveInfinity);
                }
            }

            foreach ((ResourceCostWedge wedge, ResearchSO_CostModel wedgeModel) in wedges)
            {
                BigDouble active = BigDouble.PositiveInfinity;
                if (wedge.HasMax())
                {
                    active = wedge.untilLevel - startLevel;
                    if (!(active > 0))
                    {
                        continue;
                    }
                }

                foreach (ResourceTuple cost in wedge.costList.costs)
                {
                    if (cost.resource == null)
                    {
                        continue;
                    }
                    BigDouble value = BigDoubleBridge.ToNew(cost.GetValue());
                    if (!(value > 0) && !wedgeModel.AccruesFromZero)
                    {
                        continue;
                    }
                    if (!wedgeModel.TryGetLinearCoefficients(
                        value, startLevel, out BigDouble first, out BigDouble slope))
                    {
                        return false;
                    }
                    if (first < 0 || slope < 0
                        || BigDouble.IsNaN(first) || BigDouble.IsNaN(slope))
                    {
                        return false;
                    }
                    if (!(first > 0) && !(slope > 0))
                    {
                        continue;
                    }
                    AddLinearContribution(
                        contributions, cost.resource, first, slope, active);
                }
            }

            if (contributions.Count == 0)
            {
                result = cap;
                return true;
            }

            BigDouble min = cap;
            foreach (KeyValuePair<ResourceSO, List<LinearContribution>> pair in contributions)
            {
                BigDouble available = GetRawAvailable(pair.Key);
                if (BigDouble.IsNaN(available) || !(available > 0))
                {
                    min = BigDouble.Zero;
                    break;
                }
                BigDouble count = SolveLinearResource(pair.Value, available, cap);
                min = BigDouble.Min(min, count);
                if (!(min > 0))
                {
                    min = BigDouble.Zero;
                    break;
                }
            }

            result = BigDouble.Min(min, cap);
            return true;
        }

        private static void AddLinearContribution(
            Dictionary<ResourceSO, List<LinearContribution>> contributions,
            ResourceSO resource,
            BigDouble first,
            BigDouble slope,
            BigDouble active)
        {
            if (resource == null)
            {
                return;
            }
            if (!contributions.TryGetValue(resource, out List<LinearContribution> list))
            {
                list = new List<LinearContribution>();
                contributions[resource] = list;
            }
            list.Add(new LinearContribution
            {
                First = first,
                Slope = slope,
                Active = active
            });
        }

        private static BigDouble GetRawAvailable(ResourceSO resource)
        {
            if (resource == null)
            {
                return BigDouble.Zero;
            }
            return resource.bandwidthResource
                ? BigDoubleBridge.ToNew(resource.GetMissing())
                : BigDoubleBridge.ToNew(resource.quantity)
                    * BigDoubleBridge.ToNew(resource.quality.AsPercent());
        }

        private static BigDouble SolveLinearResource(
            List<LinearContribution> contributions, BigDouble available, BigDouble cap)
        {
            if (BigDouble.IsNaN(available) || available <= 0)
            {
                return BigDouble.Zero;
            }
            if (BigDouble.IsInfinity(available))
            {
                return cap;
            }

            BigDouble remaining = available;
            BigDouble queued = BigDouble.Zero;
            int maxSegments = contributions.Count + 2;
            for (int segment = 0; segment < maxSegments && queued < cap; segment++)
            {
                BigDouble segmentLength = cap - queued;
                BigDouble first = BigDouble.Zero;
                BigDouble slope = BigDouble.Zero;
                foreach (LinearContribution contribution in contributions)
                {
                    if (!BigDouble.IsInfinity(contribution.Active))
                    {
                        BigDouble left = contribution.Active - queued;
                        if (!(left > 0))
                        {
                            continue;
                        }
                        if (left < segmentLength)
                        {
                            segmentLength = left;
                        }
                    }
                    first += contribution.First + contribution.Slope * queued;
                    slope += contribution.Slope;
                }
                if (!(segmentLength > 0))
                {
                    return queued;
                }
                if (!(first > 0) && !(slope > 0))
                {
                    return cap;
                }

                BigDouble count;
                if (slope == 0)
                {
                    count = first > 0 ? (remaining / first).floor() : segmentLength;
                }
                else if (slope > 0)
                {
                    count = BigDouble.affordArithmeticSeries(
                        remaining, first, slope, BigDouble.Zero).floor();
                }
                else
                {
                    return queued;
                }
                if (BigDouble.IsNaN(count) || count < 0)
                {
                    count = BigDouble.Zero;
                }
                if (count > segmentLength)
                {
                    count = segmentLength;
                }

                BigDouble cost = SegmentCost(count, first, slope);
                for (int i = 0; i < 4 && count > 0 && cost > remaining; i++)
                {
                    BigDouble ratio = cost / remaining;
                    BigDouble reduced;
                    if (BigDouble.IsInfinity(ratio) || BigDouble.IsNaN(ratio))
                    {
                        reduced = count - BigDouble.One;
                    }
                    else
                    {
                        reduced = (count / ratio).floor();
                        if (!(reduced < count))
                        {
                            reduced = count - BigDouble.One;
                        }
                    }
                    if (reduced < 0)
                    {
                        reduced = BigDouble.Zero;
                    }
                    count = reduced;
                    cost = SegmentCost(count, first, slope);
                }
                if (cost > remaining)
                {
                    return queued;
                }
                for (int i = 0; i < 4 && count < segmentLength; i++)
                {
                    BigDouble next = count + BigDouble.One;
                    BigDouble nextCost = SegmentCost(next, first, slope);
                    if (!(nextCost <= remaining))
                    {
                        break;
                    }
                    count = next;
                    cost = nextCost;
                }

                if (count < segmentLength)
                {
                    return queued + count;
                }
                if (queued + segmentLength >= cap)
                {
                    return cap;
                }
                remaining -= cost;
                queued += segmentLength;
            }
            return queued;
        }

        private static BigDouble SegmentCost(
            BigDouble count, BigDouble first, BigDouble slope)
        {
            if (!(count > 0))
            {
                return BigDouble.Zero;
            }
            if (slope == 0)
            {
                return count * first;
            }
            return BigDouble.sumArithmeticSeries(
                count, first, slope, BigDouble.Zero);
        }

        private static BigDouble ClampAffordable(
            ResearchSO research, BigDouble startLevel, BigDouble cap, BigDouble candidate)
        {
            if (BigDouble.IsNaN(candidate))
            {
                return BigDouble.Zero;
            }
            candidate = BigDouble.Min(BigDouble.Max(candidate, BigDouble.Zero), cap);
            if (candidate <= 0)
            {
                return BigDouble.Zero;
            }
            if (BigDouble.IsInfinity(candidate))
            {
                return candidate;
            }
            if (!IsResearchCostAffordable(research, startLevel, candidate))
            {
                BigDouble probe = candidate;
                for (int i = 0; i < 8 && probe > 0; i++)
                {
                    ResourceCostList cost = GetBatchDevelopmentCostBig(
                        research, startLevel, probe);
                    BigDouble ratio = GetCostAffordabilityRatio(cost);
                    if (!(ratio > 1))
                    {
                        break;
                    }
                    BigDouble reduced = BigDouble.IsInfinity(ratio) || BigDouble.IsNaN(ratio)
                        ? probe - BigDouble.One
                        : (probe / ratio).floor();
                    if (!(reduced < probe))
                    {
                        reduced = probe - BigDouble.One;
                    }
                    probe = BigDouble.Max(reduced, BigDouble.Zero);
                }
                if (probe > 0 && !IsResearchCostAffordable(research, startLevel, probe))
                {
                    probe = BigDouble.Max(probe - BigDouble.One, BigDouble.Zero);
                }
                candidate = probe;
            }
            for (int i = 0; i < 4 && candidate < cap; i++)
            {
                BigDouble next = candidate + BigDouble.One;
                if (!IsResearchCostAffordable(research, startLevel, next))
                {
                    break;
                }
                candidate = next;
            }
            return candidate;
        }

        private static Dictionary<ResourceSO, BigDouble> GetBatchCostTotals(
            ResourceCostList cost)
        {
            var totals = new Dictionary<ResourceSO, BigDouble>();
            if (cost == null || cost.costs == null)
            {
                return totals;
            }
            foreach (ResourceTuple tuple in cost.costs)
            {
                if (tuple.resource == null)
                {
                    continue;
                }
                BigDouble value = BigDoubleBridge.ToNew(tuple.GetValue());
                if (!(value > 0))
                {
                    continue;
                }
                if (totals.TryGetValue(tuple.resource, out BigDouble existing))
                {
                    totals[tuple.resource] = existing + value;
                }
                else
                {
                    totals[tuple.resource] = value;
                }
            }
            return totals;
        }

        private static bool IsResearchCostAffordable(
            ResearchSO research, BigDouble startLevel, BigDouble count)
        {
            ResourceCostList cost = GetBatchDevelopmentCostBig(research, startLevel, count);
            foreach (KeyValuePair<ResourceSO, BigDouble> pair in GetBatchCostTotals(cost))
            {
                ResourceSO resource = pair.Key;
                BigDouble rawCost = pair.Value;
                if (resource.bandwidthResource)
                {
                    BigDouble missing = BigDoubleBridge.ToNew(resource.GetMissing());
                    if (!(missing >= rawCost))
                    {
                        return false;
                    }
                }
                else
                {
                    BigDouble quality = BigDoubleBridge.ToNew(resource.quality.AsPercent());
                    if (!(quality > 0))
                    {
                        return false;
                    }
                    BigDouble trueSpend = rawCost / quality;
                    BigDouble quantity = BigDoubleBridge.ToNew(resource.quantity);
                    if (!(quantity >= trueSpend))
                    {
                        return false;
                    }
                }
            }
            return true;
        }

        private static BigDouble GetCostAffordabilityRatio(ResourceCostList cost)
        {
            BigDouble ratio = BigDouble.One;
            foreach (KeyValuePair<ResourceSO, BigDouble> pair in GetBatchCostTotals(cost))
            {
                ResourceSO resource = pair.Key;
                BigDouble rawCost = pair.Value;
                BigDouble spend;
                BigDouble available;
                if (resource.bandwidthResource)
                {
                    spend = rawCost;
                    available = BigDoubleBridge.ToNew(resource.GetMissing());
                }
                else
                {
                    BigDouble quality = BigDoubleBridge.ToNew(resource.quality.AsPercent());
                    if (!(quality > 0))
                    {
                        return BigDouble.PositiveInfinity;
                    }
                    spend = rawCost / quality;
                    available = BigDoubleBridge.ToNew(resource.quantity);
                }
                if (!(available > 0) || BigDouble.IsNaN(available))
                {
                    return BigDouble.PositiveInfinity;
                }
                BigDouble resourceRatio = spend / available;
                if (BigDouble.IsNaN(resourceRatio))
                {
                    return BigDouble.PositiveInfinity;
                }
                ratio = BigDouble.Max(ratio, resourceRatio);
            }
            return ratio;
        }

        private static BigDouble GetCostValue(ResourceCostList list, ResourceSO resource)
        {
            BigDouble total = BigDouble.Zero;
            foreach (ResourceTuple cost in list.costs)
            {
                if (ReferenceEquals(cost.resource, resource))
                {
                    total += BigDoubleBridge.ToNew(cost.GetValue());
                }
            }
            return total;
        }

        private static BigDouble GetWedgeMaxCount(
            ResearchSO research, BigDouble startLevel, BigDouble cap)
        {
            BigDouble min = cap;
            foreach (ResourceCostWedge wedge in research.researchCostWedges)
            {
                if (wedge == null || wedge.costList == null || wedge.costList.costs.Count == 0)
                {
                    continue;
                }

                ResearchSO_CostModel wedgeModel = ResearchSO_CostModel.Create(
                    wedge.perLevelMod, research.GetName() + " wedge");
                if (wedgeModel == null)
                {
                    return BigDouble.Zero;
                }

                BigDouble wedgeCap = cap;
                if (wedge.HasMax())
                {
                    wedgeCap = BigDouble.Min(
                        wedgeCap, BigDouble.Max(wedge.untilLevel - startLevel, BigDouble.Zero));
                    if (!(wedgeCap > 0))
                    {
                        continue;
                    }
                }

                foreach (ResourceTuple cost in wedge.costList.costs)
                {
                    if (cost.resource == null)
                    {
                        continue;
                    }
                    if (cost.GetValue() <= 0 && !wedgeModel.AccruesFromZero)
                    {
                        continue;
                    }

                    BigDouble available;
                    BigDouble priceStart;
                    if (cost.resource.bandwidthResource)
                    {
                        available = BigDoubleBridge.ToNew(cost.resource.GetMissing());
                        priceStart = BigDoubleBridge.ToNew(cost.GetValue());
                    }
                    else
                    {
                        available = BigDoubleBridge.ToNew(cost.resource.quantity);
                        priceStart = BigDoubleBridge.ToNew(cost.resource.GetTrueSpend(cost.GetValue()));
                    }

                    if (!(available > 0))
                    {
                        return BigDouble.Zero;
                    }

                    min = BigDouble.Min(
                        min,
                        wedgeModel.MaxCount(priceStart, startLevel, available, wedgeCap));
                    if (!(min > 0))
                    {
                        return BigDouble.Zero;
                    }
                }
            }
            return BigDouble.Max(min, BigDouble.Zero);
        }

        private static ResourceCostList GetZeroCostList(ResearchSO research)
        {
            ResourceCostList total = new ResourceCostList();
            if (research.researchCost != null && research.researchCost.costs.Count > 0)
            {
                total = new ResourceCostList(
                    research.researchCost.costs.Select(cost => cost.NewValue(BigDouble.Zero)));
            }

            if (research.researchCostWedges != null)
            {
                foreach (ResourceCostWedge wedge in research.researchCostWedges)
                {
                    if (wedge == null || wedge.costList == null || wedge.costList.costs.Count == 0)
                    {
                        continue;
                    }
                    total = total.Add(new ResourceCostList(
                        wedge.costList.costs.Select(cost => cost.NewValue(BigDouble.Zero))));
                }
            }
            return total;
        }

        public static ResourceCostList GetBatchDevelopmentCostBig(
            ResearchSO research, BigDouble startLevel, BigDouble count)
        {
            if (research == null)
            {
                return new ResourceCostList();
            }
            if (count <= 0)
            {
                return GetZeroCostList(research);
            }

            ResourceCostList total = new ResourceCostList();
            ResearchSO_CostModel model = GetResearchSO_CostModel(research);
            if (model == null)
            {
                return GetZeroCostList(research);
            }

            if (research.researchCost != null && research.researchCost.costs.Count > 0)
            {
                total = total.Add(new ResourceCostList(research.researchCost.costs.Select(
                    cost => cost.NewValue(model.Sum(cost.GetValue(), startLevel, count)))));
            }

            if (research.researchCostWedges != null)
            {
                foreach (ResourceCostWedge wedge in research.researchCostWedges)
                {
                    if (wedge == null || wedge.costList == null || wedge.costList.costs.Count == 0)
                    {
                        continue;
                    }

                    ResearchSO_CostModel wedgeModel = ResearchSO_CostModel.Create(
                        wedge.perLevelMod, research.GetName() + " wedge");
                    if (wedgeModel == null)
                    {
                        continue;
                    }

                    BigDouble lowActive;
                    BigDouble activeCount;
                    if (wedge.HasMax())
                    {
                        BigDouble highActive = GetWedgeActiveLevel(wedge, startLevel + count);
                        lowActive = GetWedgeActiveLevel(wedge, startLevel);
                        if (!(highActive > lowActive))
                        {
                            continue;
                        }
                        activeCount = highActive - lowActive;
                    }
                    else
                    {
                        lowActive = startLevel > 0 ? startLevel : BigDouble.Zero;
                        activeCount = count;
                    }

                    total = total.Add(new ResourceCostList(wedge.costList.costs.Select(cost =>
                    {
                        BigDouble value = BigDoubleBridge.ToNew(cost.GetValue());
                        return cost.NewValue(
                            wedgeModel.Sum(value, lowActive, activeCount));
                    })));
                }
            }

            return total;
        }

        private static BigDouble GetWedgeActiveLevel(ResourceCostWedge wedge, BigDouble level)
        {
            if (level <= 0)
            {
                return BigDouble.Zero;
            }
            return wedge.HasMax()
                ? BigDouble.Min(level, wedge.untilLevel)
                : level;
        }

        public static ResourceCostList GetDevelopmentCostAtLevelBig(
            ResearchSO research, BigDouble level)
        {
            if (research == null)
            {
                return new ResourceCostList();
            }

            BigDouble start = level - BigDouble.One;
            return GetBatchDevelopmentCostBig(research, start, BigDouble.One);
        }
        public static BigDouble GetDevelopmentCostLevelBig(ResearchSO research)
        {
            if (research == null)
            {
                return BigDouble.Zero;
            }
            if (!research.IsLinkedResearch())
            {
                return ResearchSO_LevelHelpers.GetPurchasedLevels(research);
            }

            BigDouble total = BigDouble.Zero;
            int linkedCostTypes = 0;
            foreach (ResearchTypeSO type in research.GetLinkedResearchTypes())
            {
                if (type != null && type.linkedDevelopCost)
                {
                    total = ResearchSO_LevelHelpers.Add(
                        total, ResearchTypeSO_LevelHelpers.GetTotalDevelopingLevel(type));
                    linkedCostTypes++;
                }
            }
            return linkedCostTypes > 0
                ? total
                : ResearchSO_LevelHelpers.GetPurchasedLevels(research);
        }

        public static ResourceCostList GetDevelopmentCostBig(ResearchSO research)
        {
            if (research == null)
            {
                return new ResourceCostList();
            }

            return GetDevelopmentCostAtLevelBig(
                research, ResearchSO_LevelHelpers.GetQueuedPurchasedLevel(research) + BigDouble.One);
        }

        public static BigDouble RequireAdjustLevelBig(ResearchSO research, BigDouble level)
        {
            if (research == null)
            {
                return level;
            }
            return BigDoubleBridge.ToNew(
                research.GetRequirementLevelMod().Adjust(BigDoubleBridge.ToOld(level)));
        }

        private static bool TryInvertRequirementLevel(
            ResearchSO research, BigDouble requirementLevel, out BigDouble level)
        {
            level = requirementLevel;
            if (research == null)
            {
                return true;
            }

            List<ValueModifier> modifiers = research.GetRequirementLevelMod()
                .GetAllModifiers()
                .Where(modifier => !ReferenceEquals(modifier, null) && !modifier.IsEmpty())
                .ToList();
            for (int i = modifiers.Count - 1; i >= 0; i--)
            {
                ValueModifier modifier = modifiers[i];
                BigDouble value = BigDoubleBridge.ToNew(modifier.GetRealAdjust());
                switch (modifier.type)
                {
                    case ValueModifier.ValueModifierType.Raw:
                        level -= value;
                        break;

                    case ValueModifier.ValueModifierType.MultiDiminishing:
                        level /= BigDouble.One + value;
                        break;

                    case ValueModifier.ValueModifierType.MultiStacking:
                        if (value == 0)
                        {
                            return false;
                        }
                        level /= value;
                        break;

                    case ValueModifier.ValueModifierType.Reduction:
                        level *= BigDouble.One + value;
                        break;

                    case ValueModifier.ValueModifierType.Exponent:
                        if (value == 0 || value == 1)
                        {
                            if (value == 0)
                            {
                                return false;
                            }
                            continue;
                        }
                        level = level.pow(BigDouble.One / value);
                        break;

                    default:
                        return false;
                }
            }
            return !BigDouble.IsNaN(level);
        }

        public static BigDouble GetRequirementExclusiveMax(ResearchSO research, BigDouble startLevel)
        {
            Prerequisites.Container container = research?.levelPrerequisites;
            if (container == null
                || container.prerequisites == null
                || container.prerequisites.Count == 0)
            {
                return BigDouble.PositiveInfinity;
            }

            BigDouble maxRequirementLevel = BigDouble.PositiveInfinity;
            foreach (IRequirementCondition prerequisite in container.prerequisites)
            {
                BigDouble requirementCap = GetRequirementCapForCondition(prerequisite, startLevel);
                maxRequirementLevel = BigDouble.Min(maxRequirementLevel, requirementCap);
                if (maxRequirementLevel <= 0)
                {
                    return BigDouble.Zero;
                }
            }

            if (maxRequirementLevel >= BigDouble.PositiveInfinity)
            {
                return BigDouble.PositiveInfinity;
            }

            if (!TryInvertRequirementLevel(research, maxRequirementLevel, out BigDouble level))
            {
                return BigDouble.Zero;
            }
            return BigDouble.Max(level.floor() + BigDouble.One, BigDouble.Zero);
        }

        private static BigDouble GetRequirementCapForCondition(
            IRequirementCondition prerequisite, BigDouble startLevel)
        {
            if (prerequisite is OrRequirement orRequirement)
            {
                if (orRequirement.orConditions == null || orRequirement.orConditions.Count == 0)
                {
                    return BigDouble.Zero;
                }

                BigDouble best = BigDouble.Zero;
                foreach (IRequirementCondition child in orRequirement.orConditions)
                {
                    best = BigDouble.Max(best, GetRequirementCapForCondition(child, startLevel));
                    if (best >= BigDouble.PositiveInfinity)
                    {
                        return BigDouble.PositiveInfinity;
                    }
                }
                return best;
            }

            if (prerequisite is AndRequirement andRequirement)
            {
                if (andRequirement.andConditions == null || andRequirement.andConditions.Count == 0)
                {
                    return BigDouble.PositiveInfinity;
                }

                BigDouble best = BigDouble.PositiveInfinity;
                foreach (IRequirementCondition child in andRequirement.andConditions)
                {
                    best = BigDouble.Min(best, GetRequirementCapForCondition(child, startLevel));
                    if (best <= 0)
                    {
                        return BigDouble.Zero;
                    }
                }
                return best;
            }

            if (prerequisite is ResearchRequirement researchRequirement)
            {
                return GetResearchRequirementCap(researchRequirement);
            }

            if (prerequisite is ResearchTypeRequirement typeRequirement)
            {
                BigDouble stat = GetResearchTypeStat(typeRequirement);
                return InvertLeveledValue(
                    typeRequirement.value, BigDouble.Max(stat, BigDouble.Zero) + 0.499999999);
            }

            long fallbackLevel = ClampToLong(BigDouble.Max(startLevel, BigDouble.Zero));
            return prerequisite.IsValid(new ConditionInfo(fallbackLevel))
                ? BigDouble.PositiveInfinity
                : BigDouble.Zero;
        }

        private static BigDouble GetResearchRequirementCap(ResearchRequirement requirement)
        {
            if (requirement.item == null)
            {
                return BigDouble.Zero;
            }

            BigDouble itemLevel = ResearchSO_LevelHelpers.GetLevel(requirement.item);
            switch (requirement.reqType)
            {
                case UpgradeRequirementType.OneLevel:
                    return itemLevel > 0 ? BigDouble.PositiveInfinity : BigDouble.Zero;

                case UpgradeRequirementType.MaxLevel:
                    return itemLevel >= requirement.item.maxLevel
                        ? BigDouble.PositiveInfinity
                        : BigDouble.Zero;

                case UpgradeRequirementType.AtLeast:
                    return InvertLeveledValue(
                        requirement.value, BigDouble.Max(itemLevel, BigDouble.Zero) + 0.499999999);

                case UpgradeRequirementType.Visible:
                    return requirement.item.IsVisible() ? BigDouble.PositiveInfinity : BigDouble.Zero;

                default:
                    return BigDouble.Zero;
            }
        }

        private static BigDouble GetResearchTypeStat(ResearchTypeRequirement requirement)
        {
            if (requirement.item == null)
            {
                return BigDouble.Zero;
            }

            return requirement.reqType switch
            {
                ResearchTypeRequirementType.PeakLevel
                    => ResearchTypeSO_LevelHelpers.GetPeakLevel(requirement.item),
                ResearchTypeRequirementType.TotalLevel
                    => ResearchTypeSO_LevelHelpers.GetTotalLevel(requirement.item),
                ResearchTypeRequirementType.InvestmentLevel
                    => ResearchTypeSO_LevelHelpers.GetCurrentInvestmentLevel(requirement.item),
                ResearchTypeRequirementType.TotalPurchasedLevel
                    => ResearchTypeSO_LevelHelpers.GetTotalPurchasedLevel(requirement.item),
                _ => BigDouble.Zero
            };
        }

        public static BigDouble GetLeveledValueBig(LeveledValue value, BigDouble level)
        {
            if (value == null)
            {
                return BigDouble.Zero;
            }
            try
            {
                if (level <= 0)
                {
                    return BigDoubleBridge.ToNew(value.baseValue);
                }
                if (value.modPerLevel.IsEmpty())
                {
                    return BigDoubleBridge.ToNew(
                        value.perLevel.MultiplyScalar(BigDoubleBridge.ToOld(level))
                            .Adjust(value.baseValue));
                }
                return BigDoubleBridge.ToNew(
                    value.modPerLevel
                        .SumSequenceAdjust(value.perLevel, BigDoubleBridge.ToOld(level - BigDouble.One))
                        .Adjust(value.baseValue));
            }
            catch
            {
                return BigDouble.Zero;
            }
        }

        private static BigDouble InvertLeveledValue(LeveledValue value, BigDouble target)
        {
            if (value == null)
            {
                return BigDouble.PositiveInfinity;
            }

            BigDouble baseline = BigDoubleBridge.ToNew(value.baseValue);
            if (target < baseline || BigDouble.IsNaN(target))
            {
                return BigDouble.Zero;
            }

            if (ReferenceEquals(value.perLevel, null) || value.perLevel.IsEmpty())
            {
                return BigDouble.PositiveInfinity;
            }

            BigDouble perLevel = BigDoubleBridge.ToNew(value.perLevel.GetRealAdjust());
            if (ReferenceEquals(value.modPerLevel, null) || value.modPerLevel.IsEmpty())
            {
                switch (value.perLevel.type)
                {
                    case ValueModifier.ValueModifierType.Raw:
                        return perLevel > 0
                            ? BigDouble.Max(BigDouble.Zero, (target - baseline) / perLevel)
                            : BigDouble.PositiveInfinity;

                    case ValueModifier.ValueModifierType.MultiDiminishing:
                        if (!(perLevel > 0) || !(baseline > 0))
                        {
                            return BigDouble.PositiveInfinity;
                        }
                        return BigDouble.Max(
                            BigDouble.Zero, (target / baseline - BigDouble.One) / perLevel);

                    case ValueModifier.ValueModifierType.MultiStacking:
                        if (!(perLevel > 1) || !(baseline > 0))
                        {
                            return BigDouble.PositiveInfinity;
                        }
                        return BigDouble.Max(
                            BigDouble.Zero, (target / baseline).log(perLevel));

                    case ValueModifier.ValueModifierType.Reduction:
                        if (!(perLevel > 0) || !(target > 0))
                        {
                            return BigDouble.PositiveInfinity;
                        }
                        return BigDouble.Max(
                            BigDouble.Zero, (baseline / target - BigDouble.One) / perLevel);

                    default:
                        return BigDouble.Zero;
                }
            }

            BigDouble modPerLevel = BigDoubleBridge.ToNew(value.modPerLevel.GetRealAdjust());
            if (value.modPerLevel.type == ValueModifier.ValueModifierType.Raw
                || value.modPerLevel.type == ValueModifier.ValueModifierType.MultiDiminishing)
            {
                BigDouble add = value.modPerLevel.type == ValueModifier.ValueModifierType.Raw
                    ? modPerLevel
                    : perLevel * modPerLevel;
                BigDouble sumTarget = value.perLevel.type switch
                {
                    ValueModifier.ValueModifierType.Raw => target - baseline,
                    ValueModifier.ValueModifierType.MultiDiminishing
                        => target / baseline - BigDouble.One,
                    _ => BigDouble.NaN
                };
                if (BigDouble.IsNaN(sumTarget))
                {
                    return BigDouble.Zero;
                }
                return SolveQuadratic(add / 2, perLevel - add / 2, sumTarget);
            }

            if (value.modPerLevel.type == ValueModifier.ValueModifierType.MultiStacking)
            {
                BigDouble sumTarget = value.perLevel.type switch
                {
                    ValueModifier.ValueModifierType.Raw => target - baseline,
                    ValueModifier.ValueModifierType.MultiDiminishing
                        => target / baseline - BigDouble.One,
                    _ => BigDouble.NaN
                };
                if (BigDouble.IsNaN(sumTarget) || !(perLevel > 0) || modPerLevel == 1)
                {
                    return BigDouble.Zero;
                }
                BigDouble inside = BigDouble.One
                    + sumTarget * (modPerLevel - BigDouble.One) / perLevel;
                if (!(inside > 0) || !(modPerLevel > 1))
                {
                    return BigDouble.PositiveInfinity;
                }
                return BigDouble.Max(BigDouble.Zero, inside.log(modPerLevel));
            }

            return BigDouble.Zero;
        }

        private static BigDouble SolveQuadratic(BigDouble a, BigDouble b, BigDouble c)
        {
            if (a == 0)
            {
                return b > 0
                    ? BigDouble.Max(BigDouble.Zero, c / b)
                    : BigDouble.PositiveInfinity;
            }
            if (!(a > 0))
            {
                return BigDouble.PositiveInfinity;
            }

            BigDouble discriminant = b * b + 4 * a * c;
            if (discriminant < 0)
            {
                return BigDouble.Zero;
            }
            return BigDouble.Max(BigDouble.Zero, (-b + BigDouble.Sqrt(discriminant)) / (2 * a));
        }

        public static BigDouble GetMaxWithinDevelopRange(
            ResearchSO research, BigDouble startLevel, BigDouble cap)
        {
            if (research == null || cap <= 0)
            {
                return BigDouble.Zero;
            }

            BigDouble rangeU = GetRangeExclusiveMax(research);
            BigDouble requirementU = GetRequirementExclusiveMax(research, startLevel);
            BigDouble exclusiveMax = BigDouble.Min(rangeU, requirementU);
            if (exclusiveMax >= BigDouble.PositiveInfinity)
            {
                return cap;
            }
            return BigDouble.Min(
                BigDoubleMath.SubtractOrKeep(exclusiveMax, startLevel), cap);
        }

        private static BigDouble GetRangeExclusiveMax(ResearchSO research)
        {
            BigDouble leeway = ResearchSO_LevelHelpers.GetLeewayPoints(research);
            BigDouble artificial = ResearchSO_LevelHelpers.HasArtificialMaxLevel(research)
                ? ResearchSO_LevelHelpers.GetArtificialMaxLevel(research)
                : BigDouble.PositiveInfinity;

            BigDouble researchCurrent = ResearchSO_LevelHelpers.GetCurrentInvestmentLevel(research);
            BigDouble maxInvestment = BigDouble.PositiveInfinity;
            foreach (ResearchTypeSO type in research.researchTypes)
            {
                if (type == null || !ResearchTypeSO_LevelHelpers.HasMaxInvestmentLevel(type))
                {
                    continue;
                }
                BigDouble typeBound = BigDoubleMath.SubtractOrKeep(
                    ResearchSO_LevelHelpers.Add(
                        ResearchTypeSO_LevelHelpers.GetMaxInvestmentLevel(type),
                        researchCurrent),
                    ResearchTypeSO_LevelHelpers.GetCurrentInvestmentLevel(type));
                maxInvestment = BigDouble.Min(maxInvestment, typeBound);
            }

            BigDouble bound = BigDouble.Min(artificial, maxInvestment);
            if (bound >= BigDouble.PositiveInfinity)
            {
                return BigDouble.PositiveInfinity;
            }
            return BigDouble.Max(leeway, bound);
        }

        public static bool MeetsLevelRequirementsAt(ResearchSO research, BigDouble level)
        {
            if (research == null)
            {
                return true;
            }

            BigDouble requirementLevel = RequireAdjustLevelBig(research, level);
            if (requirementLevel < 0)
            {
                return true;
            }

            Prerequisites.Container container = research.levelPrerequisites;
            if (container == null
                || container.prerequisites == null
                || container.prerequisites.Count == 0)
            {
                return true;
            }

            long levelArgument = ClampToLong(requirementLevel);
            foreach (IRequirementCondition prerequisite in container.prerequisites)
            {
                if (prerequisite is ResearchRequirement researchRequirement)
                {
                    BigDouble itemLevel = ResearchSO_LevelHelpers.GetLevel(researchRequirement.item);
                    switch (researchRequirement.reqType)
                    {
                        case UpgradeRequirementType.OneLevel:
                            if (!(itemLevel > 0))
                            {
                                return false;
                            }
                            break;

                        case UpgradeRequirementType.MaxLevel:
                            if (researchRequirement.item == null
                                || !(itemLevel >= researchRequirement.item.maxLevel))
                            {
                                return false;
                            }
                            break;

                        case UpgradeRequirementType.AtLeast:
                            if (BigDouble.Round(GetLeveledValueBig(
                                    researchRequirement.value, requirementLevel)) > itemLevel)
                            {
                                return false;
                            }
                            break;

                        case UpgradeRequirementType.Visible:
                            if (researchRequirement.item == null
                                || !researchRequirement.item.IsVisible())
                            {
                                return false;
                            }
                            break;
                    }
                }
                else if (prerequisite is ResearchTypeRequirement typeRequirement)
                {
                    BigDouble stat = GetResearchTypeStat(typeRequirement);
                    if (BigDouble.Round(GetLeveledValueBig(
                            typeRequirement.value, requirementLevel)) > stat)
                    {
                        return false;
                    }
                }
                else if (!prerequisite.IsValid(new ConditionInfo(levelArgument)))
                {
                    return false;
                }
            }
            return true;
        }

        public static bool IsWithinDevelopRangeAt(ResearchSO research, BigDouble level)
        {
            if (research == null || !MeetsLevelRequirementsAt(research, level))
            {
                return false;
            }

            BigDouble leeway = ResearchSO_LevelHelpers.GetLeewayPoints(research);
            if (level < leeway)
            {
                return true;
            }

            if (ResearchSO_LevelHelpers.HasArtificialMaxLevel(research)
                && !(level < ResearchSO_LevelHelpers.GetArtificialMaxLevel(research)))
            {
                return false;
            }

            return IsBelowMaxInvestmentLevelAt(research, level);
        }

        public static bool IsBelowMaxInvestmentLevelAt(ResearchSO research, BigDouble level)
        {
            if (research == null)
            {
                return false;
            }

            BigDouble currentInvestment = ResearchSO_LevelHelpers.GetCurrentInvestmentLevel(research);
            BigDouble extra = level - currentInvestment;
            foreach (ResearchTypeSO type in research.researchTypes)
            {
                if (type == null || !ResearchTypeSO_LevelHelpers.HasMaxInvestmentLevel(type))
                {
                    continue;
                }

                BigDouble typeCurrent = ResearchTypeSO_LevelHelpers.GetCurrentInvestmentLevel(type);
                if (!(typeCurrent + extra < ResearchTypeSO_LevelHelpers.GetMaxInvestmentLevel(type)))
                {
                    return false;
                }
            }
            return true;
        }

        private static long ClampToLong(BigDouble value)
        {
            if (BigDouble.IsNaN(value))
            {
                return 0L;
            }
            return value.ToLong();
        }
    }

    [HarmonyPatch(typeof(ResearchSO), nameof(ResearchSO.Initialize))]
    internal static class ResearchSO_Initialize
    {
        [HarmonyPostfix]
        private static void Postfix(ResearchSO __instance)
        {
            ResearchSO_LevelHelpers.SyncMirrors(__instance);
        }
    }

    [HarmonyPatch(typeof(ResearchSO), nameof(ResearchSO.QueueDevelopment))]
    internal static class ResearchSO_QueueDevelopment
    {
        [HarmonyPrefix]
        private static bool Prefix(ResearchSO __instance)
        {
            long start = Stopwatch.GetTimestamp();
            int selection = MultiBuy_Helpers.Selection;
            BigDouble startLevel = ResearchSO_LevelHelpers.Add(
                ResearchSO_LevelHelpers.GetPurchasedLevels(__instance),
                ResearchSO_LevelHelpers.GetQueuedLevels(__instance));
            BigDouble levelCap = ResearchSO_Helpers.GetQueueLevelCap(__instance, startLevel);

            if (!(levelCap > 0))
            {
                MultiBuy_Helpers.Record("Research.QueueDevelopment", selection, 0, start);
                return false;
            }

            BigDouble countToQueue = ResearchSO_Helpers.GetQueueCount(
                __instance, startLevel, levelCap);
            if (countToQueue > 0)
            {
                ResearchSO_LevelHelpers.AddQueuedLevels(__instance, countToQueue);
                __instance.ApplyResearchCost();
                if (!__instance.isDeveloping)
                {
                    __instance.Develop();
                }
            }

            MultiBuy_Helpers.Record(
                "Research.QueueDevelopment",
                selection,
                countToQueue.ToInt(),
                start);
            return false;
        }
    }

    [HarmonyPatch(typeof(ResearchSO), nameof(ResearchSO.Develop))]
    internal static class ResearchSO_Develop
    {
        [HarmonyPrefix]
        private static bool Prefix(ResearchSO __instance)
        {
            ResearchSO_Helpers.EnsureFillList(__instance);
            __instance.ComputeLinkedDifficulty();
            __instance.isActive = true;
            __instance.isDeveloping = true;

            BigDouble queued = ResearchSO_LevelHelpers.GetQueuedLevelsRaw(__instance);
            ResearchSO_LevelHelpers.SetQueuedLevels(
                __instance, BigDoubleMath.SubtractOrKeep(queued, BigDouble.One));

            __instance.ApplyResearchCost();
            __instance.RecalculateTypeLevels();
            __instance.resourceFillList.SetupDrain(__instance.GetGuid(), __instance.GetRequiredTime());
            foreach (ResearchTypeSO type in __instance.GetLinkedResearchTypes())
            {
                type.UpdateResearchLevel();
            }
            GlobalVariables.GetResearchDevelopSfx().Play();
            return false;
        }
    }

    [HarmonyPatch(typeof(ResearchSO), "SetLevel", [typeof(int)])]
    public static class ResearchSO_SetLevel
    {
        [HarmonyPrefix]
        public static bool Prefix(ResearchSO __instance, ref int levelN)
        {
            ResearchSO_Helpers.EnsureFillList(__instance);
            BigDouble target;
            BigDouble queued = ResearchSO_LevelHelpers.GetQueuedLevelsRaw(__instance);
            if (queued > 0)
            {
                target = ResearchSO_LevelHelpers.Add(
                    ResearchSO_LevelHelpers.Add(
                        ResearchSO_LevelHelpers.GetPurchasedLevels(__instance), queued),
                    BigDouble.One);
            }
            else if (levelN < 0)
            {
                target = ResearchSO_LevelHelpers.Add(
                    ResearchSO_LevelHelpers.GetPurchasedLevels(__instance), BigDouble.One);
            }
            else
            {
                target = levelN;
            }

            ResearchSO_LevelHelpers.SetLevel(__instance, target);
            ResearchSO_LevelHelpers.SetQueuedLevels(__instance, BigDouble.Zero);
            levelN = ResearchSO_LevelHelpers.GetPurchasedLevels(__instance).ToInt();
            return true;
        }
    }

    [HarmonyPatch(typeof(ResearchSO), nameof(ResearchSO.ApplyResearchCost))]
    internal static class ResearchSO_ApplyResearchCost
    {
        [HarmonyPrefix]
        private static bool Prefix(ResearchSO __instance)
        {
            BigDouble queuedPurchasedLevel = BigDouble.Max(
                ResearchSO_LevelHelpers.GetQueuedPurchasedLevel(__instance), BigDouble.Zero);
            ResearchSO_Helpers.GetBatchDevelopmentCostBig(
                    __instance, BigDouble.Zero, queuedPurchasedLevel)
                .PerformUsage(__instance.GetGuid());
            return false;
        }
    }

    [HarmonyPatch(typeof(ResearchSO), nameof(ResearchSO.GetDevelopmentCost))]
    internal static class ResearchSO_GetDevelopmentCost
    {
        [HarmonyPrefix]
        private static bool Prefix(ResearchSO __instance, ref ResourceCostList __result)
        {
            __result = ResearchSO_Helpers.GetDevelopmentCostBig(__instance);
            return false;
        }
    }

    [HarmonyPatch(typeof(ResearchSO), nameof(ResearchSO.GetDevelopmentCostAtLevel))]
    internal static class ResearchSO_GetDevelopmentCostAtLevel
    {
        [HarmonyPrefix]
        private static bool Prefix(
            ResearchSO __instance, int levelN, ref ResourceCostList __result)
        {
            __result = ResearchSO_Helpers.GetDevelopmentCostAtLevelBig(__instance, levelN);
            return false;
        }
    }

    [HarmonyPatch(typeof(ResearchSO), nameof(ResearchSO.GetDevelopCostObservers))]
    internal static class ResearchSO_GetDevelopCostObservers
    {
        [HarmonyPostfix]
        private static IEnumerable<IPassiveObservable> Postfix(
            IEnumerable<IPassiveObservable> __result, ResearchSO __instance)
        {
            foreach (IPassiveObservable observer in __result)
            {
                yield return observer;
            }

            yield return new ObservingProperty<BigDouble>(
                () => ResearchSO_LevelHelpers.GetPurchasedLevels(__instance));
            yield return new ObservingProperty<BigDouble>(
                () => ResearchSO_LevelHelpers.GetQueuedLevels(__instance));
            foreach (ResearchTypeSO type in __instance.GetLinkedResearchTypes())
            {
                ResearchTypeSO captured = type;
                if (captured != null)
                {
                    yield return new ObservingProperty<BigDouble>(
                        () => ResearchTypeSO_LevelHelpers.GetTotalDevelopingLevel(captured));
                }
            }
        }
    }

    [HarmonyPatch(typeof(ResearchSO), nameof(ResearchSO.CancelDevelopment))]
    internal static class ResearchSO_CancelDevelopment
    {
        [HarmonyPrefix]
        private static bool Prefix(ResearchSO __instance)
        {
            if (!__instance.IsDeveloping())
            {
                return false;
            }

            __instance.isActive = false;
            __instance.isDeveloping = false;
            ResearchSO_LevelHelpers.SetQueuedLevels(__instance, BigDouble.Zero);
            __instance.ApplyResearchCost();
            __instance.RecalculateTypeLevels();
            __instance.resourceFillList.ClearInvestment();
            foreach (ResearchTypeSO type in __instance.GetLinkedResearchTypes())
            {
                type.UpdateResearchLevel();
            }
            return false;
        }
    }

    [HarmonyPatch(typeof(ResearchSO), nameof(ResearchSO.SubmitBonusLevel))]
    internal static class ResearchSO_SubmitBonusLevel
    {
        [HarmonyPrefix]
        private static bool Prefix(ResearchSO __instance)
        {
            BigDouble count = ResearchSO_Helpers.GetPlannedBonusCount(__instance);
            if (count < 1)
            {
                return false;
            }
            ResearchSO_LevelHelpers.AddSelfBonusLevels(__instance, count);
            __instance.ApplySelfBonusLevels();
            return false;
        }
    }

    [HarmonyPatch(typeof(ResearchSO), nameof(ResearchSO.ApplySelfBonusLevels))]
    internal static class ResearchSO_ApplySelfBonusLevels
    {
        [HarmonyPrefix]
        private static bool Prefix(ResearchSO __instance)
        {
            __instance.ClearBonusLevelUsage();
            __instance.bonusLevels.Remove(__instance.GetGuid());

            BigDouble selfBonus = ResearchSO_LevelHelpers.GetSelfBonusLevels(__instance);
            if (selfBonus > 0)
            {
                __instance.bonusLevels.Add(
                    ValueModifier.Raw(__instance.GetGuid(), BigDoubleBridge.ToOld(selfBonus))
                        .SetReference(__instance));
                __instance.ComputeBonusLevelUsage();
            }
            return false;
        }
    }

    [HarmonyPatch(typeof(ResearchSO), nameof(ResearchSO.ComputeBonusLevelUsage))]
    internal static class ResearchSO_ComputeBonusLevelUsage
    {
        [HarmonyPrefix]
        private static bool Prefix(ResearchSO __instance)
        {
            BigDouble remaining = ResearchSO_LevelHelpers.GetSelfBonusLevels(__instance);
            if (remaining <= 0)
            {
                return false;
            }

            foreach (ResearchTypeSO type in __instance.researchTypes)
            {
                if (type == null)
                {
                    continue;
                }

                BigDouble free = ResearchTypeSO_LevelHelpers.GetRemainingFreeBonusLevels(type);
                BigDouble used = BigDouble.Min(remaining, free);
                remaining -= used;
                type.ApplyFreeBonusLevelUsage(
                    ValueModifier.Raw(__instance.GetGuid(), BigDoubleBridge.ToOld(used))
                        .SetReference(__instance));
                if (remaining <= 0)
                {
                    break;
                }
            }
            return false;
        }
    }

    [HarmonyPatch(typeof(ResearchSO), nameof(ResearchSO.GetRequirementLevel))]
    internal static class ResearchSO_GetRequirementLevel
    {
        [HarmonyPrefix]
        private static bool Prefix(ResearchSO __instance, ref int __result)
        {
            __result = ResearchSO_Helpers.RequireAdjustLevelBig(
                __instance, ResearchSO_LevelHelpers.GetBaseLevel(__instance)).ToInt();
            return false;
        }
    }

    [HarmonyPatch(typeof(ResearchSO), nameof(ResearchSO.RequireAdjustLevel))]
    internal static class ResearchSO_RequireAdjustLevel
    {
        [HarmonyPrefix]
        private static bool Prefix(ResearchSO __instance, int lvValue, ref int __result)
        {
            __result = ResearchSO_Helpers.RequireAdjustLevelBig(__instance, lvValue).ToInt();
            return false;
        }
    }

    [HarmonyPatch(typeof(ResearchSO), nameof(ResearchSO.GetLevelRequirements))]
    internal static class ResearchSO_GetLevelRequirements
    {
        [HarmonyPrefix]
        private static bool Prefix(ResearchSO __instance, ref List<TooltipNode> __result)
        {
            BigDouble requirementLevel = ResearchSO_Helpers.RequireAdjustLevelBig(
                __instance, ResearchSO_LevelHelpers.GetBaseLevel(__instance));
            if (!(requirementLevel >= 0))
            {
                __result = new List<TooltipNode>
                {
                    GlobalVariables.GetAttribute("ResearchReqTooLow")
                        .CreateNode()
                        .SetTooltipable(__instance.GetReqToLowTooltipable())
                };
                return false;
            }

            ResearchSO_Helpers.PushRequirementLevel(requirementLevel);
            try
            {
                __result = __instance.levelPrerequisites.GetConditionNodes(
                    new ConditionInfo(requirementLevel.ToLong()));
            }
            finally
            {
                ResearchSO_Helpers.PopRequirementLevel();
            }
            return false;
        }
    }

    [HarmonyPatch(typeof(ResearchSO), nameof(ResearchSO.MeetsLevelRequirements))]
    internal static class ResearchSO_MeetsLevelRequirements
    {
        [HarmonyPrefix]
        private static bool Prefix(ResearchSO __instance, ref bool __result)
        {
            __result = ResearchSO_Helpers.MeetsLevelRequirementsAt(
                __instance, ResearchSO_LevelHelpers.GetBaseLevel(__instance));
            return false;
        }
    }

    [HarmonyPatch(typeof(ResearchSO), nameof(ResearchSO.MeetsLevelRequirementsAt))]
    internal static class ResearchSO_MeetsLevelRequirementsAt
    {
        [HarmonyPrefix]
        private static bool Prefix(ResearchSO __instance, int lvValue, ref bool __result)
        {
            __result = ResearchSO_Helpers.MeetsLevelRequirementsAt(__instance, lvValue);
            return false;
        }
    }

    [HarmonyPatch(typeof(ResearchSO), nameof(ResearchSO.GetDevelopError))]
    internal static class ResearchSO_GetDevelopError
    {
        [HarmonyPrefix]
        private static bool Prefix(ResearchSO __instance, ref string __result)
        {
            if (__instance == null)
            {
                __result = string.Empty;
                return false;
            }
            if (__instance.IsComplete())
            {
                __result = LocalizationManager.GetString("Research", 0);
                return false;
            }

            BigDouble queuedBaseLevel = ResearchSO_LevelHelpers.GetQueuedBaseLevel(__instance);
            if (!ResearchSO_Helpers.MeetsLevelRequirementsAt(__instance, queuedBaseLevel)
                || !ResearchSO_Helpers.IsWithinDevelopRangeAt(__instance, queuedBaseLevel))
            {
                __result = LocalizationManager.GetString("Research", 1);
                return false;
            }
            __result = string.Empty;
            return false;
        }
    }

    [HarmonyPatch(typeof(ResearchSO), nameof(ResearchSO.IsWithinDevelopRange))]
    internal static class ResearchSO_IsWithinDevelopRange
    {
        [HarmonyPrefix]
        private static bool Prefix(ResearchSO __instance, ref bool __result)
        {
            BigDouble level = ResearchSO_LevelHelpers.GetBaseLevel(__instance);
            if (__instance.IsComplete()
                || !ResearchSO_Helpers.MeetsLevelRequirementsAt(__instance, level)
                || !ResourceCostList_Helpers.HasEnough(
                    ResearchSO_Helpers.GetDevelopmentCostBig(__instance)))
            {
                __result = false;
                return false;
            }

            if (ResearchSO_LevelHelpers.GetLeewayPoints(__instance) <= level)
            {
                __result = !__instance.HasArtificialMaxLevel()
                    ? __instance.IsBelowMaxInvestmentLevel()
                    : false;
                return false;
            }

            __result = true;
            return false;
        }
    }

    [HarmonyPatch(typeof(ResearchSO), nameof(ResearchSO.IsWithinDevelopRangeAt))]
    internal static class ResearchSO_IsWithinDevelopRangeAt
    {
        [HarmonyPrefix]
        private static bool Prefix(ResearchSO __instance, int lvValue, ref bool __result)
        {
            __result = ResearchSO_Helpers.IsWithinDevelopRangeAt(__instance, lvValue);
            return false;
        }
    }

    [HarmonyPatch(typeof(ResearchSO), nameof(ResearchSO.StillHasLeeway))]
    internal static class ResearchSO_StillHasLeeway
    {
        [HarmonyPrefix]
        private static bool Prefix(ResearchSO __instance, ref bool __result)
        {
            __result = ResearchSO_LevelHelpers.GetLeewayPoints(__instance)
                > ResearchSO_LevelHelpers.GetQueuedBaseLevel(__instance);
            return false;
        }
    }

    [HarmonyPatch(typeof(ResearchSO), nameof(ResearchSO.StillHasLeewayAt))]
    internal static class ResearchSO_StillHasLeewayAt
    {
        [HarmonyPrefix]
        private static bool Prefix(ResearchSO __instance, int lvValue, ref bool __result)
        {
            __result = ResearchSO_LevelHelpers.GetLeewayPoints(__instance) > lvValue;
            return false;
        }
    }

    [HarmonyPatch(typeof(ResearchSO), nameof(ResearchSO.IsBelowArtificialMaxLevel))]
    internal static class ResearchSO_IsBelowArtificialMaxLevel
    {
        [HarmonyPrefix]
        private static bool Prefix(ResearchSO __instance, ref bool __result)
        {
            __result = !ResearchSO_LevelHelpers.HasArtificialMaxLevel(__instance)
                || ResearchSO_LevelHelpers.GetBaseLevel(__instance)
                    < ResearchSO_LevelHelpers.GetArtificialMaxLevel(__instance);
            return false;
        }
    }

    [HarmonyPatch(typeof(ResearchSO), nameof(ResearchSO.IsBelowArtificialMaxLevelAt))]
    internal static class ResearchSO_IsBelowArtificialMaxLevelAt
    {
        [HarmonyPrefix]
        private static bool Prefix(ResearchSO __instance, int lvValue, ref bool __result)
        {
            __result = !ResearchSO_LevelHelpers.HasArtificialMaxLevel(__instance)
                || lvValue < ResearchSO_LevelHelpers.GetArtificialMaxLevel(__instance);
            return false;
        }
    }

    [HarmonyPatch(typeof(ResearchSO), nameof(ResearchSO.IsBelowMaxInvestmentLevel))]
    internal static class ResearchSO_IsBelowMaxInvestmentLevel
    {
        [HarmonyPrefix]
        private static bool Prefix(ResearchSO __instance, ref bool __result)
        {
            BigDouble level = ResearchSO_LevelHelpers.GetBaseLevel(__instance);
            BigDouble extra = level - ResearchSO_LevelHelpers.GetCurrentInvestmentLevel(__instance);
            __result = true;
            foreach (ResearchTypeSO type in __instance.researchTypes)
            {
                if (type == null || !ResearchTypeSO_LevelHelpers.HasMaxInvestmentLevel(type))
                {
                    continue;
                }
                BigDouble typeCurrent = ResearchTypeSO_LevelHelpers.GetCurrentInvestmentLevel(type);
                if (!(typeCurrent + extra < ResearchTypeSO_LevelHelpers.GetMaxInvestmentLevel(type)))
                {
                    __result = false;
                    break;
                }
            }
            return false;
        }
    }

    [HarmonyPatch(typeof(ResearchSO), nameof(ResearchSO.IsBelowMaxInvestmentLevelAt))]
    internal static class ResearchSO_IsBelowMaxInvestmentLevelAt
    {
        [HarmonyPrefix]
        private static bool Prefix(ResearchSO __instance, int lvValue, ref bool __result)
        {
            BigDouble level = lvValue;
            BigDouble extra = level - ResearchSO_LevelHelpers.GetCurrentInvestmentLevel(__instance);
            __result = true;
            foreach (ResearchTypeSO type in __instance.researchTypes)
            {
                if (type == null || !ResearchTypeSO_LevelHelpers.HasMaxInvestmentLevel(type))
                {
                    continue;
                }
                BigDouble typeCurrent = ResearchTypeSO_LevelHelpers.GetCurrentInvestmentLevel(type);
                if (!(typeCurrent + extra < ResearchTypeSO_LevelHelpers.GetMaxInvestmentLevel(type)))
                {
                    __result = false;
                    break;
                }
            }
            return false;
        }
    }

    [HarmonyPatch(typeof(ResearchSO), nameof(ResearchSO.HasArtificialMaxLevel))]
    internal static class ResearchSO_HasArtificialMaxLevel
    {
        [HarmonyPrefix]
        private static bool Prefix(ResearchSO __instance, ref bool __result)
        {
            __result = ResearchSO_LevelHelpers.HasArtificialMaxLevel(__instance);
            return false;
        }
    }

    [HarmonyPatch(typeof(ResearchSO), nameof(ResearchSO.GetPurchasedLevels))]
    internal static class ResearchSO_GetPurchasedLevels
    {
        [HarmonyPrefix]
        private static bool Prefix(ResearchSO __instance, ref int __result)
        {
            __result = ResearchSO_LevelHelpers.GetPurchasedLevels(__instance).ToInt();
            return false;
        }
    }

    [HarmonyPatch(typeof(ResearchSO), nameof(ResearchSO.GetBaseLevel))]
    internal static class ResearchSO_GetBaseLevel
    {
        [HarmonyPrefix]
        private static bool Prefix(ResearchSO __instance, ref int __result)
        {
            __result = ResearchSO_LevelHelpers.GetBaseLevel(__instance).ToInt();
            return false;
        }
    }

    [HarmonyPatch(typeof(ResearchSO), nameof(ResearchSO.GetBonusLevels))]
    internal static class ResearchSO_GetBonusLevels
    {
        [HarmonyPrefix]
        private static bool Prefix(ResearchSO __instance, ref int __result)
        {
            __result = ResearchSO_LevelHelpers.GetBonusLevels(__instance).ToInt();
            return false;
        }
    }

    [HarmonyPatch(typeof(ResearchSO), nameof(ResearchSO.GetLevel))]
    internal static class ResearchSO_GetLevel
    {
        [HarmonyPrefix]
        private static bool Prefix(ResearchSO __instance, ref int __result)
        {
            __result = ResearchSO_LevelHelpers.GetLevel(__instance).ToInt();
            return false;
        }
    }

    [HarmonyPatch(typeof(ResearchSO), nameof(ResearchSO.GetQueuedLevels))]
    internal static class ResearchSO_GetQueuedLevels
    {
        [HarmonyPrefix]
        private static bool Prefix(ResearchSO __instance, ref int __result)
        {
            __result = ResearchSO_LevelHelpers.GetQueuedLevels(__instance).ToInt();
            return false;
        }
    }

    [HarmonyPatch(typeof(ResearchSO), nameof(ResearchSO.GetQueuedTotalLevel))]
    internal static class ResearchSO_GetQueuedTotalLevel
    {
        [HarmonyPrefix]
        private static bool Prefix(ResearchSO __instance, ref int __result)
        {
            __result = ResearchSO_LevelHelpers.GetQueuedTotalLevel(__instance).ToInt();
            return false;
        }
    }

    [HarmonyPatch(typeof(ResearchSO), nameof(ResearchSO.GetQueuedPurchasedLevel))]
    internal static class ResearchSO_GetQueuedPurchasedLevel
    {
        [HarmonyPrefix]
        private static bool Prefix(ResearchSO __instance, ref int __result)
        {
            __result = ResearchSO_LevelHelpers.GetQueuedPurchasedLevel(__instance).ToInt();
            return false;
        }
    }

    [HarmonyPatch(typeof(ResearchSO), nameof(ResearchSO.GetDevelopingLevels))]
    internal static class ResearchSO_GetDevelopingLevels
    {
        [HarmonyPrefix]
        private static bool Prefix(ResearchSO __instance, ref int __result)
        {
            __result = ResearchSO_LevelHelpers.GetDevelopingLevels(__instance).ToInt();
            return false;
        }
    }

    [HarmonyPatch(typeof(ResearchSO), nameof(ResearchSO.GetQueuedBaseLevel))]
    internal static class ResearchSO_GetQueuedBaseLevel
    {
        [HarmonyPrefix]
        private static bool Prefix(ResearchSO __instance, ref int __result)
        {
            __result = ResearchSO_LevelHelpers.GetQueuedBaseLevel(__instance).ToInt();
            return false;
        }
    }

    [HarmonyPatch(typeof(ResearchSO), nameof(ResearchSO.GetQueuedPurchasedValue))]
    internal static class ResearchSO_GetQueuedPurchasedValue
    {
        [HarmonyPrefix]
        private static bool Prefix(ResearchSO __instance, ref int __result)
        {
            __result = ResearchSO_LevelHelpers.GetQueuedPurchasedValue(__instance).ToInt();
            return false;
        }
    }

    [HarmonyPatch(typeof(ResearchSO), nameof(ResearchSO.GetQueuedBaseValue))]
    internal static class ResearchSO_GetQueuedBaseValue
    {
        [HarmonyPrefix]
        private static bool Prefix(ResearchSO __instance, ref int __result)
        {
            __result = ResearchSO_LevelHelpers.GetQueuedBaseValue(__instance).ToInt();
            return false;
        }
    }

    [HarmonyPatch(typeof(ResearchSO), nameof(ResearchSO.GetFreeBonusLevelsLeft))]
    internal static class ResearchSO_GetFreeBonusLevelsLeft
    {
        [HarmonyPrefix]
        private static bool Prefix(ResearchSO __instance, ref int __result)
        {
            __result = ResearchSO_LevelHelpers.GetMaxFreeBonusLevels(__instance).ToInt();
            return false;
        }
    }

    [HarmonyPatch(typeof(ResearchSO), nameof(ResearchSO.GetArtificialMaxLevel))]
    internal static class ResearchSO_GetArtificialMaxLevel
    {
        [HarmonyPrefix]
        private static bool Prefix(ResearchSO __instance, ref int __result)
        {
            __result = ResearchSO_LevelHelpers.GetArtificialMaxLevel(__instance).ToInt();
            return false;
        }
    }

    [HarmonyPatch(typeof(ResearchSO), nameof(ResearchSO.GetLeewayPoints))]
    internal static class ResearchSO_GetLeewayPoints
    {
        [HarmonyPrefix]
        private static bool Prefix(ResearchSO __instance, ref int __result)
        {
            __result = ResearchSO_LevelHelpers.GetLeewayPoints(__instance).ToInt();
            return false;
        }
    }

    [HarmonyPatch(typeof(ResearchSO), nameof(ResearchSO.GetCurrentInvestmentLevel))]
    internal static class ResearchSO_GetCurrentInvestmentLevel
    {
        [HarmonyPrefix]
        private static bool Prefix(ResearchSO __instance, ref int __result)
        {
            __result = ResearchSO_LevelHelpers.GetCurrentInvestmentLevel(__instance).ToInt();
            return false;
        }
    }

    [HarmonyPatch(typeof(ResearchSO), nameof(ResearchSO.GetLevelFrac))]
    internal static class ResearchSO_GetLevelFrac
    {
        [HarmonyPrefix]
        private static bool Prefix(ResearchSO __instance, ref string __result)
        {
            BigDouble baseLevel = ResearchSO_LevelHelpers.GetBaseLevel(__instance);
            if (!__instance.HasMaxLevel())
            {
                __result = Utils.BeautifyNumber(BigDoubleBridge.ToOld(baseLevel));
                return false;
            }

            __result = Utils.FractionStr(
                Utils.BeautifyNumber(BigDoubleBridge.ToOld(baseLevel)),
                __instance.hiddenLevel ? "?" : __instance.GetMaxLevel().ToString());
            return false;
        }
    }

    [HarmonyPatch(typeof(ResearchSO), nameof(ResearchSO.GetBonusLevelStr))]
    internal static class ResearchSO_GetBonusLevelStr
    {
        [HarmonyPrefix]
        private static bool Prefix(ResearchSO __instance, ref string __result)
        {
            BigDouble bonus = ResearchSO_LevelHelpers.GetBonusLevels(__instance);
            if (bonus <= 0)
            {
                __result = "";
                return false;
            }

            __result = Utils.Colorize(
                string.Format(
                    "{0}(+{1})",
                    "<space=0.1em>",
                    Utils.BeautifyNumber(BigDoubleBridge.ToOld(bonus))),
                GlobalVariables.GetPositiveColor());
            return false;
        }
    }

    [HarmonyPatch(typeof(ResearchSO), nameof(ResearchSO.GetDisplayType))]
    internal static class ResearchSO_GetDisplayType
    {
        [HarmonyPrefix]
        private static bool Prefix(ResearchSO __instance, ref string __result)
        {
            __result = "Lv " + __instance.GetLevelFrac()
                + __instance.GetBonusLevelStr() + " " + __instance.GetBaseDisplayType();
            return false;
        }
    }

    [HarmonyPatch(typeof(ResearchSO), nameof(ResearchSO.GetScalingInfo))]
    internal static class ResearchSO_GetScalingInfo
    {
        [HarmonyPrefix]
        private static bool Prefix(ResearchSO __instance, ref ScalingInfo __result)
        {
            BigDouble level = ResearchSO_LevelHelpers.GetLevel(__instance);
            __result = ScalingInfo.Basic(BigDoubleBridge.ToOld(level), __instance.GetPower())
                .SetTotalEffectLevel(BigDoubleBridge.ToOld(level));
            return false;
        }
    }

    [HarmonyPatch(typeof(ResearchSO), nameof(ResearchSO.GetNextScalingInfo))]
    internal static class ResearchSO_GetNextScalingInfo
    {
        [HarmonyPrefix]
        private static bool Prefix(ResearchSO __instance, ref ScalingInfo __result)
        {
            BigDouble level = ResearchSO_LevelHelpers.GetLevel(__instance) + BigDouble.One;
            __result = ScalingInfo.Basic(BigDoubleBridge.ToOld(level), __instance.GetPower());
            return false;
        }
    }

    [HarmonyPatch(typeof(ResearchSO), nameof(ResearchSO.GetBaseScalingInfo))]
    internal static class ResearchSO_GetBaseScalingInfo
    {
        [HarmonyPrefix]
        private static bool Prefix(ResearchSO __instance, ref ScalingInfo __result)
        {
            BigDouble level = ResearchSO_LevelHelpers.GetLevel(__instance);
            __result = ScalingInfo.Basic(BigDouble.One, __instance.GetPower())
                .SetTotalEffectLevel(BigDoubleBridge.ToOld(level));
            return false;
        }
    }

    [HarmonyPatch(typeof(ResearchSO), nameof(ResearchSO.CollectSaveData))]
    internal static class ResearchSO_CollectSaveData
    {
        [HarmonyPostfix]
        private static void Postfix(ResearchSO __instance, JsonSaveData __result)
        {
            ExperienceContainer_Helpers.WriteSaveLevel(
                __result, "level", ResearchSO_LevelHelpers.GetPurchasedLevels(__instance));
            ExperienceContainer_Helpers.WriteSaveLevel(
                __result, "queuedLevels", ResearchSO_LevelHelpers.GetQueuedLevelsRaw(__instance));
            ExperienceContainer_Helpers.WriteSaveLevel(
                __result, "selfBonusLevels", ResearchSO_LevelHelpers.GetSelfBonusLevels(__instance));
        }
    }

    [HarmonyPatch(typeof(ResearchSO), nameof(ResearchSO.LoadSaveData), new[] { typeof(JObject) })]
    internal static class ResearchSO_LoadSaveData
    {
        public sealed class Pending
        {
            public BigDouble Level;
            public BigDouble QueuedLevels;
            public BigDouble SelfBonusLevels;
            public bool HasLevel;
            public bool HasQueuedLevels;
            public bool HasSelfBonusLevels;
        }

        [HarmonyPrefix]
        private static void Prefix(JObject data, out Pending __state)
        {
            __state = ReadPending(data);
        }

        [HarmonyPostfix]
        private static void Postfix(ResearchSO __instance, Pending __state)
        {
            ApplyPending(__instance, __state);
        }

        internal static Pending ReadPending(JObject data)
        {
            Pending pending = new Pending();
            if (data == null)
            {
                return pending;
            }

            pending.HasLevel = ExperienceContainer_Helpers.TryReadSaveLevel(
                data, "level", out pending.Level);
            pending.HasQueuedLevels = ExperienceContainer_Helpers.TryReadSaveLevel(
                data, "queuedLevels", out pending.QueuedLevels);
            pending.HasSelfBonusLevels = ExperienceContainer_Helpers.TryReadSaveLevel(
                data, "selfBonusLevels", out pending.SelfBonusLevels);
            return pending;
        }

        internal static void ApplyPending(ResearchSO research, Pending pending)
        {
            if (pending == null)
            {
                ResearchSO_LevelHelpers.ReadMirrors(research);
                return;
            }

            bool applied = false;
            if (pending.HasLevel)
            {
                ResearchSO_LevelHelpers.SetLevel(research, pending.Level);
                applied = true;
            }
            if (pending.HasQueuedLevels)
            {
                ResearchSO_LevelHelpers.SetQueuedLevels(research, pending.QueuedLevels);
                applied = true;
            }
            if (pending.HasSelfBonusLevels)
            {
                ResearchSO_LevelHelpers.SetSelfBonusLevels(research, pending.SelfBonusLevels);
                applied = true;
            }
            if (!applied)
            {
                ResearchSO_LevelHelpers.ReadMirrors(research);
            }
        }
    }

    [HarmonyPatch(typeof(ResearchSO), nameof(ResearchSO.ResetData))]
    internal static class ResearchSO_ResetData
    {
        [HarmonyPostfix]
        private static void Postfix(ResearchSO __instance)
        {
            ResearchSO_LevelHelpers.ReadMirrors(__instance);
        }
    }
}
