using HarmonyLib;

namespace OrbQoLMod.Patches
{
    [HarmonyPatch(typeof(UIExperienceBar), "Render")]
    public static class UIExperienceBar_Render
    {
        [HarmonyPostfix]
        public static void Postfix(UIExperienceBar __instance)
        {
            if (__instance.experienceEl is ExperienceContainer container)
            {
                __instance.masteryLevelElement.text =
                    Utils.BeautifyNumber(ExperienceContainer_Helpers.Get(container));
            }
        }
    }
}
