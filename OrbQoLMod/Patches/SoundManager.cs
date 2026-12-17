using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;
using OrbQoLMod.Tests;

using OrbQoLMod.Helpers;

namespace OrbQoLMod.Patches
{
    // this impl isnt perfect and causes alot of cutting out, but it 100% fixes sound erorrs when alot play over time and makes it mostly async too
    internal static class SoundSystem
    {
        internal const int PoolSize = 128;
        internal const int PerFramePerSoundCap = 1;
        private const int PumpBatch = 8;
        internal const int MaxActiveVoices = 128;
        private const int MaxPlayingVoices = 64;
        private static readonly bool DebugLog = Array.Exists(Environment.GetCommandLineArgs(), arg => string.Equals(arg, "-sounddebug", StringComparison.OrdinalIgnoreCase));
        private static int droppedFrame;
        private static int droppedActive;
        private static int droppedPool;
        private static int releasedPlaying;
        private static float nextLog;

        private sealed class FrameCounter
        {
            public int Frame;
            public int Count;
        }

        private sealed class State
        {
            public AudioClip Clip;
            public bool Looping;
            public bool Started;
            public float StartedAt;
            public float ReleaseAt;
            public float SilentSince;
            public float DelayUntil;
            public bool StopRequested;
        }

        private static readonly ConditionalWeakTable<AudioElement, State> States = new();
        private static readonly ConcurrentQueue<AudioElement> Free = new();
        private static readonly ConcurrentQueue<AudioElement> Pending = new();
        private static readonly List<AudioElement> Active = new();
        private static readonly List<AudioElement> Delayed = new();
        private static readonly Dictionary<AudioClip, int> Counts = new();
        private static readonly Dictionary<AudioClip, FrameCounter> FrameCounts = new();

        public static void Initialize(List<AudioElement> pool)
        {
            Free.Clear();
            Pending.Clear();
            Active.Clear();
            Delayed.Clear();
            Counts.Clear();
            FrameCounts.Clear();

            if (pool == null)
            {
                return;
            }

            foreach (AudioElement element in pool)
            {
                if (element != null)
                {
                    Free.Enqueue(element);
                }
            }
        }

        public static bool EnsurePool(SoundManager manager)
        {
            if (manager == null)
            {
                return false;
            }

            manager.audioMaximum = PoolSize;
            if (manager.audioElements != null && manager.audioElements.Count > 0)
            {
                return false;
            }

            manager.PrepareAudioElements();
            Initialize(manager.audioElements);
            return true;
        }
        public static AudioElement Play(AudioClip clip, float volume, bool looping)
        {
            if (clip == null || SoundManager.instance == null)
            {
                return TestSaveAudio.Dummy;
            }

            EnsurePool(SoundManager.instance);
            if (SoundManager.instance.audioElements == null)
            {
                return TestSaveAudio.Dummy;
            }

            int frame = Time.frameCount;
            if (!FrameCounts.TryGetValue(clip, out FrameCounter frameCounter) || frameCounter.Frame != frame)
            {
                frameCounter = new FrameCounter { Frame = frame };
                FrameCounts[clip] = frameCounter;
            }
            if (frameCounter.Count >= PerFramePerSoundCap)
            {
                droppedFrame++;
                return TestSaveAudio.Dummy;
            }
            frameCounter.Count++;

            if (Active.Count >= MaxActiveVoices)
            {
                droppedActive++;
                return TestSaveAudio.Dummy;
            }

            while (Free.TryDequeue(out AudioElement element))
            {
                if (element == null)
                {
                    continue;
                }

                State state = States.GetValue(element, static _ => new State());
                state.Clip = clip;
                state.Looping = looping;
                state.Started = false;
                state.StartedAt = 0f;
                state.ReleaseAt = 0f;
                state.SilentSince = 0f;
                state.DelayUntil = 0f;
                state.StopRequested = false;

                Counts.TryGetValue(clip, out int active);
                Counts[clip] = active + 1;
                Active.Add(element);

                try
                {
                    element.Initialize()
                        .SetClip(clip)
                        .SetVolume(volume)
                        .SetLooping(looping)
                        .VariatePitch();
                }
                catch
                {
                    Release(element);
                    return TestSaveAudio.Dummy;
                }

                Pending.Enqueue(element);
                return element;
            }

            droppedPool++;
            return TestSaveAudio.Dummy;
        }

