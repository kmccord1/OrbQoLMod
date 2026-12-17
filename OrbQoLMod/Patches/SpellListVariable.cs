using System.Collections.Generic;
using HarmonyLib;
using OrbQoLMod.Helpers;

namespace OrbQoLMod.Patches
{
    using BigDouble = BreakEternity.BigDouble;

    internal static class SpellListVariable_Helpers
    {
        public static BigDouble GetGlyphCountBig(
            SpellListVariable loadout, GlyphSO glyph)
        {
            if (loadout == null || glyph == null)
            {
                return BigDouble.Zero;
            }

            BigDouble total = BigDouble.Zero;
            foreach (Spell spell in loadout)
            {
                if (spell?.augmentGlyphRefs == null)
                {
                    continue;
                }
                total += StackSidecar_Helpers.GetItemQuantity(
                    spell.augmentGlyphRefs, glyph);
            }
            return total;
        }
    }

    [HarmonyPatch(typeof(SpellListVariable), nameof(SpellListVariable.GetGlyphCount))]
    internal static class SpellListVariable_GetGlyphCount
    {
        [HarmonyPrefix]
        private static bool Prefix(
            SpellListVariable __instance, GlyphSO glyph, ref int __result)
        {
            __result = SpellListVariable_Helpers.GetGlyphCountBig(
                __instance, glyph).ToInt();
            return false;
        }
    }
}
