using HarmonyLib;
using OrbQoLMod.Helpers;

namespace OrbQoLMod.Patches
{
    using BigDouble = BreakEternity.BigDouble;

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
            if (__instance?.quantityText == null)
            {
                return;
            }

            if (__instance.currentList?.itemStack != null && __instance.item != null)
            {
                __instance.quantityText.text = Utils.BeautifyNumber(BigDoubleBridge.ToOld(
                    HarvestElementListVariable_Helpers.GetStacks(
                        __instance.currentList, __instance.item)));
                return;
            }

            __instance.quantityText.text = Utils.BeautifyNumber(
                __instance.GetQuantity());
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

    [HarmonyPatch(typeof(UIEquipmentItem), "CanEquip")]
    internal static class UIEquipmentItem_CanEquip
    {
        [HarmonyPrefix]
        private static bool Prefix(UIEquipmentItem __instance, ref bool __result)
        {
            if (__instance.item == null || __instance.selectedEquipment == null)
            {
                return true;
            }

            if (!__instance.selectedEquipment.Contains(__instance.item)
                && !__instance.HasTypeRoom())
            {
                __result = false;
                return false;
            }

            if (!__instance.item.usageCost.HasEnough())
            {
                __result = false;
                return false;
            }

            Stacked.AbstractStackedEntry<EquipmentSO> entry =
                __instance.selectedEquipment.itemStack.GetEntry(__instance.item);
            BigDouble equipped = entry != null
                ? StackSidecar_Helpers.GetEntryQuantity(entry)
                : EquipmentSO_Helpers.GetEquippedLevel(__instance.item);
            __result = EquipmentSO_Helpers.GetMaxLevelBig(__instance.item) - equipped > 0;
            return false;
        }
    }

    [HarmonyPatch(typeof(UIEquipmentItem), "GetQuantityString", new[] { typeof(int) })]
    internal static class UIEquipmentItem_GetQuantityString
    {
        [HarmonyPrefix]
        private static bool Prefix(UIEquipmentItem __instance, int quantity, ref string __result)
        {
            if (__instance.item == null || __instance.selectedEquipment == null)
            {
                return true;
            }

            Stacked.AbstractStackedEntry<EquipmentSO> entry =
                __instance.selectedEquipment.itemStack.GetEntry(__instance.item);
            BigDouble equipped = entry != null
                ? StackSidecar_Helpers.GetEntryQuantity(entry)
                : EquipmentSO_Helpers.GetEquippedLevel(__instance.item);

            if (!__instance.isForEquipping)
            {
                __result = "Lv " + Utils.BeautifyNumber(BigDoubleBridge.ToOld(equipped));
                return false;
            }

            BigDouble remaining = BigDouble.Max(
                EquipmentSO_Helpers.GetMaxLevelBig(__instance.item) - equipped,
                BigDouble.Zero);
            __result = Utils.BeautifyNumber(BigDoubleBridge.ToOld(remaining));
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
                BigDouble quantity = BigDouble.Max(
                    GlyphStack_Helpers.GetStacks(
                        __instance.selectionCompare, __instance.item),
                    BigDouble.One);
                __result = Utils.BeautifyNumber(BigDoubleBridge.ToOld(quantity))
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

