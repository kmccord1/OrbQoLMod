using HarmonyLib;

namespace OrbQoLMod.Patches
{
    using BigDouble = BreakEternity.BigDouble;

    internal static class PlotNodeActionSO_Helpers
    {
        public static BigDouble SanitizeFactor(BigDouble value)
        {
            if (BigDouble.IsNaN(value) || value <= 0)
            {
                return BigDouble.One;
            }

            return value;
        }
    }

    [HarmonyPatch(typeof(PlotNodeActionSO), nameof(PlotNodeActionSO.ParentSizeQuality))]
    internal static class PlotNodeActionSO_ParentSizeQuality
    {
        [HarmonyPrefix]
        private static bool Prefix(
            PlotNodeActionSO __instance, PlotNodeSO parent, ref global::BigDouble __result)
        {
            BigDouble size = __instance.useParentSize && parent != null
                ? PlotNodeActionSO_Helpers.SanitizeFactor(
                    BigDoubleBridge.ToNew(parent.GetTotalNextSizePercent()))
                : BigDouble.One;
            BigDouble quality = __instance.useParentQuality && parent != null
                ? PlotNodeActionSO_Helpers.SanitizeFactor(
                    BigDoubleBridge.ToNew(parent.qualityMod.AsPercent()))
                : BigDouble.One;

            __result = BigDoubleBridge.ToOld(
                PlotNodeActionSO_Helpers.SanitizeFactor(size * quality));
            return false;
        }
    }

    [HarmonyPatch(typeof(PlotNodeActionSO), nameof(PlotNodeActionSO.GetQuickModPercent))]
    internal static class PlotNodeActionSO_GetQuickModPercent
    {
        [HarmonyPrefix]
        private static bool Prefix(
            PlotNodeActionSO __instance, PlotNodeSO parent, ref global::BigDouble __result)
        {
            BigDouble total = BigDouble.One;
            if (__instance.sizeModNodes != null)
            {
                foreach (PlotNodeSO node in __instance.sizeModNodes)
                {
                    if (node == null)
                    {
                        continue;
                    }

                    total *= PlotNodeActionSO_Helpers.SanitizeFactor(
                        BigDoubleBridge.ToNew(node.GetTotalNextSizePercent()));
                }
            }

            if (__instance.qualityModNodes != null)
            {
                foreach (PlotNodeSO node in __instance.qualityModNodes)
                {
                    if (node == null)
                    {
                        continue;
                    }

                    total *= PlotNodeActionSO_Helpers.SanitizeFactor(
                        BigDoubleBridge.ToNew(node.qualityMod.AsPercent()));
                }
            }

            total *= PlotNodeActionSO_Helpers.SanitizeFactor(
                BigDoubleBridge.ToNew(__instance.ParentSizeQuality(parent)));
            __result = BigDoubleBridge.ToOld(
                PlotNodeActionSO_Helpers.SanitizeFactor(total));
            return false;
        }
    }
}
