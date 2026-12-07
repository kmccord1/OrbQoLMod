using HarmonyLib;
using Requirements;

namespace OrbQoLMod.Patches
{
    using BigDouble = BreakEternity.BigDouble;

    [HarmonyPatch(typeof(LeveledValue), nameof(LeveledValue.AtCondition))]
    internal static class LeveledValue_AtCondition
    {
        [HarmonyPrefix]
        private static bool Prefix(
            LeveledValue __instance, ConditionInfo conditionInfo, ref global::BigDouble __result)
        {
            if (!ResearchSO_Helpers.TryGetRequirementLevel(out BigDouble level))
            {
                return true;
            }
            __result = BigDoubleBridge.ToOld(
                ResearchSO_Helpers.GetLeveledValueBig(__instance, level));
            return false;
        }
    }
}
