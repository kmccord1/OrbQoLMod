using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using OrbQoLMod.Patches;
using Requirements;
using UnityEngine;

using OrbQoLMod.Helpers;

namespace OrbQoLMod.CostModels
{
    using BigDouble = BreakEternity.BigDouble;

    internal enum ScalingModelKind
    {
        Unknown,
        Constant,
        Linear,
        Geometric,
        LinearGeometric,
        GeometricReduction,
        ExponentialQuadratic,
        ExponentialQuadraticReduction,
        Quadratic
    }

    /// <summary>
    /// Exact per-level cost model for one confirmed modifier/exponent stack.
    /// Costs are expressed in the same units the game uses: the raw value returned
    /// by ValueModifierList.MultiplyScalar(level).Adjust(base), optionally rounded
    /// by the container's custom cost function.
    /// </summary>
    internal sealed class ScalingModel
    {
        private const int DirectSumLimit = 512;
        private static readonly HashSet<string> LoggedUnknown = new();
        [ThreadStatic] private static bool SuppressUnknownLog;

        private sealed class ContainerModelCache
        {
            public bool Valid;
            public ScalingModel Model;
            public ValueModifierList RequiredXpPerLevelList;
            public ValueModifier RequiredXpPerLevel;
            public BigDouble PerLevelScaling;
            public BigDouble RequiredXpBase;
            public Func<global::BigDouble, global::BigDouble> ModifyReqFunc;
            public bool ListMode;
        }

        private static readonly ConditionalWeakTable<ExperienceContainer, ContainerModelCache> ContainerModels = new();

        private readonly ScalingModelKind kind;
        private readonly BigDouble baseCost;
        private readonly BigDouble ratio;
        private readonly BigDouble slope;
        private readonly BigDouble quadratic;
        private readonly BigDouble exponent;
        private readonly BigDouble reduction;
        private readonly BigDouble roundTo;
        private readonly string name;

        private ScalingModel(
            ScalingModelKind kind,
            BigDouble baseCost,
            BigDouble ratio,
            BigDouble slope,
            BigDouble quadratic,
            BigDouble exponent,
            BigDouble reduction,
            BigDouble roundTo,
            string name)
        {
            this.kind = kind;
            this.baseCost = baseCost;
            this.ratio = ratio;
            this.slope = slope;
            this.quadratic = quadratic;
            this.exponent = exponent;
            this.reduction = reduction;
            this.roundTo = roundTo;
            this.name = name;
        }

        public bool IsKnown => kind != ScalingModelKind.Unknown;

        public string Name => name;

        internal static ScalingModel CreateConstant(BigDouble baseCost, string label)
        {
            return new ScalingModel(
                ScalingModelKind.Constant, baseCost,
                BigDouble.Zero, BigDouble.Zero, BigDouble.Zero, BigDouble.Zero, BigDouble.Zero, BigDouble.Zero,
                label);
        }

        internal static ScalingModel TryCreateForTests(
            ValueModifierList list, BigDouble baseCost, BigDouble roundTo, string context, bool logUnknown = true)
        {
            bool previous = SuppressUnknownLog;
            SuppressUnknownLog = !logUnknown;
            try
            {
                return TryCreate(list, baseCost, roundTo, context);
            }
            finally
            {
                SuppressUnknownLog = previous;
            }
        }

        public static ScalingModel TryCreateForResource(ResourceSO resource, BigDouble currentMaxQuantity, string context)
        {
            if (resource == null)
            {
                return null;
            }

            ValueModifierList list = resource.maxQuantityLevelMods?.GetValue();
            if (list == null || list.modifiers == null || list.modifiers.Count == 0)
            {
                return new ScalingModel(
                    ScalingModelKind.Constant, currentMaxQuantity,
                    BigDouble.Zero, BigDouble.Zero, BigDouble.Zero, BigDouble.Zero, BigDouble.Zero, BigDouble.Zero,
                    "Resource constant");
            }

            BigDouble baseValue = GetResourceBaseWithoutLevelMods(resource, list);
            if (!(baseValue > 0) || BigDouble.IsNaN(baseValue))
            {
                LogUnknown(context, list, BigDouble.Zero, "invalid maxQuantity base");
                return null;
            }

            ValueModifierList effectiveList = GetEffectiveLevelList(resource, list);
            ScalingModel model = TryCreate(effectiveList, baseValue, BigDouble.Zero, context);
            if (model == null)
            {
                return null;
            }

            if (!Validate(model, effectiveList, baseValue))
            {
                LogUnknown(context, list, BigDouble.Zero, "model validation failed");
                return null;
            }

            BigDouble currentLevel = ResourceSO_Helpers.GetAppliedLevels(resource);
            if (!ApproximatelyEqual(model.RawCostAt(currentLevel), currentMaxQuantity))
            {
                if (resource.resourceType == ResourceSO.ResourceType.Experience)
                {
                    resource.maxQuantity.Add(
                        resource.maxQuantityLevelMods
                            .MultiplyScalar(BigDoubleBridge.ToOld(currentLevel))
                            .SetReference(resource));
                }
                return model;
            }

            return model;
        }

        private static ValueModifierList GetEffectiveLevelList(
            ResourceSO resource, ValueModifierList levelList)
        {
            if (levelList.modifiers == null || levelList.modifiers.Count == 0)
            {
                return levelList;
            }

            HashSet<Guid> levelGuids = new();
            int levelOrder = int.MaxValue;
            foreach (ValueModifier modifier in levelList.modifiers)
            {
                levelGuids.Add(modifier.GetGuid());
                if (modifier.order < levelOrder)
                {
                    levelOrder = modifier.order;
                }
            }

            BigDouble scale = BigDouble.One;
            foreach ((ValueModifier modifier, ModifierRecord.ModifierType _) in
                resource.maxQuantity.GetAllModifiersTyped())
            {
                if (levelGuids.Contains(modifier.GetGuid()) || modifier.order < levelOrder)
                {
                    continue;
                }

                BigDouble value = BigDoubleBridge.ToNew(modifier.GetRealAdjust());
                switch (modifier.type)
                {
                    case ValueModifier.ValueModifierType.MultiDiminishing:
                        scale *= BigDouble.One + value;
                        break;

                    case ValueModifier.ValueModifierType.MultiStacking:
                        scale *= value;
                        break;

                    case ValueModifier.ValueModifierType.Reduction:
                        scale /= BigDouble.One + value;
                        break;
                }
            }

            if (scale == 1)
            {
                return levelList;
            }

            List<ValueModifier> scaled = new();
            foreach (ValueModifier modifier in levelList.modifiers)
            {
                if (modifier.type == ValueModifier.ValueModifierType.Raw)
                {
                    scaled.Add(new ValueModifier(
                        modifier,
                        BigDoubleBridge.ToNew(modifier.GetRealAdjust()) * scale));
                }
                else
                {
                    scaled.Add(modifier);
                }
            }
            return new ValueModifierList(scaled, levelList.exponents);
        }

