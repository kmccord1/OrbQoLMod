using HarmonyLib;

namespace OrbQoLMod.Patches
{
    [HarmonyPatch(typeof(AdvancementSO), nameof(AdvancementSO.Initialize))]
    public static class AdvancementSO_Initialize
    {
        [HarmonyPostfix]
        public static void Postfix(AdvancementSO __instance)
        {
            if (__instance.xpContainer != null)
            {
                ExperienceContainer_Helpers.SetLevel(__instance.xpContainer, __instance.levels, true);
            }
        }
    }

    [HarmonyPatch(typeof(AdvancementSO), nameof(AdvancementSO.GainLevels))]
    public static class AdvancementSO_GainLevels
    {
        [HarmonyPostfix]
        public static void Postfix(AdvancementSO __instance)
        {
            if (__instance.xpContainer != null)
            {
                ExperienceContainer_Helpers.SetLevel(__instance.xpContainer, __instance.levels, true);
            }
        }
    }
}
