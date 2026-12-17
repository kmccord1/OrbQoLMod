using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using HarmonyLib;
using OrbQoLMod.Helpers;

namespace OrbQoLMod.Patches
{
    using BigDouble = BreakEternity.BigDouble;

    internal static class SpellUsageCalculator_Helpers
    {
        private static readonly ConditionalWeakTable<SpellUsageCalculator, Dictionary<Guid, BigDouble>>
            FreeLoadoutUses = new();

        public static Dictionary<Guid, BigDouble> Get(SpellUsageCalculator calculator)
        {
            return FreeLoadoutUses.GetValue(
                calculator, static _ => new Dictionary<Guid, BigDouble>());
        }

        public static ResourceCostList Calculate(
            SpellUsageCalculator calculator, Spell spell, bool mutate)
        {
            Dictionary<Guid, BigDouble> remainingByGlyph = Get(calculator);
            ResourceCostList cost = spell.GetUsageCost();
            foreach (GlyphSO glyph in spell.GetAugmentGlyphs())
            {
                BigDouble quantity = StackSidecar_Helpers.GetItemQuantity(
                    spell.augmentGlyphRefs, glyph);
                BigDouble freeUsages = GlyphSO_LevelHelpers.GetFreeUsages(glyph);
                BigDouble nonFree = BigDouble.Max(quantity - freeUsages, BigDouble.Zero);
                if (!(nonFree > 0))
                {
                    continue;
                }

                if (!remainingByGlyph.TryGetValue(glyph.GetGuid(), out BigDouble remaining))
                {
                    remaining = GlyphSO_LevelHelpers.GetFreeLoadoutUsages(glyph);
                    remainingByGlyph[glyph.GetGuid()] = remaining;
                }

                if (!(remaining > 0))
                {
                    continue;
                }

                BigDouble used = BigDouble.Min(nonFree, remaining);
                cost = cost.Subtract(glyph.GetUsageCost().Multiply(
                    BigDoubleBridge.ToOld(used)));
                if (mutate)
                {
                    remainingByGlyph[glyph.GetGuid()] = remaining - used;
                }
            }

            return cost;
        }
    }

    [HarmonyPatch(typeof(SpellUsageCalculator), "CalculateLoadoutUsageOfSpell")]
    internal static class SpellUsageCalculator_CalculateLoadoutUsageOfSpell
    {
        [HarmonyPrefix]
        private static bool Prefix(
            SpellUsageCalculator __instance,
            Spell spell,
            bool mutate,
            ref ResourceCostList __result)
        {
            __result = SpellUsageCalculator_Helpers.Calculate(__instance, spell, mutate);
            return false;
        }
    }

    [HarmonyPatch(typeof(SpellUsageCalculator), nameof(SpellUsageCalculator.Reset))]
    internal static class SpellUsageCalculator_Reset
    {
        [HarmonyPostfix]
        private static void Postfix(SpellUsageCalculator __instance)
        {
            SpellUsageCalculator_Helpers.Get(__instance).Clear();
        }
    }
}
