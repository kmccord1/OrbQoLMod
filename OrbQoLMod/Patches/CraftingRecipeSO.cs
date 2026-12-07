using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

using OrbQoLMod.Helpers;


namespace OrbQoLMod.Patches
{
    using BigDouble = BreakEternity.BigDouble;

    internal static class CraftingRecipeSO_Helpers
    {
        private static readonly BigDouble MaxLevel = BigDouble.Pow(10, 1e30);
        private const int ExactLevelCount = 64;
        private const int TailTermCount = 24;

        public static global::BigDouble GetMaxAffordable(CraftingRecipeSO recipe, global::BigDouble prevQuantity)
        {
            BigDouble max = recipe.useQuantityAsLevel
                ? GetMaxAffordableLevels(recipe, BigDoubleBridge.ToNew(prevQuantity))
                : GetMaxAffordableQuantity(recipe.GetCachedBaseCost());
            return BigDoubleBridge.ToOld(max);
        }

        public static global::BigDouble GetMultiBuyQuantity(CraftingRecipeSO recipe, global::BigDouble prevQuantity)
        {
            int multiBuy = GlobalVariables.GetMultiBuy();
            BigDouble max = BigDoubleBridge.ToNew(GetMaxAffordable(recipe, prevQuantity));

            if (multiBuy <= 1)
            {
                return max >= 1 ? 1 : 0;
            }

            if (multiBuy <= 99)
            {
                return (max * multiBuy / 100).ceil();
            }

            return BigDoubleBridge.ToOld(max);
        }

        public static global::BigDouble GetPurchaseQuantity(CraftingRecipeSO recipe, global::BigDouble prevQuantity)
        {
            BigDouble previous = BigDoubleBridge.ToNew(prevQuantity);

            if (!UseStartingLevel(recipe, previous))
            {
                return GetMultiBuyQuantity(recipe, prevQuantity);
            }

            BigDouble starting = BigDoubleBridge.ToNew(recipe.GetStartingQuantity());

            if ((int)GlobalVariables.GetMultiBuy() <= 1)
            {
                return BigDoubleBridge.ToOld(starting);
            }

            return BigDoubleBridge.ToOld(BigDoubleBridge.ToNew(GetMultiBuyQuantity(recipe, recipe.GetStartingQuantity())) + starting);
        }

        private sealed class PurchaseQuantityCache
        {
            public int Selection;
            public BigDouble StartLevel;
            public float NextUpdate;
            public BigDouble Quantity;
        }

        private static readonly ConditionalWeakTable<CraftingRecipeSO, PurchaseQuantityCache>
            PurchaseQuantityCaches = new();

        public static global::BigDouble GetPurchaseQuantityCached(
            CraftingRecipeSO recipe, global::BigDouble prevQuantity)
        {
            BigDouble previous = BigDoubleBridge.ToNew(prevQuantity).floor();
            int selection = GlobalVariables.GetMultiBuy();
            float now = Time.realtimeSinceStartup;
            PurchaseQuantityCache cache = PurchaseQuantityCaches.GetValue(
                recipe, static _ => new PurchaseQuantityCache());
            if (cache.Selection == selection
                && cache.StartLevel == previous
                && now < cache.NextUpdate)
            {
                return BigDoubleBridge.ToOld(cache.Quantity);
            }

            cache.Selection = selection;
            cache.StartLevel = previous;
            cache.Quantity = BigDoubleBridge.ToNew(
                GetPurchaseQuantity(recipe, prevQuantity));
            cache.NextUpdate = now + 0.2f;
            return BigDoubleBridge.ToOld(cache.Quantity);
        }

        public static ResourceCostList GetNextCost(CraftingRecipeSO recipe, global::BigDouble nextQuantity)
        {
            if (!recipe.useQuantityAsLevel)
            {
                return recipe.GetCachedBaseCost();
            }

            return SetToLevel(recipe.GetCachedBaseCost(), recipe.GetTrueCostPerLevelMod(), BigDoubleBridge.ToNew(nextQuantity));
        }

