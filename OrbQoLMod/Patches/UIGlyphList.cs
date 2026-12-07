using System;
using System.Diagnostics;
using HarmonyLib;
using Stacked;

using OrbQoLMod.Helpers;

namespace OrbQoLMod.Patches
{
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
                    int maxAffordable = __instance.stackEntryMode == StackEntryMode.Add
                        ? glyph.GetMaxUsages() - __instance.selectedGlyphs.GetStacks(glyph)
                        : __instance.selectedGlyphs.GetStacks(glyph);
                    count = MultiBuy_Helpers.Resolve(Math.Max(0, maxAffordable));
                    if (count > 0)
                    {
                        __instance.selectedGlyphs.ModeStack(__instance.stackEntryMode, glyph, count);
                    }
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
}
