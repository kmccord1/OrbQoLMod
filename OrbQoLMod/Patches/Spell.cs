using System;
using System.Collections.Generic;
using HarmonyLib;
using OrbQoLMod.Helpers;
using Stacked;

namespace OrbQoLMod.Patches
{
    using BigDouble = BreakEternity.BigDouble;

    internal static class Spell_Helpers
    {
        public static BigDouble GetOutputLevelBig()
        {
            return IntVariable_Helpers.GetValue(Player.GetSpellOutputLevel());
        }

        public static BigDouble GetLevelBig(Spell spell)
        {
            if (spell == null)
            {
                return BigDouble.One;
            }

            return BigDouble.Max(
                GetOutputLevelBig() - spell.GetBaseEffectLevel(), BigDouble.One);
        }

        public static string FormatTime(global::BigDouble secondsOld)
        {
            BigDouble seconds = BigDoubleBridge.ToNew(secondsOld);
            if (seconds > 0 && seconds < 0.01)
            {
                return Utils.BeautifyNumber(
                    BigDoubleBridge.ToOld(BigDouble.One / seconds)) + "/s";
            }
            return Utils.BeautifyTimeAccurate(secondsOld);
        }

        public static void ReplaceTime(
            List<TooltipNode> nodes, string label, global::BigDouble seconds)
        {
            string text = label + FormatTime(seconds);
            foreach (TooltipNode node in nodes)
            {
                if (node?.text == null)
                {
                    continue;
                }
                int index = node.text.IndexOf(label, StringComparison.Ordinal);
                if (index >= 0)
                {
                    node.text = node.text.Substring(0, index) + text;
                }
            }
        }
    }

    [HarmonyPatch(typeof(Spell), nameof(Spell.GetLevelString))]
    internal static class Spell_GetLevelString
    {
        [HarmonyPostfix]
        private static void Postfix(ref string __result)
        {
            BigDouble level = Spell_Helpers.GetOutputLevelBig();
            if (level > int.MaxValue)
            {
                __result = Utils.BeautifyNumber(BigDoubleBridge.ToOld(level));
            }
        }
    }

    [HarmonyPatch(typeof(Spell), nameof(Spell.GetScalingInfo))]
    internal static class Spell_GetScalingInfo
    {
        [HarmonyPostfix]
        private static void Postfix(Spell __instance, ScalingInfo __result)
        {
            BigDouble level = Spell_Helpers.GetLevelBig(__instance);
            __result.Level = BigDoubleBridge.ToOld(level);
            __result.TotalEffectLevel = BigDoubleBridge.ToOld(
                level + __instance.GetBaseEffectLevel());
        }
    }

    [HarmonyPatch(typeof(Spell), nameof(Spell.GetExtraNodes))]
    internal static class Spell_GetExtraNodes
    {
        [HarmonyPostfix]
        private static void Postfix(Spell __instance, List<TooltipNode> __result)
        {
            Spell_Helpers.ReplaceTime(
                __result, "Cooldown Time: ", __instance.GetCooldownTime());
        }
    }

    [HarmonyPatch(typeof(Spell), nameof(Spell.GetBriefExtraNodes))]
    internal static class Spell_GetBriefExtraNodes
    {
        [HarmonyPostfix]
        private static void Postfix(Spell __instance, List<TooltipNode> __result)
        {
            Spell_Helpers.ReplaceTime(
                __result, "Casting Time: ", __instance.GetCastingTime());
            Spell_Helpers.ReplaceTime(
                __result, "Cooldown Time: ", __instance.GetCooldownTime());
        }
    }

    [HarmonyPatch(typeof(Spell), nameof(Spell.SetAugmentGlyphs))]
    internal static class Spell_SetAugmentGlyphs
    {
        [HarmonyPrefix]
        private static bool Prefix(Spell __instance, StackedIdRecord<GlyphSO> glyphs)
        {
            __instance.augmentGlyphRefs = new StackedIdRecord<GlyphSO>(glyphs);
            GlyphStack_Helpers.CopyQuantities(glyphs, __instance.augmentGlyphRefs);
            __instance.augmentGlyphs = __instance.augmentGlyphRefs.GetItemList();
            __instance.EmptyRecords();
            __instance.reference.LoadGlyphs(__instance, __instance.augmentGlyphRefs);
            __instance.ComputeCost();
            return false;
        }
    }

    [HarmonyPatch(typeof(Spell), nameof(Spell.ExecuteGlyphOnCastEffects))]
    internal static class Spell_ExecuteGlyphOnCastEffects
    {
        [HarmonyPrefix]
        private static bool Prefix(Spell __instance)
        {
            foreach (GlyphSO glyph in __instance.augmentGlyphs)
            {
                BigDouble quantity = StackSidecar_Helpers.GetItemQuantity(
                    __instance.augmentGlyphRefs, glyph);
                GlyphSO_QuantityHelpers
                    .TriggerOnCastEffect(glyph, quantity);
            }
            return false;
        }
    }

    [HarmonyPatch(typeof(Spell), nameof(Spell.ExecuteGlyphDuringCastEffects))]
    internal static class Spell_ExecuteGlyphDuringCastEffects
    {
        [HarmonyPrefix]
        private static bool Prefix(Spell __instance)
        {
            foreach (GlyphSO glyph in __instance.augmentGlyphs)
            {
                if (!glyph.HasOnToggleEffects())
                {
                    continue;
                }
                BigDouble quantity = StackSidecar_Helpers.GetItemQuantity(
                    __instance.augmentGlyphRefs, glyph);
                StatusEffect effect = GlyphSO_QuantityHelpers
                    .ApplyDuringCastEffect(glyph, quantity, __instance.IsChanneled())
                    .PersistingFor(__instance.stateTime, __instance.maxStateTime)
                    .ApplyToPlayer();
                __instance.currentPersistedEffects.Add(effect);
            }
            return false;
        }
    }

    [HarmonyPatch(typeof(Spell), nameof(Spell.GetAugmentResPowerPercent))]
    internal static class Spell_GetAugmentResPowerPercent
    {
        [HarmonyPrefix]
        private static bool Prefix(Spell __instance, ref global::BigDouble __result)
        {
            BigDouble total = StackSidecar_Helpers.GetTotal(
                __instance.augmentGlyphRefs);
            __result = Utils.DissectMultiplier(
                BigDoubleBridge.ToOld(total),
                __instance.GetSpellTypeAugmentResonancePercent(),
                0.04f);
            return false;
        }
    }
}
