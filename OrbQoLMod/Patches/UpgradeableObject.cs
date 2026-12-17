using System.Collections.Generic;
using HarmonyLib;

namespace OrbQoLMod.Patches
{
    using BigDouble = BreakEternity.BigDouble;

    internal static class UpgradeEffectModifier_Helpers
    {
        public static ValueModifier Scale(EffectExecutionInfo execInfo, ValueModifier modifier)
        {
            if (execInfo.GetReference() is not NumberVariable)
            {
                return modifier;
            }
            if (modifier.type != ValueModifier.ValueModifierType.Raw)
            {
                return modifier;
            }

            BigDouble level = BigDoubleBridge.ToNew(execInfo.GetScalingInfo().GetLevel());
            if (level <= 1)
            {
                return modifier;
            }

            return modifier.MultiplyScalar(BigDoubleBridge.ToOld(level));
        }
    }

    [HarmonyPatch(typeof(UpgradeableObject.UpgradeEffectModifier), nameof(UpgradeableObject.UpgradeEffectModifier.Execute))]
    internal static class UpgradeEffectModifier_Execute
    {
        [HarmonyPrefix]
        private static bool Prefix(UpgradeableObject.UpgradeEffectModifier __instance, EffectExecutionInfo execInfo, EffectResultInfo resultInfo)
        {
            ValueModifier modifier = UpgradeEffectModifier_Helpers.Scale(execInfo, __instance.modifier);
            if (__instance.useTargetRef)
            {
                UpgradeableObject target = resultInfo.GetTargetObject<UpgradeableObject>(__instance.targetReference);
                execInfo.ImplementModifier(target.GetUpgradeModAccessor(__instance.ModRef()).modifierRecord, modifier, resultInfo);
            }
            else
            {
                execInfo.ImplementModifier(__instance.GetRecord(), modifier, resultInfo);
            }
            return false;
        }
    }

    [HarmonyPatch(typeof(UpgradeableObject.UpgradeEffectModifier), nameof(UpgradeableObject.UpgradeEffectModifier.RemoveEffects))]
    internal static class UpgradeEffectModifier_RemoveEffects
    {
        [HarmonyPrefix]
        private static bool Prefix(UpgradeableObject.UpgradeEffectModifier __instance, EffectExecutionInfo execInfo, EffectResultInfo resultInfo)
        {
            ValueModifier modifier = __instance.modifier;
            if (__instance.useTargetRef)
            {
                UpgradeableObject target = resultInfo.GetTargetObject<UpgradeableObject>(__instance.targetReference);
                execInfo.RemoveModifier(target.GetUpgradeModAccessor(__instance.ModRef()).modifierRecord, modifier);
            }
            else
            {
                execInfo.RemoveModifier(__instance.GetRecord(), modifier);
            }
            return false;
        }
    }
    [HarmonyPatch(typeof(UpgradeableObject.UpgradeEffectModifier), nameof(UpgradeableObject.UpgradeEffectModifier.GetTooltipNodes), new[] { typeof(EffectExecutionInfo), typeof(EffectResultInfo) })]
    internal static class UpgradeEffectModifier_GetTooltipNodes
    {
        [HarmonyPrefix]
        private static bool Prefix(
            UpgradeableObject.UpgradeEffectModifier __instance,
            EffectExecutionInfo execInfo,
            EffectResultInfo resultInfo,
            ref List<TooltipNode> __result)
        {
            if (resultInfo == null)
            {
                return true;
            }

            ValueModifier modifier = UpgradeEffectModifier_Helpers.Scale(execInfo, __instance.modifier);
            if (__instance.useTargetRef)
            {
                UpgradeableObject target = resultInfo.GetTargetObject<UpgradeableObject>(__instance.targetReference);
                __result = target.GetUpgradeModifierNodes(__instance.ModRef(), execInfo.Adjust(modifier));
            }
            else
            {
                __result = __instance.GetModifierNodes(execInfo.Adjust(modifier));
            }
            return false;
        }
    }


    [HarmonyPatch(typeof(UpgradeableObject.UpgradeEffectModifier), nameof(UpgradeableObject.UpgradeEffectModifier.GetTooltipNodes), new[] { typeof(EffectExecutionInfo) })]
    internal static class UpgradeEffectModifier_GetTooltipNodesSimple
    {
        [HarmonyPrefix]
        private static bool Prefix(
            UpgradeableObject.UpgradeEffectModifier __instance,
            EffectExecutionInfo info,
            ref List<TooltipNode> __result)
        {
            if (__instance.useTargetRef)
            {
                return true;
            }

            ValueModifier modifier = UpgradeEffectModifier_Helpers.Scale(info, __instance.modifier);
            __result = __instance.GetModifierNodes(info.Adjust(modifier));
            return false;
        }
    }

    internal static class UpgradeableObject_Helpers
    {
        public static string FormatCostScalingValue(global::BigDouble multiplier)
        {
            if (multiplier > 0 && multiplier < 0.001)
            {
                return "x1 + " + Utils.BeautifyNumber(multiplier);
            }
            if (multiplier >= 0.999 && multiplier < 1.001 && multiplier != 1)
            {
                return "x1 + " + Utils.BeautifyNumber(
                    BigDoubleBridge.ToOld(BigDoubleBridge.ToNew(multiplier)
                        - BigDouble.One));
            }
            return null;
        }
    }


    [HarmonyPatch(typeof(UpgradeableObject), nameof(UpgradeableObject.GetModifierDisplayNode))]
    internal static class UpgradeableObject_GetModifierDisplayNode
    {
        [HarmonyPrefix]
        private static bool Prefix(
            UpgradeableObject __instance,
            UpgradeableObject.ModifierReference modifierReference,
            ref TooltipNode __result)
        {
            UpgradeableObject.ModifierAccessor accessor = __instance.GetUpgradeModAccessor(modifierReference);
            UpgradeableObject.ModifierPropertyRef propertyRef = __instance.GetPropertyRef(modifierReference);
            ModifierRecord record = accessor.GetModifierRecord();
            bool isScaled = false;
            BigDouble value;
            if (record is ValueModifierRecord valueRecord)
            {
                value = BigDoubleBridge.ToNew(valueRecord.AsBigDouble());
            }
            else
            {
                value = BigDoubleBridge.ToNew(record.Adjust(100));
                isScaled = true;
            }

            string item;
            if (propertyRef.IsMod() || isScaled)
            {
                BigDouble multiplier = value / 100.0;
                if (multiplier > 0 && multiplier < 1)
                {
                    item = "/" + Utils.BeautifyNumber(BigDoubleBridge.ToOld(
                        BigDouble.One / multiplier));
                }
                else
                {
                    item = "x" + Utils.BeautifyNumber(BigDoubleBridge.ToOld(multiplier));
                }
            }
            else
            {
                item = Utils.BeautifyNumber(BigDoubleBridge.ToOld(value));
            }

            __result = TooltipNode.ListNode(
                (propertyRef.modTerm + ":", GlobalVariables.GetWarningColor()),
                (item, GlobalVariables.GetEmphasisColor()));
            return false;
        }
    }
}
