using System;
using UnityEngine;

namespace OrbQoLMod.Helpers
{
    internal static class ModLogger
    {
        private const string ModStr = "[OrbQoLMod]";

        public static void Debug(object message)
        {
            UnityEngine.Debug.Log(Format("Debug", message));
        }

        public static void Info(object message)
        {
            UnityEngine.Debug.Log(Format("Info", message));
        }

        public static void Warn(object message)
        {
            UnityEngine.Debug.LogWarning(Format("Warn", message));
        }

        public static void Error(object message)
        {
            UnityEngine.Debug.LogError(Format("Error", message));
        }

        private static string Format(string state, object message)
        {
            return $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] [{state}] {ModStr} {message}";
        }
    }
}
