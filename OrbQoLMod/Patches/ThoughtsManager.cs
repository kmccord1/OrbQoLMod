using System.Collections.Generic;
using HarmonyLib;

namespace OrbQoLMod.Patches
{
    [HarmonyPatch(typeof(ThoughtsManager), "DetectRasteringThought")]
    internal static class ThoughtsManager_DetectRasteringThought
    {
        [HarmonyPrefix]
        private static bool Prefix(ThoughtsManager __instance)
        {
            List<ThoughtStreamSO> streams = __instance.allThoughtStreams.ToList();
            for (int i = 0; i < streams.Count; i++)
            {
                ThoughtStreamSO stream = streams[i];
                if (stream.IsFirstReadyFrame())
                {
                    __instance.OpenThoughtStream(stream);
                    break;
                }
            }
            return false;
        }
    }
}
