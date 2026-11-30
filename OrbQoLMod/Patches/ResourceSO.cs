using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;

namespace OrbQoLMod.Patches
{
    // so the way this optimization works rn is a little cursed... gonna redo it later with custom formulas for every modifier path :)
    [HarmonyPatch(typeof(ResourceSO), "CheckIfLeveledUp", [])]
    public static class ResourceSO_CheckIfLeveledUp
    {
        [HarmonyPrefix]
        public static bool Prefix(ResourceSO __instance)
        {
            BigDouble quantity = __instance.quantity;
            BigDouble maxQuantity = __instance.maxQuantity;

            if (quantity < maxQuantity)
            {
                return false;
            }

            ValueModifierList modList = __instance.maxQuantityLevelMods.GetValue();
            BigDouble levelsGained = BigDouble.Zero;

            if (modList != null && modList.modifiers != null && modList.modifiers.Count > 0)
            {
                ValueModifier firstMod = modList.modifiers[0];
                BigDouble adjOne = firstMod.Adjust(1);

                switch (firstMod.type)
                {
                    case ValueModifier.ValueModifierType.Raw:
                    case ValueModifier.ValueModifierType.MultiDiminishing:
                    case ValueModifier.ValueModifierType.Reduction:
                        if (adjOne > 0)
                        {
                            BigDouble half = 0.5 * adjOne;
                            BigDouble b = maxQuantity - half;
                            BigDouble c = -quantity;
                            BigDouble disc = b * b - 4 * half * c;
                            if (disc >= 0)
                            {
                                levelsGained = BigDouble.Floor((-b + BigDouble.Sqrt(disc)) / (2 * half));
                            }
                        }
                        else
                        {
                            levelsGained = BigDouble.Floor(quantity / maxQuantity);
                        }
                        break;

                    case ValueModifier.ValueModifierType.MultiStacking:
                    case ValueModifier.ValueModifierType.Exponent:
                        {
                            BigDouble ratio = quantity / maxQuantity;
                            if (ratio > 1.0 && adjOne > 1.0)
                            {
                                levelsGained = BigDouble.Floor(BigDouble.Log(ratio, adjOne));
                            }
                            break;
                        }

                    default:
                        levelsGained = BigDouble.Floor(quantity / maxQuantity);
                        break;
                }
            }
            else
            {
                levelsGained = BigDouble.Floor(quantity / maxQuantity);
            }

            if (levelsGained <= 0)
            {
                levelsGained = 1;
            }

            long currentLevel = __instance.appliedLevels;
            bool hasExponents = modList.exponents != null && modList.exponents.Count > 0;

            long num;
            BigDouble exactCost;

            if (hasExponents)
            {
                levelsGained = ResourceSO_Helpers.AffordableGainedLevels(modList, maxQuantity, currentLevel, quantity);
                if (levelsGained <= 0)
                {
                    levelsGained = 1;
                }
                num = levelsGained.ToLong();
                exactCost = ResourceSO_Helpers.GetTotalXpRequired(modList, maxQuantity, currentLevel, num);
            }
            else
            {
                num = levelsGained.ToLong();
                long upperBound = levelsGained > long.MaxValue ? long.MaxValue : levelsGained.ToLong();
                long lowerBound = 1;
                long bestGained = 0;

                while (lowerBound <= upperBound)
                {
                    long mid = lowerBound + (upperBound - lowerBound) / 2;
                    BigDouble cost = modList.MultiplyScalar(mid).Adjust(maxQuantity);

                    if (cost <= quantity)
                    {
                        bestGained = mid;
                        lowerBound = mid + 1;
                    }
                    else
                    {
                        upperBound = mid - 1;
                    }
                }

                levelsGained = bestGained;
                exactCost = modList.MultiplyScalar(levelsGained).Adjust(maxQuantity);
            }

            __instance.quantity = BigDouble.Max(0, quantity - exactCost);
            __instance.appliedLevels += num;
            __instance.ApplyLevels();

            while (__instance.quantity >= __instance.maxQuantity)
            {
                __instance.quantity -= __instance.maxQuantity;
                __instance.appliedLevels += 1L;
                num += 1L;
                __instance.ApplyLevels();
            }

            List<TooltipNode> item = GainEffect.ExecuteAndRetrieve(__instance.perLevelGainEffects, ScalingInfo.Default(), num).Item1;
            GlobalVariables.GetLevelSfx().Play();
            if (__instance.levelVariable != null)
            {
                EventLogManager.CreateLogPopup(TooltipNode.List(
                [
                    __instance.levelVariable.GetNamedDisplayNode("+" + num.ToString())
                ]).Concat(item).ToList());
                EventLogManager.CreateLog("Leveled", __instance.levelVariable).SetExtra("Lv " + (__instance.appliedLevels - num).ToString() + " -> " + __instance.appliedLevels.ToString());
            }
            else
            {
                EventLogManager.CreateLogPopup(TooltipNode.List(
                [
                    __instance.CreateTooltipNode("+" + num.ToString(), "Level")
                ]).Concat(item).ToList());
                EventLogManager.CreateLog("Completed", __instance).SetExtra("Lv " + (__instance.appliedLevels - num).ToString() + " -> " + __instance.appliedLevels.ToString());
            }

            return false;
        }
        public static class ResourceSO_Helpers
        {
            /// <summary>
            /// O(1) cost model for resources whose maxQuantityLevelMods include an Exponent modifier.
            /// Measured in levels-gained (d) from the CURRENT level, so it supports starting at non-zero levels:
            ///   log10(cost_d) = a*d^2 + bEff*d + cEff, where
            ///   a     = e * log10(s)
            ///   bEff  = log10(s) + 2*a*currentLevel
            ///   cEff  = log10(currentMaxQuantity)
            /// and cost_d is the XP to buy the (d+1)-th level from the current level.
            /// NOTE: This probably only works for Modifier MultiStacking with Exponent MultiDiminishing.
            /// </summary>
            public static BigDouble GetTotalXpRequired(ValueModifierList modList, BigDouble currentMaxQuantity, long currentLevel, long gainedLevels)
            {
                if (gainedLevels <= 0)
                {
                    return BigDouble.Zero;
                }

                BigDouble total = BigDouble.Zero;
                long d = gainedLevels - 1;
                while (d >= 0)
                {
                    BigDouble term = CostAtLevel(modList, currentLevel, currentMaxQuantity, d);
                    if (total > 0 && term < total * 1e-16)
                    {
                        break;
                    }
                    total += term;
                    d--;
                }
                return total;
            }