        public static bool SetDelay(AudioElement element, float delay)
        {
            if (element == null || !States.TryGetValue(element, out State state))
            {
                return false;
            }
            if (delay <= 0f)
            {
                return true;
            }

            state.DelayUntil = Time.realtimeSinceStartup + delay;
            if (state.Started)
            {
                state.Started = false;
                state.SilentSince = 0f;
                try
                {
                    element.audioSource.Stop();
                }
                catch
                {
                }
                if (!Delayed.Contains(element))
                {
                    Delayed.Add(element);
                }
            }
            return true;
        }

        public static void Pump()
        {
            if (DebugLog && Time.realtimeSinceStartup >= nextLog)
            {
                nextLog = Time.realtimeSinceStartup + 1f;
                int playing = 0;
                foreach (AudioElement active in Active)
                {
                    try
                    {
                        if (active != null && active.IsPlaying())
                        {
                            playing++;
                        }
                    }
                    catch
                    {
                    }
                }
                ModLogger.Info($"[Sound] active={Active.Count} pending={Pending.Count} free={Free.Count} playing={playing} droppedFrame={droppedFrame} droppedActive={droppedActive} droppedPool={droppedPool} releasedPlaying={releasedPlaying}");
            }

            float now = Time.realtimeSinceStartup;
            int playingCount = 0;
            foreach (AudioElement active in Active)
            {
                try
                {
                    if (active != null && active.IsPlaying())
                    {
                        playingCount++;
                    }
                }
                catch
                {
                }
            }

            int processed = 0;
            while (playingCount < MaxPlayingVoices && processed < PumpBatch && Pending.TryDequeue(out AudioElement element))
            {
                processed++;
                if (element == null)
                {
                    continue;
                }

                State state = States.GetValue(element, static _ => new State());
                if (state.StopRequested)
                {
                    Release(element);
                    continue;
                }
                if (state.DelayUntil > now)
                {
                    Delayed.Add(element);
                    continue;
                }

                StartElement(element, state, ref playingCount);
            }

            for (int i = Delayed.Count - 1; i >= 0; i--)
            {
                AudioElement element = Delayed[i];
                if (element == null)
                {
                    Delayed.RemoveAt(i);
                    continue;
                }

                State state = States.GetValue(element, static _ => new State());
                if (state.StopRequested)
                {
                    Delayed.RemoveAt(i);
                    Release(element);
                    continue;
                }
                if (state.DelayUntil > now)
                {
                    continue;
                }
                if (playingCount >= MaxPlayingVoices)
                {
                    continue;
                }

                Delayed.RemoveAt(i);
                StartElement(element, state, ref playingCount);
            }

            for (int i = Active.Count - 1; i >= 0; i--)
            {
                AudioElement element = Active[i];
                if (element == null)
                {
                    Active.RemoveAt(i);
                    continue;
                }

                State state = States.GetValue(element, static _ => new State());
                if (!state.Started)
                {
                    continue;
                }

                try
                {
                    if (element.IsPlaying())
                    {
                        state.SilentSince = 0f;
                    }
                    else
                    {
                        if (state.SilentSince <= 0f)
                        {
                            state.SilentSince = now;
                        }

                        if (now - state.SilentSince >= 0.25f)
                        {
                            Release(element);
                        }
                    }
                }
                catch
                {
                    Release(element);
                }
            }
        }

        private static void StartElement(AudioElement element, State state, ref int playingCount)
        {
            state.Started = true;
            state.StartedAt = Time.realtimeSinceStartup;
            state.ReleaseAt = state.Looping
                ? float.MaxValue
                : Time.realtimeSinceStartup + Mathf.Max(0.1f, state.Clip != null ? state.Clip.length + 0.1f : 0.1f);
            state.SilentSince = 0f;
            try
            {
                element.Play();
                playingCount++;
            }
            catch
            {
                Release(element);
            }
        }
        public static void MarkStopped(AudioElement element)
        {
            if (element == null || !States.TryGetValue(element, out State state))
            {
                return;
            }

            if (state.Started)
            {
                Release(element);
            }
            else
            {
                state.StopRequested = true;
            }
        }

        public static void SetLooping(AudioElement element, bool looping)
        {
            if (element == null || !States.TryGetValue(element, out State state))
            {
                return;
            }

            state.Looping = looping;
            if (state.Started)
            {
                state.ReleaseAt = looping
                    ? float.MaxValue
                    : Time.realtimeSinceStartup + Mathf.Max(0.1f, state.Clip != null ? state.Clip.length + 0.1f : 0.1f);
            }
        }
        public static int CountFor(AudioClip clip)
        {
            return clip != null && Counts.TryGetValue(clip, out int count) ? count : 0;
        }

