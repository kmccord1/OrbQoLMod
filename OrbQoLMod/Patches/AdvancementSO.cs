using HarmonyLib;

namespace OrbQoLMod.Patches
{
    using BigDouble = BreakEternity.BigDouble;

    [HarmonyPatch(
        typeof(AdvancementSO.AdvancementSaveData),
        nameof(AdvancementSO.AdvancementSaveData.ApplyTo))]
    internal static class AdvancementSO_AdvancementSaveData_ApplyTo
    {
        [HarmonyPostfix]
        private static void Postfix(AdvancementSO.AdvancementSaveData __instance, AdvancementSO advancement)
        {
            ExperienceContainer_Helpers.SetLevel(
                advancement.xpContainer, BigDoubleBridge.ToNew(advancement.levels), true);
        }
    }

    [HarmonyPatch(typeof(AdvancementSO), nameof(AdvancementSO.Initialize))]
    internal static class AdvancementSO_Initialize
    {
        [HarmonyPostfix]
        private static void Postfix(AdvancementSO __instance)
        {
            ExperienceContainer_Helpers.SetLevel(
                __instance.xpContainer, BigDoubleBridge.ToNew(__instance.levels), true);
        }
    }

    [HarmonyPatch(typeof(AdvancementSO), nameof(AdvancementSO.GainLevels))]
    internal static class AdvancementSO_GainLevels
    {
        [HarmonyPrefix]
        private static bool Prefix(AdvancementSO __instance, BigDouble levelsN)
        {
            if (levelsN <= 0)
            {
                return false;
            }

            BigDouble before = BigDoubleBridge.ToNew(__instance.levels);
            __instance.levels = BigDoubleBridge.ToOld(before + levelsN);
            ExperienceContainer_Helpers.SetLevel(__instance.xpContainer, __instance.levels, true);
            __instance.ApplyEffects();

            EventLog eventLog = EventLogManager.CreateLog("Leveled up", __instance);
            eventLog.SetExtra("Level " + Utils.BeautifyNumber(BigDoubleBridge.ToOld(before))
                + " -> " + Utils.BeautifyNumber(BigDoubleBridge.ToOld(
                    BigDoubleBridge.ToNew(__instance.levels))));
            EventLogManager.CreateLogPopup(TooltipNode.ListNode(
                __instance.CreateTooltipNode(),
                $"leveled up! ({Utils.BeautifyNumber(BigDoubleBridge.ToOld(before))} -> "
                + $"{Utils.BeautifyNumber(BigDoubleBridge.ToOld(BigDoubleBridge.ToNew(__instance.levels)))})"));
            GlobalVariables.GetAdvancementLevelSfx().Play();
            return false;
        }
    }

    [HarmonyPatch(typeof(AdvancementSO), nameof(AdvancementSO.GainXp))]
    internal static class AdvancementSO_GainXp
    {
        [HarmonyPrefix]
        private static bool Prefix(AdvancementSO __instance, BigDouble xpN)
        {
            if (xpN <= 0)
            {
                return false;
            }

            __instance.xpContainer.GainExperience(xpN);
            BigDouble gained = ExperienceContainer_Helpers.GainBigLevels(
                __instance.xpContainer);
            if (gained > 0)
            {
                __instance.GainLevels(gained);
            }
            __instance.xp = BigDoubleBridge.ToOld(__instance.xpContainer.GetExperience());
            return false;
        }
    }
}
