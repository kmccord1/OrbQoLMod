using HarmonyLib;
using Requirements;

namespace OrbQoLMod.Patches
{
    using BigDouble = BreakEternity.BigDouble;

    [HarmonyPatch(typeof(ResearchRequirement), "InternalIsValid")]
    internal static class ResearchRequirement_InternalIsValid
    {
        [HarmonyPrefix]
        private static bool Prefix(ResearchRequirement __instance, ConditionValueInstance instance, ref bool __result)
        {
            if (__instance.item == null)
            {
                __result = false;
                return false;
            }

            BigDouble itemLevel = ResearchSO_LevelHelpers.GetLevel(__instance.item);
            switch (__instance.reqType)
            {
                case UpgradeRequirementType.OneLevel:
                    __result = itemLevel > 0;
                    return false;

                case UpgradeRequirementType.MaxLevel:
                    __result = itemLevel >= __instance.item.maxLevel;
                    return false;

                case UpgradeRequirementType.AtLeast:
                    __result = itemLevel
                        >= BigDouble.Round(BigDoubleBridge.ToNew(instance.value));
                    return false;

                case UpgradeRequirementType.Visible:
                    __result = __instance.item.IsVisible();
                    return false;

                default:
                    return true;
            }
        }
    }

    [HarmonyPatch(typeof(ResearchRequirement), "InternalGetProgressInfo")]
    internal static class ResearchRequirement_InternalGetProgressInfo
    {
        [HarmonyPrefix]
        private static bool Prefix(
            ResearchRequirement __instance,
            ConditionValueInstance instance,
            ref PrerequisiteProgress __result)
        {
            if (__instance.item == null)
            {
                return true;
            }

            BigDouble itemLevel = ResearchSO_LevelHelpers.GetLevel(__instance.item);
            switch (__instance.reqType)
            {
                case UpgradeRequirementType.OneLevel:
                    __result = PrerequisiteProgress.Basic(
                        BigDoubleBridge.ToOld(itemLevel), 1);
                    return false;

                case UpgradeRequirementType.MaxLevel:
                    __result = PrerequisiteProgress.Basic(
                        BigDoubleBridge.ToOld(itemLevel), __instance.item.maxLevel);
                    return false;

                case UpgradeRequirementType.AtLeast:
                    __result = PrerequisiteProgress.Basic(
                        BigDoubleBridge.ToOld(itemLevel), instance.value);
                    return false;

                case UpgradeRequirementType.Visible:
                    __result = PrerequisiteProgress.Boolean(__instance.item.IsVisible());
                    return false;

                default:
                    return true;
            }
        }
    }

    [HarmonyPatch(typeof(ResearchRequirement), "InternalGetConditionTooltipNode")]
    internal static class ResearchRequirement_InternalGetConditionTooltipNode
    {
        [HarmonyPrefix]
        private static bool Prefix(
            ResearchRequirement __instance,
            ConditionValueInstance instance,
            ref TooltipNode __result)
        {
            if (__instance.item == null)
            {
                return true;
            }

            BigDouble itemLevel = ResearchSO_LevelHelpers.GetLevel(__instance.item);
            string current = Utils.BeautifyNumber(BigDoubleBridge.ToOld(itemLevel));
            switch (__instance.reqType)
            {
                case UpgradeRequirementType.OneLevel:
                    __result = instance.GetFlatNode(__instance.item);
                    return false;

                case UpgradeRequirementType.MaxLevel:
                    __result = instance.GetLevelNode(
                        __instance.item,
                        current,
                        __instance.item.maxLevel.ToString());
                    return false;

                case UpgradeRequirementType.AtLeast:
                    __result = instance.GetLevelNode(
                        __instance.item,
                        current,
                        Utils.BeautifyNumber(instance.value));
                    return false;

                case UpgradeRequirementType.Visible:
                    __result = instance.GetVisibleNode(__instance.item);
                    return false;

                default:
                    return true;
            }
        }
    }
}
