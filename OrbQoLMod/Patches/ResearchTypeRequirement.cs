using HarmonyLib;
using Requirements;

namespace OrbQoLMod.Patches
{
    using BigDouble = BreakEternity.BigDouble;

    [HarmonyPatch(typeof(ResearchTypeRequirement), "InternalIsValid")]
    internal static class ResearchTypeRequirement_InternalIsValid
    {
        [HarmonyPrefix]
        private static bool Prefix(
            ResearchTypeRequirement __instance,
            ConditionValueInstance instance,
            ref bool __result)
        {
            if (__instance.item == null)
            {
                __result = false;
                return false;
            }

            BigDouble stat = GetStat(__instance);
            __result = stat >= BigDouble.Round(BigDoubleBridge.ToNew(instance.value));
            return false;
        }

        internal static BigDouble GetStat(ResearchTypeRequirement requirement)
        {
            return requirement.reqType switch
            {
                ResearchTypeRequirementType.PeakLevel
                    => ResearchTypeSO_LevelHelpers.GetPeakLevel(requirement.item),
                ResearchTypeRequirementType.TotalLevel
                    => ResearchTypeSO_LevelHelpers.GetTotalLevel(requirement.item),
                ResearchTypeRequirementType.InvestmentLevel
                    => ResearchTypeSO_LevelHelpers.GetCurrentInvestmentLevel(requirement.item),
                ResearchTypeRequirementType.TotalPurchasedLevel
                    => ResearchTypeSO_LevelHelpers.GetTotalPurchasedLevel(requirement.item),
                _ => BigDouble.Zero
            };
        }
    }

    [HarmonyPatch(typeof(ResearchTypeRequirement), "InternalGetProgressInfo")]
    internal static class ResearchTypeRequirement_InternalGetProgressInfo
    {
        [HarmonyPrefix]
        private static bool Prefix(
            ResearchTypeRequirement __instance,
            ConditionValueInstance instance,
            ref PrerequisiteProgress __result)
        {
            if (__instance.item == null)
            {
                return true;
            }

            __result = PrerequisiteProgress.Basic(
                BigDoubleBridge.ToOld(GetStat(__instance)), instance.value);
            return false;
        }

        private static BigDouble GetStat(ResearchTypeRequirement requirement)
        {
            return ResearchTypeRequirement_InternalIsValid.GetStat(requirement);
        }
    }

    [HarmonyPatch(typeof(ResearchTypeRequirement), "InternalGetConditionTooltipNode")]
    internal static class ResearchTypeRequirement_InternalGetConditionTooltipNode
    {
        [HarmonyPrefix]
        private static bool Prefix(
            ResearchTypeRequirement __instance,
            ConditionValueInstance instance,
            ref TooltipNode __result)
        {
            if (__instance.item == null)
            {
                return true;
            }

            string current = Utils.BeautifyNumber(BigDoubleBridge.ToOld(
                ResearchTypeRequirement_InternalIsValid.GetStat(__instance)));
            string required = Utils.BeautifyNumber(instance.value);
            switch (__instance.reqType)
            {
                case ResearchTypeRequirementType.PeakLevel:
                case ResearchTypeRequirementType.TotalLevel:
                    __result = instance.GetLevelNode(__instance.item, current, required);
                    return false;

                case ResearchTypeRequirementType.InvestmentLevel:
                    __result = instance.GetValueNode(
                        __instance.item, "Investment Lv", current, required);
                    return false;

                case ResearchTypeRequirementType.TotalPurchasedLevel:
                    __result = instance.GetValueNode(
                        __instance.item, "Purchased Lv", current, required);
                    return false;

                default:
                    return true;
            }
        }
    }
}
