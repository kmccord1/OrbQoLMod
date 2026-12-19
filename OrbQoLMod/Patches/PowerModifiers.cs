using HarmonyLib;

namespace OrbQoLMod.Patches
{
    [HarmonyPatch(typeof(PowerModifiers), nameof(PowerModifiers.Adjust))]
    internal static class PowerModifiers_Adjust
    {
        [HarmonyPrefix]
        private static bool Prefix(PowerModifiers __instance, global::BigDouble value, ref global::BigDouble __result)
        {
            if (__instance.powerMods.Count == 0)
            {
                __result = value;
                return false;
            }

            global::BigDouble result = value;
            for (int i = 0; i < __instance.powerMods.Count; i++)
            {
                result *= __instance.powerMods[i].GetEffectPercent();
            }
            __result = result;
            return false;
        }
    }
}