        public static ScalingModel TryCreateForContainer(ExperienceContainer container, string context)
        {
            if (container == null)
            {
                return null;
            }

            ContainerModelCache cache = ContainerModels.GetValue(container, static _ => new ContainerModelCache());
            if (cache.Valid
                && cache.ListMode == container.listMode
                && ReferenceEquals(cache.RequiredXpPerLevelList, container.requiredXpPerLevelList)
                && cache.RequiredXpPerLevel.Equals(container.requiredXpPerLevel)
                && cache.PerLevelScaling == BigDoubleBridge.ToNew(container.perLevelScaling)
                && cache.RequiredXpBase == BigDoubleBridge.ToNew(container.requiredXpBase)
                && ReferenceEquals(cache.ModifyReqFunc, container.modifyReqFunc))
            {
                return cache.Model;
            }

            ValueModifierList list;
            if (container.listMode)
            {
                list = container.requiredXpPerLevelList?.MultiplyScalarModOnly(container.perLevelScaling);
            }
            else
            {
                list = new ValueModifierList(container.requiredXpPerLevel.MultiplyScalar(container.perLevelScaling));
            }

            if (list == null || list.modifiers == null || list.modifiers.Count == 0)
            {
                LogUnknown(context ?? ExperienceContainer_Helpers.Describe(container), list, BigDouble.Zero, "empty cost list");
                return null;
            }

            if (!TryDetectRoundTo(container.modifyReqFunc, out BigDouble roundTo))
            {
                LogUnknown(context ?? ExperienceContainer_Helpers.Describe(container), list, BigDouble.Zero, "unsupported modifyReqFunc");
                return null;
            }

            BigDouble baseValue = container.requiredXpBase;
            if (!(baseValue > 0) || BigDouble.IsNaN(baseValue))
            {
                LogUnknown(context ?? ExperienceContainer_Helpers.Describe(container), list, roundTo, "invalid requiredXpBase");
                return null;
            }

            ScalingModel model = TryCreate(list, baseValue, roundTo, context, container);
            if (model == null)
            {
                return null;
            }

            if (!Validate(model, list, baseValue))
            {
                LogUnknown(context ?? ExperienceContainer_Helpers.Describe(container), list, roundTo, "model validation failed");
                return null;
            }

            cache.Model = model;
            cache.RequiredXpPerLevelList = container.requiredXpPerLevelList;
            cache.RequiredXpPerLevel = container.requiredXpPerLevel;
            cache.PerLevelScaling = container.perLevelScaling;
            cache.RequiredXpBase = container.requiredXpBase;
            cache.ModifyReqFunc = container.modifyReqFunc;
            cache.ListMode = container.listMode;
            cache.Valid = true;
            return model;
        }

        internal static BigDouble GetResourceBaseWithoutLevelMods(ResourceSO resource, ValueModifierList levelList)
        {
            ValueModifierRecord record = resource.maxQuantity;
            if (record == null)
            {
                return BigDouble.Zero;
            }

            HashSet<Guid> levelGuids = new();
            foreach (ValueModifier modifier in levelList.modifiers)
            {
                levelGuids.Add(modifier.GetGuid());
            }

            ValueModifierRecord clone = new(record.baseValue);
            foreach ((ValueModifier modifier, ModifierRecord.ModifierType type) in record.GetAllModifiersTyped())
            {
                if (levelGuids.Contains(modifier.GetGuid()))
                {
                    continue;
                }
                clone.Add(modifier, type);
            }

            return clone.GetValue();
        }

        internal static ValueModifierList GetEffectiveLevelListForTests(
            ResourceSO resource, ValueModifierList levelList)
            => GetEffectiveLevelList(resource, levelList);

        private static bool TryDetectRoundTo(Func<global::BigDouble, global::BigDouble> modifyReqFunc, out BigDouble roundTo)
        {
            roundTo = BigDouble.Zero;
            if (modifyReqFunc == null)
            {
                return true;
            }

            double[] samples = { 0, 1, 49, 50, 51, 99, 100, 12345, 1_000_037 };
            foreach (double sample in samples)
            {
                BigDouble expected = BigDouble.Floor(((BigDouble)sample) / 50) * 50;
                BigDouble actual;
                try
                {
                    actual = BigDoubleBridge.ToNew(modifyReqFunc(BigDoubleBridge.ToOld((BigDouble)sample)));
                }
                catch
                {
                    return false;
                }

                if (!ApproximatelyEqual(expected, actual))
                {
                    return false;
                }
            }

            roundTo = 50;
            return true;
        }

        private static ScalingModel TryCreate(
            ValueModifierList list, BigDouble baseValue, BigDouble roundTo, string context,
            ExperienceContainer contextContainer = null)
        {
            if (!TryGetSingleOrderStack(list, out Dictionary<ValueModifier.ValueModifierType, BigDouble> mods,
                    out Dictionary<ValueModifier.ValueModifierType, BigDouble> exps, out string reason))
            {
                LogUnknown(context ?? (contextContainer != null ? ExperienceContainer_Helpers.Describe(contextContainer) : null), list, roundTo, reason);
                return null;
            }

            BigDouble raw = GetMod(mods, ValueModifier.ValueModifierType.Raw);
            BigDouble diminishing = GetMod(mods, ValueModifier.ValueModifierType.MultiDiminishing);
            BigDouble stacking = GetMod(mods, ValueModifier.ValueModifierType.MultiStacking);
            BigDouble reduction = GetMod(mods, ValueModifier.ValueModifierType.Reduction);
            BigDouble baseExponent = GetMod(mods, ValueModifier.ValueModifierType.Exponent);
            BigDouble exponent = GetMod(exps, ValueModifier.ValueModifierType.MultiDiminishing);
            int modCount = CountNonZero(mods);
            int expCount = CountNonZero(exps);

            ScalingModelKind kind;
            string name;

            if (modCount == 0 && expCount == 0)
            {
                return new ScalingModel(
                    ScalingModelKind.Constant, baseValue,
                    BigDouble.Zero, BigDouble.Zero, BigDouble.Zero, BigDouble.Zero, BigDouble.Zero, roundTo,
                    "Constant");
            }

            if (modCount == 1 && expCount == 0
                && mods.ContainsKey(ValueModifier.ValueModifierType.Raw))
            {
                kind = ScalingModelKind.Linear;
                name = $"Linear raw={raw}";
                return new ScalingModel(
                    kind, baseValue, BigDouble.Zero, raw, BigDouble.Zero, BigDouble.Zero, BigDouble.Zero, roundTo, name);
            }

            if (modCount == 1 && expCount == 0
                && mods.ContainsKey(ValueModifier.ValueModifierType.MultiStacking))
            {
                if (!(stacking > 1))
                {
                    LogUnknown(context ?? (contextContainer != null ? ExperienceContainer_Helpers.Describe(contextContainer) : null), list, roundTo, "geometric ratio <= 1");
                    return null;
                }
                kind = ScalingModelKind.Geometric;
                name = $"Geometric x{stacking}";
                return new ScalingModel(
                    kind, baseValue, stacking, BigDouble.Zero, BigDouble.Zero, BigDouble.Zero, BigDouble.Zero, roundTo, name);
            }

            if (modCount == 1 && expCount == 0
                && mods.ContainsKey(ValueModifier.ValueModifierType.MultiDiminishing))
            {
                kind = ScalingModelKind.Quadratic;
                name = $"Linear multiply +{diminishing}";
                return new ScalingModel(
                    kind, baseValue, BigDouble.Zero, diminishing, BigDouble.Zero, BigDouble.Zero, BigDouble.Zero, roundTo, name);
            }

            if (modCount == 2 && expCount == 0
                && mods.ContainsKey(ValueModifier.ValueModifierType.MultiDiminishing)
                && mods.ContainsKey(ValueModifier.ValueModifierType.MultiStacking))
            {
                if (!(stacking > 1))
                {
                    LogUnknown(context ?? (contextContainer != null ? ExperienceContainer_Helpers.Describe(contextContainer) : null), list, roundTo, "geometric ratio <= 1");
                    return null;
                }
                kind = ScalingModelKind.LinearGeometric;
                name = $"Linear+geometric +{diminishing} x{stacking}";
                return new ScalingModel(
                    kind, baseValue, stacking, diminishing, BigDouble.Zero, BigDouble.Zero, BigDouble.Zero, roundTo, name);
            }

            if (modCount == 2 && expCount == 0
                && mods.ContainsKey(ValueModifier.ValueModifierType.MultiStacking)
                && mods.ContainsKey(ValueModifier.ValueModifierType.Reduction))
            {
                if (!(stacking > 2))
                {
                    LogUnknown(context ?? (contextContainer != null ? ExperienceContainer_Helpers.Describe(contextContainer) : null), list, roundTo, "geometric reduction ratio must be > 2");
                    return null;
                }
                kind = ScalingModelKind.GeometricReduction;
                name = $"Geometric+reduction x{stacking} /(1+{reduction}L)";
                return new ScalingModel(
                    kind, baseValue, stacking, BigDouble.Zero, BigDouble.Zero, BigDouble.Zero, reduction, roundTo, name);
            }

            if (modCount == 1 && expCount == 1
                && mods.ContainsKey(ValueModifier.ValueModifierType.MultiStacking)
                && exps.ContainsKey(ValueModifier.ValueModifierType.MultiDiminishing))
            {
                if (!(stacking > 1) || exponent == 0)
                {
                    LogUnknown(context ?? (contextContainer != null ? ExperienceContainer_Helpers.Describe(contextContainer) : null), list, roundTo, "invalid exponent stack");
                    return null;
                }
                kind = ScalingModelKind.ExponentialQuadratic;
                name = $"Exponential-quadratic x{stacking} exp+{exponent}";
                return new ScalingModel(
                    kind, baseValue, stacking, BigDouble.Zero, BigDouble.Zero, exponent, BigDouble.Zero, roundTo, name);
            }

            if (modCount == 2 && expCount == 1
                && mods.ContainsKey(ValueModifier.ValueModifierType.MultiStacking)
                && mods.ContainsKey(ValueModifier.ValueModifierType.Reduction)
                && exps.ContainsKey(ValueModifier.ValueModifierType.MultiDiminishing))
            {
                if (!(stacking > 2) || exponent == 0)
                {
                    LogUnknown(context ?? (contextContainer != null ? ExperienceContainer_Helpers.Describe(contextContainer) : null), list, roundTo, "invalid exponent/reduction stack");
                    return null;
                }
                kind = ScalingModelKind.ExponentialQuadraticReduction;
                name = $"Exponential-quadratic-reduction x{stacking} exp+{exponent} /(1+{reduction}L)";
                return new ScalingModel(
                    kind, baseValue, stacking, BigDouble.Zero, BigDouble.Zero, exponent, reduction, roundTo, name);
            }

            if (modCount == 1 && expCount == 1
                && mods.ContainsKey(ValueModifier.ValueModifierType.MultiDiminishing)
                && exps.ContainsKey(ValueModifier.ValueModifierType.MultiDiminishing))
            {
                if (!(diminishing > 0) || exponent <= 0)
                {
                    LogUnknown(context ?? (contextContainer != null ? ExperienceContainer_Helpers.Describe(contextContainer) : null), list, roundTo, "invalid quadratic stack");
                    return null;
                }
                kind = ScalingModelKind.Quadratic;
                BigDouble quadratic = diminishing * exponent;
                name = $"Quadratic +{diminishing}L^2*{exponent}";
                return new ScalingModel(
                    kind, baseValue, BigDouble.Zero, diminishing, quadratic, exponent, BigDouble.Zero, roundTo, name);
            }

            LogUnknown(
                context ?? (contextContainer != null ? ExperienceContainer_Helpers.Describe(contextContainer) : null), list, roundTo,
                $"unsupported stack mods={modCount} exps={expCount} baseMod={baseExponent}");
            return null;
        }

