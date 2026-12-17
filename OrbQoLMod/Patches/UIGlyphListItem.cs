using HarmonyLib;
using Stacked;

namespace OrbQoLMod.Patches
{
    using BigDouble = BreakEternity.BigDouble;

    internal static class UIGlyphListItem_Helpers
    {
        public static string FormatQuantity(int quantity, int max)
        {
            return Utils.FractionStr(
                Utils.BeautifyNumber(quantity), Utils.BeautifyNumber(max));
        }

        public static BigDouble GetActiveQuantity(UIGlyphListItem item)
        {
            if (item?.item == null)
            {
                return BigDouble.One;
            }

            return BigDouble.Max(
                GlyphStack_Helpers.GetStacks(item.selectionCompare, item.item),
                BigDouble.One);
        }
    }

    [HarmonyPatch(typeof(UIGlyphListItem), "GetRenderQuantityStr")]
    internal static class UIGlyphListItem_GetRenderQuantityStr
    {
        [HarmonyPrefix]
        private static bool Prefix(
            UIGlyphListItem __instance, int quantity, ref string __result)
        {
            if (__instance.item == null)
            {
                return true;
            }

            BigDouble max = GlyphSO_LevelHelpers.GetMaxUsages(__instance.item);
            BigDouble stacks = GlyphStack_Helpers.GetStacks(
                __instance.selectionCompare, __instance.item);
            if (__instance.stackEntryMode == StackEntryMode.Remove)
            {
                __result = Utils.BeautifyNumber(BigDoubleBridge.ToOld(stacks));
                return false;
            }

            BigDouble remaining = BigDouble.Max(max - stacks, BigDouble.Zero);
            __result = Utils.FractionStr(
                Utils.BeautifyNumber(BigDoubleBridge.ToOld(remaining)),
                Utils.BeautifyNumber(BigDoubleBridge.ToOld(max)));
            return false;
        }
    }

    [HarmonyPatch(typeof(UIGlyphListItem), "GetInteractableMaxLoadout")]
    internal static class UIGlyphListItem_GetInteractableMaxLoadout
    {
        [HarmonyPrefix]
        private static bool Prefix(UIGlyphListItem __instance, ref bool __result)
        {
            if (__instance.item == null
                || __instance.selectionCompare == null
                || !__instance.IsStackable())
            {
                return true;
            }

            BigDouble remaining = GlyphSO_LevelHelpers.GetMaxUsages(__instance.item)
                - SpellListVariable_Helpers.GetGlyphCountBig(
                    __instance.equippedLoadout, __instance.item);
            if (__instance.stackEntryMode == StackEntryMode.Remove)
            {
                __result = remaining > 0;
                return false;
            }

            __result = remaining > 0
                && (__instance.selectionCompare.Contains(__instance.item)
                    || __instance.selectionCompare.HasEmptySpot());
            return false;
        }
    }

    [HarmonyPatch(typeof(UIGlyphListItem), "GetTooltipActiveQuantity")]
    internal static class UIGlyphListItem_GetTooltipActiveQuantity
    {
        [HarmonyPrefix]
        private static bool Prefix(UIGlyphListItem __instance, ref int __result)
        {
            if (__instance.item == null || __instance.selectionCompare == null)
            {
                return true;
            }

            BigDouble quantity = UIGlyphListItem_Helpers.GetActiveQuantity(__instance);
            GlyphSO_QuantityHelpers.SetTooltipQuantity(__instance.item, quantity);
            __result = quantity.ToInt();
            return false;
        }
    }

    [HarmonyPatch(typeof(UIGlyphListItem), "GetTotalModifierTooltip")]
    internal static class UIGlyphListItem_GetTotalModifierTooltip
    {
        [HarmonyPrefix]
        private static bool Prefix(
            UIGlyphListItem __instance, ref OverwriteTooltip __result)
        {
            if (__instance.item == null || __instance.selectionCompare == null)
            {
                return true;
            }

            GlyphSO glyph = __instance.item;
            BigDouble quantity = UIGlyphListItem_Helpers.GetActiveQuantity(__instance);
            GlyphSO_QuantityHelpers.SetTooltipQuantity(glyph, quantity);

            __result = new OverwriteTooltip(glyph)
                .SetUpdateTooltipObservable(
                    new ObservingProperty<int>(() => __instance.GetTooltipActiveQuantity()))
                .SetUsageCost(() => glyph.GetUsageCost().Multiply(
                    BigDoubleBridge.ToOld(
                        UIGlyphListItem_Helpers.GetActiveQuantity(__instance))))
                .SetDisplayType(__instance.GetCustomDisplayType)
                .SetTooltipNodes(() => glyph.GetQuantityTooltipNodes(
                    __instance.GetTooltipActiveQuantity()));
            return false;
        }
    }

    [HarmonyPatch(typeof(UIGlyphListItem), "GetRenderQuantity")]
    internal static class UIGlyphListItem_GetRenderQuantity
    {
        [HarmonyPrefix]
        private static bool Prefix(UIGlyphListItem __instance, ref int __result)
        {
            if (__instance.item == null
                || __instance.selectionCompare == null
                || !__instance.IsStackable())
            {
                return true;
            }

            BigDouble stacks = GlyphStack_Helpers.GetStacks(
                __instance.selectionCompare, __instance.item);
            BigDouble value = __instance.stackEntryMode == StackEntryMode.Remove
                ? stacks
                : BigDouble.Max(
                    GlyphSO_LevelHelpers.GetMaxUsages(__instance.item) - stacks,
                    BigDouble.Zero);

            __result = value.ToInt();
            return false;
        }
    }

    [HarmonyPatch(typeof(UIGlyphListItem), "GetInteractable")]
    internal static class UIGlyphListItem_GetInteractable
    {
        [HarmonyPrefix]
        private static bool Prefix(UIGlyphListItem __instance, ref bool __result)
        {
            if (__instance.item == null
                || __instance.selectionCompare == null
                || !__instance.IsStackable())
            {
                return true;
            }

            BigDouble stacks = GlyphStack_Helpers.GetStacks(
                __instance.selectionCompare, __instance.item);
            if (__instance.stackEntryMode == StackEntryMode.Remove)
            {
                __result = stacks > 0;
                return false;
            }

            __result = stacks < GlyphSO_LevelHelpers.GetMaxUsages(__instance.item)
                && (__instance.selectionCompare.Contains(__instance.item)
                    || __instance.selectionCompare.HasEmptySpot());
            return false;
        }
    }
}