        public static ResourceCostList GetNextMultiCost(CraftingRecipeSO recipe, global::BigDouble purchaseQuantity)
        {
            if (!recipe.useQuantityAsLevel)
            {
                return recipe.GetCachedBaseCost().Multiply(purchaseQuantity);
            }

            return SetToLevel(recipe.GetCachedBaseCost(), recipe.GetTrueCostPerLevelMod(), BigDoubleBridge.ToNew(purchaseQuantity));
        }


        public static ResourceCostList GetTotalCost(CraftingRecipeSO recipe, global::BigDouble currentQuantity, global::BigDouble addQuantity)
        {
            ResourceCostList baseCost = recipe.GetCachedBaseCost();
            BigDouble add = BigDoubleBridge.ToNew(addQuantity);

            if (!recipe.useQuantityAsLevel)
            {
                return baseCost.Multiply(add);
            }

            return SumLevels(baseCost, recipe.GetTrueCostPerLevelMod(), BigDoubleBridge.ToNew(currentQuantity), add);
        }

        public static global::BigDouble CalcTotalCostValue(CraftingRecipeSO recipe, global::BigDouble quantity)
        {
            if (!recipe.useQuantityAsLevel)
            {
                return recipe.GetCachedBaseCost().Multiply(quantity).GetTotalRarityCost();
            }

            return SetToLevel(recipe.GetCachedBaseCost(), recipe.GetTrueCostPerLevelMod(), BigDoubleBridge.ToNew(quantity)).GetTotalRarityCost();
        }

        public static global::BigDouble GetMagnitudeOrder(CraftingRecipeSO recipe, global::BigDouble quantity)
        {
            if (recipe.useQuantityAsLevel)
            {
                return quantity;
            }

            BigDouble value = BigDoubleBridge.ToNew(quantity);
            BigDouble magnitude = BigDoubleBridge.ToNew(recipe.GetMagnitude());
            return BigDoubleBridge.ToOld(value.log(magnitude));
        }
        public static ScalingInfo GetQuanLvScalingInfo(CraftingRecipeSO recipe, global::BigDouble quantity)
        {
            return new ScalingInfo
            {
                Level = BigDoubleBridge.ToOld(BigDoubleBridge.ToNew(quantity).round()),
                Power = recipe.GetPower(),
                Speed = recipe.GetSpeed()
            };
        }

        public static ScalingInfo GetTrueScalingInfo(CraftingRecipeSO recipe, global::BigDouble quantity)
        {
            if (!recipe.useQuantityAsLevel)
            {
                return recipe.GetScalingInfo();
            }

            return GetQuanLvScalingInfo(recipe, quantity);
        }

        private static bool UseStartingLevel(CraftingRecipeSO recipe, BigDouble prevQuantity)
        {
            if (prevQuantity <= 0)
            {
                return recipe.GetMainType().isLevelType;
            }

            return false;
        }

        private static ResourceCostList SetToLevel(ResourceCostList baseCost, ValueModifierList perLevelModifiers, BigDouble level)
        {
            if (level <= 1)
            {
                return new ResourceCostList(baseCost.costs);
            }

            return new ResourceCostList(baseCost.costs.Select(cost => cost.NewValue(perLevelModifiers.MultiplyScalar(level - 1).Adjust(cost.GetValue()))).ToList());
        }

        private static ResourceCostList SumLevels(ResourceCostList baseCost, ValueModifierList perLevelModifiers, BigDouble startLevel, BigDouble count)
        {
            if (count <= 0)
            {
                return new ResourceCostList();
            }

            if (count <= ExactLevelCount)
            {
                ResourceCostList total = new ResourceCostList();
                for (BigDouble offset = count - 1; offset >= 0; offset -= 1)
                {
                    total = total.Add(SetToLevel(baseCost, perLevelModifiers, startLevel + offset + 1));
                }
                return total;
            }


            ResourceCostList sum = new ResourceCostList();
            for (int i = 0; i < TailTermCount; i++)
            {
                ResourceCostList term = SetToLevel(baseCost, perLevelModifiers, startLevel + count - i);
                if (i > 0 && IsNegligible(term, sum))
                {
                    break;
                }
                sum = sum.Add(term);
            }
            return sum;
        }

