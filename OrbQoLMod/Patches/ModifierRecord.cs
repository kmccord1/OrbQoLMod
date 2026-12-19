using HarmonyLib;

namespace OrbQoLMod.Patches
{
    using BigDouble = BreakEternity.BigDouble;

    [HarmonyPatch(typeof(ModifierRecord), nameof(ModifierRecord.Adjust), new[] { typeof(global::BigDouble) })]
    internal static class ModifierRecord_Adjust_BigDouble
    {
        [HarmonyPrefix]
        private static bool Prefix(ModifierRecord __instance, global::BigDouble value, ref global::BigDouble __result)
        {
            __result = BigDoubleBridge.ToOld(
                ValueModifier_Helpers.AdjustWith(BigDoubleBridge.ToNew(value), __instance));
            return false;
        }
    }
}
