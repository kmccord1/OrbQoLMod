using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using OrbQoLMod.CostModels;
using UnityEngine;

namespace OrbQoLMod.Patches
{
    using BigDouble = BreakEternity.BigDouble;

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
                __instance.ApplyMaxQuantityFromLevels();
                maxQuantity = __instance.maxQuantity.GetValue();
                if (quantity < maxQuantity)
                {
                    break;
                }

                if (!(maxQuantity > 0) || BigDouble.IsNaN(maxQuantity) || BigDouble.IsInfinity(maxQuantity))
                {
                    // Invalid thresholds should not wipe stored XP.
                    ResourceSO_Helpers.MarkUnchanged(__instance, level, quantity);
                    return false;
                }

                BigDouble gained = ResourceSO_Helpers.CalculateGainedLevels(
                    __instance, quantity, maxQuantity, level, out BigDouble exactCost);

                if (gained <= 0)
                {
                    ResourceSO_Helpers.MarkUnchanged(__instance, level, quantity);
                    return false;
                }

                if (BigDouble.IsNaN(gained))
                {
                    ResourceSO_Helpers.MarkUnchanged(__instance, level, quantity);
                    return false;
                }

                bool levelUnchanged = level + gained == level;
                bool precisionCollapsed = BigDoubleMath.IsNegligible(maxQuantity, quantity)
                    || (quantity > 0 && maxQuantity < quantity / 1e12);
                BigDouble canonicalRemainder = maxQuantity * 0.5;
                BigDouble extraLevels = BigDouble.Zero;
                BigDouble remainder;
                if (!(exactCost > 0))
                {
                    remainder = quantity;
                }
                else if (exactCost >= quantity)
                {
                    if (precisionCollapsed || levelUnchanged)
                    {
                        // At these magnitudes the threshold is below the
                        // representable precision of the XP total, or the level
                        // cannot represent the gained increment, so leave a
                        // stable partial-progress remainder instead of zeroing.
                        remainder = canonicalRemainder;
                    }
                    else
                    {
                        remainder = BigDouble.Zero;
                    }
                }
                else
                {
                    remainder = quantity - exactCost;
                    if (BigDouble.IsNaN(remainder) || remainder < 0)
                    {
                        remainder = precisionCollapsed || levelUnchanged
                            ? canonicalRemainder
                            : BigDouble.Zero;
                    }
                    else if ((precisionCollapsed || levelUnchanged)
                        && (remainder >= maxQuantity || remainder == quantity))
                    {
                        if (remainder == quantity)
                        {
                            unrepresentableRemainder = true;
                        }
                        else
                        {
                            extraLevels = BigDouble.Floor(
                                (remainder - canonicalRemainder) / maxQuantity);
                            if (extraLevels < BigDouble.Zero)
                            {
                                extraLevels = BigDouble.Zero;
                            }
                        }
                        remainder = canonicalRemainder;
                    }
                    else if (remainder == quantity)
                    {
                        // The subtraction collapsed below BigDouble precision;
                        // keep the quantity rather than zeroing the XP.
                        unrepresentableRemainder = true;
                    }
                    else if (remainder >= maxQuantity)
                    {
                        BigDouble overflowLevels = BigDouble.Floor(
                            remainder / maxQuantity);
                        if (overflowLevels > BigDouble.Zero)
                        {
                            extraLevels += overflowLevels;
                            remainder -= overflowLevels * maxQuantity;
                        }
                        if (remainder >= maxQuantity)
                        {
                            remainder = canonicalRemainder;
                        }
                    }
                }

                if (levelUnchanged && remainder <= 0)
                {
                    remainder = canonicalRemainder;
                }

                __instance.quantity = remainder;
                level = ResourceSO_Helpers.AddAppliedLevels(__instance, gained + extraLevels);
                __instance.ApplyLevels();

                totalGained += gained + extraLevels;
                quantity = __instance.quantity;