        private static bool IsNegligible(ResourceCostList term, ResourceCostList sum)
        {
            foreach (ResourceTuple cost in term.costs)
            {
                ResourceTuple total = sum.costs.Find(entry => entry.resource == cost.resource);
                if (total.resource == null || cost.GetValue() >= total.GetValue() * 1e-15)
                {
                    return false;
                }
            }
            return true;
        }

        private static BigDouble GetMaxAffordableLevels(CraftingRecipeSO recipe, BigDouble startLevel)
        {
            startLevel = startLevel.floor();

            ResourceCostList baseCost = recipe.GetCachedBaseCost();
            ValueModifierList perLevelModifiers = recipe.GetTrueCostPerLevelMod();

            if (baseCost.costs.Count == 0)
            {
                return MaxLevel;
            }

            if (!SetToLevel(baseCost, perLevelModifiers, startLevel + 1).HasEnough())
            {
                return 0;
            }

            BigDouble maxBase = BigDoubleBridge.ToNew(baseCost.MaximumCostTimes());
            if (maxBase <= 1)
            {
                return 1;
            }

            if (!TryGetCostModel(perLevelModifiers, out BigDouble multiplier, out BigDouble exponent))
            {
                return ClampLevels(
                    baseCost, perLevelModifiers, startLevel,
                    BigDouble.Min(maxBase, MaxLevel));
            }

            BigDouble maxAdditional = BigDouble.MaxValue;

            foreach (ResourceTuple cost in baseCost.costs)
            {
                if (cost.resource == null || cost.GetValue() <= 0)
                {
                    continue;
                }

                BigDouble maxSpends = BigDoubleBridge.ToNew(cost.resource.GetMaxSpends(cost.GetValue()));
                if (maxSpends <= 0)
                {
                    return 0;
                }

                if (maxSpends <= 1)
                {
                    maxAdditional = BigDouble.Min(maxAdditional, 1);
                    continue;
                }

                BigDouble logMaxSpends = maxSpends.log(multiplier) - (multiplier / (multiplier - 1)).log(multiplier) * 1.01;
                if (logMaxSpends <= 0)
                {
                    maxAdditional = BigDouble.Min(maxAdditional, 1);
                    continue;
                }


                BigDouble scaled;
                if (exponent > 0)
                {
                    scaled = ((1 + 4 * exponent * logMaxSpends).sqrt() - 1) / (2 * exponent);
                }
                else
                {
                    scaled = logMaxSpends;
                }

                BigDouble additional = (scaled + 1 - startLevel).floor();
                if (additional > MaxLevel)
                {
                    additional = MaxLevel;
                }

                if (additional < maxAdditional)
                {
                    maxAdditional = additional;
                }
            }

            if (maxAdditional == BigDouble.MaxValue)
            {
                return ClampLevels(
                    baseCost, perLevelModifiers, startLevel,
                    BigDouble.Min(maxBase, MaxLevel));
            }

            BigDouble result = BigDouble.Max(maxAdditional, 0);
            if (result <= ExactLevelCount)
            {
                if (result > 1 && !SumLevels(baseCost, perLevelModifiers, startLevel, result).HasEnough())
                {
                    result -= 1;
                }

                for (int i = 0; i < 4; i++)
                {
                    if (!SumLevels(baseCost, perLevelModifiers, startLevel, result + 1).HasEnough())
                    {
                        break;
                    }
                    result += 1;
                }
            }

            return ClampLevels(
                baseCost, perLevelModifiers, startLevel, result);
        }