        private static bool TryGetSingleOrderStack(
            ValueModifierList list,
            out Dictionary<ValueModifier.ValueModifierType, BigDouble> mods,
            out Dictionary<ValueModifier.ValueModifierType, BigDouble> exps,
            out string reason)
        {
            mods = new Dictionary<ValueModifier.ValueModifierType, BigDouble>();
            exps = new Dictionary<ValueModifier.ValueModifierType, BigDouble>();
            reason = null;

            if (list == null)
            {
                reason = "null list";
                return false;
            }

            foreach (ValueModifier modifier in list.modifiers)
            {
                if (modifier.order != 0)
                {
                    reason = "non-zero modifier order";
                    return false;
                }

                if (modifier.IsEmpty())
                {
                    continue;
                }

                if (modifier.type == ValueModifier.ValueModifierType.MultiStacking)
                {
                    mods[modifier.type] = mods.TryGetValue(modifier.type, out BigDouble current)
                        ? current * BigDoubleBridge.ToNew(modifier.GetRealAdjust())
                        : BigDoubleBridge.ToNew(modifier.GetRealAdjust());
                }
                else if (modifier.type == ValueModifier.ValueModifierType.Exponent)
                {
                    mods[modifier.type] = mods.TryGetValue(modifier.type, out BigDouble current)
                        ? current * BigDoubleBridge.ToNew(modifier.GetRealAdjust())
                        : BigDoubleBridge.ToNew(modifier.GetRealAdjust());
                }
                else
                {
                    mods[modifier.type] = mods.TryGetValue(modifier.type, out BigDouble current)
                        ? current + BigDoubleBridge.ToNew(modifier.GetRealAdjust())
                        : BigDoubleBridge.ToNew(modifier.GetRealAdjust());
                }
            }

            foreach (ValueModifier exponent in list.exponents)
            {
                if (exponent.order != 0)
                {
                    reason = "non-zero exponent order";
                    return false;
                }

                if (exponent.IsEmpty())
                {
                    continue;
                }

                if (exponent.type != ValueModifier.ValueModifierType.MultiDiminishing)
                {
                    reason = $"unsupported exponent type {exponent.type}";
                    return false;
                }

                exps[exponent.type] = exps.TryGetValue(exponent.type, out BigDouble current)
                    ? current + BigDoubleBridge.ToNew(exponent.GetRealAdjust())
                    : BigDoubleBridge.ToNew(exponent.GetRealAdjust());
            }

            return true;
        }

        private static BigDouble GetMod(
            Dictionary<ValueModifier.ValueModifierType, BigDouble> mods, ValueModifier.ValueModifierType type)
        {
            return mods.TryGetValue(type, out BigDouble value) ? value : BigDouble.Zero;
        }

        private static int CountNonZero(Dictionary<ValueModifier.ValueModifierType, BigDouble> mods)
        {
            int count = 0;
            foreach (BigDouble value in mods.Values)
            {
                if (value != 0)
                {
                    count++;
                }
            }
            return count;
        }

        public BigDouble CostAt(BigDouble level)
        {
            BigDouble cost;
            if (level.layer >= 2)
            {
                cost = Pow10(Log10CostAt(level));
            }
            else
            {
                cost = RawCostAt(level);
            }

            if (roundTo > 0)
            {
                cost = BigDouble.Floor(cost / roundTo) * roundTo;
            }
            return SanitizeCost(cost);
        }

        private static BigDouble Log10(BigDouble value)
        {
            if (value <= 0 || BigDouble.IsNaN(value))
            {
                return BigDouble.Zero;
            }
            return value.log10();
        }

        private static BigDouble LogAdd(BigDouble left, BigDouble right)
        {
            if (BigDouble.IsNaN(left) || BigDouble.IsNaN(right))
            {
                return BigDouble.Zero;
            }
            if (BigDouble.IsInfinity(left) || BigDouble.IsInfinity(right))
            {
                return BigDouble.PositiveInfinity;
            }

            BigDouble high = left > right ? left : right;
            BigDouble low = left > right ? right : left;
            if (low < high - 16)
            {
                return high;
            }

            BigDouble diff = low - high;
            return high + (BigDouble.One + diff.pow10()).log10();
        }

        internal BigDouble Log10CostForTests(BigDouble level) => Log10CostAt(level);

        internal BigDouble EstimateForTests(
            BigDouble startLevel, BigDouble availableXp)
            => EstimateCount(startLevel, availableXp);

        internal BigDouble Log10CumulativeForTests(BigDouble startLevel, BigDouble count)
            => Log10CumulativeCost(startLevel, count);

        internal BigDouble BaseCostForTests => baseCost;

        internal BigDouble SlopeForTests => slope;

