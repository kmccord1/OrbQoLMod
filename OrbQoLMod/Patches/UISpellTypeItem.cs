using HarmonyLib;

namespace OrbQoLMod.Patches
{
    using BigDouble = BreakEternity.BigDouble;

    [HarmonyPatch(typeof(UILevelableItem), nameof(UILevelableItem.RenderContent))]
    public static class UILevelableItem_RenderContent_SpellType
    {
        [HarmonyPostfix]
        public static void Postfix(UILevelableItem __instance)
        {
            if (__instance?.levelElement == null || !(__instance.item is SpellTypeSO spellType))
            {
                return;
            }

            string text = Utils.BeautifyNumber(SpellTypeSO_LevelHelpers.GetTypeLevel(spellType));
            __instance.levelElement.text = __instance.useLevelText ? "Lv " + text : text;
        }
    }

    [HarmonyPatch(typeof(UISpellTypeItem), nameof(UISpellTypeItem.RenderContent))]
    public static class UISpellTypeItem_RenderContent
    {
        [HarmonyPostfix]
        public static void Postfix(UISpellTypeItem __instance)
        {
            if (__instance?.levelElement == null || __instance.item == null)
            {
                return;
            }

            BigDouble level = SpellTypeSO_LevelHelpers.GetTypeLevel(__instance.item);
            __instance.levelElement.text = "Lv " + (__instance.item.hasNoLevels
                ? "--"
                : Utils.BeautifyNumber(level));
        }
    }
}
