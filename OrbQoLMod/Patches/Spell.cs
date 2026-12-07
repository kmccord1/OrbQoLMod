using System;
using System.Collections.Generic;
using HarmonyLib;

namespace OrbQoLMod.Patches
{
    using BigDouble = BreakEternity.BigDouble;

    internal static class Spell_Helpers
    {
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
}