        private BigDouble Log10CostAt(BigDouble level)
        {
            if (level <= 0)
            {
                return Log10(RawCostAt(BigDouble.Zero));
            }

            BigDouble logBase = Log10(baseCost);
            BigDouble logLevel = level.log10();

            switch (kind)
            {
                case ScalingModelKind.Constant:
                    return logBase;

                case ScalingModelKind.Linear:
                    return LogAdd(logBase, Log10(slope) + logLevel);

                case ScalingModelKind.Geometric:
                    return logBase + level * Log10(ratio);

                case ScalingModelKind.LinearGeometric:
                    return logBase + level * Log10(ratio)
                        + LogAdd(BigDouble.Zero, Log10(slope) + logLevel);

                case ScalingModelKind.GeometricReduction:
                    return logBase + level * Log10(ratio)
                        - LogAdd(BigDouble.Zero, Log10(reduction) + logLevel);

                case ScalingModelKind.ExponentialQuadratic:
                    {
                        BigDouble levelTermLog = LogAdd(
                            logLevel, Log10(exponent) + 2 * logLevel);
                        BigDouble levelTerm = Pow10(levelTermLog);
                        return logBase + levelTerm * Log10(ratio);
                    }

                case ScalingModelKind.ExponentialQuadraticReduction:
                    {
                        BigDouble levelTermLog = LogAdd(
                            logLevel, Log10(exponent) + 2 * logLevel);
                        BigDouble levelTerm = Pow10(levelTermLog);
                        BigDouble divisorLog = LogAdd(
                            BigDouble.Zero, Log10(reduction) + levelTermLog);
                        return logBase + levelTerm * Log10(ratio) - divisorLog;
                    }

                case ScalingModelKind.Quadratic:
                    {
                        if (quadratic > 0)
                        {
                            BigDouble linearLog = Log10(slope) + logLevel;
                            BigDouble quadLog = Log10(quadratic) + 2 * logLevel;
                            BigDouble sumLog = LogAdd(
                                BigDouble.Zero, LogAdd(linearLog, quadLog));
                            return logBase + sumLog;
                        }

                        return logBase + LogAdd(
                            BigDouble.Zero, Log10(slope) + logLevel);
                    }

                default:
                    return Log10(RawCostAt(level));
            }
        }

        private BigDouble Log10CumulativeCost(BigDouble startLevel, BigDouble count)
        {
            if (count <= 0)
            {
                return BigDouble.Zero;
            }

            BigDouble logCount = count.log10();
            BigDouble logBase = Log10(baseCost);
            BigDouble endLevel = startLevel + count;
            BigDouble logEnd = endLevel.log10();

            switch (kind)
            {
                case ScalingModelKind.Constant:
                    return logBase + logCount;

                case ScalingModelKind.Linear:
                    {
                        BigDouble term1 = logBase + logCount;
                        BigDouble term2 = Log10(slope) + logCount
                            + Log10(count - 1) - System.Math.Log10(2);
                        return LogAdd(term1, term2);
                    }

                case ScalingModelKind.Geometric:
                    {
                        BigDouble logRatio = Log10(ratio);
                        return logBase + startLevel * logRatio + count * logRatio
                            - Log10(ratio - 1);
                    }

                case ScalingModelKind.LinearGeometric:
                    {
                        BigDouble logRatio = Log10(ratio);
                        BigDouble logFactor = LogAdd(
                            BigDouble.Zero, Log10(slope) + logEnd);
                        return logBase + startLevel * logRatio + count * logRatio
                            - Log10(ratio - 1) + logFactor;
                    }

                case ScalingModelKind.GeometricReduction:
                    {
                        BigDouble last = Log10CostAt(startLevel + count - 1);
                        return last + Log10(ratio) - Log10(ratio - 1);
                    }

                case ScalingModelKind.ExponentialQuadratic:
                case ScalingModelKind.ExponentialQuadraticReduction:
                    return Log10CostAt(startLevel + count - 1);

                case ScalingModelKind.Quadratic:
                    {
                        BigDouble start = startLevel > 0 ? startLevel : BigDouble.Zero;
                        BigDouble logStart = start > 0 ? start.log10() : BigDouble.Zero;

                        BigDouble termCount = logBase + logCount;
                        BigDouble termLinear = logBase + Log10(slope) + logCount
                            + LogAdd(logStart, logCount) - System.Math.Log10(2);

                        BigDouble cube = 3 * logCount - System.Math.Log10(3);
                        BigDouble startSquared = 2 * logStart + logCount;
                        BigDouble startCount = logStart + 2 * logCount;
                        BigDouble sum2 = LogAdd(
                            LogAdd(cube, startSquared), startCount);
                        BigDouble termQuadratic = logBase + Log10(quadratic) + sum2;

                        return LogAdd(termCount, LogAdd(termLinear, termQuadratic));
                    }

                default:
                    return Log10(CumulativeCost(startLevel, count));
            }
        }

        public BigDouble RawCostAt(BigDouble level)
        {
            if (level < 0)
            {
                level = BigDouble.Zero;
            }

            switch (kind)
            {
                case ScalingModelKind.Constant:
                    return baseCost;

                case ScalingModelKind.Linear:
                    return baseCost + slope * level;

                case ScalingModelKind.Geometric:
                    return baseCost * BigDouble.Pow(ratio, level);

                case ScalingModelKind.LinearGeometric:
                    return baseCost * (BigDouble.One + slope * level) * BigDouble.Pow(ratio, level);

                case ScalingModelKind.GeometricReduction:
                    return baseCost * BigDouble.Pow(ratio, level) / (BigDouble.One + reduction * level);

                case ScalingModelKind.ExponentialQuadratic:
                    {
                        BigDouble scaledStacking = BigDouble.Pow(ratio, level);
                        BigDouble exponentFactor = BigDouble.One + exponent * level;
                        return baseCost * BigDouble.Pow(scaledStacking, exponentFactor);
                    }

                case ScalingModelKind.ExponentialQuadraticReduction:
                    {
                        BigDouble scaledStacking = BigDouble.Pow(ratio, level);
                        BigDouble exponentFactor = BigDouble.One + exponent * level;
                        BigDouble adjustedReduction = reduction * level * exponentFactor;
                        return baseCost * BigDouble.Pow(scaledStacking, exponentFactor)
                            / (BigDouble.One + adjustedReduction);
                    }

                case ScalingModelKind.Quadratic:
                    if (exponent > 0)
                    {
                        BigDouble adjusted = slope * level * (BigDouble.One + exponent * level);
                        return baseCost * (BigDouble.One + adjusted);
                    }
                    return baseCost * (BigDouble.One + slope * level);

                default:
                    return BigDouble.PositiveInfinity;
            }
        }

        public BigDouble CumulativeCost(BigDouble startLevel, BigDouble count)
        {
            if (count <= 0)
            {
                return BigDouble.Zero;
            }

            if (IsTailModel(kind) && roundTo <= 0)
            {
                return TailCumulative(startLevel, count);
            }

            if (roundTo > 0)
            {
                if (count <= DirectSumLimit)
                {
                    return DirectCumulative(startLevel, count);
                }

                // Rounding is sub-precision once the gain count is large; the
                // smooth formula keeps the search O(1) for bulk gains.
                return SmoothCumulative(startLevel, count);
            }

            return SmoothCumulative(startLevel, count);
        }

        private static bool IsTailModel(ScalingModelKind kind)
        {
            return kind == ScalingModelKind.GeometricReduction
                || kind == ScalingModelKind.ExponentialQuadratic
                || kind == ScalingModelKind.ExponentialQuadraticReduction;
        }

        private BigDouble DirectCumulative(BigDouble startLevel, BigDouble count)
        {
            BigDouble total = BigDouble.Zero;
            BigDouble level = startLevel;
            BigDouble limit = startLevel + count;
            if (!(limit > startLevel))
            {
                // At this precision every level step is indistinguishable.
                return CostAt(startLevel) * count;
            }

            int guard = 0;
            while (level < limit && guard++ < DirectSumLimit)
            {
                BigDouble term = CostAt(level);
                total += term;

                BigDouble next = level + BigDouble.One;
                if (!(next > level))
                {
                    // At layer 2+ adding one level is not representable. For
                    // growing series the last term dominates; for flat series
                    // multiply the indistinguishable term by the remaining count.
                    BigDouble remaining = limit - level;
                    if (!(remaining > 1))
                    {
                        return total;
                    }

                    if (IsTailModel(kind))
                    {
                        return total;
                    }

                    return total + term * (remaining - BigDouble.One);
                }

                level = next;
            }
            return total;
        }