                if (unrepresentableRemainder)
                {
                    ResourceSO_Helpers.MarkUnchanged(__instance, level, quantity);
                    break;
                }
            }

            if (totalGained <= 0)
            {
                return false;
            }

            if (level > startLevel)
            {
                List<TooltipNode> item = GainEffect.ExecuteAndRetrieve(
                    __instance.perLevelGainEffects, ScalingInfo.Default(), totalGained).Item1;
                GlobalVariables.GetLevelSfx().Play();
                if (__instance.levelVariable)
                {
                    EventLogManager.CreateLogPopup(TooltipNode.List(
                    [
                        __instance.levelVariable.GetNamedDisplayNode("+" + Utils.BeautifyNumber(totalGained))
                    ]).Concat(item).ToList());
                    EventLogManager.CreateLog("Leveled", __instance.levelVariable)
                        .SetExtra("Lv " + Utils.BeautifyNumber(startLevel) + " -> " + Utils.BeautifyNumber(level));
                }
                else
                {
                    EventLogManager.CreateLogPopup(TooltipNode.List(
                    [
                        __instance.CreateTooltipNode("+" + Utils.BeautifyNumber(totalGained), "Level")
                    ]).Concat(item).ToList());
                    EventLogManager.CreateLog("Completed", __instance)
                        .SetExtra("Lv " + Utils.BeautifyNumber(startLevel) + " -> " + Utils.BeautifyNumber(level));
                }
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

    [HarmonyPatch(typeof(ResourceSO), nameof(ResourceSO.GainInternal))]
    public static class ResourceSO_GainInternal
    {
        [HarmonyPrefix]
        public static bool Prefix(ResourceSO __instance, global::BigDouble amount, bool overflow)
        {
            if (__instance.IsExperience() || !__instance.HasMaxQuantity()
                || (overflow && __instance.canOverflow))
            {
                return true;
            }
            BigDouble quantity = BigDoubleBridge.ToNew(__instance.quantity);
            BigDouble max = BigDoubleBridge.ToNew(__instance.maxQuantity.GetValue());
            BigDouble missing = BigDouble.Max(max - quantity, BigDouble.Zero);
            __instance.quantity = BigDoubleBridge.ToOld(
                quantity + BigDouble.Min(BigDoubleBridge.ToNew(amount), missing));
            return false;
        }
    }

    [HarmonyPatch(typeof(ResourceSO), nameof(ResourceSO.RegisterGain))]
    public static class ResourceSO_RegisterGain
    {
        [HarmonyPrefix]
        public static bool Prefix(ResourceSO __instance, global::BigDouble amount)
        {
            if (__instance.IsExperience() || !__instance.HasMaxQuantity()
                || amount <= 0)
            {
                return true;
            }
            BigDouble quantity = BigDoubleBridge.ToNew(__instance.quantity);
            BigDouble max = BigDoubleBridge.ToNew(__instance.maxQuantity.GetValue());
            BigDouble gain = BigDouble.Max(
                BigDouble.Min(max - quantity, BigDoubleBridge.ToNew(amount)), BigDouble.Zero);
            __instance.lifetimeQuantity = BigDoubleBridge.ToOld(
                BigDoubleBridge.ToNew(__instance.lifetimeQuantity) + gain);
            if (!__instance.visible)
            {
                __instance.MakeVisible();
            }
            return false;
        }
    }

    [HarmonyPatch(typeof(ResourceSO), nameof(ResourceSO.HasUsageMissing))]
    public static class ResourceSO_HasUsageMissing
    {
        [HarmonyPrefix]
        public static bool Prefix(ResourceSO __instance, global::BigDouble amount, ref bool __result)
        {
            if (!__instance.HasMaxQuantity())
            {
                __result = false;
                return false;
            }
            BigDouble missing = BigDouble.Max(
                BigDoubleBridge.ToNew(__instance.maxQuantity.GetValue())
                    - BigDoubleBridge.ToNew(__instance.quantity),
                BigDouble.Zero).floor();
            __result = missing >= BigDoubleBridge.ToNew(amount).floor();
            return false;
        }
    }

    [HarmonyPatch(typeof(ResourceSO), nameof(ResourceSO.GetMaxSpends), new[] { typeof(global::BigDouble) })]
    public static class ResourceSO_GetMaxSpends
    {
        [HarmonyPrefix]
        public static bool Prefix(
            ResourceSO __instance, global::BigDouble amount, ref global::BigDouble __result)
        {
            if (!__instance.bandwidthResource)
            {
                return true;
            }

            BigDouble missing = BigDouble.Max(
                BigDoubleBridge.ToNew(__instance.maxQuantity.GetValue())
                    - BigDoubleBridge.ToNew(__instance.quantity),
                BigDouble.Zero);
            BigDouble spend = BigDouble.Round(
                BigDoubleBridge.ToNew(__instance.GetTrueSpend(amount)));
            if (!(spend > 0))
            {
                __result = BigDoubleBridge.ToOld(BigDouble.PositiveInfinity);
                return false;
            }

            __result = BigDoubleBridge.ToOld(
                BigDouble.Floor(BigDouble.Round(missing) / spend));
            return false;
        }
    }

    [HarmonyPatch(typeof(ResourceSO), nameof(ResourceSO.HasAmount))]
    public static class ResourceSO_HasAmount
    {
        [HarmonyPrefix]
        public static bool Prefix(ResourceSO __instance, global::BigDouble amount, ref bool __result)
        {
            if (__instance.bandwidthResource)
            {
                return true;
            }
            if (GameManager.DEBUG)
            {
                __result = true;
                return false;
            }
            __result = BigDoubleBridge.ToNew(__instance.quantity)
                >= BigDoubleBridge.ToNew(__instance.GetTrueSpend(amount));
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

            string text = "Lv " + Utils.Colorize(Utils.BeautifyNumber(displayLevel), Color.white)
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
                __instance.ApplyMaxQuantityFromLevels();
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
                resource.ApplyMaxQuantityFromLevels();
            }
        }
    }

    [HarmonyPatch(typeof(ResourceSO), nameof(ResourceSO.ApplyPerQuantityEffects))]
    public static class ResourceSO_ApplyPerQuantityEffects
    {
        [HarmonyPrefix]
        public static bool Prefix(ResourceSO __instance)
        {
            if (__instance.perQuantityEffects.Count > 0 && __instance.visible)
            {
                BigDouble effectQuantity = __instance.GetEffectQuantity();
                if (!BigDouble.IsNaN(effectQuantity))
                {
                    ScalingInfo scalingInfo = ResourceSO_Helpers.GetEffectScaling();
                    List<PersistentEffectDeprecated.Property> effects = __instance.perQuantityEffects;
                    for (int i = 0; i < effects.Count; i++)
                    {
                        effects[i].ApplyEffects(scalingInfo, effectQuantity);
                    }
                }
            }
            return false;
        }
    }

    public static class ResourceSO_Helpers
    {
        private static readonly ScalingInfo EffectScaling = ScalingInfo.Basic(1, 100);

        public static ScalingInfo GetEffectScaling()
        {
            return EffectScaling;
        }

        private sealed class AppliedLevelsBox
        {
            public BigDouble Value;
            public BigDouble Offset;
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

            AppliedLevelsBox box = AppliedLevels.GetValue(resource, static _ => new AppliedLevelsBox());
            box.Value = value;
            box.Offset = BigDouble.Zero;
            resource.appliedLevels = value.ToLong();
            UnchangedLevels.Remove(resource);
        }

        public static BigDouble AddAppliedLevels(ResourceSO resource, BigDouble gained)
        {
            if (resource == null)
            {
                return BigDouble.Zero;
            }

            AppliedLevelsBox box = AppliedLevels.GetValue(
                resource, static r => new AppliedLevelsBox { Value = r.appliedLevels });
            if (!(gained > 0))
            {
                return box.Value;
            }

            BigDouble before = box.Value;
            BigDouble pending = box.Offset + gained;
            BigDouble combined = before + pending;
            if (combined > before)
            {
                BigDouble roundedDelta = combined - before;
                box.Value = combined;
                BigDouble residual = pending - roundedDelta;
                box.Offset = residual > 0 ? residual : BigDouble.Zero;
            }
            else
            {
                box.Offset = pending;
            }
            resource.appliedLevels = box.Value.ToLong();
            UnchangedLevels.Remove(resource);
            return box.Value;
        }

        public static BigDouble GetAppliedLevelOffset(ResourceSO resource)
        {
            if (resource == null)
            {
                return BigDouble.Zero;
            }
            AppliedLevelsBox box = AppliedLevels.GetValue(
                resource, static r => new AppliedLevelsBox { Value = r.appliedLevels });
            return box.Offset;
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

        public static BigDouble CalculateGainedLevels(
            ResourceSO resource, BigDouble quantity, BigDouble currentMaxQuantity,
            BigDouble currentLevel, out BigDouble exactCost)
        {
            exactCost = BigDouble.Zero;
            if (resource == null)
            {
                return BigDouble.Zero;
            }

            ScalingModel model = ScalingModel.TryCreateForResource(
                resource, currentMaxQuantity, Describe(resource));
            if (model == null)
            {
                return BigDouble.Zero;
            }

            ScalingModel.BucketResult result = model.FindAffordable(
                currentLevel, quantity);
            BigDouble count = result.Count;
            if (!(count > 0))
            {
                return BigDouble.Zero;
            }
            count = BigDouble.Floor(count);
            if (!(count > 0))
            {
                return BigDouble.Zero;
            }

            BigDouble cost = model.CumulativeCost(currentLevel, count);
            for (int i = 0; i < 8 && count > 0
                && (BigDouble.IsNaN(cost) || cost > quantity); i++)
            {
                BigDouble excess = cost - quantity;
                BigDouble nextCost = model.RawCostAt(currentLevel + count);
                if (BigDouble.IsNaN(nextCost) || !(nextCost > 0))
                {
                    nextCost = model.RawCostAt(currentLevel);
                }
                BigDouble step = nextCost > 0 && !BigDouble.IsNaN(nextCost)
                    ? (excess / nextCost).floor() + BigDouble.One
                    : BigDouble.One;
                if (!(step > 0) || BigDouble.IsNaN(step))
                {
                    step = BigDouble.One;
                }
                if (step > count)
                {
                    step = count;
                }
                BigDouble previous = count - step;
                if (!(previous < count))
                {
                    previous = count - BigDouble.One;
                }
                if (previous <= 0)
                {
                    previous = BigDouble.Zero;
                }
                count = previous;
                cost = count > 0
                    ? model.CumulativeCost(currentLevel, count)
                    : BigDouble.Zero;
            }
            if (!(count > 0) || BigDouble.IsNaN(cost) || cost < 0 || cost > quantity)
            {
                return BigDouble.Zero;
            }

            for (int i = 0; i < 4; i++)
            {
                BigDouble next = count + BigDouble.One;
                if (!(next > count))
                {
                    break;
                }
                BigDouble nextCost = model.CumulativeCost(currentLevel, next);
                if (BigDouble.IsNaN(nextCost) || nextCost > quantity)
                {
                    break;
                }
                count = next;
                cost = nextCost;
            }

            exactCost = cost;
            return count;
        }

        private static string Describe(ResourceSO resource)
        {
            string name = resource.GetName();
            return $"ResourceSO {resource.resourceType} '{name}'";
        }

        public static bool TryReadSaveLevels(JObject data, out BigDouble levels)
        {
            levels = BigDouble.Zero;
            if (data == null)
            {
                return false;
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
    }
}
