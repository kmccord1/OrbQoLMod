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
                && hasExperienceElement.GetExperienceElement() is ExperienceContainer container)
            {
                __instance.masteryLevelElement.text =
                    $"{GlobalVariables.GetMasteryLevelAttr().GetName()} {ExperienceContainer_Helpers.Get(container)}";
            }
        }
    }
}
