using System;
using System.Diagnostics;
using HarmonyLib;
using Stacked;

using OrbQoLMod.Helpers;

namespace OrbQoLMod.Patches
{
    using BigDouble = BreakEternity.BigDouble;

    [HarmonyPatch(typeof(UIGlyphList), nameof(UIGlyphList.SelectGlyph))]
    internal static class UIGlyphList_SelectGlyph
    {
        [HarmonyPrefix]
        private static bool Prefix(UIGlyphList __instance, GlyphSO glyph)
        {
            long start = Stopwatch.GetTimestamp();
            int selection = MultiBuy_Helpers.Selection;
            int count = 0;
            if (glyph == null)
            {
                MultiBuy_Helpers.Record("Glyph.SelectGlyph", selection, 0, start);
                return false;
            }

            if ((bool)__instance.onGlyphClick)
            {
                __instance.onGlyphClick.Raise(glyph);
            }
            if ((bool)__instance.onGuidClick)
            {
                __instance.onGuidClick.Raise(glyph.GetGuid());
            }

            if (!__instance.onGlyphClick || !__instance.onGuidClick)
            {
                if ((bool)__instance.selectedGlyphs && __instance.selectedGlyphs.IsStackable())
                {
                    BigDouble amount;
                    if (__instance.stackEntryMode == StackEntryMode.Add)
                    {
                        BigDouble maxAffordable =
                            GlyphSO_LevelHelpers.GetMaxUsages(glyph)
                            - GlyphStack_Helpers.GetStacks(__instance.selectedGlyphs, glyph);
                        amount = MultiBuy_Helpers.Resolve(
                            BigDouble.Max(maxAffordable, BigDouble.Zero));
                        GlyphStack_Helpers.StackBig(
                            __instance.selectedGlyphs, glyph, amount);
                    }
                    else
                    {
                        BigDouble maxAffordable =
                            GlyphStack_Helpers.GetStacks(__instance.selectedGlyphs, glyph);
                        amount = MultiBuy_Helpers.Resolve(maxAffordable);
                        GlyphStack_Helpers.UnstackBig(
                            __instance.selectedGlyphs, glyph, amount);
                    }

                    count = amount.ToInt();
                }
                else if ((bool)__instance.selectedGlyphs)
                {
                    __instance.selectedGlyphs.Toggle(glyph);
                }
            }

            MultiBuy_Helpers.Record("Glyph.SelectGlyph", selection, count, start);
            return false;
        }
    }

    [HarmonyPatch(typeof(StackableListVariable<GlyphSO>), nameof(StackableListVariable<GlyphSO>.ModeStack))]
    internal static class GlyphListVariable_ModeStack
    {
        [HarmonyPrefix]
        private static bool Prefix(
            object __instance, StackEntryMode mode, object item, int quantity)
        {
            if (!(__instance is StackableListVariable<GlyphSO> list)
                || !(item is GlyphSO glyph)
                || quantity <= 0)
            {
                return true;
            }

            if (mode == StackEntryMode.Add)
            {
                GlyphStack_Helpers.StackBig(list, glyph, new BigDouble(quantity));
            }
            else
            {
                GlyphStack_Helpers.UnstackBig(list, glyph, new BigDouble(quantity));
            }
            return false;
        }
    }

    [HarmonyPatch(typeof(StackableListVariable<GlyphSO>), nameof(StackableListVariable<GlyphSO>.SetStack))]
    internal static class GlyphListVariable_SetStack
    {
        [HarmonyPostfix]
        private static void Postfix(object __instance, object __0)
        {
            if (!(__instance is StackableListVariable<GlyphSO> list)
                || !(__0 is StackedIdRecord<GlyphSO> newStack)
                || list.itemStack == null)
            {
                return;
            }

            GlyphStack_Helpers.CopyQuantities(newStack, list.itemStack);
            list.SetValue(list.itemStack.GetItems());
        }
    }

    [HarmonyPatch(typeof(StackableListVariable<GlyphSO>), nameof(StackableListVariable<GlyphSO>.Stack))]
    internal static class GlyphListVariable_Stack
    {
        [HarmonyPrefix]
        private static bool Prefix(object __instance, object __0, int __1)
        {
            if (!(__instance is StackableListVariable<GlyphSO> list)
                || !(__0 is GlyphSO glyph) || __1 <= 0)
            {
                return true;
            }

            GlyphStack_Helpers.StackBig(list, glyph, new BigDouble(__1));
            return false;
        }
    }

    [HarmonyPatch(typeof(StackableListVariable<GlyphSO>), nameof(StackableListVariable<GlyphSO>.Unstack))]
    internal static class GlyphListVariable_Unstack
    {
        [HarmonyPrefix]
        private static bool Prefix(object __instance, object __0, int __1)
        {
            if (!(__instance is StackableListVariable<GlyphSO> list)
                || !(__0 is GlyphSO glyph) || __1 <= 0)
            {
                return true;
            }

            GlyphStack_Helpers.UnstackBig(list, glyph, new BigDouble(__1));
            return false;
        }
    }
}
