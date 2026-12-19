using System.Collections.Generic;
using HarmonyLib;

namespace OrbQoLMod.Patches
{
    [HarmonyPatch(typeof(DiscoveryTreeSO), "DetectRequiredDiscovers")]
    internal static class DiscoveryTreeSO_DetectRequiredDiscovers
    {
        [HarmonyPrefix]
        private static bool Prefix(DiscoveryTreeSO __instance)
        {
            List<IDiscoverable> items = __instance.remRequiredItems;
            if (__instance.hasRequiredDiscovery && items.Count > 0)
            {
                return false;
            }
            bool found = false;
            IDiscoverable next = null;
            for (int i = 0; i < items.Count; i++)
            {
                IDiscoverable candidate = items[i];
                if (candidate.IsDiscoverVisible())
                {
                    found = true;
                    next = candidate;
                    break;
                }
            }
            __instance.hasRequiredDiscovery = found;
            if (found)
            {
                __instance.requiredObservable.UpdateObservable();
                __instance.nextRequiredDiscover = next;
            }
            return false;
        }
    }
}
