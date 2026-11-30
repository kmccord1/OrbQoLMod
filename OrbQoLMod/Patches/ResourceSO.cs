using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace OrbQoLMod.Patches
{
    using BigDouble = BreakEternity.BigDouble;

    // so the way this optimization works rn is a little cursed... gonna redo it later with custom formulas for every modifier path :)
    [HarmonyPatch(typeof(ResourceSO), "CheckIfLeveledUp", [])]
    public static class ResourceSO_CheckIfLeveledUp
    {
        private const int MaxBulkPasses = 1;

        [HarmonyPrefix]
        public static bool Prefix(ResourceSO __instance)
        {
            BigDouble quantity = __instance.quantity;
            BigDouble maxQuantity = __instance.maxQuantity.GetValue();

            if (quantity < maxQuantity)
            {
                return false;
            }

            BigDouble startLevel = ResourceSO_Helpers.GetAppliedLevels(__instance);
            if (ResourceSO_Helpers.ShouldSkipUnchanged(__instance, startLevel, quantity))
            {
                return false;
            }

            BigDouble level = startLevel;
            BigDouble totalGained = BigDouble.Zero;
            bool unrepresentableRemainder = false;

            for (int pass = 0; pass < MaxBulkPasses; pass++)
            {
                maxQuantity = __instance.maxQuantity.GetValue();
                if (quantity < maxQuantity)
                {
                    break;
                }

                if (!(maxQuantity > 0) || BigDouble.IsNaN(maxQuantity) || BigDouble.IsInfinity(maxQuantity))
                {
                    __instance.quantity = BigDouble.Zero;
                    quantity = BigDouble.Zero;
                    break;
                }

                BigDouble gained = ResourceSO_Helpers.CalculateGainedLevels(
                    __instance, quantity, maxQuantity, level, out BigDouble exactCost);
                ResourceSO_Helpers.CapGainedLevels(
                    __instance, level, quantity, ref gained, ref exactCost);

                if (gained <= 0)
                {
                    gained = BigDouble.One;
                    exactCost = maxQuantity;
                }

                if (level + gained == level)
                {
                    // The level cannot represent this gain (for example +1 at
                    // layer 2). Keep the XP and skip the notification work.
                    ResourceSO_Helpers.MarkUnchanged(__instance, level, quantity);
                    return false;
                }

                BigDouble remainder;
                if (BigDoubleMath.IsNegligible(exactCost, quantity))
                {
                    // The cost is below the representable precision of the quantity.
                    remainder = quantity;
                    unrepresentableRemainder = true;
                }
                else if (exactCost >= quantity || !BigDoubleMath.CanRepresentDifference(quantity, exactCost))
                {
                    // Covers layer 2+ where BE subtraction collapses to the larger
                    // operand; skip the subtraction and consume the leveled cost.
                    remainder = BigDouble.Zero;
                }
                else
                {
                    remainder = quantity - exactCost;
                }

                __instance.quantity = remainder;
                level += gained;
                ResourceSO_Helpers.SetAppliedLevels(__instance, level);
                __instance.ApplyLevels();

                totalGained += gained;
                quantity = __instance.quantity;

                if (unrepresentableRemainder)
                {
                    break;
                }
            }

            if (totalGained <= 0)
            {
                return false;
            }

            List<TooltipNode> item = GainEffect.ExecuteAndRetrieve(
                __instance.perLevelGainEffects, ScalingInfo.Default(), totalGained).Item1;
            GlobalVariables.GetLevelSfx().Play();
            if (__instance.levelVariable)
            {
                EventLogManager.CreateLogPopup(TooltipNode.List(
                [
                    __instance.levelVariable.GetNamedDisplayNode("+" + totalGained.ToString())
                ]).Concat(item).ToList());
                EventLogManager.CreateLog("Leveled", __instance.levelVariable)
                    .SetExtra("Lv " + startLevel.ToString() + " -> " + level.ToString());
            }
            else
            {
                EventLogManager.CreateLogPopup(TooltipNode.List(
                [
                    __instance.CreateTooltipNode("+" + totalGained.ToString(), "Level")
                ]).Concat(item).ToList());
                EventLogManager.CreateLog("Completed", __instance)
                    .SetExtra("Lv " + startLevel.ToString() + " -> " + level.ToString());
            }

            return false;
        }
    }

    [HarmonyPatch(typeof(ResourceSO), nameof(ResourceSO.ApplyLevels))]
    public static class ResourceSO_ApplyLevels
    {
        [HarmonyPrefix]
        public static bool Prefix(ResourceSO __instance)
        {
            if (__instance.resourceType != ResourceSO.ResourceType.Experience)
            {
                return false;
            }

            BigDouble levels = ResourceSO_Helpers.GetAppliedLevels(__instance);
            if (levels != 0)
            {
                if (__instance.levelVariable)
                {
                    __instance.levelVariable.value.Add(ValueModifier.Raw(__instance.GetId(), levels));
                }

                PersistentEffectDeprecated.ApplyEffects(
                    __instance.perLevelEffects, ScalingInfo.Basic(levels, 100), 1);
                __instance.ApplyMaxQuantityFromLevels();
            }

            return false;
        }
    }

    [HarmonyPatch(typeof(ResourceSO), nameof(ResourceSO.ApplyMaxQuantityFromLevels))]
    public static class ResourceSO_ApplyMaxQuantityFromLevels
    {
        [HarmonyPrefix]
        public static bool Prefix(ResourceSO __instance)
        {
            if (__instance.resourceType == ResourceSO.ResourceType.Experience)
            {
                BigDouble levels = ResourceSO_Helpers.GetAppliedLevels(__instance);
                __instance.maxQuantity.Add(
                    __instance.maxQuantityLevelMods.MultiplyScalar(levels).SetReference(__instance));
            }

            return false;
        }
    }

    [HarmonyPatch(typeof(ResourceSO), nameof(ResourceSO.GetMissingPercentRateEulers))]
    public static class ResourceSO_GetMissingPercentRateEulers
    {
        private static readonly BigDouble TinyRate = BigDouble.Pow(10, -100);

        [HarmonyPrefix]
        public static bool Prefix(ResourceSO __instance, float deltaTime, ref global::BigDouble __result)
        {
            BigDouble max = __instance.maxQuantity.GetValue();
            BigDouble quantity = __instance.quantity;
            if (!__instance.HasMaxQuantity() || quantity >= max)
            {
                __result = BigDouble.Zero;
                return false;
            }

            BigDouble missing = max - quantity;
            if (missing <= 0 || BigDouble.IsNaN(missing))
            {
                missing = max;
            }

            BigDouble ratePercent = __instance.rateMissingPercent.GetValue();
            if (missing.layer >= 2)
            {
                if (ratePercent > 0)
                {
                    // Positive missing rates fill to the cap at layer 2.
                    // Extremely tiny rates are effectively zero.
                    __result = ratePercent >= TinyRate ? missing : BigDouble.Zero;
                    return false;
                }

                if (ratePercent < 0)
                {
                    // Negative missing rates only subtract if the result is
                    // representable; otherwise precision is lost and they
                    // are ignored.
                    BigDouble negativeRate = ratePercent.AsPercent() * deltaTime / 60;
                    BigDouble diff = -Utils.GetEulersDiff(missing, -negativeRate);
                    __result = diff < 0 ? diff : BigDouble.Zero;
                    return false;
                }

                __result = BigDouble.Zero;
                return false;
            }

            BigDouble rate = ratePercent.AsPercent() * deltaTime / 60;
            __result = -Utils.GetEulersDiff(missing, -rate);
            return false;
        }
    }

    [HarmonyPatch(typeof(ResourceSO), nameof(ResourceSO.GetInterestPercentRateEulers))]
    public static class ResourceSO_GetInterestPercentRateEulers
    {
        [HarmonyPrefix]
        public static bool Prefix(ResourceSO __instance, float deltaTime, ref global::BigDouble __result)
        {
            BigDouble value = __instance.quantity;
            if (value.layer >= 2)
            {
                // Percentage interest is below layer-2 precision.
                __result = BigDouble.Zero;
                return false;
            }

            BigDouble rate = __instance.rateInterestPercent.AsPercent() * deltaTime / 60;
            __result = Utils.GetEulersDiff(value, rate);
            return false;
        }
    }

    [HarmonyPatch(typeof(ResourceSO), nameof(ResourceSO.GetOverflowGain))]
    public static class ResourceSO_GetOverflowGain
    {
        [HarmonyPostfix]
        public static void Postfix(ref global::BigDouble __result)
        {
            BigDouble value = __result;
            if (value < 0 || BigDouble.IsNaN(value) || BigDouble.IsInfinity(value))
            {
                __result = BigDouble.Zero;
            }
        }
    }

    [HarmonyPatch(typeof(ResourceSO), nameof(ResourceSO.GetLossRate))]
    public static class ResourceSO_GetLossRate
    {
        [HarmonyPrefix]
        public static bool Prefix(ResourceSO __instance, bool withoutOverflow, ref global::BigDouble __result)
        {
            BigDouble quantity = __instance.quantity;
            if (!__instance.inLossMode || quantity == 0)
            {
                __result = BigDouble.Zero;
                return false;
            }

            BigDouble lossPercentRaw = __instance.lossPercent.GetValue();
            BigDouble lossPercent = __instance.lossPercent.AsPercent();
            bool hasMax = __instance.HasMaxQuantity();
            BigDouble max = hasMax ? __instance.maxQuantity.GetValue() : BigDouble.Zero;

            if (lossPercentRaw == 0 && (withoutOverflow || !hasMax || quantity <= max))
            {
                __result = BigDouble.Zero;
                return false;
            }

            BigDouble loss = quantity * lossPercent;
            if (quantity.layer >= 2 && lossPercent.abs() < 1 && loss.abs() >= quantity.abs())
            {
                // The percentage is below layer-2 precision; skip the loss
                // instead of turning it into the entire quantity.
                loss = BigDouble.Zero;
            }

            BigDouble overflowLoss = BigDouble.Zero;
            if (!withoutOverflow && hasMax && quantity > max)
            {
                BigDouble overflow = quantity - max;
                BigDouble overflowMultiplier = 0.85 * Player.GetResourceOverflowLoss().AsPercent();
                if (overflowMultiplier > 0)
                {
                    BigDouble rawOverflowLoss = overflow * overflowMultiplier;
                    if (overflow.layer >= 2 && overflowMultiplier < 1
                        && rawOverflowLoss.abs() >= overflow.abs())
                    {
                        rawOverflowLoss = BigDouble.Zero;
                    }
                    overflowLoss = rawOverflowLoss;
                }
            }

            __result = loss + overflowLoss + __instance.baseLoss;
            return false;
        }
    }

    [HarmonyPatch(typeof(ResourceSO), nameof(ResourceSO.Increment))]
    public static class ResourceSO_Increment
    {
        [HarmonyTranspiler]
        public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            MethodInfo clamp = AccessTools.Method(
                typeof(ResourceSO_Helpers), nameof(ResourceSO_Helpers.ClampOverflow));
            MethodInfo spendDecay = AccessTools.Method(
                typeof(ResourceSO_Helpers), nameof(ResourceSO_Helpers.SpendDecay));
            int search = -1;
            bool sawDecayTimers = false;

            foreach (CodeInstruction instruction in instructions)
            {
                if (instruction.opcode == OpCodes.Ldfld
                    && instruction.operand is FieldInfo decayField
                    && decayField.Name == "decayTimers")
                {
                    sawDecayTimers = true;
                }

                if (sawDecayTimers
                    && instruction.opcode == OpCodes.Call
                    && instruction.operand is MethodInfo spend
                    && spend.Name == "Spend"
                    && spend.DeclaringType == typeof(ResourceSO))
                {
                    CodeInstruction call = new CodeInstruction(OpCodes.Call, spendDecay);
                    call.labels.AddRange(instruction.labels);
                    call.blocks.AddRange(instruction.blocks);
                    yield return call;
                    sawDecayTimers = false;
                    continue;
                }

                if (instruction.opcode == OpCodes.Ldc_R8
                    && instruction.operand is double value && value == 0.01)
                {
                    search = 16;
                }
                else if (search >= 0)
                {
                    search--;
                }

                if (search >= 0
                    && instruction.opcode == OpCodes.Stfld
                    && instruction.operand is FieldInfo field
                    && field.Name == "quantity")
                {
                    CodeInstruction call = new CodeInstruction(OpCodes.Call, clamp);
                    call.labels.AddRange(instruction.labels);
                    call.blocks.AddRange(instruction.blocks);
                    yield return call;
                    search = -1;
                    continue;
                }

                yield return instruction;
            }
        }
    }

    [HarmonyPatch(typeof(ResourceSO), nameof(ResourceSO.SetLevel))]
    public static class ResourceSO_SetLevel
    {
        [HarmonyPrefix]
        public static bool Prefix(ResourceSO __instance, long level)
        {
            ResourceSO_Helpers.SetAppliedLevels(__instance, level);
            __instance.ApplyLevels();
            return false;
        }
    }

    [HarmonyPatch(typeof(ResourceSO), nameof(ResourceSO.ResetData))]
    public static class ResourceSO_ResetData
    {
        [HarmonyPostfix]
        public static void Postfix(ResourceSO __instance)
        {
            ResourceSO_Helpers.SetAppliedLevels(__instance, BigDouble.Zero);
        }
    }

    [HarmonyPatch(typeof(ResourceSO), nameof(ResourceSO.GetBaseTooltipNodes))]
    public static class ResourceSO_GetBaseTooltipNodes
    {
        [HarmonyPostfix]
        public static void Postfix(ResourceSO __instance, List<TooltipNode> __result)
        {
            if (__result == null || !__instance.IsExperience())
            {
                return;
            }

            BigDouble level = __instance.levelVariable
                ? __instance.levelVariable.value.AsBigDouble()
                : ResourceSO_Helpers.GetAppliedLevels(__instance);
            BigDouble displayLevel = level + 1;

            string text = "Lv " + Utils.Colorize(displayLevel.ToString(), Color.white)
                + " in " + Utils.Colorize(Utils.BeautifyNumber(__instance.GetMissing()), Color.white)
                + " Xp:";

            foreach (TooltipNode node in __result)
            {
                if (node?.text != null
                    && node.text.StartsWith("Lv ", StringComparison.Ordinal)
                    && node.text.EndsWith(" Xp:", StringComparison.Ordinal))
                {
                    node.text = text;
                    break;
                }
            }
        }
    }

    [HarmonyPatch(typeof(ResourceSO), nameof(ResourceSO.CollectSaveData))]
    public static class ResourceSO_CollectSaveData
    {
        [HarmonyPostfix]
        public static void Postfix(ResourceSO __instance, JsonSaveData __result)
        {
            if (__result?.obj == null)
            {
                return;
            }

            BigDouble levels = ResourceSO_Helpers.GetAppliedLevels(__instance);
            if (levels > long.MaxValue || levels < long.MinValue)
            {
                __result.obj["appliedLevels"] = levels.ToString();
            }
            else
            {
                __result.obj["appliedLevels"] = levels.ToLong();
            }
            __result.data = __result.obj.ToString(Formatting.None);
        }
    }

    [HarmonyPatch(typeof(ResourceSO), nameof(ResourceSO.LoadSaveData), new[] { typeof(JObject) })]
    public static class ResourceSO_LoadSaveData
    {
        public sealed class PendingLevels
        {
            public BigDouble Value;
            public bool HasValue;
        }

        [HarmonyPrefix]
        public static void Prefix(JObject data, out PendingLevels __state)
        {
            __state = null;
            if (!ResourceSO_Helpers.TryReadSaveLevels(data, out BigDouble levels))
            {
                return;
            }

            data["appliedLevels"] = levels.ToLong();
            __state = new PendingLevels { Value = levels, HasValue = true };
        }

        [HarmonyPostfix]
        public static void Postfix(ResourceSO __instance, PendingLevels __state)
        {
            if (__state != null && __state.HasValue)
            {
                ResourceSO_Helpers.SetAppliedLevels(__instance, __state.Value);
            }
        }
    }

    [HarmonyPatch(typeof(ResourceSO.ResourceSaveData), nameof(ResourceSO.ResourceSaveData.ApplyTo))]
    public static class ResourceSaveData_ApplyTo
    {
        [HarmonyPostfix]
        public static void Postfix(ResourceSO.ResourceSaveData __instance, ResourceSO resource)
        {
            if (resource != null)
            {
                ResourceSO_Helpers.SetAppliedLevels(resource, __instance.appliedLevels);
            }
        }
    }

    public static class ResourceSO_Helpers
    {
        private sealed class AppliedLevelsBox
        {
            public BigDouble Value;
        }

        private sealed class UnchangedLevelBox
        {
            public BigDouble Level;
            public BigDouble Quantity;
        }

        private static readonly ConditionalWeakTable<ResourceSO, AppliedLevelsBox> AppliedLevels = new();
        private static readonly ConditionalWeakTable<ResourceSO, UnchangedLevelBox> UnchangedLevels = new();

        public static BigDouble GetAppliedLevels(ResourceSO resource)
        {
            if (resource == null)
            {
                return BigDouble.Zero;
            }

            AppliedLevelsBox box = AppliedLevels.GetValue(
                resource, static r => new AppliedLevelsBox { Value = r.appliedLevels });
            return box.Value;
        }

        public static void SetAppliedLevels(ResourceSO resource, BigDouble value)
        {
            if (resource == null)
            {
                return;
            }

            if (BigDouble.IsNaN(value))
            {
                value = BigDouble.Zero;
            }
            else if (BigDouble.IsInfinity(value))
            {
                value = value > 0 ? BigDouble.MaxValue : BigDouble.MinValue;
            }

            AppliedLevelsBox box = AppliedLevels.GetValue(resource, static _ => new AppliedLevelsBox());
            box.Value = value;
            resource.appliedLevels = value.ToLong();
            UnchangedLevels.Remove(resource);
        }

        public static bool ShouldSkipUnchanged(ResourceSO resource, BigDouble level, BigDouble quantity)
        {
            if (resource == null)
            {
                return false;
            }

            if (UnchangedLevels.TryGetValue(resource, out UnchangedLevelBox box))
            {
                if (box.Level == level && quantity <= box.Quantity)
                {
                    return true;
                }
                UnchangedLevels.Remove(resource);
            }

            return false;
        }

        public static void MarkUnchanged(ResourceSO resource, BigDouble level, BigDouble quantity)
        {
            if (resource == null)
            {
                return;
            }

            UnchangedLevelBox box = UnchangedLevels.GetValue(resource, static _ => new UnchangedLevelBox());
            box.Level = level;
            box.Quantity = quantity;
        }

        public static void ClampOverflow(ResourceSO resource, global::BigDouble max)
        {
            if (resource == null)
            {
                return;
            }

            if (resource.canOverflow && !resource.noOverflowRubberBand)
            {
                return;
            }

            resource.quantity = max;
        }

        public static void SpendDecay(
            ResourceSO resource, global::BigDouble amount,
            bool isRaw, bool pauseLoss, bool triggerDecay, bool triggerReplenish)
        {
            BigDouble decay = amount;
            BigDouble quantity = resource.quantity;
            if (decay > 0 && quantity.layer >= 2)
            {
                // Decay is a spread-out spend; at layer 2+ any positive
                // amount is indistinguishable from the full quantity.
                return;
            }

            resource.Spend(amount, isRaw, pauseLoss, triggerDecay, triggerReplenish);
        }

        public static bool TryReadSaveLevels(JObject data, out BigDouble levels)
        {
            levels = BigDouble.Zero;
            if (data == null)
            {
                return false;
            }

            // Older mod builds wrote the exact value to appliedLevelsBD.
            if (TryParseLevelToken(data["appliedLevelsBD"], out levels))
            {
                return true;
            }

            return TryParseLevelToken(data["appliedLevels"], out levels);
        }

        private static bool TryParseLevelToken(JToken token, out BigDouble value)
        {
            value = BigDouble.Zero;
            if (token == null || token.Type == JTokenType.Null)
            {
                return false;
            }

            try
            {
                value = BigDouble.Parse(token.ToString());
                return true;
            }
            catch
            {
                return false;
            }
        }

        private enum CostShapeKind
        {
            Unsupported,
            Linear,
            Constant,
            Decreasing,
            Geometric
        }

        private readonly struct CostShape
        {
            public readonly CostShapeKind Kind;
            public readonly BigDouble C0;
            public readonly BigDouble Delta;
            public readonly BigDouble Ratio;

            public CostShape(CostShapeKind kind, BigDouble c0, BigDouble delta, BigDouble ratio)
            {
                Kind = kind;
                C0 = c0;
                Delta = delta;
                Ratio = ratio;
            }
        }

        private readonly struct ExponentCostModel
        {
            public readonly BigDouble A;
            public readonly BigDouble B;
            public readonly BigDouble C;

            public ExponentCostModel(BigDouble a, BigDouble b, BigDouble c)
            {
                A = a;
                B = b;
                C = c;
            }
        }

        private static readonly BigDouble ExactTailLevels = 1024;
        private static readonly BigDouble BinarySearchLimit = 1000000000;
        private static readonly BigDouble MaxRunawayGain = long.MaxValue;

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
        public static bool CanUseExponentModel(ValueModifierList modList)
        {
            if (modList?.modifiers == null || modList.exponents == null || modList.exponents.Count == 0)
            {
                return false;
            }

            bool hasStacking = false;
            bool hasExponent = false;
            BigDouble stacking = BigDouble.Zero;
            BigDouble exponent = BigDouble.Zero;

            foreach (ValueModifier modifier in modList.modifiers)
            {
                if (modifier.type == ValueModifier.ValueModifierType.MultiStacking)
                {
                    stacking = modifier.GetRealAdjust();
                    hasStacking = true;
                    break;
                }
            }

            foreach (ValueModifier modifier in modList.exponents)
            {
                if (modifier.type == ValueModifier.ValueModifierType.MultiDiminishing)
                {
                    exponent = modifier.GetRealAdjust();
                    hasExponent = true;
                    break;
                }
            }

            return hasStacking && hasExponent && modList.modifiers.Count == 1 && modList.exponents.Count == 1
                && stacking > 1 && exponent > 0;
        }

        public static BigDouble CalculateGainedLevels(
            ResourceSO resource, BigDouble quantity, BigDouble maxQuantity, BigDouble currentLevel, out BigDouble exactCost)
        {
            ValueModifierList modList = resource.maxQuantityLevelMods.GetValue();
            bool hasLevelMods = modList?.modifiers != null && modList.modifiers.Count > 0;
            bool useExponentModel = hasLevelMods && CanUseExponentModel(modList);

            if (!hasLevelMods)
            {
                BigDouble gained = BigDouble.Floor(quantity / maxQuantity);
                if (gained <= 0)
                {
                    gained = BigDouble.One;
                }
                exactCost = maxQuantity * gained;
                return gained;
            }

            if (useExponentModel)
            {
                BigDouble gained = AffordableGainedLevels(modList, maxQuantity, currentLevel, quantity);
                if (gained <= 0)
                {
                    gained = BigDouble.One;
                }
                exactCost = GetTotalXpRequired(modList, maxQuantity, currentLevel, gained);
                return gained;
            }

            BigDouble fallback = FindAffordableLevels(modList, maxQuantity, quantity, out exactCost);
            if (fallback <= 0)
            {
                fallback = BigDouble.One;
                exactCost = CostForLevels(modList, maxQuantity, BigDouble.Zero);
            }
            return fallback;
        }

        public static void CapGainedLevels(
            ResourceSO resource, BigDouble currentLevel, BigDouble quantity,
            ref BigDouble gained, ref BigDouble exactCost)
        {
            if (gained <= 0 || currentLevel <= 0 || quantity <= 0)
            {
                return;
            }

            BigDouble maxQuantity = resource.maxQuantity.GetValue();
            if (maxQuantity.layer < 2)
            {
                return;
            }

            ValueModifierList modList = resource.maxQuantityLevelMods.GetValue();
            BigDouble growth = EstimateGrowthFactor(modList);
            if (growth > 1)
            {
                BigDouble target = quantity.log10() / growth.log10();
                BigDouble capped = target - currentLevel;
                if (capped < 0)
                {
                    capped = BigDouble.Zero;
                }
                if (capped < gained)
                {
                    gained = capped;
                    exactCost = quantity;
                }
            }
            else if (gained > 1)
            {
                gained = BigDouble.One;
                exactCost = quantity;
            }
        }

        public static BigDouble GetTotalXpRequired(
            ValueModifierList modList, BigDouble currentMaxQuantity, BigDouble currentLevel, BigDouble gainedLevels)
        {
            ExponentCostModel model = GetModel(modList, currentLevel, currentMaxQuantity);
            return GetTotalXpRequired(in model, gainedLevels);
        }

        public static BigDouble AffordableGainedLevels(
            ValueModifierList modList, BigDouble currentMaxQuantity, BigDouble currentLevel, BigDouble availableXp)
        {
            ExponentCostModel model = GetModel(modList, currentLevel, currentMaxQuantity);
            BigDouble logAvailable = availableXp.log10();
            BigDouble targetLog = logAvailable;
            BigDouble estimate = BigDouble.Zero;

            for (int i = 0; i < 4; i++)
            {
                BigDouble nextEstimate = SolveExponentLevels(in model, targetLog);
                if (nextEstimate <= 0)
                {
                    break;
                }
                estimate = nextEstimate;

                BigDouble gap = LogGapAtLevel(in model, estimate - 1);
                BigDouble factor = TailFactor(gap);
                BigDouble adjustedLog = logAvailable - factor.log10();
                if (!(adjustedLog < targetLog))
                {
                    break;
                }
                targetLog = adjustedLog;
            }

            if (estimate < 1)
            {
                estimate = BigDouble.One;
            }

            BigDouble cost = GetTotalXpRequired(in model, estimate);
            int guard = 0;
            while (cost > availableXp && estimate > 1 && guard++ < 32)
            {
                BigDouble next = estimate - 1;
                if (!(next < estimate))
                {
                    BigDouble ratio = availableXp / cost;
                    if (ratio < 1)
                    {
                        next = BigDouble.Floor(estimate * ratio);
                    }
                }
                if (!(next < estimate))
                {
                    break;
                }
                if (next < 1)
                {
                    next = BigDouble.One;
                }
                estimate = next;
                cost = GetTotalXpRequired(in model, estimate);
            }

            guard = 0;
            while (guard++ < 16)
            {
                BigDouble next = estimate + 1;
                if (!(next > estimate))
                {
                    break;
                }
                BigDouble nextCost = GetTotalXpRequired(in model, next);
                if (nextCost > availableXp)
                {
                    break;
                }
                estimate = next;
            }

            return estimate;
        }

        public static BigDouble FindAffordableLevels(
            ValueModifierList modList, BigDouble currentMaxQuantity, BigDouble availableXp, out BigDouble exactCost)
        {
            exactCost = BigDouble.Zero;
            CostShape shape = AnalyzeShape(modList, currentMaxQuantity);
            if (shape.Kind == CostShapeKind.Decreasing)
            {
                exactCost = availableXp;
                return MaxRunawayGain;
            }

            BigDouble estimate = EstimateAffordableLevels(in shape, modList, currentMaxQuantity, availableXp);
            if (estimate < 1)
            {
                estimate = BigDouble.One;
            }

            if (estimate <= BinarySearchLimit)
            {
                estimate = RefineAffordableLevels(in shape, modList, currentMaxQuantity, availableXp, estimate);
            }
            else
            {
                estimate = CorrectLargeEstimate(
                    in shape, modList, currentMaxQuantity, availableXp, estimate);
            }

            if (estimate < 1)
            {
                estimate = BigDouble.One;
            }

            exactCost = CumulativeCost(in shape, modList, currentMaxQuantity, estimate);
            if (exactCost > availableXp)
            {
                exactCost = availableXp;
            }
            return estimate;
        }

        private static BigDouble CorrectLargeEstimate(
            in CostShape shape, ValueModifierList modList, BigDouble currentMaxQuantity,
            BigDouble availableXp, BigDouble estimate)
        {
            BigDouble cost = CumulativeCost(in shape, modList, currentMaxQuantity, estimate);

            for (int i = 0; i < 12; i++)
            {
                if (BigDouble.IsInfinity(cost))
                {
                    BigDouble halved = BigDouble.Floor(estimate / 2);
                    if (!(halved < estimate))
                    {
                        halved = estimate - 1;
                    }
                    if (halved < 1)
                    {
                        halved = BigDouble.One;
                    }
                    estimate = halved;
                    cost = CumulativeCost(in shape, modList, currentMaxQuantity, estimate);
                    continue;
                }

                BigDouble delta = cost.log10() - availableXp.log10();
                if (delta == 0)
                {
                    break;
                }

                BigDouble derivative = EstimateLogCostDerivative(in shape, modList, estimate);
                if (!(derivative > 0))
                {
                    break;
                }

                BigDouble relative = (delta / derivative) / estimate;
                BigDouble factor = BigDouble.One - relative;
                if (!(factor > 0))
                {
                    estimate = BigDouble.One;
                    cost = CumulativeCost(in shape, modList, currentMaxQuantity, estimate);
                    continue;
                }

                BigDouble next = BigDouble.Floor(estimate * factor);
                if (delta > 0 && !(next < estimate))
                {
                    next = estimate - 1;
                }
                if (delta < 0 && !(next > estimate))
                {
                    next = estimate + 1;
                }
                if (next < 1)
                {
                    next = BigDouble.One;
                }
                if (next == estimate)
                {
                    break;
                }

                estimate = next;
                cost = CumulativeCost(in shape, modList, currentMaxQuantity, estimate);
            }

            int guard = 0;
            while (guard++ < 8)
            {
                BigDouble next = estimate + 1;
                if (!(next > estimate))
                {
                    break;
                }
                BigDouble nextCost = CumulativeCost(in shape, modList, currentMaxQuantity, next);
                if (nextCost > availableXp)
                {
                    break;
                }
                estimate = next;
            }

            return estimate;
        }

        private static BigDouble EstimateLogCostDerivative(
            in CostShape shape, ValueModifierList modList, BigDouble level)
        {
            switch (shape.Kind)
            {
                case CostShapeKind.Geometric:
                    return shape.Ratio > 1 ? shape.Ratio.log10() : BigDouble.Zero;

                case CostShapeKind.Linear:
                    if (shape.Delta > 0 && level > 0)
                    {
                        return BigDouble.One / (level * Math.Log(10));
                    }
                    return BigDouble.Zero;

                default:
                    BigDouble growth = EstimateGrowthFactor(modList);
                    if (growth > 1)
                    {
                        return growth.log10();
                    }
                    if (level > 0)
                    {
                        return BigDouble.One / (level * Math.Log(10));
                    }
                    return BigDouble.Zero;
            }
        }

        public static BigDouble CostForLevels(ValueModifierList modList, BigDouble currentMaxQuantity, BigDouble levels)
        {
            return modList.MultiplyScalar(levels).Adjust(currentMaxQuantity);
        }

        public static BigDouble SumCostRange(
            ValueModifierList modList, BigDouble baseValue, BigDouble start, BigDouble count)
        {
            if (count <= 0)
            {
                return BigDouble.Zero;
            }

            if (count <= 64)
            {
                BigDouble total = BigDouble.Zero;
                int exactCount = count.ToInt();
                for (int i = 0; i < exactCount; i++)
                {
                    total += CostForLevels(modList, baseValue, start + i);
                }
                return total;
            }

            CostShape shape = AnalyzeShape(modList, baseValue);
            switch (shape.Kind)
            {
                case CostShapeKind.Linear:
                    return (count * shape.C0)
                        + (shape.Delta * (count * (((2 * start) + count) - 1) / 2));

                case CostShapeKind.Constant:
                    return shape.C0 * count;

                case CostShapeKind.Geometric:
                    return baseValue * (BigDouble.Pow(shape.Ratio, start)
                        * ((BigDouble.Pow(shape.Ratio, count) - 1) / (shape.Ratio - 1)));

                default:
                    break;
            }

            BigDouble topIndex = (start + count) - 1;
            BigDouble totalTop = CostForLevels(modList, baseValue, topIndex);
            if (GrowthDominatesTail(modList))
            {
                return totalTop;
            }

            if (count > ExactTailLevels)
            {
                BigDouble probeLow = CostForLevels(modList, baseValue, ExactTailLevels - 1);
                BigDouble probeHigh = CostForLevels(modList, baseValue, ExactTailLevels);
                if (probeLow > 0 && probeHigh > 0)
                {
                    BigDouble ratio = probeHigh / probeLow;
                    if (ratio > 1 + 1e-9)
                    {
                        BigDouble multiplier = ratio / (ratio - 1);
                        if (multiplier > count)
                        {
                            multiplier = count;
                        }
                        return totalTop * multiplier;
                    }
                }
                return totalTop * count;
            }

            BigDouble index = topIndex - 1;
            int guard = 0;
            while (index >= start && guard++ < 2048)
            {
                BigDouble term = CostForLevels(modList, baseValue, index);
                if (BigDoubleMath.IsNegligible(term, totalTop))
                {
                    break;
                }
                totalTop += term;
                if (totalTop.layer >= 2)
                {
                    break;
                }
                index -= 1;
            }

            return totalTop;
        }

        /// <summary>
        /// Largest per-level multiplicative factor in the modifier list. When this
        /// exceeds ~1e16, every term except the last is below BE's precision, so
        /// callers can skip computing them at all.
        /// </summary>
        public static BigDouble EstimateGrowthFactor(ValueModifierList modList)
        {
            BigDouble growth = BigDouble.One;
            if (modList?.modifiers != null)
            {
                foreach (ValueModifier mod in modList.modifiers)
                {
                    if (mod.type == ValueModifier.ValueModifierType.MultiStacking)
                    {
                        BigDouble value = mod.GetRealAdjust();
                        if (value > growth)
                        {
                            growth = value;
                        }
                    }
                }
            }
            return growth;
        }

        public static bool GrowthDominatesTail(ValueModifierList modList)
        {
            BigDouble growth = EstimateGrowthFactor(modList);
            if (growth <= 1)
            {
                return false;
            }
            if (growth.layer >= 2)
            {
                return true;
            }
            return Math.Log10(growth.ToDouble()) > 16.0;
        }

        private static BigDouble RefineAffordableLevels(
            in CostShape shape, ValueModifierList modList, BigDouble currentMaxQuantity, BigDouble availableXp, BigDouble estimate)
        {
            BigDouble low = BigDouble.Zero;
            BigDouble high = estimate;

            BigDouble lowCost = BigDouble.Zero;
            BigDouble highCost = CumulativeCost(in shape, modList, currentMaxQuantity, high);
            if (highCost <= availableXp)
            {
                low = high;
                lowCost = highCost;
                while (high < BinarySearchLimit)
                {
                    BigDouble next = high * 2;
                    if (!(next > high))
                    {
                        break;
                    }

                    BigDouble nextCost = CumulativeCost(in shape, modList, currentMaxQuantity, next);
                    if (BigDouble.IsNaN(nextCost) || nextCost <= lowCost)
                    {
                        // BigDouble layer 2+ loses the per-level increase; do not
                        // double past the first representable cost step.
                        break;
                    }

                    high = next;
                    if (nextCost > availableXp)
                    {
                        break;
                    }

                    low = high;
                    lowCost = nextCost;
                }
            }

            int guard = 0;
            while (low < high && guard++ < 64)
            {
                BigDouble mid = BigDouble.Floor((low + high + 1) / 2);
                if (!(mid > low))
                {
                    break;
                }

                BigDouble cost = CumulativeCost(in shape, modList, currentMaxQuantity, mid);
                if (BigDouble.IsNaN(cost) || (cost <= availableXp && cost > lowCost))
                {
                    low = mid;
                    lowCost = cost;
                }
                else
                {
                    if (cost <= availableXp && cost <= lowCost)
                    {
                        break;
                    }
                    high = mid - 1;
                }
            }

            if (low < 1)
            {
                low = BigDouble.One;
            }
            return low;
        }

        private static CostShape AnalyzeShape(ValueModifierList modList, BigDouble currentMaxQuantity)
        {
            if (modList?.modifiers == null || modList.modifiers.Count == 0)
            {
                return new CostShape(CostShapeKind.Constant, currentMaxQuantity, BigDouble.Zero, BigDouble.Zero);
            }

            if (modList.exponents != null && modList.exponents.Count == 0 && modList.modifiers.Count == 1)
            {
                ValueModifier only = modList.modifiers[0];
                if (only.type == ValueModifier.ValueModifierType.MultiStacking)
                {
                    BigDouble ratio = only.GetRealAdjust();
                    if (ratio > 1)
                    {
                        return new CostShape(CostShapeKind.Geometric, currentMaxQuantity, BigDouble.Zero, ratio);
                    }
                }
            }

            BigDouble c0 = CostForLevels(modList, currentMaxQuantity, BigDouble.Zero);
            BigDouble c1 = CostForLevels(modList, currentMaxQuantity, BigDouble.One);
            if (c1 < c0)
            {
                return new CostShape(CostShapeKind.Decreasing, c0, BigDouble.Zero, BigDouble.Zero);
            }

            BigDouble delta = c1 - c0;
            BigDouble c2 = CostForLevels(modList, currentMaxQuantity, 2);
            if (delta == 0)
            {
                if (c2 == c1)
                {
                    return new CostShape(CostShapeKind.Constant, c0, BigDouble.Zero, BigDouble.Zero);
                }
                return new CostShape(CostShapeKind.Unsupported, c0, BigDouble.Zero, BigDouble.Zero);
            }

            if ((c2 - c1) == delta)
            {
                return new CostShape(CostShapeKind.Linear, c0, delta, BigDouble.Zero);
            }

            return new CostShape(CostShapeKind.Unsupported, c0, BigDouble.Zero, BigDouble.Zero);
        }

        private static BigDouble EstimateAffordableLevels(
            in CostShape shape, ValueModifierList modList, BigDouble currentMaxQuantity, BigDouble availableXp)
        {
            switch (shape.Kind)
            {
                case CostShapeKind.Linear:
                    {
                        BigDouble half = shape.Delta / 2;
                        BigDouble b = shape.C0 - half;
                        BigDouble disc = (b * b) + ((2 * shape.Delta) * availableXp);
                        if (disc >= 0)
                        {
                            BigDouble result = (-b + BigDouble.Sqrt(disc)) / shape.Delta;
                            if (result > 0)
                            {
                                return BigDouble.Floor(result);
                            }
                        }
                        break;
                    }

                case CostShapeKind.Constant:
                    if (shape.C0 > 0)
                    {
                        return BigDouble.Floor(availableXp / shape.C0);
                    }
                    break;

                case CostShapeKind.Geometric:
                    {
                        BigDouble inside = 1 + ((availableXp * (shape.Ratio - 1)) / currentMaxQuantity);
                        if (inside > 1)
                        {
                            return BigDouble.Floor(inside.log(shape.Ratio));
                        }
                        break;
                    }

                default:
                    return EstimateUnsupportedLevels(modList, currentMaxQuantity, availableXp);
            }

            return EstimateLegacyLevels(modList, currentMaxQuantity, availableXp);
        }

        private static BigDouble EstimateUnsupportedLevels(
            ValueModifierList modList, BigDouble currentMaxQuantity, BigDouble availableXp)
        {
            BigDouble probe = 1024;
            BigDouble costProbe = CostForLevels(modList, currentMaxQuantity, probe);
            BigDouble costNext = CostForLevels(modList, currentMaxQuantity, probe + 1);

            if (costProbe > 0 && costNext > 0)
            {
                BigDouble ratio = costNext / costProbe;
                if (ratio <= 1 + 1e-9)
                {
                    return BigDouble.Floor(availableXp / costNext);
                }

                if (ratio > 1)
                {
                    BigDouble inside = 1 + ((availableXp * (ratio - 1)) / costProbe);
                    if (inside > 1)
                    {
                        return BigDouble.Floor(probe + inside.log(ratio));
                    }
                }
            }

            return EstimateLegacyLevels(modList, currentMaxQuantity, availableXp);
        }

        private static BigDouble EstimateLegacyLevels(
            ValueModifierList modList, BigDouble currentMaxQuantity, BigDouble availableXp)
        {
            if (modList?.modifiers != null && modList.modifiers.Count > 0)
            {
                ValueModifier first = modList.modifiers[0];
                BigDouble adjOne = first.Adjust(1);

                switch (first.type)
                {
                    case ValueModifier.ValueModifierType.Raw:
                    case ValueModifier.ValueModifierType.MultiDiminishing:
                    case ValueModifier.ValueModifierType.Reduction:
                        if (adjOne > 0)
                        {
                            BigDouble half = 0.5 * adjOne;
                            BigDouble b = currentMaxQuantity - half;
                            BigDouble c = -availableXp;
                            BigDouble disc = (b * b) - ((4 * half) * c);
                            if (disc >= 0)
                            {
                                BigDouble result = (-b + BigDouble.Sqrt(disc)) / (2 * half);
                                if (result > 0)
                                {
                                    return BigDouble.Floor(result);
                                }
                            }
                        }
                        break;

                    case ValueModifier.ValueModifierType.MultiStacking:
                    case ValueModifier.ValueModifierType.Exponent:
                        {
                            BigDouble ratio = availableXp / currentMaxQuantity;
                            if (ratio > 1 && adjOne > 1)
                            {
                                return BigDouble.Floor(ratio.log(adjOne));
                            }
                            break;
                        }
                }
            }

            return BigDouble.Floor(availableXp / currentMaxQuantity);
        }

        private static BigDouble CumulativeCost(
            in CostShape shape, ValueModifierList modList, BigDouble currentMaxQuantity, BigDouble levels)
        {
            if (levels <= 0)
            {
                return BigDouble.Zero;
            }

            switch (shape.Kind)
            {
                case CostShapeKind.Linear:
                    return (levels * shape.C0) + (shape.Delta * ((levels * (levels - 1)) / 2));

                case CostShapeKind.Constant:
                    return shape.C0 * levels;

                case CostShapeKind.Geometric:
                    return currentMaxQuantity * ((BigDouble.Pow(shape.Ratio, levels) - 1) / (shape.Ratio - 1));

                case CostShapeKind.Decreasing:
                    return BigDouble.MaxValue;

                default:
                    return TailCumulativeCost(modList, currentMaxQuantity, levels);
            }
        }

        private static BigDouble TailCumulativeCost(
            ValueModifierList modList, BigDouble currentMaxQuantity, BigDouble levels)
        {
            if (levels <= 0)
            {
                return BigDouble.Zero;
            }

            BigDouble topIndex = levels - 1;
            BigDouble total = CostForLevels(modList, currentMaxQuantity, topIndex);
            if (levels <= 1 || GrowthDominatesTail(modList))
            {
                // The next term is already below BE's representable difference;
                // skip computing the rest of the tail entirely.
                return total;
            }

            if (levels > ExactTailLevels)
            {
                BigDouble probeLow = CostForLevels(modList, currentMaxQuantity, ExactTailLevels - 1);
                BigDouble probeHigh = CostForLevels(modList, currentMaxQuantity, ExactTailLevels);
                if (probeLow > 0 && probeHigh > 0)
                {
                    BigDouble ratio = probeHigh / probeLow;
                    if (ratio > 1 + 1e-9)
                    {
                        BigDouble multiplier = ratio / (ratio - 1);
                        if (multiplier > levels)
                        {
                            multiplier = levels;
                        }
                        return total * multiplier;
                    }
                }
                return total * levels;
            }

            BigDouble index = topIndex - 1;
            int guard = 0;

            while (index >= 0 && guard++ < 2048)
            {
                BigDouble term = CostForLevels(modList, currentMaxQuantity, index);
                if (BigDoubleMath.IsNegligible(term, total))
                {
                    break;
                }
                total += term;
                if (total.layer >= 2)
                {
                    break;
                }
                index -= 1;
            }

            return total;
        }

        private static ExponentCostModel GetModel(
            ValueModifierList modList, BigDouble currentLevel, BigDouble currentMaxQuantity)
        {
            ValueModifier stacking = modList.modifiers.First(m => m.type == ValueModifier.ValueModifierType.MultiStacking);
            ValueModifier exponent = modList.exponents.First(m => m.type == ValueModifier.ValueModifierType.MultiDiminishing);
            BigDouble stackingValue = stacking.GetRealAdjust();
            BigDouble exponentValue = exponent.GetRealAdjust();
            BigDouble logS = stackingValue.log10();
            BigDouble a = exponentValue * logS;
            BigDouble bEff = logS + ((2 * a) * currentLevel);
            BigDouble cEff = currentMaxQuantity.log10();
            return new ExponentCostModel(a, bEff, cEff);
        }

        private static BigDouble SolveExponentLevels(in ExponentCostModel model, BigDouble targetLog)
        {
            BigDouble c = model.C - targetLog;
            BigDouble discriminant = (model.B * model.B) - ((4 * model.A) * c);
            if (discriminant < 0)
            {
                return BigDouble.Zero;
            }

            BigDouble sqrt = BigDouble.Sqrt(discriminant);
            BigDouble result;

            if (model.B >= 0)
            {
                BigDouble denominator = -model.B - sqrt;
                if (denominator == 0)
                {
                    return BigDouble.Zero;
                }
                result = (2 * c) / denominator;
            }
            else
            {
                result = (-model.B + sqrt) / (2 * model.A);
            }

            if (result < 0)
            {
                return BigDouble.Zero;
            }
            return BigDouble.Floor(result);
        }

        private static BigDouble LogCostAtLevel(in ExponentCostModel model, BigDouble d)
        {
            return ((model.A * d) * d) + (model.B * d) + model.C;
        }

        private static BigDouble LogGapAtLevel(in ExponentCostModel model, BigDouble d)
        {
            return ((2 * model.A) * d) + model.B - model.A;
        }

        private static BigDouble TailFactor(BigDouble logGap)
        {
            if (logGap >= 16)
            {
                return BigDouble.One;
            }

            BigDouble ratio = BigDouble.Pow(10, logGap);
            if (ratio > 1)
            {
                return ratio / (ratio - 1);
            }
            return BigDouble.One;
        }

        private static BigDouble GetTotalXpRequired(in ExponentCostModel model, BigDouble gainedLevels)
        {
            if (gainedLevels <= 0)
            {
                return BigDouble.Zero;
            }

            BigDouble d = gainedLevels - 1;
            BigDouble logCost = LogCostAtLevel(in model, d);
            BigDouble total = BigDouble.Pow(10, logCost);

            if (d <= 0)
            {
                return total;
            }

            if (d > ExactTailLevels)
            {
                BigDouble gap = LogGapAtLevel(in model, d);
                return total * TailFactor(gap);
            }

            int guard = 0;

            while (d > 0 && guard++ < 2048)
            {
                BigDouble nextLogCost = LogCostAtLevel(in model, d - 1);
                BigDouble gap = logCost - nextLogCost;
                if (gap > 16 || total.layer >= 2)
                {
                    // The next term is below representable precision (or BE is
                    // already saturated at layer 2+). Skip computing it.
                    break;
                }

                total += BigDouble.Pow(10, nextLogCost);
                logCost = nextLogCost;
                d -= 1;
            }

            return total;
        }
    }
}
