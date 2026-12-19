using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Reaction;

namespace OrbQoLMod.Patches
{
    using BigDouble = BreakEternity.BigDouble;

    internal static class PassiveAbility_Helpers
    {
        private static readonly ConditionalWeakTable<PassiveAbility, ScalingInfo> FrameScalingInfos =
            new ConditionalWeakTable<PassiveAbility, ScalingInfo>();

        [ThreadStatic]
        private static ScalingInfo _scratchScalingInfo;

        private static void RefreshScalingInfo(PassiveAbility ability, ScalingInfo target)
        {
            ScalingInfo_Helpers.CopyInto(target, ability.scaling, ability.reference.scalingMods);
            ScalingValueModifierRecords_Helpers.ApplyToInto(ability.reference.scalingMods, target);
            target.Multiply(ScalingType.Power, ability.reference.powerModifiers.Adjust(1));
        }

        public static void RefreshFrameScalingInfo(PassiveAbility ability)
        {
            if (ability == null || ability.reference == null)
            {
                return;
            }
            ScalingInfo buffer = FrameScalingInfos.GetValue(ability, static _ => new ScalingInfo());
            RefreshScalingInfo(ability, buffer);
            ability.frameScalingInfo = buffer;
        }

        public static ScalingInfo GetScratchScalingInfo(PassiveAbility ability)
        {
            if (ability == null || ability.reference == null)
            {
                return null;
            }
            if (_scratchScalingInfo == null)
            {
                _scratchScalingInfo = new ScalingInfo();
            }
            RefreshScalingInfo(ability, _scratchScalingInfo);
            return _scratchScalingInfo;
        }

        public static BigDouble GetWholeTokens(PassiveAbility ability)
        {
            if (ability == null)
            {
                return BigDouble.Zero;
            }
            return BigDouble.Min(
                BigDoubleBridge.ToNew(ability.tokens),
                BigDoubleBridge.ToNew(ability.GetMaxTokens())).floor();
        }

        public static int GetWholeTokens(PassiveAbility ability, ScalingInfo scalingInfo)
        {
            if (ability == null)
            {
                return 0;
            }
            if (scalingInfo == null)
            {
                return GetWholeTokens(ability).ToInt();
            }

            BigDouble maxTokens = ability.HasMaxTokens()
                ? BigDoubleBridge.ToNew(ability.reference.maxTokenScaling.Adjust(
                    scalingInfo, ability.reference.maxTokens))
                : (BigDouble)1000;
            BigDouble tokens = BigDoubleBridge.ToNew(ability.tokens);
            return BigDouble.Floor(BigDouble.Min(tokens, maxTokens)).ToInt();
        }

        public static int GetWholeTokensForFrame(PassiveAbility ability)
        {
            return ability == null ? 0 : GetWholeTokens(ability, ability.GetFrameScalingInfo());
        }

        public static bool CheckTriggerBig(
            PassiveAbility ability, ReactionTrigger trigger, BigDouble times)
        {
            if (ability == null || times <= 0)
            {
                return false;
            }

            ScalingInfo scalingInfo = ability.GetScalingInfo();
            if ((!ability.reference.ignoreReactionCooldown && ability.IsOnCooldown())
                || !ability.reference.reactionChance.CheckChance(scalingInfo))
            {
                return false;
            }

            ResourceCostList cost = ability.reference.reactionCost.GetCost(scalingInfo)
                .Multiply(ability.reference.scalingMods.GetCostMod().AsPercent());
            double tokenCost = ability.reference.ConsumesAllTokens()
                ? 1.0
                : ability.reference.reactionTokenCost;
            bool lacksTokens = tokenCost != 0.0 && tokenCost > ability.tokens;
            if (!cost.HasEnough() || lacksTokens || !ability.IsValidTrigger(trigger))
            {
                return false;
            }

            BigDouble count = times;
            if (!cost.IsEmpty())
            {
                count = BigDouble.Min(count, cost.MaximumCostTimes());
            }
            if (!ability.reference.ConsumesAllTokens() && tokenCost > 0.0)
            {
                count = BigDouble.Min(
                    count, BigDouble.Floor(ability.tokens / tokenCost));
            }
            if (count <= 0)
            {
                return false;
            }

            cost.Multiply(count).PerformCost();
            if (tokenCost > 0.0)
            {
                ability.SpendTokens(ability.reference.ConsumesAllTokens()
                    ? ability.tokens
                    : BigDoubleBridge.ToNew(tokenCost) * count);
            }

            ModifierRecord cooldownModifiers = ReactionListener.CollectModifiers(
                TargetModifierType.Cooldown, ability.reference.reactionListeners, trigger);
            ModifierRecord powerModifiers = ReactionListener.CollectModifiers(
                TargetModifierType.Power, ability.reference.reactionListeners, trigger);
            EnterCooldownBig(ability, cooldownModifiers, powerModifiers, count);
            return true;
        }

