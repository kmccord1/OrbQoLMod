using HarmonyLib;

namespace OrbQoLMod.Patches
{
    [HarmonyPatch(typeof(UITimeRuneItem), nameof(UITimeRuneItem.RenderContent))]
    internal static class UITimeRuneItem_RenderContent
    {
        [HarmonyPostfix]
        private static void Postfix(UITimeRuneItem __instance)
        {
            if (__instance.levelText != null)
            {
                __instance.levelText.text = Utils.BeautifyNumber(
                    ExperienceContainer_Helpers.GetDisplayLevel(__instance.item.GetExperienceElement()));
            }
        }
    }
}