        private BigDouble TailCumulative(BigDouble startLevel, BigDouble count)
        {
            if (count <= DirectSumLimit)
            {
                return DirectCumulative(startLevel, count);
            }

            BigDouble endLevel = startLevel + count - BigDouble.One;
            BigDouble last = CostAt(endLevel);
            if (BigDouble.IsNaN(last) || BigDouble.IsInfinity(last) || last <= 0)
            {
                return BigDouble.PositiveInfinity;
            }

            // Tail is a one-shot geometric factor. For the reduction models the
            // denominator changes slowly compared with the exponential ratio, so
            // the standard geometric tail is accurate to well below BigDouble
            // precision at the levels where this path is used.
            if (kind == ScalingModelKind.GeometricReduction && ratio > 1)
            {
                return last * (ratio / (ratio - 1));
            }

            if ((kind == ScalingModelKind.ExponentialQuadratic
                    || kind == ScalingModelKind.ExponentialQuadraticReduction)
                && ratio > 1)
            {
                // Consecutive-term ratio at the tail: r^(-(1 + 2*e*N - e)).
                BigDouble exponentArg = BigDouble.One + 2 * exponent * endLevel - exponent;
                BigDouble logRatioTerm = -exponentArg * Log10(ratio);
                BigDouble ratioTerm = Pow10(logRatioTerm);
                if (ratioTerm > 0 && ratioTerm < 1)
                {
                    return last / (BigDouble.One - ratioTerm);
                }
            }

            return last;
        }

        private BigDouble SmoothCumulative(BigDouble startLevel, BigDouble count)
        {
            if (count <= 0)
            {
                return BigDouble.Zero;
            }

            switch (kind)
            {
                case ScalingModelKind.Constant:
                    return baseCost * count;

                case ScalingModelKind.Linear:
                    return (baseCost * count) + (slope * (count * startLevel + count * (count - 1) / 2));

                case ScalingModelKind.Geometric:
                    if (ratio == 1)
                    {
                        return baseCost * count;
                    }
                    return baseCost * BigDouble.Pow(ratio, startLevel)
                        * ((BigDouble.Pow(ratio, count) - 1) / (ratio - 1));

                case ScalingModelKind.LinearGeometric:
                    {
                        if (ratio == 1)
                        {
                            return baseCost * (count + slope * (count * startLevel + count * (count - 1) / 2));
                        }

                        BigDouble ratioPowCount = BigDouble.Pow(ratio, count);
                        BigDouble t0 = (ratioPowCount - 1) / (ratio - 1);
                        BigDouble denominator = (BigDouble.One - ratio) * (BigDouble.One - ratio);
                        BigDouble t1 = (ratio - count * ratioPowCount + (count - 1) * ratioPowCount * ratio)
                            / denominator;
                        BigDouble prefix = BigDouble.Pow(ratio, startLevel);
                        BigDouble sum0 = prefix * t0;
                        BigDouble sum1 = prefix * (startLevel * t0 + t1);
                        return baseCost * (sum0 + slope * sum1);
                    }

                case ScalingModelKind.Quadratic:
                    {
                        BigDouble sum1 = count * startLevel + count * (count - 1) / 2;
                        BigDouble sum2 = count * startLevel * startLevel
                            + startLevel * count * (count - 1)
                            + count * (count - 1) * (2 * count - 1) / 6;
                        return baseCost * (count + slope * sum1 + quadratic * sum2);
                    }

                default:
                    return TailCumulative(startLevel, count);
            }
        }

        public BucketResult FindAffordable(BigDouble startLevel, BigDouble availableXp)
        {
            if (BigDouble.IsNaN(availableXp) || availableXp <= 0)
            {
                return new BucketResult(BigDouble.Zero, BigDouble.Zero);
            }

            if (availableXp.layer >= 2 || startLevel.layer >= 2)
            {
                return FindAffordableLog(startLevel, availableXp);
            }

            BigDouble firstCost = CostAt(startLevel);
            if (BigDouble.IsNaN(firstCost) || !IsAffordable(firstCost, availableXp))
            {
                return new BucketResult(BigDouble.Zero, BigDouble.Zero);
            }

            BigDouble estimate = EstimateCount(startLevel, availableXp);

            // The non-log refinement only nudges by a few levels and then
            // halves. It cannot locate a huge count whose estimate is off by
            // even a small relative amount, and it cannot shrink a count that
            // the estimate overshot by many orders of magnitude. Rounding is
            // already sub-precision past DirectSumLimit (CumulativeCost uses
            // the smooth formula there), so switch to the O(1) log-space
            // solver for any bulk count it would have to refine.
            if (estimate >= BigDouble.Pow10(30))
            {
                return FindAffordableLog(startLevel, availableXp);
            }

            if (startLevel > 1_000_000 && firstCost > 0)
            {
                // The marginal cost at the current level is an upper bound on
                // the affordable count (every level costs at least the first
                // one), so only use it to cap an estimate that is too high.
                // It is a count, not an absolute level: never compare it with
                // startLevel.
                BigDouble marginalEstimate = availableXp / firstCost;
                if (marginalEstimate < 1)
                {
                    marginalEstimate = BigDouble.One;
                }
                if (marginalEstimate < estimate
                    || estimate <= BigDouble.One)
                {
                    estimate = marginalEstimate;
                }
            }

            BigDouble count = BigDouble.Floor(
                Refine(startLevel, availableXp, estimate));
            if (count <= 0)
            {
                return new BucketResult(BigDouble.Zero, BigDouble.Zero);
            }

            BigDouble cost = CumulativeCost(startLevel, count);
            if (cost > availableXp)
            {
                cost = availableXp;
            }
            return new BucketResult(count, SanitizeCost(cost));
        }

        private BigDouble EstimateCount(BigDouble startLevel, BigDouble availableXp)
        {
            BigDouble estimate;
            switch (kind)
            {
                case ScalingModelKind.Constant:
                    estimate = baseCost > 0 ? BigDouble.Floor(availableXp / baseCost) : BigDouble.One;
                    break;

                case ScalingModelKind.Linear:
                    estimate = EstimateLinear(startLevel, availableXp);
                    break;

                case ScalingModelKind.Geometric:
                case ScalingModelKind.LinearGeometric:
                case ScalingModelKind.GeometricReduction:
                    estimate = EstimateGeometric(startLevel, availableXp);
                    if (kind == ScalingModelKind.LinearGeometric && slope > 0)
                    {
                        estimate = estimate + BigDouble.One;
                    }
                    if (kind == ScalingModelKind.GeometricReduction)
                    {
                        estimate = estimate * 1.1 + 8;
                    }
                    break;

                case ScalingModelKind.ExponentialQuadratic:
                case ScalingModelKind.ExponentialQuadraticReduction:
                    estimate = EstimateExponentialQuadratic(startLevel, availableXp);
                    break;

                case ScalingModelKind.Quadratic:
                    estimate = EstimateQuadratic(startLevel, availableXp);
                    break;

                default:
                    estimate = BigDouble.One;
                    break;
            }

            if (estimate < 1)
            {
                estimate = BigDouble.One;
            }
            return estimate;
        }

        private BigDouble EstimateLinear(BigDouble startLevel, BigDouble availableXp)
        {
            if (!(slope > 0))
            {
                return baseCost > 0 ? BigDouble.Floor(availableXp / baseCost) : BigDouble.One;
            }

            BigDouble a = slope / 2;
            BigDouble b = baseCost + slope * (startLevel > 0.5
                ? startLevel - 0.5
                : BigDouble.Zero);
            if (!(b > 0))
            {
                b = baseCost > 0 ? baseCost : slope;
            }
            BigDouble discriminant = b * b + 2 * slope * availableXp;
            if (discriminant < 0)
            {
                return BigDouble.One;
            }

            BigDouble root = SafeSqrt(discriminant);
            BigDouble denominator = b + root;
            BigDouble result;
            if (b > 0 && denominator > 0)
            {
                result = 2 * availableXp / denominator;
            }
            else
            {
                result = (root - b) / (2 * a);
            }
            if (BigDouble.IsNaN(result) || result <= 0)
            {
                BigDouble first = RawCostAt(startLevel);
                result = first > 0 ? availableXp / first : BigDouble.One;
            }
            return result > 0 ? BigDouble.Floor(result) : BigDouble.One;
        }

        private BigDouble EstimateGeometric(BigDouble startLevel, BigDouble availableXp)
        {
            if (!(ratio > 1))
            {
                return BigDouble.One;
            }

            // Use the real first cost (including any linear factor), not just
            // baseCost * ratio^startLevel. Linear+geometric models otherwise
            // overestimate the affordable count by the linear term, which is
            // enormous at high levels.
            BigDouble first = RawCostAt(startLevel);
            if (!(first > 0))
            {
                return BigDouble.One;
            }

            BigDouble inside = BigDouble.One + (availableXp * (ratio - 1) / first);
            if (!(inside > 1))
            {
                return BigDouble.One;
            }

            BigDouble estimate = inside.log(ratio);
            if (kind == ScalingModelKind.LinearGeometric && slope > 0)
            {
                BigDouble startFactor = BigDouble.One + slope * startLevel;
                BigDouble endFactor = BigDouble.One
                    + slope * (startLevel + estimate);
                estimate -= (endFactor / startFactor).log(ratio);
            }
            return estimate > 0 ? BigDouble.Floor(estimate) : BigDouble.One;
        }

