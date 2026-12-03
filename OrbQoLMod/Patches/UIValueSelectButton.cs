using System;
using HarmonyLib;

namespace OrbQoLMod.Patches
{
    [HarmonyPatch(typeof(UIValueSelectButton), "GetChange")]
    internal static class UIValueSelectButton_GetChange
    {
        [HarmonyPrefix]
        private static bool Prefix(UIValueSelectButton __instance, ref int __result)
        {
            if (!__instance.useMultiBuy)
            {
                __result = 1;
                return false;
            }

            int selection = MultiBuy_Helpers.Selection;
            if (selection <= 1)
            {
                __result = 1;
                return false;
            }

            if (selection >= MultiBuy_Helpers.MaxOption)
            {
                long range = (long)__instance.maxValue - __instance.minValue;
                __result = range <= 1 ? 1 : (int)Math.Min(range, int.MaxValue);
                return false;
            }

            __result = MultiBuy_Helpers.ResolveSliderStep(__instance.maxValue);
            return false;
        }
    }
}
