using HarmonyLib;
using Reaction;

namespace OrbQoLMod.Patches
{
    using BigDouble = BreakEternity.BigDouble;

    internal static class PassiveAbility_Helpers
    {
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
}
