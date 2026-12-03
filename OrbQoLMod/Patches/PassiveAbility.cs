using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace OrbQoLMod.Patches
{
    using BigDouble = BreakEternity.BigDouble;

    internal static class PassiveAbility_Helpers
    {
        private sealed class Box
        {
            public BigDouble LastTokens;
        }

        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<PassiveAbility, Box> LastTokens = new();

        public static BigDouble GetWholeTokens(PassiveAbility ability)
        {
            if (ability == null)
            {
                return BigDouble.Zero;
            }

            BigDouble tokens = BigDoubleBridge.ToNew(ability.GetTokens());
            BigDouble max = BigDoubleBridge.ToNew(ability.GetMaxTokens());
            return BigDouble.Min(tokens, max).floor();
        }

        public static BigDouble GetLastTokens(PassiveAbility ability)
        {
            return LastTokens.GetValue(ability, static _ => new Box()).LastTokens;
        }

        public static void SetLastTokens(PassiveAbility ability, BigDouble value)
        {
            LastTokens.GetValue(ability, static _ => new Box()).LastTokens = value;
        }

        public static global::BigDouble GetPassiveTokenRatio(PassiveAbility ability)
        {
            return ability.reference.passiveEffectTokenMod
                .MultiplyScalar(BigDoubleBridge.ToOld(GetWholeTokens(ability) - ability.reference.minTokenForEffect))
                .Adjust(1);
        }

        public static global::BigDouble GetEntryTokenRatio(PassiveAbility ability)
        {
            return ability.reference.enterEffectTokenMod
                .MultiplyScalar(BigDoubleBridge.ToOld(GetWholeTokens(ability) - ability.reference.minTokenForEffect))
                .Adjust(1);
        }

        public static global::BigDouble GetExitTokenRatio(PassiveAbility ability)
        {
            return ability.reference.exitEffectTokenMod
                .MultiplyScalar(BigDoubleBridge.ToOld(GetWholeTokens(ability) - ability.reference.minTokenForEffect))
                .Adjust(1);
        }
    }

    [HarmonyPatch(typeof(PassiveAbility), nameof(PassiveAbility.GetPassiveScalingInfo))]
    internal static class PassiveAbility_GetPassiveScalingInfo
    {
        [HarmonyPrefix]
        private static bool Prefix(PassiveAbility __instance, ref ScalingInfo __result)
        {
            __result = __instance.GetScalingInfo().Clone().SetRatio(PassiveAbility_Helpers.GetPassiveTokenRatio(__instance));
            return false;
        }
    }

    [HarmonyPatch(typeof(PassiveAbility), nameof(PassiveAbility.SlowIncrement))]
    internal static class PassiveAbility_SlowIncrement
    {
        [HarmonyPrefix]
        private static bool Prefix(PassiveAbility __instance)
        {
            BigDouble whole = PassiveAbility_Helpers.GetWholeTokens(__instance);
            if (__instance.effectApplicationObserver.IsUpdated() || whole != PassiveAbility_Helpers.GetLastTokens(__instance))
            {
                __instance.ReapplyEffects();
            }
            return false;
        }
    }

    [HarmonyPatch(typeof(PassiveAbility), nameof(PassiveAbility.ReapplyEffects))]
    internal static class PassiveAbility_ReapplyEffects
    {
        [HarmonyPostfix]
        private static void Postfix(PassiveAbility __instance)
        {
            PassiveAbility_Helpers.SetLastTokens(__instance, PassiveAbility_Helpers.GetWholeTokens(__instance));
        }
    }

    [HarmonyPatch]
    internal static class PassiveTokenRatioRedirectPatch
    {
        private static readonly MethodInfo EntryMethod = AccessTools.Method(typeof(PassiveAbility), "GetEntryTokenRatio");
        private static readonly MethodInfo ExitMethod = AccessTools.Method(typeof(PassiveAbility), "GetExitTokenRatio");

        private static readonly Dictionary<MethodInfo, MethodInfo> Redirects = new Dictionary<MethodInfo, MethodInfo>
        {
            { EntryMethod, AccessTools.Method(typeof(PassiveAbility_Helpers), nameof(PassiveAbility_Helpers.GetEntryTokenRatio)) },
            { ExitMethod, AccessTools.Method(typeof(PassiveAbility_Helpers), nameof(PassiveAbility_Helpers.GetExitTokenRatio)) }
        };

        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(PassiveAbility), nameof(PassiveAbility.EnterCooldownEffects));
            yield return AccessTools.Method(typeof(PassiveAbility), nameof(PassiveAbility.ExitCooldownEffects));
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            foreach (CodeInstruction instruction in instructions)
            {
                if (instruction.operand is MethodInfo called
                    && Redirects.TryGetValue(called, out MethodInfo replacement)
                    && (instruction.opcode == OpCodes.Call || instruction.opcode == OpCodes.Callvirt))
                {
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = replacement;
                }
                yield return instruction;
            }
        }
    }

    [HarmonyPatch(typeof(UIPassiveAbilityItem), nameof(UIPassiveAbilityItem.RenderContent))]
    internal static class UIPassiveAbilityItem_RenderContent
    {
        [HarmonyPostfix]
        private static void Postfix(UIPassiveAbilityItem __instance)
        {
            if (__instance.stackText != null && __instance.stacksContainer != null && __instance.stacksContainer.gameObject.activeSelf)
            {
                BigDouble whole = PassiveAbility_Helpers.GetWholeTokens(__instance.item);
                __instance.stackText.text = Utils.BeautifyNumber(BigDoubleBridge.ToOld(whole));
            }
        }
    }
}
