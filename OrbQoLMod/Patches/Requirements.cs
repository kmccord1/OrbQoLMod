using System.Linq;
using HarmonyLib;
using Requirements;

namespace OrbQoLMod.Patches
{
    using BigDouble = BreakEternity.BigDouble;

    internal static class Requirement_Helpers
    {
        public static string Format(BigDouble value)
        {
            return Utils.BeautifyNumber(BigDoubleBridge.ToOld(value));
        }

        public static bool IsAdvancementResource(ResourceSO resource)
        {
            return resource != null && resource.resourceTypes != null
                && resource.resourceTypes.Any(type => type != null
                    && (type.GetName() ?? string.Empty).IndexOf(
                        "Advancement", System.StringComparison.OrdinalIgnoreCase) >= 0);
        }

        public static BigDouble ResourceRequirementValue(
            ResourceSO resource, ResourceRequirementType reqType)
        {
            if (resource == null)
            {
                return BigDouble.Zero;
            }
            if (reqType == ResourceRequirementType.MaxQuantity)
            {
                return BigDoubleBridge.ToNew(resource.maxQuantity.GetValue());
            }
            if (reqType == ResourceRequirementType.Quantity
                && IsAdvancementResource(resource))
            {
                return BigDoubleBridge.ToNew(resource.quantity);
            }
            return BigDoubleBridge.ToNew(resource.lifetimeQuantity);
        }
    }

    [HarmonyPatch(typeof(ResourceRequirement), "InternalIsValid")]
    internal static class ResourceRequirement_InternalIsValid
    {
        [HarmonyPrefix]
        private static bool Prefix(
            ResourceRequirement __instance,
            ConditionValueInstance instance,
            ref bool __result)
        {
            if (__instance.reqType == ResourceRequirementType.Visible)
            {
                __result = __instance.item.visible;
                return false;
            }
            if (__instance.reqType != ResourceRequirementType.Quantity
                && __instance.reqType != ResourceRequirementType.MaxQuantity)
            {
                return true;
            }
            __result = Requirement_Helpers.ResourceRequirementValue(
                __instance.item, __instance.reqType) >= BigDoubleBridge.ToNew(instance.GetDouble());
            return false;
        }
    }

    [HarmonyPatch(typeof(ResourceRequirement), "InternalGetProgressInfo")]
    internal static class ResourceRequirement_InternalGetProgressInfo
    {
        [HarmonyPrefix]
        private static bool Prefix(
            ResourceRequirement __instance,
            ConditionValueInstance instance,
            ref PrerequisiteProgress __result)
        {
            if (__instance.reqType == ResourceRequirementType.Visible)
            {
                __result = PrerequisiteProgress.Boolean(__instance.item.visible);
                return false;
            }
            if (__instance.reqType != ResourceRequirementType.Quantity
                && __instance.reqType != ResourceRequirementType.MaxQuantity)
            {
                return true;
            }
            __result = PrerequisiteProgress.Basic(
                Requirement_Helpers.ResourceRequirementValue(
                    __instance.item, __instance.reqType),
                BigDoubleBridge.ToNew(instance.GetDouble()));
            return false;
        }
    }

    [HarmonyPatch(typeof(StructureRequirement), "InternalIsValid")]
    internal static class StructureRequirement_InternalIsValid
    {
        [HarmonyPrefix]
        private static bool Prefix(
            StructureRequirement __instance,
            ConditionValueInstance instance,
            ref bool __result)
        {
            if (__instance.reqType == StructureRequirementType.Available)
            {
                __result = __instance.item.IsAvailable();
                return false;
            }
            if (__instance.reqType != StructureRequirementType.Quantity)
            {
                return true;
            }
            __result = StructureSO_LevelHelpers.GetQuantity(__instance.item)
                >= BigDoubleBridge.ToNew(instance.GetDouble());
            return false;
        }
    }

    [HarmonyPatch(typeof(StructureRequirement), "InternalGetProgressInfo")]
    internal static class StructureRequirement_InternalGetProgressInfo
    {
        [HarmonyPrefix]
        private static bool Prefix(
            StructureRequirement __instance,
            ConditionValueInstance instance,
            ref PrerequisiteProgress __result)
        {
            if (__instance.reqType == StructureRequirementType.Available)
            {
                __result = PrerequisiteProgress.Boolean(__instance.item.IsAvailable());
                return false;
            }
            if (__instance.reqType != StructureRequirementType.Quantity)
            {
                return true;
            }
            __result = PrerequisiteProgress.Basic(
                StructureSO_LevelHelpers.GetQuantity(__instance.item), instance.GetDouble());
            return false;
        }
    }

