using System.Collections.Generic;
using HarmonyLib;

namespace OrbQoLMod.Patches
{
    [HarmonyPatch(
        typeof(EventLogManager),
        nameof(EventLogManager.CreateLogPopup),
        new[] { typeof(List<TooltipNode>) })]
    internal static class EventLogManager_CreateLogPopup
    {
        [HarmonyPrefix]
        private static bool Prefix(
            List<TooltipNode> tooltipNodes,
            ref UIPopupText __result)
        {
            if (tooltipNodes == null || tooltipNodes.Count == 0)
            {
                __result = null;
                return false;
            }
            return true;
        }
    }
}
