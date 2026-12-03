using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace OrbQoLMod.Patches
{
    internal static class TestSaveAudio
    {
        private static AudioElement dummy;

        public static AudioElement Dummy
        {
            get
            {
                if (dummy == null)
                {
                    GameObject gameObject = new GameObject("OrbQoLModTestAudio");
                    Object.DontDestroyOnLoad(gameObject);
                    dummy = gameObject.AddComponent<AudioElement>();
                }
                return dummy;
            }
        }

        public static bool IsDummy(AudioElement element)
        {
            return dummy != null && ReferenceEquals(dummy, element);
        }
    }

    [HarmonyPatch]
    internal static class TestSaveAudio_Chain
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            foreach (string name in new[]
            {
                nameof(AudioElement.Initialize),
                nameof(AudioElement.SetClip),
                nameof(AudioElement.SetVolume),
                nameof(AudioElement.SetTime),
                nameof(AudioElement.RandomizeTime),
                nameof(AudioElement.SetVolumeVariable),
                nameof(AudioElement.VariatePitch),
                nameof(AudioElement.SetPitch),
                nameof(AudioElement.NormalizePitch),
                nameof(AudioElement.SetLooping),
                nameof(AudioElement.SetDelay),
                nameof(AudioElement.Play),
                nameof(AudioElement.FadeIn),
                nameof(AudioElement.FadeOut),
                nameof(AudioElement.FadeOutDestroy),
                nameof(AudioElement.OnFadeEnd),
                nameof(AudioElement.CancelFade)
            })
            {
                yield return AccessTools.Method(typeof(AudioElement), name);
            }
        }

        [HarmonyPrefix]
        private static bool Prefix(AudioElement __instance, ref AudioElement __result)
        {
            if (!TestSaveMode.Enabled && !TestSaveAudio.IsDummy(__instance))
            {
                return true;
            }
            __result = __instance;
            return false;
        }
    }

    [HarmonyPatch]
    internal static class TestSaveAudio_Void
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            foreach (string name in new[]
            {
                nameof(AudioElement.Stop),
                nameof(AudioElement.StartPlayingAfter),
                nameof(AudioElement.StopPlayingAfter),
                nameof(AudioElement.ExecuteFadeEnd),
                nameof(AudioElement.DestroyAudio)
            })
            {
                yield return AccessTools.Method(typeof(AudioElement), name);
            }
        }

        [HarmonyPrefix]
        private static bool Prefix(AudioElement __instance)
        {
            return !TestSaveMode.Enabled && !TestSaveAudio.IsDummy(__instance);
        }
    }

    [HarmonyPatch(typeof(AudioElement), "Update")]
    internal static class TestSaveAudio_Update
    {
        [HarmonyPrefix]
        private static bool Prefix(AudioElement __instance)
        {
            return !TestSaveMode.Enabled && !TestSaveAudio.IsDummy(__instance);
        }
    }
}
