using System;
using HarmonyLib;
using TMPro;

namespace OrbQoLMod.Patches
{
    [HarmonyPatch(typeof(UINumberToggleButton), "Start")]
    internal static class UINumberToggleButton_Start
    {
        [HarmonyPostfix]
        private static void Postfix(UINumberToggleButton __instance)
        {
            string label = null;
            if (Math.Abs(__instance.targetValue - 5) < 0.01)
            {
                label = "5%";
            }
            else if (Math.Abs(__instance.targetValue - 25) < 0.01)
            {
                label = "25%";
            }

            if (label == null)
            {
                return;
            }

            TextMeshProUGUI text = __instance.GetComponentInChildren<TextMeshProUGUI>(true);
            if (text != null)
            {
                text.text = label;
            }
        }
    }
}