    [HarmonyPatch(typeof(StructureRequirement), "InternalGetConditionTooltipNode")]
    internal static class StructureRequirement_InternalGetConditionTooltipNode
    {
        [HarmonyPrefix]
        private static bool Prefix(
            StructureRequirement __instance,
            ConditionValueInstance instance,
            ref TooltipNode __result)
        {
            if (__instance.reqType == StructureRequirementType.Available)
            {
                __result = instance.GetAvailableNode(__instance.item);
                return false;
            }
            if (__instance.reqType != StructureRequirementType.Quantity)
            {
                return true;
            }
            __result = instance.GetLevelNode(
                __instance.item,
                Requirement_Helpers.Format(StructureSO_LevelHelpers.GetQuantity(__instance.item)),
                instance.GetLongStr());
            return false;
        }
    }

    [HarmonyPatch(typeof(UpgradeRequirement), "InternalIsValid")]
    internal static class UpgradeRequirement_InternalIsValid
    {
        [HarmonyPrefix]
        private static bool Prefix(
            UpgradeRequirement __instance,
            ConditionValueInstance instance,
            ref bool __result)
        {
            BigDouble level = UpgradeSO_LevelHelpers.GetLevel(__instance.item);
            switch (__instance.reqType)
            {
                case UpgradeRequirementType.OneLevel:
                    __result = level > 0;
                    return false;
                case UpgradeRequirementType.MaxLevel:
                    __result = level >= __instance.item.maxLevel;
                    return false;
                case UpgradeRequirementType.AtLeast:
                    __result = level >= BigDoubleBridge.ToNew(instance.GetDouble());
                    return false;
                case UpgradeRequirementType.Visible:
                    __result = __instance.item.IsVisible();
                    return false;
                default:
                    return true;
            }
        }
    }

    [HarmonyPatch(typeof(UpgradeRequirement), "InternalGetProgressInfo")]
    internal static class UpgradeRequirement_InternalGetProgressInfo
    {
        [HarmonyPrefix]
        private static bool Prefix(
            UpgradeRequirement __instance,
            ConditionValueInstance instance,
            ref PrerequisiteProgress __result)
        {
            BigDouble level = UpgradeSO_LevelHelpers.GetLevel(__instance.item);
            switch (__instance.reqType)
            {
                case UpgradeRequirementType.OneLevel:
                    __result = PrerequisiteProgress.Basic(level, 1);
                    return false;
                case UpgradeRequirementType.MaxLevel:
                    __result = PrerequisiteProgress.Basic(level, __instance.item.maxLevel);
                    return false;
                case UpgradeRequirementType.AtLeast:
                    __result = PrerequisiteProgress.Basic(level, instance.GetDouble());
                    return false;
                case UpgradeRequirementType.Visible:
                    __result = PrerequisiteProgress.Boolean(__instance.item.IsVisible());
                    return false;
                default:
                    return true;
            }
        }
    }

    [HarmonyPatch(typeof(UpgradeRequirement), "InternalGetConditionTooltipNode")]
    internal static class UpgradeRequirement_InternalGetConditionTooltipNode
    {
        [HarmonyPrefix]
        private static bool Prefix(
            UpgradeRequirement __instance,
            ConditionValueInstance instance,
            ref TooltipNode __result)
        {
            BigDouble level = UpgradeSO_LevelHelpers.GetLevel(__instance.item);
            switch (__instance.reqType)
            {
                case UpgradeRequirementType.OneLevel:
                    __result = instance.GetFlatNode(__instance.item);
                    return false;
                case UpgradeRequirementType.MaxLevel:
                    __result = instance.GetLevelNode(
                        __instance.item,
                        Requirement_Helpers.Format(level),
                        Requirement_Helpers.Format(__instance.item.maxLevel));
                    return false;
                case UpgradeRequirementType.AtLeast:
                    __result = instance.GetLevelNode(
                        __instance.item,
                        Requirement_Helpers.Format(level),
                        instance.GetLongStr());
                    return false;
                case UpgradeRequirementType.Visible:
                    __result = instance.GetVisibleNode(__instance.item);
                    return false;
                default:
                    return true;
            }
        }
    }

    [HarmonyPatch(typeof(NumberRequirement), "InternalGetConditionTooltipNode")]
    internal static class NumberRequirement_InternalGetConditionTooltipNode
    {
        [HarmonyPrefix]
        private static bool Prefix(
            NumberRequirement __instance,
            ConditionValueInstance instance,
            ref TooltipNode __result)
        {
            if (__instance.reqType != NumberRequirementType.Value)
            {
                return true;
            }
            __result = instance.GetValueNode(
                __instance.item,
                null,
                Requirement_Helpers.Format(BigDoubleBridge.ToNew(__instance.item.value)),
                instance.GetLongStr());
            return false;
        }
    }
}
