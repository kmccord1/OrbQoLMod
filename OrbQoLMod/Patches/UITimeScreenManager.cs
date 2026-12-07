using HarmonyLib;

namespace OrbQoLMod.Patches
{
    [HarmonyPatch(typeof(UITimeScreenManager), "RenderText")]
    internal static class UITimeScreenManager_RenderText
    {
        [HarmonyPrefix]
        private static bool Prefix(UITimeScreenManager __instance)
        {
            PersistentResetManager.instance.UpdateValues();
            __instance.resetWorldInfoText.text = Utils.ParseDescription(
                LocalizationManager.GetString(
                    "PersistentReset",
                    "Modal",
                    TimeAdvancement_Helpers.Format(__instance.persistentValue),
                    TimeAdvancement_Helpers.Format(__instance.persistentValueNew)));
            __instance.resetWorldButtonText.text = __instance.resetWorldAttr.GetName();
            return false;
        }
    }
}
