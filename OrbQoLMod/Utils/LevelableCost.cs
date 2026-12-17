using System;
using System.Collections.Generic;
using OrbQoLMod.Patches;

namespace OrbQoLMod.Helpers
{
    using BigDouble = BreakEternity.BigDouble;

    internal static class LevelableCost_Helpers
    {
        public static BigDouble ApplyModifier(ValueModifier modifier, BigDouble baseValue, BigDouble scalar)
        {
            if ((object)modifier == null || modifier.IsEmpty())
            {
                return baseValue;
            }

            BigDouble adjust = BigDoubleBridge.ToNew(modifier.adjustReal);
            return modifier.type switch
            {
                ValueModifier.ValueModifierType.Raw => baseValue + adjust * scalar,
                ValueModifier.ValueModifierType.MultiDiminishing =>
                    baseValue * (BigDouble.One + adjust * scalar),
                ValueModifier.ValueModifierType.MultiStacking =>
                    baseValue * BigDouble.Pow(adjust, scalar),
                ValueModifier.ValueModifierType.Reduction =>
                    baseValue / (BigDouble.One + adjust * scalar),
                ValueModifier.ValueModifierType.Exponent =>
                    BigDouble.Pow(baseValue, BigDouble.Pow(adjust, scalar)),
                _ => baseValue
            };
        }

        public static ResourceCostList AtLevel(
            ResourceCostList baseCost, ValueModifier perLevel, BigDouble levelN)
        {
            ResourceCostList result = new ResourceCostList();
            if (baseCost?.costs == null)
            {
                return result;
            }

            BigDouble scalar = BigDouble.Max(levelN - BigDouble.One, BigDouble.Zero);
            foreach (ResourceTuple tuple in baseCost.costs)
            {
                BigDouble value = ApplyModifier(
                    perLevel, BigDoubleBridge.ToNew(tuple.GetValue()), scalar);
                result.costs.Add(new ResourceTuple(tuple.resource, BigDoubleBridge.ToOld(value)));
            }
            return result;
        }

        public static ResourceCostList SumToLevel(
            ResourceCostList baseCost, ValueModifier perLevel, BigDouble levelMinusOne)
        {
            ResourceCostList result = new ResourceCostList();
            if (baseCost?.costs == null || levelMinusOne < 0)
            {
                return result;
            }

            BigDouble count = levelMinusOne + BigDouble.One;
            BigDouble arithmeticSum = count * (count + BigDouble.One) / 2;
            foreach (ResourceTuple tuple in baseCost.costs)
            {
                BigDouble baseValue = BigDoubleBridge.ToNew(tuple.GetValue());
                BigDouble adjust = BigDoubleBridge.ToNew(perLevel.adjustReal);
                BigDouble value = perLevel.type switch
                {
                    ValueModifier.ValueModifierType.Raw =>
                        baseValue * count + adjust * arithmeticSum,
                    ValueModifier.ValueModifierType.MultiDiminishing =>
                        baseValue * count + baseValue * adjust * arithmeticSum,
                    ValueModifier.ValueModifierType.MultiStacking when adjust == 1 =>
                        baseValue * count,
                    ValueModifier.ValueModifierType.MultiStacking =>
                        baseValue * (BigDouble.Pow(adjust, count) - BigDouble.One) / (adjust - BigDouble.One),
                    _ => ApplyModifier(perLevel, baseValue, levelMinusOne) * count
                };
                result.costs.Add(new ResourceTuple(tuple.resource, BigDoubleBridge.ToOld(value)));
            }
            return result;
        }

        public static ResourceCostList Multiply(ResourceCostList cost, BigDouble factor)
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

        public static BigDouble MaxFreeLevels(
            ResourceCostList freeCost, BigDouble currentFree, int selection)
        {
            if (freeCost == null || freeCost.costs.Count == 0)
            {
                return BigDouble.Zero;
            }

            BigDouble limit = BigDouble.PositiveInfinity;
            foreach (ResourceTuple tuple in freeCost.costs)
            {
                if (tuple.resource == null)
                {
                    continue;
                }
                BigDouble cost = BigDoubleBridge.ToNew(tuple.GetValue());
                if (cost <= 0)
                {
                    continue;
                }
                BigDouble resourceAvailable = BigDoubleBridge.ToNew(tuple.resource.quantity);
                limit = BigDouble.Min(limit, resourceAvailable / cost);
            }
            if (BigDouble.IsInfinity(limit) || BigDouble.IsNaN(limit))
            {
                return BigDouble.Zero;
            }

            BigDouble available = BigDouble.Max(limit - currentFree, BigDouble.Zero);
            return MultiBuy_Helpers.Resolve(available);
        }

