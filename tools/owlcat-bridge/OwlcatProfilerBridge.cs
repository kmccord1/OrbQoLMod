using System;
using System.Runtime.InteropServices;
using BepInEx;
using BepInEx.Logging;
using UnityEngine;

namespace OrbQoLMod.DevTools
{
    // Local-only bridge: loads Owlcat's non-instrumented profiler runtime from a normal
    // BepInEx launch, so Doorstop/Harmony/mod initialization stays intact. It is dormant
    // unless the game receives -owlcat-memory. Never ship this DLL to mod users.
    [BepInPlugin("local.orbqolmod.owlcatbridge", "Owlcat Profiler Bridge (local dev)", "1.0.0")]
    public sealed class OwlcatProfilerBridge : BaseUnityPlugin
    {
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void ProfilerCall();

        [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr LoadLibrary(string path);

        [DllImport("kernel32", CharSet = CharSet.Ansi, SetLastError = true)]
        private static extern IntPtr GetProcAddress(IntPtr module, string name);

        [DllImport("kernel32", SetLastError = true)]
        private static extern bool FreeLibrary(IntPtr module);

        private IntPtr _runtime;
        private ProfilerCall _endFrame;
        private ProfilerCall _stop;
        private bool _active;

        private void Awake()
        {
            string[] args = Environment.GetCommandLineArgs();
            if (Array.IndexOf(args, "-owlcat-memory") < 0)
                return;

            try
            {
                string runtime = GetArgumentValue(args, "-owlcat-runtime");
                if (string.IsNullOrEmpty(runtime))
                    runtime = Environment.GetEnvironmentVariable("OWLCAT_PROFILER_RUNTIME");
                if (string.IsNullOrEmpty(runtime))
                {
                    Logger.LogError("[OwlcatBridge] -owlcat-memory requires -owlcat-runtime <mono_profiler_mono.dll> or OWLCAT_PROFILER_RUNTIME.");
                    return;
                }

                _runtime = LoadLibrary(runtime);
                if (_runtime == IntPtr.Zero)
                {
                    Logger.LogError("[OwlcatBridge] LoadLibrary failed for " + runtime + " (win32=" + Marshal.GetLastWin32Error() + ")");
                    return;
                }

                var start = GetExport("StartProfiling");
                _endFrame = GetExport("EndProfilingFrame");
                _stop = GetExport("StopProfiling");
                if (start == null || _endFrame == null || _stop == null)
                {
                    Logger.LogError("[OwlcatBridge] Profiler runtime is missing StartProfiling/EndProfilingFrame/StopProfiling exports.");
                    bool ignored = FreeLibrary(_runtime);
                    _runtime = IntPtr.Zero;
                    return;
                }

                Logger.LogInfo("[OwlcatBridge] Loaded " + runtime + "; waiting for owl_capture --attach...");
                start(); // Blocks until owl_capture --attach connects and configures this session.
                _active = true;
                Logger.LogInfo("[OwlcatBridge] Attached and recording on the main thread.");
            }
            catch (Exception ex)
            {
                Logger.LogError("[OwlcatBridge] Initialization failed: " + ex);
            }
        }

        // EndProfilingFrame stamps the time-series markers. Do not call it from a
        // WaitForEndOfFrame coroutine: some Unity boot paths starve those coroutines.
        // LateUpdate runs during normal player ticks and closes the profiler frame.
        private void LateUpdate()
        {
            if (_active)
                _endFrame();
        }

        private void OnApplicationQuit()
        {
            if (!_active)
                return;
            _active = false;
            try
            {
                _stop();
            }
            catch (Exception ex)
            {
                Logger.LogWarning("[OwlcatBridge] StopProfiling failed during quit: " + ex.Message);
            }
        }

        private ProfilerCall GetExport(string name)
        {
            IntPtr address = GetProcAddress(_runtime, name);
            return address == IntPtr.Zero ? null : (ProfilerCall)Marshal.GetDelegateForFunctionPointer(address, typeof(ProfilerCall));
        }

        private static string GetArgumentValue(string[] args, string flag)
        {
            int index = Array.IndexOf(args, flag);
            return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
        }
    }
}