        private static BigDouble ClampLevels(
            ResourceCostList baseCost,
            ValueModifierList perLevelModifiers,
            BigDouble startLevel,
            BigDouble count)
        {
            if (count <= 0)
            {
                return BigDouble.Zero;
            }

            if (SumLevels(baseCost, perLevelModifiers, startLevel, count).HasEnough())
            {
                return count;
            }

            BigDouble probe = count;
            for (int i = 0; i < 8 && probe > 0; i++)
            {
                probe -= BigDouble.One;
                if (probe <= 0)
                {
                    return BigDouble.Zero;
                }
                if (SumLevels(baseCost, perLevelModifiers, startLevel, probe).HasEnough())
                {
                    return probe;
                }
            }

            for (int i = 0; i < 16 && probe > 1; i++)
            {
                probe = (probe * 0.5).floor();
                if (probe <= 0)
                {
                    return BigDouble.Zero;
                }
                if (SumLevels(baseCost, perLevelModifiers, startLevel, probe).HasEnough())
                {
                    return probe;
                }
            }
            return BigDouble.Zero;
        }


        private static BigDouble GetMaxAffordableQuantity(ResourceCostList baseCost)
        {
            if (baseCost.costs.Count == 0)
            {
                return MaxLevel;
            }

            BigDouble max = BigDouble.PositiveInfinity;
            foreach (ResourceTuple cost in baseCost.costs)
            {
                if (cost.resource == null || cost.GetValue() <= 0)
                {
                    continue;
                }

                BigDouble maxSpends = BigDoubleBridge.ToNew(cost.resource.GetMaxSpends(cost.GetValue()));
                if (BigDouble.IsNaN(maxSpends))
                {
                    return 0;
                }

                if (maxSpends < max)
                {
                    max = maxSpends;
                }
            }

            if (BigDouble.IsInfinity(max))
            {
                return MaxLevel;
            }

            return BigDouble.Max(max, 0);
        }

        private static bool TryGetCostModel(ValueModifierList perLevelModifiers, out BigDouble multiplier, out BigDouble exponent)

        {
            multiplier = BigDouble.Zero;
            exponent = BigDouble.Zero;

            if (perLevelModifiers.modifiers.Count != 1)
            {
                return false;
            }

            ValueModifier main = perLevelModifiers.modifiers[0];
            if (main.type != ValueModifier.ValueModifierType.MultiStacking)
            {
                return false;
            }

            multiplier = BigDoubleBridge.ToNew(main.adjustReal);
            if (multiplier <= 1)
            {
                return false;
            }

            if (perLevelModifiers.exponents.Count == 0)
            {
                return true;
            }

            if (perLevelModifiers.exponents.Count != 1)
            {
                return false;
            }

            ValueModifier plus = perLevelModifiers.exponents[0];
            if (plus.type != ValueModifier.ValueModifierType.MultiDiminishing)
            {
                return false;
            }

            exponent = BigDoubleBridge.ToNew(plus.adjustReal);
            return exponent > 0;
        }
    }

    [HarmonyPatch]
    internal static class CraftLevelCallRedirectPatch
    {
        private static readonly MethodInfo GetMultiBuyMethod = AccessTools.Method(typeof(CraftingRecipeSO), "GetMultiBuyQuantity");
        private static readonly MethodInfo GetPurchaseMethod = AccessTools.Method(typeof(CraftingRecipeSO), "GetPurchaseQuantity");
        private static readonly MethodInfo GetPurchaseCachedMethod = AccessTools.Method(typeof(CraftingRecipeSO_Helpers), nameof(CraftingRecipeSO_Helpers.GetPurchaseQuantityCached));
        private static readonly MethodInfo CalcCostValueMethod = AccessTools.Method(typeof(CraftingRecipeSO), "CalcTotalCostValue");
        private static readonly MethodInfo MagnitudeOrderMethod = AccessTools.Method(typeof(CraftingRecipeSO), nameof(CraftingRecipeSO.GetMagnitudeOrder));

