using System;
using HarmonyLib;

namespace OrbQoLMod.Patches
{
    [HarmonyPatch(typeof(ViewSO), nameof(ViewSO.IsCorrectPlatform))]
    internal static class ViewSO_IsCorrectPlatform
    {
        [HarmonyPrefix]
        private static bool Prefix(ViewSO __instance, ref bool __result)
        {
            Conditions.EqualsCondition<ViewSO.Platforms> condition = __instance.platformSpecific;
            if (condition == null)
            {
                return true;
            }
            if (!condition.isActive)
            {
                __result = true;
                return false;
            }
            ViewSO.Platforms platform = ViewSO.GetPlatform();
            switch (condition.operand)
            {
                case Conditions.EqualsCondition<ViewSO.Platforms>.Operand.Equals:
                    __result = platform == condition.comparator;
                    return false;
                case Conditions.EqualsCondition<ViewSO.Platforms>.Operand.NotEquals:
                    __result = platform != condition.comparator;
                    return false;
                default:
                    throw new ArgumentOutOfRangeException();
            }
        }
    }
}

