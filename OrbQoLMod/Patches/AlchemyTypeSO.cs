using HarmonyLib;

namespace OrbQoLMod.Patches
{
    using BigDouble = BreakEternity.BigDouble;

    internal static class AlchemyTypeSO_LevelHelpers
    {
        public static BigDouble GetLevelBig(AlchemyTypeSO type)
        {
            if (type?.level == null)
            {
                return BigDouble.Zero;
            }

            return BigDoubleBridge.ToNew(type.level.GetValue());
        }
    }

    [HarmonyPatch(typeof(AlchemyTypeSO), nameof(AlchemyTypeSO.GetScalingInfo))]
    public static class AlchemyTypeSO_GetScalingInfo
    {
        [HarmonyPrefix]
        public static bool Prefix(AlchemyTypeSO __instance, ref ScalingInfo __result)
        {
            __result = ScalingInfo.Basic(
                BigDoubleBridge.ToOld(AlchemyTypeSO_LevelHelpers.GetLevelBig(__instance)), 100);
            return false;
        }
    }

    [HarmonyPatch(typeof(UIAlchemyType), nameof(UIAlchemyType.RenderContent))]
    public static class UIAlchemyType_RenderContent
    {
        [HarmonyPostfix]
        public static void Postfix(UIAlchemyType __instance)
        {
            if (__instance?.levelElement == null || __instance.item == null)
            {
                return;
            }

            __instance.levelElement.text = Utils.BeautifyNumber(
                AlchemyTypeSO_LevelHelpers.GetLevelBig(__instance.item));
        }
    }
}