        public static ResourceCostList Zero(ResourceCostList cost)
        {
            ResourceCostList result = new ResourceCostList();
            if (cost?.costs == null)
            {
                return result;
            }
            foreach (ResourceTuple tuple in cost.costs)
            {
                result.costs.Add(new ResourceTuple(tuple.resource, BigDoubleBridge.ToOld(BigDouble.Zero)));
            }
            return result;
        }

        public static BigDouble GetFreeMax(ResourceCostList freeCost)
        {
            if (freeCost?.costs == null || freeCost.costs.Count == 0)
            {
                return BigDouble.Zero;
            }
            BigDouble limit = BigDouble.PositiveInfinity;
            foreach (ResourceTuple tuple in freeCost.costs)
            {
                if (tuple.resource == null)
                {
                    continue;
                }
                BigDouble cost = BigDoubleBridge.ToNew(tuple.GetValue());
                if (cost <= 0)
                {
                    continue;
                }
                BigDouble available = BigDoubleBridge.ToNew(
                    tuple.resource.GetDisplayQuantity());
                limit = BigDouble.Min(limit, available / cost);
            }
            if (BigDouble.IsInfinity(limit) || BigDouble.IsNaN(limit))
            {
                return BigDouble.Zero;
            }
            return ClampToAffordable(
                limit.floor(), count => Multiply(freeCost, count));
        }

        public static BigDouble ClampToAffordable(
            BigDouble count, Func<BigDouble, ResourceCostList> costAt)
        {
            if (BigDouble.IsNaN(count))
            {
                return BigDouble.Zero;
            }
            if (count <= 0 || costAt == null)
            {
                return BigDouble.Max(count, BigDouble.Zero);
            }
            if (HasEnough(costAt(count)))
            {
                return count;
            }

            BigDouble probe = count;
            for (int i = 0; i < 10 && probe > 0; i++)
            {
                if (HasEnough(costAt(probe)))
                {
                    return probe;
                }

                BigDouble ratio = GetAffordabilityRatio(costAt(probe));
                if (!(ratio > 1))
                {
                    return probe;
                }

                BigDouble reduced = probe / ratio;
                if (!(reduced < probe))
                {
                    reduced = probe - BigDouble.One;
                }
                if (!(reduced > 0))
                {
                    return BigDouble.Zero;
                }
                probe = BigDouble.Floor(reduced);
            }
            return probe > 0 ? probe : BigDouble.Zero;
        }

        private static BigDouble GetAffordabilityRatio(ResourceCostList cost)
        {
            BigDouble ratio = BigDouble.One;
            if (cost?.costs == null)
            {
                return ratio;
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

                BigDouble available = tuple.resource.bandwidthResource
                    ? BigDoubleBridge.ToNew(tuple.resource.GetMissing())
                    : BigDoubleBridge.ToNew(tuple.resource.quantity);
                if (!(available > 0))
                {
                    return BigDouble.PositiveInfinity;
                }

                ratio = BigDouble.Max(ratio, value / available);
            }
            return ratio;
        }

        private static bool HasEnough(ResourceCostList cost)
        {
            return cost == null || cost.costs == null
                || cost.costs.Count == 0 || cost.HasEnough();
        }

        public static ResourceCostList Subtract(
            ResourceCostList end, ResourceCostList start)
        {
            Dictionary<ResourceSO, BigDouble> values = new Dictionary<ResourceSO, BigDouble>();
            if (end?.costs != null)
            {
                foreach (ResourceTuple tuple in end.costs)
                {
                    if (tuple.resource != null)
                    {
                        values[tuple.resource] = BigDoubleBridge.ToNew(tuple.GetValue());
                    }
                }
            }
            if (start?.costs != null)
            {
                foreach (ResourceTuple tuple in start.costs)
                {
                    if (tuple.resource != null)
                    {
                        BigDouble value = BigDoubleBridge.ToNew(tuple.GetValue());
                        values[tuple.resource] = values.TryGetValue(
                            tuple.resource, out BigDouble current)
                            ? current - value
                            : -value;
                    }
                }
            }
            ResourceCostList result = new ResourceCostList();
            foreach (KeyValuePair<ResourceSO, BigDouble> pair in values)
            {
                result.costs.Add(new ResourceTuple(
                    pair.Key, BigDoubleBridge.ToOld(pair.Value)));
            }
            return result;
        }

        public static ResourceCostList BatchCost(
            ResourceCostList baseCost, ValueModifier perLevel,
            BigDouble startOwned, BigDouble count)
        {
            if (count <= 0)
            {
                return new ResourceCostList();
            }
            BigDouble last = startOwned + count - BigDouble.One;
            ResourceCostList end = SumToLevel(baseCost, perLevel, last);
            ResourceCostList start = startOwned > 0
                ? SumToLevel(baseCost, perLevel, startOwned - BigDouble.One)
                : new ResourceCostList();
            return Subtract(end, start);
        }
    }
}

