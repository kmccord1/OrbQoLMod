using System.Collections.Generic;
using HarmonyLib;

namespace OrbQoLMod.Patches
{
    [HarmonyPatch(typeof(OrderedMultiplierRecord), "CollectOrderedMultipliers")]
    internal static class OrderedMultiplierRecord_CollectOrderedMultipliers
    {
        [HarmonyPrefix]
        private static bool Prefix(OrderedMultiplierRecord __instance)
        {
            List<ValueModifier> ordered = __instance.orderedMultipliers;
            if (ordered == null)
            {
                ordered = new List<ValueModifier>();
            }
            __instance.orderedMultipliers = ValueModifier_Helpers.CollectOrderedMultipliers(
                __instance, __instance.orderGuid, __instance.reference, ordered);
            return false;
        }
    }
}
