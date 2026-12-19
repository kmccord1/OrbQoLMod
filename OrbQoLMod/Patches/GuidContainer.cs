using System;
using HarmonyLib;

namespace OrbQoLMod.Patches
{
    [HarmonyPatch(typeof(GuidContainer), MethodType.Constructor, new[] { typeof(Guid) })]
    internal static class GuidContainer_GuidConstructor
    {
        [HarmonyPrefix]
        private static bool Prefix(GuidContainer __instance, Guid guid)
        {
            __instance._guid = guid;
            __instance.sg = null;
            return false;
        }
    }

    [HarmonyPatch(typeof(GuidContainer), nameof(GuidContainer.ToString))]
    internal static class GuidContainer_ToString
    {
        [HarmonyPrefix]
        private static bool Prefix(GuidContainer __instance, ref string __result)
        {
            string text = __instance.sg;
            if (text == null)
            {
                text = __instance._guid.ToString();
                __instance.sg = text;
            }
            __result = text;
            return false;
        }
    }
}