        private BigDouble EstimateExponentialQuadratic(BigDouble startLevel, BigDouble availableXp)
        {
            if (!(ratio > 1) || availableXp <= baseCost)
            {
                return BigDouble.One;
            }

            BigDouble target = (availableXp / baseCost).log(ratio);
            if (!(target > 0))
            {
                return BigDouble.One;
            }

            BigDouble level;
            if (exponent > 0)
            {
                BigDouble discriminant = BigDouble.One + 4 * exponent * target;
                level = (-BigDouble.One + SafeSqrt(discriminant)) / (2 * exponent);
            }
            else
            {
                level = target;
            }

            BigDouble count = level - startLevel + BigDouble.One;
            return count > 1 ? BigDouble.Floor(count) : BigDouble.One;
        }

        private BigDouble EstimateQuadratic(BigDouble startLevel, BigDouble availableXp)
        {
            if (!(baseCost > 0) || availableXp <= baseCost)
            {
                return BigDouble.One;
            }

            BigDouble inside = availableXp / baseCost - 1;
            BigDouble count;
            if (quadratic > 0)
            {
                BigDouble targetRatio = availableXp / baseCost;
                BigDouble logTarget = targetRatio.log10();
                BigDouble logQuad = quadratic.log10();
                if (logTarget + logQuad > 1)
                {
                    // Cumulative cost is dominated by the cubic term:
                    // available/base ~= quadratic * N^3 / 3.
                    BigDouble logN = (logTarget + System.Math.Log10(3) - logQuad) / 3;
                    count = Pow10(logN) - startLevel;
                }
                else
                {
                    BigDouble discriminant = slope * slope + 4 * quadratic * inside;
                    count = (-slope + SafeSqrt(discriminant)) / (2 * quadratic);
                }
            }
            else if (slope > 0)
            {
                count = inside / slope;
            }
            else
            {
                return BigDouble.One;
            }

            count -= startLevel;
            return count > 1 ? BigDouble.Floor(count) : BigDouble.One;
        }

        private BucketResult FindAffordableLog(
            BigDouble startLevel, BigDouble availableXp)
        {
            BigDouble logAvail = availableXp.log10();
            BigDouble logBase = Log10(baseCost);
            BigDouble logRatio = Log10(ratio);
            BigDouble logN;

            switch (kind)
            {
                case ScalingModelKind.Constant:
                    logN = logAvail - logBase;
                    break;

                case ScalingModelKind.Linear:
                    if (slope > 0)
                    {
                        BigDouble b = baseCost + slope * (startLevel > 0
                            ? startLevel
                            : BigDouble.Zero);
                        if (!(b > 0))
                        {
                            b = baseCost > 0 ? baseCost : slope;
                        }
                        BigDouble logB = Log10(b);
                        BigDouble logDisc = LogAdd(
                            2 * logB,
                            Log10(2 * slope) + logAvail);
                        BigDouble logDenom = LogAdd(logB, logDisc / 2);
                        logN = System.Math.Log10(2) + logAvail - logDenom;
                    }
                    else
                    {
                        logN = logAvail - logBase;
                    }
                    break;

                case ScalingModelKind.Geometric:
                case ScalingModelKind.LinearGeometric:
                case ScalingModelKind.GeometricReduction:
                    if (!(ratio > 1))
                    {
                        return new BucketResult(BigDouble.Zero, BigDouble.Zero);
                    }
                    {
                        BigDouble geometricCount = (logAvail - logBase
                            - startLevel * logRatio + Log10(ratio - 1)) / logRatio;
                        if (!(geometricCount > 0))
                        {
                            return new BucketResult(BigDouble.Zero, BigDouble.Zero);
                        }
                        logN = geometricCount.log10();
                    }
                    break;

                case ScalingModelKind.Quadratic:
                    if (quadratic > 0)
                    {
                        logN = (logAvail - logBase - Log10(quadratic)
                            + System.Math.Log10(3)) / 3;
                    }
                    else if (slope > 0)
                    {
                        logN = (logAvail - logBase + System.Math.Log10(2)
                            - Log10(slope)) / 2;
                    }
                    else
                    {
                        return new BucketResult(BigDouble.Zero, BigDouble.Zero);
                    }
                    break;

                case ScalingModelKind.ExponentialQuadratic:
                case ScalingModelKind.ExponentialQuadraticReduction:
                    {
                        BigDouble denominator = exponent * logRatio;
                        if (!(denominator > 0))
                        {
                            return new BucketResult(BigDouble.Zero, BigDouble.Zero);
                        }
                        BigDouble inner = (logAvail - logBase) / denominator;
                        if (!(inner > 0))
                        {
                            return new BucketResult(BigDouble.Zero, BigDouble.Zero);
                        }
                        logN = inner.log10() / 2;
                        break;
                    }

                default:
                    return new BucketResult(BigDouble.Zero, BigDouble.Zero);
            }

            if (BigDouble.IsNaN(logN) || BigDouble.IsInfinity(logN))
            {
                return new BucketResult(BigDouble.Zero, BigDouble.Zero);
            }
            if (logN < 0)
            {
                logN = BigDouble.Zero;
            }

            for (int i = 0; i < 24; i++)
            {
                BigDouble count = Pow10(logN);
                if (count < 1)
                {
                    count = BigDouble.One;
                }

                BigDouble logCost = Log10CumulativeCost(startLevel, count);
                BigDouble delta = logCost - logAvail;
                if (BigDouble.IsNaN(delta))
                {
                    break;
                }
                if (BigDouble.Abs(delta) <= 1e-6)
                {
                    break;
                }

                BigDouble step;
                switch (kind)
                {
                    case ScalingModelKind.Constant:
                        step = delta;
                        break;
                    case ScalingModelKind.Linear:
                        step = delta / 2;
                        break;
                    case ScalingModelKind.Quadratic:
                        step = delta / 3;
                        break;
                    case ScalingModelKind.Geometric:
                    case ScalingModelKind.LinearGeometric:
                    case ScalingModelKind.GeometricReduction:
                        {
                            BigDouble currentCount = Pow10(logN);
                            BigDouble adjusted = currentCount - delta / logRatio;
                            if (!(adjusted > 0))
                            {
                                adjusted = BigDouble.One;
                            }
                            logN = adjusted.log10();
                            if (logN < 0)
                            {
                                logN = BigDouble.Zero;
                            }
                            continue;
                        }
                    default:
                        {
                            BigDouble baseDiff = logCost - logBase;
                            if (!(baseDiff > 0))
                            {
                                step = BigDouble.Zero;
                            }
                            else
                            {
                                step = delta / (2 * baseDiff);
                            }
                            break;
                        }
                }

                logN -= step;
                if (BigDouble.IsNaN(logN) || BigDouble.IsInfinity(logN))
                {
                    break;
                }
                if (logN < 0)
                {
                    logN = BigDouble.Zero;
                    break;
                }
            }
            BigDouble result = Pow10(logN);
            if (result < 1)
            {
                result = BigDouble.One;
            }

            BigDouble cost = CumulativeCost(startLevel, result);
            if (BigDouble.IsNaN(cost) || cost < 0)
            {
                return new BucketResult(BigDouble.Zero, BigDouble.Zero);
            }
            if (cost > availableXp)
            {
                cost = availableXp;
            }

            return new BucketResult(result, cost);
        }

        private static BigDouble Pow10(BigDouble exponent)
        {
            if (BigDouble.IsNaN(exponent))
            {
                return BigDouble.One;
            }
            if (BigDouble.IsInfinity(exponent))
            {
                return exponent > 0 ? BigDouble.PositiveInfinity : BigDouble.One;
            }
            return exponent.pow10();
        }