        private static readonly Dictionary<MethodInfo, MethodInfo> Redirects = new Dictionary<MethodInfo, MethodInfo>
        {
            { GetMultiBuyMethod, AccessTools.Method(typeof(CraftingRecipeSO_Helpers), nameof(CraftingRecipeSO_Helpers.GetMultiBuyQuantity)) },
            { GetPurchaseMethod, AccessTools.Method(typeof(CraftingRecipeSO_Helpers), nameof(CraftingRecipeSO_Helpers.GetPurchaseQuantity)) },
            { CalcCostValueMethod, AccessTools.Method(typeof(CraftingRecipeSO_Helpers), nameof(CraftingRecipeSO_Helpers.CalcTotalCostValue)) },
            { MagnitudeOrderMethod, AccessTools.Method(typeof(CraftingRecipeSO_Helpers), nameof(CraftingRecipeSO_Helpers.GetMagnitudeOrder)) }
        };

        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(UICraftingRecipe), "RenderResourceCost");
            yield return AccessTools.Method(typeof(UICraftingRecipe), "CheckPurchaseQuantity");
            yield return AccessTools.Method(typeof(UICraftingPage), "ContextRecipeClick");
            yield return AccessTools.Method(typeof(UICraftingPage), "ContextRecipeInteraction");
            yield return AccessTools.Method(typeof(CraftingRecipeSO), nameof(CraftingRecipeSO.Execute));
            yield return AccessTools.Method(typeof(CraftingInstance), nameof(CraftingInstance.SetQuantity));
            yield return AccessTools.Method(typeof(CraftingRecipeSO), nameof(CraftingRecipeSO.CalcTimeToComplete));
        }

        private static IEnumerable<CodeInstruction> Transpiler(
            IEnumerable<CodeInstruction> instructions, MethodBase __originalMethod)
        {
            bool useCached = __originalMethod != null
                && (__originalMethod.Name == nameof(UICraftingRecipe.CheckPurchaseQuantity)
                    || __originalMethod.Name == "RenderResourceCost"
                    || __originalMethod.Name == nameof(UICraftingPage.ContextRecipeInteraction));
            foreach (CodeInstruction instruction in instructions)
            {
                if (instruction.operand is MethodInfo called
                    && (instruction.opcode == OpCodes.Call || instruction.opcode == OpCodes.Callvirt))
                {
                    if (called == GetPurchaseMethod)
                    {
                        instruction.opcode = OpCodes.Call;
                        instruction.operand = useCached ? GetPurchaseCachedMethod : AccessTools.Method(typeof(CraftingRecipeSO_Helpers), nameof(CraftingRecipeSO_Helpers.GetPurchaseQuantity));
                    }
                    else if (Redirects.TryGetValue(called, out MethodInfo replacement))
                    {
                        instruction.opcode = OpCodes.Call;
                        instruction.operand = replacement;
                    }
                }

                yield return instruction;
            }
        }
    }

    [HarmonyPatch(typeof(CraftingRecipeSO), nameof(CraftingRecipeSO.GetNextCost))]
    internal static class CraftingRecipeSO_GetNextCost
    {
        [HarmonyPrefix]
        private static bool Prefix(CraftingRecipeSO __instance, global::BigDouble nextQuantity, ref ResourceCostList __result)
        {
            __result = CraftingRecipeSO_Helpers.GetNextCost(__instance, nextQuantity);
            return false;
        }
    }

    [HarmonyPatch(typeof(CraftingRecipeSO), nameof(CraftingRecipeSO.GetNextMultiCost))]
    internal static class CraftingRecipeSO_GetNextMultiCost
    {
        [HarmonyPrefix]
        private static bool Prefix(CraftingRecipeSO __instance, global::BigDouble purchaseQuantity, ref ResourceCostList __result)
        {
            __result = CraftingRecipeSO_Helpers.GetNextMultiCost(__instance, purchaseQuantity);
            return false;
        }
    }

    [HarmonyPatch(typeof(CraftingRecipeSO), nameof(CraftingRecipeSO.GetTotalCost))]
    internal static class CraftingRecipeSO_GetTotalCost
    {
        [HarmonyPrefix]
        private static bool Prefix(CraftingRecipeSO __instance, global::BigDouble currentQuantity, global::BigDouble addQuantity, ref ResourceCostList __result)
        {
            __result = CraftingRecipeSO_Helpers.GetTotalCost(__instance, currentQuantity, addQuantity);
            return false;
        }
    }

    [HarmonyPatch(typeof(CraftingRecipeSO), nameof(CraftingRecipeSO.GetQuanLvScalingInfo))]
    internal static class CraftingRecipeSO_GetQuanLvScalingInfo
    {
        [HarmonyPrefix]
        private static bool Prefix(CraftingRecipeSO __instance, global::BigDouble quantity, ref ScalingInfo __result)
        {
            __result = CraftingRecipeSO_Helpers.GetQuanLvScalingInfo(__instance, quantity);
            return false;
        }
    }

    [HarmonyPatch(typeof(CraftingRecipeSO), nameof(CraftingRecipeSO.CalcAutomatedQuantity))]
    internal static class CraftingRecipeSO_CalcAutomatedQuantity
    {
        [HarmonyPrefix]
        private static bool Prefix(global::BigDouble quantity, ref int __result)
        {
            BigDouble log = BigDoubleBridge.ToNew(quantity).log(BigDoubleBridge.ToNew(CraftingRecipeSO.AutomatedMagnitude));
            __result = log.ToInt();
            if (__result < 0)
            {
                __result = 0;
            }
            return false;
        }
    }
    [HarmonyPatch(typeof(CraftingRecipeSO), nameof(CraftingRecipeSO.GetTrueScalingInfo))]
    internal static class CraftingRecipeSO_GetTrueScalingInfo
    {
        [HarmonyPrefix]
        private static bool Prefix(CraftingRecipeSO __instance, global::BigDouble quantity, ref ScalingInfo __result)
        {
            __result = CraftingRecipeSO_Helpers.GetTrueScalingInfo(__instance, quantity);
            return false;
        }
    }

    [HarmonyPatch(typeof(CraftingRecipeSO), nameof(CraftingRecipeSO.GetStartingQuantity))]
    internal static class CraftingRecipeSO_GetStartingQuantity
    {
        [HarmonyPrefix]
        private static bool Prefix(CraftingRecipeSO __instance, ref global::BigDouble __result)
        {
            CraftingRecipeTypeSO mainType = __instance.GetMainType();
            if (mainType == null || !mainType.isLevelType)
            {
                return true;
            }

            __result = BigDoubleBridge.ToOld(
                CraftingRecipeTypeSO_LevelHelpers.GetStartingLevel(mainType));
            return false;
        }
    }

    [HarmonyPatch(typeof(CraftingRecipeSO), nameof(CraftingRecipeSO.PurchaseQuantity))]
    internal static class CraftingRecipeSO_PurchaseQuantity
    {
        [HarmonyPostfix]
        private static void Postfix(
            CraftingRecipeSO __instance,
            global::BigDouble purchasedQuantity,
            global::BigDouble prevQuantity)
        {
            if (purchasedQuantity <= 0)
            {
                return;
            }

            CraftingRecipeTypeSO mainType = __instance.GetMainType();
            if (mainType == null || !mainType.isLevelType)
            {
                return;
            }

            BigDouble max = BigDoubleBridge.ToNew(purchasedQuantity)
                + BigDoubleBridge.ToNew(prevQuantity);
            CraftingRecipeTypeSO_LevelHelpers.SetMaxStartingLevel(mainType, max);
        }
    }
}

















