using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace OrbQoLMod.Patches
{
    /// <summary>
    /// Headless real-save testing support.
    ///
    /// Launching with -testsave:
    ///  - boots directly into the Main scene (no menu interaction),
    ///  - forces the save slot to 1 (or -testsave-slot &lt;n&gt;),
    ///  - copies the slot's save + backup into a temp folder and redirects all
    ///    SaveStateManager file paths there,
    ///  - allows saving, but only inside the temp folder.
    ///
    /// The real save files are never written. The external test script verifies
    /// their SHA-256 before/after the run.
    /// </summary>
    internal static class TestSaveMode
    {
        public const string Flag = "-testsave";
        public const string SlotFlag = "-testsave-slot";
        private const string TempFolderName = "orbqolmod-testsave";

        private static ManualLogSource logger;

        public static bool Enabled { get; private set; }

        public static int Slot { get; private set; } = 1;

        public static string SaveDirectory { get; private set; }

        public static string TempDirectory { get; private set; }

        public static string SaveRequestPath =>
            string.IsNullOrEmpty(TempDirectory) ? null : Path.Combine(TempDirectory, "save-request");

        public static void Configure(ManualLogSource log)
        {
            logger = log;

            string[] args = Environment.GetCommandLineArgs();
            Enabled = args.Any(arg => string.Equals(arg, Flag, StringComparison.OrdinalIgnoreCase));
            if (!Enabled)
            {
                return;
            }

            AudioListener.volume = 0f;
            AudioListener.pause = true;

            Slot = ParseSlot(args);
            if (Slot < 1 || Slot > 8)
            {
                LogError($"invalid slot {Slot}; using slot 1");
                Slot = 1;
            }

            SaveDirectory = Application.persistentDataPath;
            if (string.IsNullOrEmpty(SaveDirectory))
            {
                LogError("Application.persistentDataPath is empty; cannot set up test saves");
                Enabled = false;
                return;
            }

            TempDirectory = Path.Combine(SaveDirectory, TempFolderName);
            try
            {
                Directory.CreateDirectory(TempDirectory);
                if (File.Exists(SaveRequestPath))
                {
                    File.Delete(SaveRequestPath);
                }
            }
            catch (Exception ex)
            {
                LogError($"could not create {TempDirectory}: {ex}");
                Enabled = false;
                return;
            }

            string sourceMain = Path.Combine(SaveDirectory, $"ooc_save_{Slot}.sav");
            string sourceBackup = Path.Combine(SaveDirectory, $"ooc_save_{Slot}.bak.sav");
            string sourceHash = "missing";

            try
            {
                if (File.Exists(sourceMain))
                {
                    File.Copy(sourceMain, GetSavePath(Slot), true);
                    sourceHash = HashFile(sourceMain);
                }
                else
                {
                    LogError($"save slot {Slot} not found at {sourceMain}");
                }

                if (File.Exists(sourceBackup))
                {
                    File.Copy(sourceBackup, GetBackupSavePath(Slot), true);
                }
            }
            catch (Exception ex)
            {
                LogError($"could not copy save slot {Slot}: {ex}");
            }

            Log($"enabled slot={Slot} writable=true source={sourceMain} temp={TempDirectory} sha256={sourceHash}");
        }

        public static void LogSceneLoaded(string sceneName)
        {
            if (Enabled)
            {
                Log($"scene-loaded={sceneName}");
            }
        }

        public static void LogForcedSlot(SaveStateManager manager)
        {
            if (!Enabled)
            {
                return;
            }

            if (manager != null)
            {
                if (manager.saveSlotVariable != null)
                {
                    manager.saveSlotVariable.SetValue(Slot);
                }
                if (manager.savingEnabledVariable != null)
                {
                    manager.savingEnabledVariable.SetValue(true);
                }
            }

            Log($"forcing slot={Slot} saving=true");
        }

        public static void LogSaveLoaded(SaveStateManager manager)
        {
            if (!Enabled)
            {
                return;
            }

            bool found = manager != null && manager.IsSaveFound();
            int slot = manager != null ? manager.GetSaveSlot() : -1;
            Log($"save-loaded={found} slot={slot}");
            if (!found)
            {
                LogError("no valid save was loaded; the test is not using a real save");
            }
        }

        public static void LogReady(SaveStateManager manager)
        {
            if (!Enabled)
            {
                return;
            }

            bool found = manager != null && manager.IsSaveFound();
            Log($"READY saveFound={found} slot={Slot}");
        }

        public static bool TryConsumeSaveRequest()
        {
            if (!Enabled || string.IsNullOrEmpty(SaveRequestPath) || !File.Exists(SaveRequestPath))
            {
                return false;
            }

            try
            {
                File.Delete(SaveRequestPath);
            }
            catch (Exception ex)
            {
                LogError($"could not remove save request: {ex}");
            }

            return true;
        }

        public static void SaveNow()
        {
            if (!Enabled)
            {
                return;
            }

            GameManager manager = GameManager._instance;
            if (manager == null || manager.saveStateManager == null)
            {
                LogError("save request ignored: no SaveStateManager");
                return;
            }

            manager.saveStateManager.SaveToFile(Slot);
            Log($"save-requested slot={Slot} path={GetSavePath(Slot)}");
        }

        public static string GetSavePath(int saveFileId)
        {
            return Path.Combine(TempDirectory, $"ooc_save_{saveFileId}.sav");
        }

        public static string GetBackupSavePath(int saveFileId)
        {
            return Path.Combine(TempDirectory, $"ooc_save_{saveFileId}.bak.sav");
        }

        public static string GetCustomSavePath(int saveFileId, string custom)
        {
            return Path.Combine(TempDirectory, $"ooc_save_{saveFileId} - {custom}.sav");
        }

        public static string HashFile(string path)
        {
            try
            {
                using SHA256 sha = SHA256.Create();
                using FileStream stream = File.OpenRead(path);
                return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
            }
            catch (Exception ex)
            {
                return "unavailable(" + ex.GetType().Name + ")";
            }
        }

        public static void Log(string message)
        {
            logger?.LogInfo("[TestSave] " + message);
        }

        public static void LogError(string message)
        {
            logger?.LogError("[TestSave] " + message);
        }

        private static int ParseSlot(string[] args)
        {
            for (int i = 0; i < args.Length; i++)
            {
                if (string.Equals(args[i], SlotFlag, StringComparison.OrdinalIgnoreCase))
                {
                    if (i + 1 < args.Length && int.TryParse(args[i + 1], out int parsed))
                    {
                        return parsed;
                    }
                }
                else if (args[i].StartsWith(SlotFlag + "=", StringComparison.OrdinalIgnoreCase))
                {
                    if (int.TryParse(args[i].Substring(SlotFlag.Length + 1), out int parsed))
                    {
                        return parsed;
                    }
                }
            }

            return 1;
        }
    }

    // Redirect reads/writes to the temp copy so the real save cannot be touched.
    [HarmonyPatch(typeof(SaveStateManager), "GetSaveFilePath")]
    internal static class SaveStateManager_GetSaveFilePath_TestSave
    {
        [HarmonyPrefix]
        private static bool Prefix(int saveFileId, ref string __result)
        {
            if (!TestSaveMode.Enabled)
            {
                return true;
            }

            __result = TestSaveMode.GetSavePath(saveFileId);
            return false;
        }
    }

    [HarmonyPatch(typeof(SaveStateManager), "GetBackupSaveFilePath")]
    internal static class SaveStateManager_GetBackupSaveFilePath_TestSave
    {
        [HarmonyPrefix]
        private static bool Prefix(int saveFileId, ref string __result)
        {
            if (!TestSaveMode.Enabled)
            {
                return true;
            }

            __result = TestSaveMode.GetBackupSavePath(saveFileId);
            return false;
        }
    }

    [HarmonyPatch(typeof(SaveStateManager), "GetCustomSaveFilePath")]
    internal static class SaveStateManager_GetCustomSaveFilePath_TestSave
    {
        [HarmonyPrefix]
        private static bool Prefix(int saveFileId, string custom, ref string __result)
        {
            if (!TestSaveMode.Enabled)
            {
                return true;
            }

            __result = TestSaveMode.GetCustomSavePath(saveFileId, custom);
            return false;
        }
    }

    [HarmonyPatch(typeof(SaveStateManager), nameof(SaveStateManager.SavePlayerPrefs), new[] { typeof(string) })]
    internal static class SaveStateManager_SavePlayerPrefs_TestSave
    {
        [HarmonyPrefix]
        private static bool Prefix()
        {
            return !TestSaveMode.Enabled;
        }
    }

    [HarmonyPatch(typeof(SaveStateManager), nameof(SaveStateManager.DeleteFile))]
    internal static class SaveStateManager_DeleteFile_TestSave
    {
        [HarmonyPrefix]
        private static bool Prefix()
        {
            return !TestSaveMode.Enabled;
        }
    }

    [HarmonyPatch(typeof(SaveStateManager), nameof(SaveStateManager.DeletePlayerPrefsData))]
    internal static class SaveStateManager_DeletePlayerPrefsData_TestSave
    {
        [HarmonyPrefix]
        private static bool Prefix()
        {
            return !TestSaveMode.Enabled;
        }
    }

    [HarmonyPatch(typeof(SaveStateManager), nameof(SaveStateManager.InitStart))]
    internal static class SaveStateManager_InitStart_TestSave
    {
        [HarmonyPrefix]
        private static void Prefix(SaveStateManager __instance)
        {
            TestSaveMode.LogForcedSlot(__instance);
        }

        [HarmonyPostfix]
        private static void Postfix(SaveStateManager __instance)
        {
            TestSaveMode.LogSaveLoaded(__instance);
        }
    }

    [HarmonyPatch(typeof(GameManager), nameof(GameManager.InitializeGame))]
    internal static class GameManager_InitializeGame_TestSave
    {
        [HarmonyPostfix]
        private static void Postfix(GameManager __instance)
        {
            TestSaveMode.LogReady(__instance != null ? __instance.saveStateManager : null);
        }
    }
}