            public static long AffordableGainedLevels(ValueModifierList modList, BigDouble currentMaxQuantity, long currentLevel, BigDouble availableXp)
            {
                (double a, double bEff, double cEff) = Coeffs(modList, currentLevel, currentMaxQuantity);
                double logXp = BigDouble.Log10(availableXp);
                double cEff2 = cEff - logXp;
                double discriminant = (bEff * bEff) - (4.0 * a * cEff2);
                if (discriminant < 0)
                {
                    return 0;
                }
                double gained = (-bEff + Math.Sqrt(discriminant)) / (2.0 * a);
                long estimate = (long)Math.Max(0, Math.Floor(gained));

                while (estimate > 0 && GetTotalXpRequired(modList, currentMaxQuantity, currentLevel, estimate) > availableXp)
                {
                    estimate--;
                }
                while (GetTotalXpRequired(modList, currentMaxQuantity, currentLevel, estimate + 1) <= availableXp)
                {
                    estimate++;
                }
                return estimate;
            }
            private static (double a, double bEff, double cEff) Coeffs(ValueModifierList modList, long currentLevel, BigDouble currentMaxQuantity)
            {
                ValueModifier stacking = modList.modifiers.First(m => m.type == ValueModifier.ValueModifierType.MultiStacking);
                ValueModifier exponent = modList.exponents.First(m => m.type == ValueModifier.ValueModifierType.MultiDiminishing);
                double s = stacking.GetRealAdjust().ToDouble();
                double e = exponent.GetRealAdjust().ToDouble();
                double logS = Math.Log10(s);
                double a = e * logS;
                double bEff = logS + (2.0 * a * currentLevel);
                double cEff = BigDouble.Log10(currentMaxQuantity);
                return (a, bEff, cEff);
            }
            private static BigDouble CostAtLevel(ValueModifierList modList, long currentLevel, BigDouble currentMaxQuantity, long d)
            {
                (double a, double bEff, double cEff) = Coeffs(modList, currentLevel, currentMaxQuantity);
                double logCost = (a * d * d) + (bEff * d) + cEff;
                return BigDouble.Pow(10, logCost);
            }
        }
    }
}