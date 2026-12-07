using HarmonyLib;

namespace OrbQoLMod.Patches
{
    using BigDouble = BreakEternity.BigDouble;

    [HarmonyPatch(typeof(ValueModifier), nameof(ValueModifier.ToStringValue))]
    internal static class ValueModifier_ToStringValue
    {
        [HarmonyPrefix]
        private static bool Prefix(
            ref ValueModifier __instance, bool useSpace, ref string __result)
        {
            if (__instance.type != ValueModifier.ValueModifierType.MultiStacking)
            {
                return true;
            }

            BigDouble adjust = BigDoubleBridge.ToNew(__instance.adjustReal);
            if (!(adjust > 0) || !(adjust < 1))
            {
                return true;
            }

            BigDouble inverse = BigDouble.One / adjust;
            __result = "/" + Utils.BeautifyNumber(
                BigDoubleBridge.ToOld(inverse), useSpace, 1);
            return false;
        }
    }
}