        private BigDouble Refine(BigDouble startLevel, BigDouble availableXp, BigDouble estimate)
        {
            // One-shot estimate with bounded verification. No binary search:
            // nudge up while the next level is affordable, shrink down while
            // the current count is not. Every step is a single exact cost
            // evaluation, and each loop is iteration-capped.
            BigDouble count = BigDouble.Floor(estimate);
            if (count < 0)
            {
                count = BigDouble.Zero;
            }
            if (kind == ScalingModelKind.LinearGeometric
                || kind == ScalingModelKind.Quadratic
                || kind == ScalingModelKind.GeometricReduction)
            {
                return VerifyCountBounded(startLevel, availableXp, count);
            }
            return VerifyCount(startLevel, availableXp, count);
        }

        private BigDouble VerifyCountBounded(
            BigDouble startLevel, BigDouble availableXp, BigDouble guess)
        {
            BigDouble low = BigDouble.Zero;
            BigDouble high;
            BigDouble probe = BigDouble.Floor(guess);
            if (!(probe > 0))
            {
                probe = BigDouble.One;
            }

            if (IsAffordable(CumulativeCost(startLevel, probe), availableXp))
            {
                low = probe;
                high = probe;
                BigDouble step = BigDouble.Max(BigDouble.One, BigDouble.Floor(probe / 2));
                for (int i = 0; i < 128; i++)
                {
                    BigDouble next = high + step;
                    if (!(next > high))
                    {
                        break;
                    }
                    if (!IsAffordable(CumulativeCost(startLevel, next), availableXp))
                    {
                        high = next;
                        break;
                    }
                    low = next;
                    high = next;
                    step = step * 2;
                }
                if (high <= low)
                {
                    return low;
                }
            }
            else
            {
                high = probe;
                for (int i = 0; i < 128 && high > 0; i++)
                {
                    BigDouble mid = BigDouble.Floor(high / 2);
                    if (!(mid > 0))
                    {
                        break;
                    }
                    if (IsAffordable(CumulativeCost(startLevel, mid), availableXp))
                    {
                        low = mid;
                        break;
                    }
                    high = mid;
                }
            }

            if (!IsAffordable(CumulativeCost(startLevel, BigDouble.One), availableXp))
            {
                return BigDouble.Zero;
            }
            if (!(low > 0))
            {
                low = BigDouble.One;
                if (!(high > low))
                {
                    high = low + BigDouble.One;
                    if (IsAffordable(CumulativeCost(startLevel, high), availableXp))
                    {
                        return VerifyCountBoundedUp(startLevel, availableXp, low);
                    }
                    return low;
                }
            }

            for (int i = 0; i < 128; i++)
            {
                BigDouble gap = high - low;
                if (!(gap > 1))
                {
                    break;
                }
                BigDouble mid = BigDouble.Floor((low + high) / 2);
                if (!(mid > low) || !(mid < high))
                {
                    break;
                }
                if (IsAffordable(CumulativeCost(startLevel, mid), availableXp))
                {
                    low = mid;
                }
                else
                {
                    high = mid;
                }
            }
            return low;
        }

        private BigDouble VerifyCountBoundedUp(
            BigDouble startLevel, BigDouble availableXp, BigDouble count)
        {
            BigDouble low = count;
            BigDouble high = count;
            BigDouble step = BigDouble.One;
            for (int i = 0; i < 128; i++)
            {
                BigDouble next = high + step;
                if (!(next > high))
                {
                    break;
                }
                if (!IsAffordable(CumulativeCost(startLevel, next), availableXp))
                {
                    high = next;
                    break;
                }
                low = next;
                high = next;
                step = step * 2;
            }
            if (high <= low)
            {
                return low;
            }
            for (int i = 0; i < 128; i++)
            {
                BigDouble gap = high - low;
                if (!(gap > 1))
                {
                    break;
                }
                BigDouble mid = BigDouble.Floor((low + high) / 2);
                if (!(mid > low) || !(mid < high))
                {
                    break;
                }
                if (IsAffordable(CumulativeCost(startLevel, mid), availableXp))
                {
                    low = mid;
                }
                else
                {
                    high = mid;
                }
            }
            return low;
        }

        private BigDouble VerifyCount(
            BigDouble startLevel, BigDouble availableXp, BigDouble count)
        {
            for (int i = 0; i < 4; i++)
            {
                BigDouble next = count + BigDouble.One;
                if (!(next > count))
                {
                    break;
                }
                if (!IsAffordable(CumulativeCost(startLevel, next), availableXp))
                {
                    break;
                }
                count = next;
            }
            if (count >= 1_000_000)
            {
                for (int i = 0; i < 4; i++)
                {
                    BigDouble cost = CumulativeCost(startLevel, count);
                    if (IsAffordable(cost, availableXp))
                    {
                        return count;
                    }

                    BigDouble ratioOfCosts = cost / availableXp;
                    if (!(ratioOfCosts > 1))
                    {
                        break;
                    }

                    BigDouble excessLevels;
                    if (ratio > 1 && ratio > 0)
                    {
                        excessLevels = ratioOfCosts.log(ratio);
                    }
                    else
                    {
                        BigDouble last = RawCostAt(startLevel + count - BigDouble.One);
                        BigDouble derivative = count * last / cost;
                        if (!(derivative > 0) || BigDouble.IsNaN(derivative))
                        {
                            derivative = BigDouble.One;
                        }
                        excessLevels = ratioOfCosts > 0
                            ? count * ratioOfCosts.ln() / derivative
                            : BigDouble.One;
                    }
                    if (!(excessLevels > 0))
                    {
                        excessLevels = BigDouble.One;
                    }

                    BigDouble reduced = count - excessLevels;
                    if (!(reduced > 0))
                    {
                        reduced = BigDouble.Zero;
                    }
                    if (!(reduced < count))
                    {
                        break;
                    }
                    count = BigDouble.Floor(reduced);
                }
                return count > 0
                    ? count
                    : BigDouble.Zero;
            }

            for (int i = 0; i < 4 && count > 0; i++)
            {
                if (IsAffordable(CumulativeCost(startLevel, count), availableXp))
                {
                    return count;
                }
                BigDouble previous = count - BigDouble.One;
                if (!(previous < count))
                {
                    break;
                }
                count = previous;
            }
            for (int i = 0; i < 32 && count > 0; i++)
            {
                if (IsAffordable(CumulativeCost(startLevel, count), availableXp))
                {
                    return count;
                }
                BigDouble halved = count / 2;
                if (!(halved < count))
                {
                    break;
                }
                count = BigDouble.Floor(halved);
            }
            return BigDouble.Zero;
        }

        private static BigDouble SafeSqrt(BigDouble value)
        {
            if (BigDouble.IsNaN(value) || value <= 0)
            {
                return BigDouble.Zero;
            }

            BigDouble log = value.log10();
            if (BigDouble.IsNaN(log))
            {
                return BigDouble.Zero;
            }
            if (BigDouble.IsInfinity(log))
            {
                return BigDouble.PositiveInfinity;
            }

            // BE's sqrt loses precision/throws on very large layer-1 values.
            if (BigDouble.IsInfinity(value) || value.layer >= 2 || log > 1_000_000)
            {
                return (log / 2).pow10();
            }

            try
            {
                return BigDouble.Sqrt(value);
            }
            catch
            {
                return (log / 2).pow10();
            }
        }

        private static bool IsAffordable(BigDouble cost, BigDouble availableXp)
        {
            if (cost <= availableXp)
            {
                return true;
            }
            if (!(availableXp > 0))
            {
                return false;
            }
            return cost <= availableXp * (BigDouble.One + 1e-9);
        }

        private static BigDouble SanitizeCost(BigDouble cost)
        {
            if (BigDouble.IsNaN(cost) || cost < 0)
            {
                return BigDouble.PositiveInfinity;
            }
            return cost;
        }

