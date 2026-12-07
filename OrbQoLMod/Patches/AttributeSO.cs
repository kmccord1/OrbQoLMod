using HarmonyLib;

namespace OrbQoLMod.Patches
{
    [HarmonyPatch(typeof(AttributeSO), nameof(AttributeSO.CreateMultNode), new[] { typeof(int) })]
    internal static class AttributeSO_CreateMultNode
    {
        [HarmonyPrefix]
        private static bool Prefix(AttributeSO __instance, int multiplier, ref TooltipNode __result)
        {
            if (multiplier <= 1)
            {
                return true;
            }

            __result = __instance.CreateNode(
                $"x{Utils.BeautifyNumber(multiplier)} {__instance.GetName()}");
            return false;
        }
    }
}