        private static void EnterCooldownBig(
            PassiveAbility ability,
            ModifierRecord cooldownModifiers,
            ModifierRecord powerModifiers,
            BigDouble times)
        {
            ScalingInfo scalingInfo = ability.GetScalingInfo().Clone()
                .SetPower(powerModifiers.Adjust(ability.GetPower()))
                .SetRatio(BigDoubleBridge.ToOld(times));
            bool wasOnCooldown = ability.IsOnCooldown();
            ability.currentCooldown = cooldownModifiers.Adjust(ability.GetCooldown());
            if (!wasOnCooldown)
            {
                ability.EnterCooldownEffects(scalingInfo);
            }
            if (ability.reference.expireAttachedStatusEffect
                && ability.attachedStatusEffect != null)
            {
                ability.attachedStatusEffect.Expire();
            }
            ability.ChangeTokens(
                BigDoubleBridge.ToNew(ability.reference.tokensOnEnter.GetValue(scalingInfo))
                * times);
        }
    }

    [HarmonyPatch(typeof(PassiveAbility), nameof(PassiveAbility.GetPassiveTokenRatio))]
    internal static class PassiveAbility_GetPassiveTokenRatio
    {
        [HarmonyPrefix]
        private static bool Prefix(PassiveAbility __instance, ref global::BigDouble __result)
        {
            __result = BigDoubleBridge.ToOld(__instance.reference.passiveEffectTokenMod
                .MultiplyScalar(BigDoubleBridge.ToOld(
                    PassiveAbility_Helpers.GetWholeTokens(__instance)
                    - __instance.reference.minTokenForEffect))
                .Adjust(1));
            return false;
        }
    }

    [HarmonyPatch(typeof(PassiveAbility), nameof(PassiveAbility.GetEntryTokenRatio))]
    internal static class PassiveAbility_GetEntryTokenRatio
    {
        [HarmonyPrefix]
        private static bool Prefix(PassiveAbility __instance, ref global::BigDouble __result)
        {
            __result = BigDoubleBridge.ToOld(__instance.reference.enterEffectTokenMod
                .MultiplyScalar(BigDoubleBridge.ToOld(
                    PassiveAbility_Helpers.GetWholeTokens(__instance)
                    - __instance.reference.minTokenForEffect))
                .Adjust(1));
            return false;
        }
    }

    [HarmonyPatch(typeof(PassiveAbility), nameof(PassiveAbility.GetExitTokenRatio))]
    internal static class PassiveAbility_GetExitTokenRatio
    {
        [HarmonyPrefix]
        private static bool Prefix(PassiveAbility __instance, ref global::BigDouble __result)
        {
            __result = BigDoubleBridge.ToOld(__instance.reference.exitEffectTokenMod
                .MultiplyScalar(BigDoubleBridge.ToOld(
                    PassiveAbility_Helpers.GetWholeTokens(__instance)
                    - __instance.reference.minTokenForEffect))
                .Adjust(1));
            return false;
        }
    }

    [HarmonyPatch(typeof(PassiveAbility), nameof(PassiveAbility.CheckTrigger))]
    internal static class PassiveAbility_CheckTrigger
    {
        [HarmonyPrefix]
        private static bool Prefix(PassiveAbility __instance, ReactionTrigger reactionTrigger)
        {
            if (!ReactionTrigger_Helpers.TryGetTimes(reactionTrigger, out BigDouble times))
            {
                return true;
            }

            PassiveAbility_Helpers.CheckTriggerBig(__instance, reactionTrigger, times);
            return false;
        }
    }

    [HarmonyPatch(typeof(PassiveAbility), "IncrementDurations")]
    internal static class PassiveAbility_IncrementDurations
    {
        [HarmonyTranspiler]
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            MethodInfo original = AccessTools.Method(
                typeof(PassiveAbility), nameof(PassiveAbility.GetWholeTokens));
            MethodInfo replacement = AccessTools.Method(
                typeof(PassiveAbility_Helpers), nameof(PassiveAbility_Helpers.GetWholeTokensForFrame));

