using HarmonyLib;

namespace OrbQoLMod.Patches
{
    [HarmonyPatch(typeof(UIExperienceBar), "Render")]
    public static class UIExperienceBar_Render
    {
        [HarmonyPostfix]
        public static void Postfix(UIExperienceBar __instance)
        {
            if (__instance.experienceEl != null)
            {
                __instance.masteryLevelElement.text =
                    Utils.BeautifyNumber(ExperienceContainer_Helpers.GetDisplayLevel(__instance.experienceEl));
            }
        }
    }
}
