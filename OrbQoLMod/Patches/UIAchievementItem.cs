using HarmonyLib;

namespace OrbQoLMod.Patches
{
    using BigDouble = BreakEternity.BigDouble;

    [HarmonyPatch(typeof(UIAchievementItem), nameof(UIAchievementItem.RenderContent))]
    internal static class UIAchievementItem_RenderContent
    {
        [HarmonyPostfix]
        private static void Postfix(UIAchievementItem __instance)
        {
            if (__instance.item == null || __instance.tierText == null)
            {
                return;
            }
            BigDouble level = AchievementSO_LevelHelpers.GetLevel(__instance.item);
            if (level > int.MaxValue)
            {
                __instance.tierText.text = Utils.BeautifyNumber(
                    BigDoubleBridge.ToOld(level));
                if (__instance.tierContainer != null)
                {
                    __instance.tierContainer.gameObject.SetActive(true);
                }
            }
        }
    }
}
