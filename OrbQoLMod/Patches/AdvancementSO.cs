using System.Collections.Generic;
using HarmonyLib;

namespace OrbQoLMod.Patches
{
    [HarmonyPatch(typeof(AdvancementSO), nameof(AdvancementSO.Initialize))]
    public static class AdvancementSO_Initialize
    {
        [HarmonyPostfix]
        public static void Postfix(AdvancementSO __instance)
        {
            if (__instance.xpContainer != null)
            {
                ExperienceContainer_Helpers.SetLevel(__instance.xpContainer, __instance.levels, true);
            }
        }
    }

    [HarmonyPatch(typeof(AdvancementSO), nameof(AdvancementSO.GainLevels))]
    public static class AdvancementSO_GainLevels
    {
        [HarmonyPostfix]
        public static void Postfix(AdvancementSO __instance)
        {
            if (__instance.xpContainer != null)
            {
                ExperienceContainer_Helpers.SetLevel(__instance.xpContainer, __instance.levels, true);
            }
        }
    }

    [HarmonyPatch(typeof(AdvancementSO), nameof(AdvancementSO.GainXp))]
    public static class AdvancementSO_GainXp
    {
        [HarmonyPrefix]
        public static bool Prefix(AdvancementSO __instance, global::BigDouble xpN)
        {
            if (__instance.xpContainer == null)
            {
                return false;
            }

            __instance.xpContainer.GainExperience(xpN);
            if (__instance.xpContainer.IsReadyToLevel())
            {
                BreakEternity.BigDouble gained =
                    ExperienceContainer_Helpers.GainBigLevels(__instance.xpContainer);
                if (gained > 0)
                {
                    __instance.GainLevels(gained);
                }
            }

            __instance.xp = __instance.xpContainer.GetExperience();
            return false;
        }
    }

    [HarmonyPatch(typeof(AdvancementSO), nameof(AdvancementSO.GetTooltipNodes))]
    public static class AdvancementSO_GetTooltipNodes
    {
        [HarmonyPrefix]
        public static bool Prefix(AdvancementSO __instance, ref List<TooltipNode> __result)
        {
            List<TooltipNode> list = new List<TooltipNode>();
            string level = Utils.BeautifyNumber(BigDoubleBridge.ToOld(BigDoubleBridge.ToNew(__instance.levels)));
            list.Add(($"Lv {level} ({Utils.FractionStr(__instance.GetCurrentXp(), __instance.GetRequiredXp())} xp)", GlobalVariables.GetSubColor()));
            if (__instance.isPersistent)
            {
                list.Add(GlobalVariables.GetAttribute("Persistent").CreateNode());
            }
            else
            {
                list.Add((LocalizationManager.GetString("Permanent", 0), GlobalVariables.GetEmphasisColor()));
            }
            list.AddRange(EffectBlock.GetAllTooltipNodes(__instance.advancementEffects, __instance.CreateExecInfo(__instance.GetInstanceScalingInfo(__instance.levels))));
            __result = list;
            return false;
        }
    }
}