            foreach (CodeInstruction instruction in instructions)
            {
                if ((instruction.opcode == OpCodes.Call || instruction.opcode == OpCodes.Callvirt)
                    && instruction.operand is MethodInfo method
                    && method == original)
                {
                    CodeInstruction call = new CodeInstruction(OpCodes.Call, replacement);
                    call.labels.AddRange(instruction.labels);
                    call.blocks.AddRange(instruction.blocks);
                    yield return call;
                    continue;
                }
                yield return instruction;
            }
        }
    }

    [HarmonyPatch(typeof(PassiveAbility), nameof(PassiveAbility.Increment))]
    internal static class PassiveAbility_Increment
    {
        [HarmonyPrefix]
        private static bool Prefix(PassiveAbility __instance, float deltaTime)
        {
            if (__instance == null || __instance.reference == null)
            {
                return true;
            }
            PassiveAbility_Helpers.RefreshFrameScalingInfo(__instance);
            if (__instance.currentCooldown > 0)
            {
                __instance.currentCooldown -= (global::BigDouble)deltaTime;
                if (__instance.currentCooldown <= 0)
                {
                    __instance.ExitCooldown();
                }
            }
            if (__instance.isRepeating)
            {
                __instance.repeaterTimer.Increment(deltaTime);
            }
            __instance.IncrementTokenRate(deltaTime);
            __instance.IncrementDurations(deltaTime);
            if (__instance.queuedUpToReapply && __instance.isPassiveActive)
            {
                __instance.ReapplyEffects();
            }
            return false;
        }
    }

    [HarmonyPatch(typeof(PassiveAbility), nameof(PassiveAbility.SlowIncrement))]
    internal static class PassiveAbility_SlowIncrement
    {
        [HarmonyPrefix]
        private static bool Prefix(PassiveAbility __instance, float deltaTime)
        {
            if (__instance == null || __instance.reference == null)
            {
                return true;
            }

            ScalingInfo scalingInfo = PassiveAbility_Helpers.GetScratchScalingInfo(__instance);
            bool tokensChanged = PassiveAbility_Helpers.GetWholeTokens(__instance, scalingInfo)
                != __instance.lastTokens;
            if (__instance.effectApplicationObserver.IsUpdated() || tokensChanged)
            {
                __instance.ReapplyEffects();
            }
            return false;
        }
    }

    [HarmonyPatch(typeof(PassiveAbility), nameof(PassiveAbility.GetWholeTokens))]
    internal static class PassiveAbility_GetWholeTokens
    {
        [HarmonyPrefix]
        private static bool Prefix(PassiveAbility __instance, ref int __result)
        {
            if (__instance == null || __instance.reference == null)
            {
                return true;
            }
            __result = PassiveAbility_Helpers.GetWholeTokens(
                __instance, PassiveAbility_Helpers.GetScratchScalingInfo(__instance));
            return false;
        }
    }

    [HarmonyPatch(typeof(PassiveAbility), "InternalChangeTokens")]
    internal static class PassiveAbility_InternalChangeTokens
    {
        [HarmonyPrefix]
        private static bool Prefix(PassiveAbility __instance, global::BigDouble tokenChange, ref bool __result)
        {
            if (__instance == null || __instance.reference == null)
            {
                return true;
            }
            ScalingInfo scalingInfo = PassiveAbility_Helpers.GetScratchScalingInfo(__instance);
            if (scalingInfo == null)
            {
                return true;
            }
            BigDouble maxTokens = __instance.HasMaxTokens()
                ? BigDoubleBridge.ToNew(__instance.reference.maxTokenScaling.Adjust(scalingInfo, __instance.reference.maxTokens))
                : (BigDouble)1000;
            BigDouble tokens = BigDoubleBridge.ToNew(__instance.tokens);
            int wholeBefore = BigDouble.Floor(BigDouble.Min(tokens, maxTokens)).ToInt();
            BigDouble updated = BigDouble.Max(tokens + BigDoubleBridge.ToNew(tokenChange), BigDouble.Zero);
            if (__instance.HasMaxTokens())
            {
                updated = BigDouble.Min(updated, maxTokens + BigDouble.One);
            }
            __instance.tokens = BigDoubleBridge.ToOld(updated);
            __result = wholeBefore != BigDouble.Floor(BigDouble.Min(updated, maxTokens)).ToInt();
            return false;
        }
    }
}
