using System.Collections.Generic;
using System.Linq;
using HarmonyLib;

namespace OrbQoLMod.Patches
{
    using BigDouble = BreakEternity.BigDouble;

    internal static class NumberVariable_Helpers
    {
        public static void AddBig(NumberVariable variable, BigDouble amount)
        {
            if (variable == null || amount == 0)
            {
                return;
            }

            variable.value.Stack(new ValueModifier(
                ValueModifier.Raw(BigDoubleBridge.ToOld(amount)), variable.GetGuid()));
        }
    }

    [HarmonyPatch(typeof(NumberVariable), nameof(NumberVariable.GetExecInfo))]
    internal static class NumberVariable_GetExecInfo
    {
        [HarmonyPrefix]
        private static bool Prefix(NumberVariable __instance, int bonusLevels, ref EffectExecutionInfo __result)
        {
            BigDouble level = BigDoubleBridge.ToNew(__instance.value) - 1 + bonusLevels;
            __result = EffectExecutionInfo.CreatePersistent(
                ScalingInfo.Basic(BigDoubleBridge.ToOld(level), 100)).SetOwner(__instance);
            return false;
        }
    }

    [HarmonyPatch(typeof(NumberVariable), nameof(NumberVariable.ApplyEffects))]
    internal static class NumberVariable_ApplyEffects
    {
        [HarmonyPrefix]
        private static bool Prefix(NumberVariable __instance, int bonusLevels)
        {
            if (BigDoubleBridge.ToNew(__instance.value) + bonusLevels <= 1)
            {
                __instance.RemoveEffects();
            }
            else
            {
                PersistentEffectBlock.ApplyEffects(__instance.persistentEffectBlocks, __instance.GetExecInfo(bonusLevels));
                if (ReferenceEquals(__instance, Player.GetTotalEquipmentMastery()))
                {
                    EquipmentMastery_Helpers.Repair((IntVariable)__instance);
                }
            }
            return false;
        }
    }
    [HarmonyPatch(typeof(NumberVariable), nameof(NumberVariable.GetScalingInfo))]
    internal static class NumberVariable_GetScalingInfo
    {
        [HarmonyPrefix]
        private static bool Prefix(NumberVariable __instance, ref ScalingInfo __result)
        {
            BigDouble value = BigDoubleBridge.ToNew(__instance.value);
            __result = ScalingInfo.Basic(BigDoubleBridge.ToOld(value), BigDoubleBridge.ToOld(value));
            return false;
        }
    }

    [HarmonyPatch(typeof(NumberVariable), nameof(NumberVariable.GetBaseTooltipNodes))]
    internal static class NumberVariable_GetBaseTooltipNodes
    {
        [HarmonyPostfix]
        private static void Postfix(NumberVariable __instance, bool useTotal, ref List<TooltipNode> __result)
        {
            if (!useTotal || !ReferenceEquals(__instance, Player.GetTotalEquipmentMastery()))
            {
                return;
            }

            BigDouble bonus = EquipmentMastery_Helpers.GetWorkshopBonus((IntVariable)__instance);
            if (bonus <= 0)
            {
                return;
            }

            string text = "+" + Utils.BeautifyNumber(BigDoubleBridge.ToOld(bonus)) + " ";
            foreach (TooltipNode node in __result)
            {
                ReplaceWorkshopValue(node, text);
            }
        }

        private static bool ReplaceWorkshopValue(TooltipNode node, string text)
        {
            if (node == null)
            {
                return false;
            }

            bool hasWorkshop = node.text == "Workshop" || node.children.Any(child => child.text == "Workshop");
            if (hasWorkshop)
            {
                foreach (TooltipNode child in node.children)
                {
                    if (child.text != null && child.text.StartsWith("+"))
                    {
                        child.text = text;
                        return true;
                    }
                }
            }

            foreach (TooltipNode child in node.children)
            {
                if (ReplaceWorkshopValue(child, text))
                {
                    return true;
                }
            }
            return false;
        }
    }

    [HarmonyPatch(typeof(NumberVariable), nameof(NumberVariable.SetValue), new[] { typeof(global::BigDouble) })]
    internal static class NumberVariable_SetValueBig
    {
        [HarmonyPostfix]
        private static void Postfix(NumberVariable __instance)
        {
            if (__instance is IntVariable intVariable)
            {
                IntVariable_Helpers.SyncSidecar(intVariable);
            }
        }
    }

    [HarmonyPatch(typeof(NumberVariable), nameof(NumberVariable.ClearStackedEffects))]
    internal static class NumberVariable_ClearStackedEffects
    {
        [HarmonyPostfix]
        private static void Postfix(NumberVariable __instance)
        {
            if (__instance is IntVariable intVariable)
            {
                IntVariable_Helpers.SyncSidecar(intVariable);
            }
        }
    }
}
