using HarmonyLib;
using System.Collections.Generic;


namespace OrbQoLMod.Patches
{
    // challenge tweaks
    [HarmonyPatch(typeof(ChallengeSO), "Initialize")]
    public static class ChallengeSO_Initialize
    {
        private static readonly HashSet<ChallengeSO> initialized = new HashSet<ChallengeSO>();
        public static void Prefix(ChallengeSO __instance)
        {
            if (initialized.Contains(__instance))
            {
                return;
            }
            initialized.Add(__instance);
            if (__instance.name == "WeakenedTimeRunes")
            {
                return;
            }
            __instance.maxLevel = -1;
        }
    }
}