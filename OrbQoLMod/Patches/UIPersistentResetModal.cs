using HarmonyLib;

namespace OrbQoLMod.Patches
{
    [HarmonyPatch(typeof(UIPersistentResetModal), nameof(UIPersistentResetModal.OnOpenModal))]
    internal static class UIPersistentResetModal_OnOpenModal
    {
        [HarmonyPrefix]
        private static bool Prefix(UIPersistentResetModal __instance)
        {
            __instance.resetWorldInfoText.text = Utils.ParseDescription(
                LocalizationManager.GetString(
                    "PersistentReset",
                    "Modal",
                    TimeAdvancement_Helpers.Format(__instance.persistentValue),
                    TimeAdvancement_Helpers.Format(__instance.persistentValueNew)));
            __instance.resetWorldButtonText.text = __instance.resetWorldAttr.GetName();
            __instance.RenderNewChallengeButton();
            PersistentResetManager.instance.FetchNewChallenges();
            return false;
        }
    }
}