        private static void Release(AudioElement element)
        {
            if (element == null || !States.TryGetValue(element, out State state))
            {
                return;
            }

            try
            {
                if (state.Started && element.IsPlaying())
                {
                    releasedPlaying++;
                }
            }
            catch
            {
            }

            Active.Remove(element);
            if (state.Clip != null && Counts.TryGetValue(state.Clip, out int count))
            {
                if (count <= 1)
                {
                    Counts.Remove(state.Clip);
                }
                else
                {
                    Counts[state.Clip] = count - 1;
                }
            }

            Delayed.Remove(element);
            state.Clip = null;
            state.Started = false;
            state.DelayUntil = 0f;
            state.StopRequested = false;
            Free.Enqueue(element);
        }
    }

    [HarmonyPatch(typeof(SoundManager), nameof(SoundManager.Awake))]
    internal static class SoundManager_Awake
    {
        [HarmonyPostfix]
        private static void Postfix(SoundManager __instance)
        {
            SoundSystem.EnsurePool(__instance);
        }
    }

    [HarmonyPatch(typeof(SoundManager), nameof(SoundManager.Start))]
    internal static class SoundManager_Start
    {
        [HarmonyPrefix]
        private static bool Prefix(SoundManager __instance)
        {
            SoundSystem.EnsurePool(__instance);
            return false;
        }
    }
    [HarmonyPatch(typeof(SoundManager), nameof(SoundManager.PrepareAudioElements))]
    internal static class SoundManager_PrepareAudioElements
    {
        [HarmonyPrefix]
        private static void Prefix(SoundManager __instance)
        {
            __instance.audioMaximum = SoundSystem.PoolSize;
        }

        [HarmonyPostfix]
        private static void Postfix(SoundManager __instance)
        {
            SoundSystem.Initialize(__instance.audioElements);
        }
    }

    [HarmonyPatch(typeof(SoundManager), nameof(SoundManager.Play), new[] { typeof(AudioClip), typeof(float) })]
    internal static class SoundManager_Play
    {
        [HarmonyPrefix]
        private static bool Prefix(AudioClip audioClip, float volume, ref AudioElement __result)
        {
            __result = SoundSystem.Play(audioClip, volume, looping: false);
            return false;
        }
    }

    [HarmonyPatch(typeof(SoundManager), nameof(SoundManager.PlayLoop), new[] { typeof(AudioClip), typeof(float) })]
    internal static class SoundManager_PlayLoop
    {
        [HarmonyPrefix]
        private static bool Prefix(AudioClip audioClip, float volume, ref AudioElement __result)
        {
            __result = SoundSystem.Play(audioClip, volume, looping: true);
            return false;
        }
    }

    [HarmonyPatch(typeof(SoundManager), "Update")]
    internal static class SoundManager_Update
    {
        [HarmonyPostfix]
        private static void Postfix()
        {
            SoundSystem.Pump();
        }
    }

    [HarmonyPatch(typeof(AudioElement), nameof(AudioElement.SetDelay))]
    internal static class AudioElement_SetDelay
    {
        [HarmonyPrefix]
        private static bool Prefix(AudioElement __instance, float delay)
        {
            return !SoundSystem.SetDelay(__instance, delay);
        }
    }
    [HarmonyPatch(typeof(AudioElement), nameof(AudioElement.SetLooping))]
    internal static class AudioElement_SetLooping
    {
        [HarmonyPostfix]
        private static void Postfix(AudioElement __instance, bool looping)
        {
            SoundSystem.SetLooping(__instance, looping);
        }
    }
    [HarmonyPatch(typeof(AudioElement), nameof(AudioElement.Stop))]
    internal static class AudioElement_Stop
    {
        [HarmonyPostfix]
        private static void Postfix(AudioElement __instance)
        {
            SoundSystem.MarkStopped(__instance);
        }
    }

    [HarmonyPatch(typeof(SoundManager), nameof(SoundManager.GetAudioElement))]
    internal static class SoundManager_GetAudioElement
    {
        [HarmonyPrefix]
        private static bool Prefix(SoundManager __instance, ref AudioElement __result)
        {
            if (TestSaveMode.Enabled || __instance == null || __instance.audioElements == null || __instance.audioElements.Count == 0)
            {
                __result = TestSaveAudio.Dummy;
                return false;
            }
            return true;
        }
    }
}
