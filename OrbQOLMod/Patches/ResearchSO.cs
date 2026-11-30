using HarmonyLib;

namespace OrbQoLMod.Patches
{
    // make research queue complete all at once
    [HarmonyPatch(typeof(ResearchSO), "SetLevel", [typeof(int)])]
    public static class ResearchSO_SetLevel
    {
        [HarmonyPrefix]
        public static bool Prefix(ResearchSO __instance, ref int levelN)
        {
            // yep... it really is this simple! :)
            levelN = __instance.level + __instance.queuedLevels + 1;
            __instance.queuedLevels = 0;
            return true;
        }
    }
}