using HarmonyLib;
using OrbQoLMod.Helpers;

namespace OrbQoLMod.Patches
{
    [HarmonyPatch(typeof(UIHarvestType), nameof(UIHarvestType.RenderContent))]
    internal static class UIHarvestType_RenderContent
    {
        [HarmonyPostfix]
        private static void Postfix(UIHarvestType __instance)
        {
            if (__instance?.levelText != null && __instance.item != null)
            {
                __instance.levelText.text = LevelableBulk_Helpers.FormatLevel(
                    __instance.item.GetLevel());
            }
        }
    }

    [HarmonyPatch(typeof(UIRitual), nameof(UIRitual.RenderContent))]
    internal static class UIRitual_RenderContent
    {
        [HarmonyPostfix]
        private static void Postfix(UIRitual __instance)
        {
            if (__instance?.levelElement != null && __instance.item != null)
            {
                __instance.levelElement.text = LevelableBulk_Helpers.FormatLevel(
                    __instance.item.GetReachedLevel());
            }
        }
    }

    [HarmonyPatch(typeof(UIChallengeItem), nameof(UIChallengeItem.RenderContent))]
    internal static class UIChallengeItem_RenderContent
    {
        [HarmonyPostfix]
        private static void Postfix(UIChallengeItem __instance)
        {
            if (__instance?.lvText != null && __instance.item != null)
            {
                __instance.lvText.text = LevelableBulk_Helpers.FormatLevel(
                    __instance.item.GetDisplayLevel());
            }
        }
    }

    [HarmonyPatch(typeof(UICharacterItem), nameof(UICharacterItem.RenderContent))]
    internal static class UICharacterItem_RenderContent
    {
        [HarmonyPostfix]
        private static void Postfix(UICharacterItem __instance)
        {
            if (__instance?.characterName != null && __instance.item != null
                && !__instance.item.IsEmpty())
            {
                __instance.characterName.text = __instance.item.GetName() + " "
                    + Utils.Colorize(
                        "(" + LevelableBulk_Helpers.FormatLevel(__instance.item.GetLevel()) + ")",
                        new UnityEngine.Color(1f, 1f, 1f, 0.5f));
            }
        }
    }

    [HarmonyPatch(typeof(UIHarvestItem), nameof(UIHarvestItem.RenderContent))]
    internal static class UIHarvestItem_RenderContent
    {
        [HarmonyPostfix]
        private static void Postfix(UIHarvestItem __instance)
        {
            if (__instance?.quantityText != null)
            {
                __instance.quantityText.text = Utils.BeautifyNumber(
                    __instance.GetQuantity());
            }
        }
    }

    [HarmonyPatch(typeof(UIAlchemyRecipe), nameof(UIAlchemyRecipe.RenderContent))]
    internal static class UIAlchemyRecipe_RenderContent
    {
        [HarmonyPostfix]
        private static void Postfix(UIAlchemyRecipe __instance)
        {
            if (__instance?.recipeLevelText != null && __instance.item != null)
            {
                __instance.recipeLevelText.text = LevelableBulk_Helpers.FormatLevel(
                    __instance.item.GetMaxLevel());
            }
        }
    }

    [HarmonyPatch(typeof(UICraftingInstance), nameof(UICraftingInstance.RenderContent))]
    internal static class UICraftingInstance_RenderContent
    {
        [HarmonyPostfix]
        private static void Postfix(UICraftingInstance __instance)
        {
            if (__instance?.quantityText != null && __instance.item != null
                && __instance.item.reference != null
                && __instance.item.reference.useQuantityAsLevel)
            {
                __instance.quantityText.text = Utils.BeautifyNumber(__instance.item.quantity);
            }
        }
    }

    [HarmonyPatch(typeof(UIEquipmentItem), "GetQuantityString", new[] { typeof(int) })]
    internal static class UIEquipmentItem_GetQuantityString
    {
        [HarmonyPrefix]
        private static bool Prefix(UIEquipmentItem __instance, int quantity, ref string __result)
        {
            if (__instance.isForEquipping)
            {
                return true;
            }

            __result = Utils.BeautifyNumber(quantity);
            return false;
        }
    }

    [HarmonyPatch(typeof(UIGlyphListItem), "GetCustomDisplayType")]
    internal static class UIGlyphListItem_GetCustomDisplayType
    {
        [HarmonyPostfix]
        private static void Postfix(UIGlyphListItem __instance, ref string __result)
        {
            if (__instance != null && __instance.item != null && __instance.IsStackable())
            {
                __result = Utils.BeautifyNumber(__instance.GetTooltipActiveQuantity())
                    + " " + __instance.item.GetDisplayType();
                return;
            }
            if (!string.IsNullOrEmpty(__result))
            {
                __result = __result.Replace("Lv ", "");
            }
        }
    }

    [HarmonyPatch(typeof(UICraftingRecipe), "GetNameText")]
    internal static class UICraftingRecipe_GetNameText
    {
        [HarmonyPostfix]
        private static void Postfix(ref string __result)
        {
            if (!string.IsNullOrEmpty(__result))
            {
                __result = __result.Replace("Lv ", "");
            }
        }
    }}

