using HarmonyLib;

namespace OrbQoLMod.Patches
{
    [HarmonyPatch(typeof(UITooltip), "RenderXpBar")]
    public static class UITooltip_RenderXpBar
    {
        [HarmonyPostfix]
        public static void Postfix(UITooltip __instance)
        {
            if (__instance.item is IHasExperienceElement hasExperienceElement
                && hasExperienceElement.GetExperienceElement() != null)
            {
                __instance.masteryLevelElement.text =
                    $"{GlobalVariables.GetMasteryLevelAttr().GetName()} {Utils.BeautifyNumber(ExperienceContainer_Helpers.GetDisplayLevel(hasExperienceElement.GetExperienceElement()))}";
            }
        }
    }
}
