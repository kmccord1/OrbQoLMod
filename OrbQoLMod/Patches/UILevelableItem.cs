using HarmonyLib;
using OrbQoLMod.Helpers;

namespace OrbQoLMod.Patches
{
    using BigDouble = BreakEternity.BigDouble;

    [HarmonyPatch(typeof(UILevelableItem), nameof(UILevelableItem.RenderContent))]
    internal static class UILevelableItem_RenderContent
    {
        [HarmonyPostfix]
        private static void Postfix(UILevelableItem __instance)
        {
            if (__instance == null || __instance.item == null)
            {
                return;
            }

            if (__instance.levelElement != null)
            {
                __instance.levelElement.text = GetLevelText(__instance);
            }

            if (__instance.costButton != null)
            {
                bool shouldSetCost = false;
                ResourceCostList displayCost = UILevelableItem_PurchaseLevel.CanBulk(__instance.item)
                    ? LevelableBulk_Helpers.GetDisplayCost(
                        __instance.item, LevelableBulk_Helpers.UsesBulk, out shouldSetCost)
                    : null;
                if (shouldSetCost && displayCost != null)
                {
                    __instance.costButton.SetCost(displayCost);
                }
                string name = __instance.item.GetLevelTooltip()?.GetName() ?? "";
                BigDouble count = LevelableBulk_Helpers.UsesBulk
                    ? LevelableBulk_Helpers.Resolve(LevelableBulk_Helpers.GetPaidMaxCached(__instance.item))
                    : BigDouble.One;
                __instance.costButton.SetName(LevelableBulk_Helpers.WithCount(name, count));
            }
        }

        private static string GetLevelText(UILevelableItem instance)
        {
            switch (instance.item)
            {
                case GlyphSO glyph:
                    return FormatLevels(
                        GlyphSO_LevelHelpers.GetPurchasedLevel(glyph),
                        GlyphSO_LevelHelpers.GetFreeLevels(glyph),
                        instance.showFreeLevels);
                case EquipmentTypeSO equipmentType:
                    return FormatLevels(
                        EquipmentTypeSO_LevelHelpers.GetPurchasedLevel(equipmentType),
                        EquipmentTypeSO_LevelHelpers.GetFreeLevels(equipmentType),
                        instance.showFreeLevels);
                case ResourceTypeSO resourceType:
                    return FormatLevels(
                        ResourceTypeSO_LevelHelpers.GetPurchasedLevel(resourceType),
                        ResourceTypeSO_LevelHelpers.GetFreeLevels(resourceType),
                        instance.showFreeLevels);
                case TimeRuneSO timeRune:
                    return LevelableBulk_Helpers.FormatLevel(
                        TimeRuneSO_LevelHelpers.GetRuneLevel(timeRune));
                case SpellTypeSO spellType:
                    return LevelableBulk_Helpers.FormatLevel(
                        SpellTypeSO_LevelHelpers.GetTypeLevel(spellType));
                default:
                    return Utils.BeautifyNumber(instance.item.GetLevel());
            }
        }

        private static string FormatLevels(
            BigDouble purchased, BigDouble free, bool showFreeLevels)
        {
            if (free <= 0)
            {
                return LevelableBulk_Helpers.FormatLevel(purchased);
            }
            if (!showFreeLevels)
            {
                return Utils.Colorize(
                    LevelableBulk_Helpers.FormatLevel(purchased + free),
                    GlobalVariables.GetPositiveColor());
            }
            return LevelableBulk_Helpers.FormatLevel(purchased)
                + Utils.Colorize(
                    "+" + LevelableBulk_Helpers.FormatLevel(free),
                    GlobalVariables.GetPositiveColor());
        }
    }

    [HarmonyPatch(typeof(UILevelableItem), "RenderFreeLevelButton")]
    internal static class UILevelableItem_RenderFreeLevelButton
    {
        [HarmonyPostfix]
        private static void Postfix(UILevelableItem __instance)
        {
            if (__instance?.freeLevelButtonText == null
                || !(__instance.item is ILevelableHasFree)
                || !LevelableBulk_Helpers.UsesBulk)
            {
                return;
            }

            BigDouble count = LevelableBulk_Helpers.UsesBulk
                ? LevelableBulk_Helpers.Resolve(LevelableBulk_Helpers.GetFreeMaxCached(__instance.item))
                : BigDouble.One;
            __instance.freeLevelButtonText.text = LevelableBulk_Helpers.WithCount(
                __instance.freeLevelButtonText.text, count);
        }
    }

    [HarmonyPatch(typeof(UILevelableItem), "PurchaseLevel")]
    internal static class UILevelableItem_PurchaseLevel
    {
        [HarmonyPrefix]
        private static bool Prefix(UILevelableItem __instance)
        {
            if (!CanBulk(__instance.item))
            {
                return true;
            }

            BigDouble max = LevelableBulk_Helpers.GetPaidMax(__instance.item);
            BigDouble count = MultiBuy_Helpers.Resolve(max);
            if (count < 1)
            {
                return false;
            }
            LevelableBulk_Helpers.PurchasePaid(__instance.item, count);
            return false;
        }

        internal static bool CanBulk(ILevelable item)
        {
            return item is GlyphSO
                || item is EquipmentTypeSO
                || item is ResourceTypeSO
                || item is TimeRuneSO;
        }
    }

    [HarmonyPatch(typeof(UILevelableItem), "PurchaseFreeLevel")]
    internal static class UILevelableItem_PurchaseFreeLevel
    {
        [HarmonyPrefix]
        private static bool Prefix(UILevelableItem __instance)
        {
            if (!UILevelableItem_PurchaseLevel.CanBulk(__instance.item)
                || !(__instance.item is ILevelableHasFree))
            {
                return true;
            }

            BigDouble max = LevelableBulk_Helpers.GetFreeMax(__instance.item);
            BigDouble count = MultiBuy_Helpers.Resolve(max);
            if (count < 1)
            {
                return false;
            }
            LevelableBulk_Helpers.PurchaseFree(__instance.item, count);
            return false;
        }
    }
}