        private static bool Validate(ScalingModel model, ValueModifierList list, BigDouble baseCost)
        {
            BigDouble[] levels = { 0, 1, 2, 3, 5, 10, 25, 100 };
            foreach (BigDouble level in levels)
            {
                BigDouble expected;
                try
                {
                    if (list.exponents != null && list.exponents.Count != 0)
                    {
                        expected = BigDoubleBridge.ToNew(list.MultiplyScalar(level).Adjust(baseCost));
                    }
                    else
                    {
                        expected = ValueModifier_Helpers.AdjustWithScaled(
                            list.modifiers, level, BigDoubleBridge.ToNew(baseCost));
                    }
                }
                catch
                {
                    return false;
                }

                if (!ApproximatelyEqual(expected, model.RawCostAt(level)))
                {
                    return false;
                }
            }

            return true;
        }

        private static bool ApproximatelyEqual(BigDouble left, BigDouble right)
        {
            if (left == right)
            {
                return true;
            }
            if (BigDouble.IsNaN(left) || BigDouble.IsNaN(right))
            {
                return false;
            }
            if (BigDouble.IsInfinity(left) || BigDouble.IsInfinity(right))
            {
                return BigDouble.IsInfinity(left) && BigDouble.IsInfinity(right)
                    && ((left > 0) == (right > 0));
            }

            BigDouble scale = BigDouble.Max(BigDouble.Abs(left), BigDouble.Abs(right));
            if (scale == 0)
            {
                return true;
            }

            BigDouble absDiff = BigDouble.Abs(left - right);
            if (absDiff <= scale * 1e-9)
            {
                return true;
            }

            if (left > 0 && right > 0)
            {
                return BigDouble.Abs(left.log10() - right.log10()) <= 1e-9;
            }

            return false;
        }

        public static string Describe(ValueModifierList list)
        {
            if (list == null)
            {
                return "list=null";
            }

            StringBuilder builder = new();
            builder.Append("mods=[");
            for (int i = 0; i < list.modifiers.Count; i++)
            {
                if (i > 0)
                {
                    builder.Append(", ");
                }
                builder.Append(Format(list.modifiers[i]));
            }
            builder.Append("] exp=[");
            for (int i = 0; i < list.exponents.Count; i++)
            {
                if (i > 0)
                {
                    builder.Append(", ");
                }
                builder.Append(Format(list.exponents[i]));
            }
            builder.Append(']');
            return builder.ToString();
        }

        private static string Format(ValueModifier modifier)
        {
            return $"{modifier.type}(real={BigDoubleBridge.ToNew(modifier.GetRealAdjust())},order={modifier.order})";
        }

        public static void LogUnknown(string context, ValueModifierList list, BigDouble roundTo, string reason)
        {
            if (SuppressUnknownLog)
            {
                return;
            }

            string key = context + "|" + Describe(list) + "|" + roundTo.ToString() + "|" + reason;
            if (!LoggedUnknown.Add(key))
            {
                return;
            }

            ModLogger.Warn(
                $"[ScalingModel] Unsupported cost stack for {context}; gains will be 0. " +
                $"stack={Describe(list)} round={roundTo} reason={reason}");
        }

        public readonly struct BucketResult
        {
            public readonly BigDouble Count;
            public readonly BigDouble Cost;

            public BucketResult(BigDouble count, BigDouble cost)
            {
                Count = count;
                Cost = cost;
            }
        }
    }

    /// <summary>
    /// Exact inverse of the game's <see cref="LeveledValue.AtLevel"/> scaling models.
    /// Returns the largest level whose requirement is at most the supplied target.
    /// All supported shapes are monotonic and solved in O(1); no iteration over levels.
    /// </summary>
    internal static class AchievementTierModel
    {
        public static BigDouble MaxLevel(LeveledValue leveled, BigDouble target)
        {
            BigDouble raw = MaxLevelRaw(leveled, target);
            if (raw <= 0 || BigDouble.IsInfinity(raw) || BigDouble.IsNaN(raw)
                || raw > int.MaxValue - 2)
            {
                return raw;
            }

            long level = raw.floor().ToInt();
            for (int i = 0; i < 4 && BigDoubleBridge.ToNew(leveled.AtLevel(level + 1)) <= target; i++)
            {
                level++;
            }
            for (int i = 0; i < 4 && level > 0
                && BigDoubleBridge.ToNew(leveled.AtLevel(level)) > target; i++)
            {
                level--;
            }
            return level;
        }

        private static BigDouble MaxLevelRaw(LeveledValue leveled, BigDouble target)
        {
            if (leveled == null || BigDouble.IsNaN(target))
            {
                return BigDouble.Zero;
            }

            ValueModifier per = leveled.perLevel;
            ValueModifier mod = leveled.modPerLevel;
            BigDouble baseValue = leveled.baseValue;
            if ((object)per == null || per.IsEmpty())
            {
                return target >= baseValue ? BigDouble.PositiveInfinity : BigDouble.Zero;
            }
            if (BigDouble.IsInfinity(target))
            {
                return BigDouble.PositiveInfinity;
            }

            BigDouble a = BigDoubleBridge.ToNew(per.adjustReal);
            bool multiplyInner = per.type == ValueModifier.ValueModifierType.MultiStacking
                || per.type == ValueModifier.ValueModifierType.Exponent;
            if (!(a > 0))
            {
                return BigDouble.Zero;
            }

            bool decreasing = per.type == ValueModifier.ValueModifierType.Reduction
                || (per.type == ValueModifier.ValueModifierType.MultiStacking && a < 1)
                || (per.type == ValueModifier.ValueModifierType.Exponent && a < 1);
            if (decreasing)
            {
                return target >= baseValue ? BigDouble.PositiveInfinity : BigDouble.Zero;
            }

            BigDouble innerTarget;
            switch (per.type)
            {
                case ValueModifier.ValueModifierType.Raw:
                    innerTarget = target - baseValue;
                    break;
                case ValueModifier.ValueModifierType.MultiDiminishing:
                    if (!(baseValue > 0))
                    {
                        return BigDouble.Zero;
                    }
                    innerTarget = target / baseValue - 1;
                    break;
                case ValueModifier.ValueModifierType.Reduction:
                    if (!(target > 0))
                    {
                        return BigDouble.Zero;
                    }
                    innerTarget = baseValue / target - 1;
                    break;
                case ValueModifier.ValueModifierType.MultiStacking:
                    if (!(baseValue > 0) || !(target > 0))
                    {
                        return BigDouble.Zero;
                    }
                    innerTarget = (target / baseValue).log(a);
                    break;
                case ValueModifier.ValueModifierType.Exponent:
                    if (!(baseValue > 1) || !(target > 0))
                    {
                        return BigDouble.Zero;
                    }
                    innerTarget = target.log(baseValue).log(a);
                    break;
                default:
                    return BigDouble.Zero;
            }

            if (BigDouble.IsNaN(innerTarget))
            {
                return BigDouble.Zero;
            }

            if ((object)mod == null || mod.IsEmpty())
            {
                return multiplyInner
                    ? innerTarget
                    : innerTarget / a;
            }

            BigDouble m = BigDoubleBridge.ToNew(mod.adjustReal);
            BigDouble fTarget = multiplyInner ? innerTarget : innerTarget / a;
            switch (mod.type)
            {
                case ValueModifier.ValueModifierType.Raw:
                case ValueModifier.ValueModifierType.MultiDiminishing:
                    BigDouble c = mod.type == ValueModifier.ValueModifierType.Raw && !multiplyInner
                        ? m / a
                        : m;
                    return SolveQuadratic(c, fTarget);
                case ValueModifier.ValueModifierType.MultiStacking:
                    if (!(m > 0))
                    {
                        return BigDouble.Zero;
                    }
                    if (m == 1)
                    {
                        return fTarget;
                    }
                    BigDouble geometric = 1 + fTarget * (m - 1);
                    return geometric > 0
                        ? geometric.log(m)
                        : BigDouble.Zero;
                default:
                    return BigDouble.Zero;
            }
        }

        private static BigDouble SolveQuadratic(BigDouble c, BigDouble f)
        {
            if (c == 0)
            {
                return f;
            }

            BigDouble half = c / 2;
            BigDouble p = 1 - half;
            BigDouble discriminant = p * p + 2 * c * f;
            if (!(discriminant >= 0))
            {
                return BigDouble.Zero;
            }

            BigDouble level = (BigDouble.Sqrt(discriminant) - p) / c;
            return BigDouble.Max(level, BigDouble.Zero);
        }
    }
}
