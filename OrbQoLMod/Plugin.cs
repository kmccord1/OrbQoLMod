using System.Collections;
using System.Diagnostics;
using System.IO;
using BepInEx;
using HarmonyLib;
using OrbQoLMod.Helpers;
using OrbQoLMod.Patches;
using UnityEngine;
using UnityEngine.SceneManagement;

using OrbQoLMod.Tests;

namespace OrbQoLMod;

[BepInPlugin(MyPluginInfo.PLUGIN_GUID, MyPluginInfo.PLUGIN_NAME, MyPluginInfo.PLUGIN_VERSION)]
public class Plugin : BaseUnityPlugin
{
    private static readonly Harmony HarmonyInstance = new("OrbQoLMod");

    private bool testSaveBootStarted;
    private bool saveWatchStarted;

    private void Awake()
    {
        long initTime = Stopwatch.GetTimestamp();
        ModLogger.Info("Start init...");

        StackedEntryJson.Install();
        TestSaveMode.Configure();

        HarmonyInstance.PatchAll();
        BigDoublePatch.InitializeStaticValues();
        SceneManager.sceneLoaded += OnSceneLoaded;

        if (TestSaveMode.Enabled)
        {
            testSaveBootStarted = true;
            StartCoroutine(BootTestSaveScene());
        }

        double initTime2 = (Stopwatch.GetTimestamp() - initTime) * 1000.0 / Stopwatch.Frequency;
        ModLogger.Info($"Init done: {initTime2:F2} ms");
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (TestSaveMode.Enabled)
        {
            TestSaveMode.LogSceneLoaded(scene.name);
            if (scene.name != "Main" && !testSaveBootStarted)
            {
                testSaveBootStarted = true;
                StartCoroutine(BootTestSaveScene());
            }
            else if (scene.name == "Main" && !saveWatchStarted)
            {
                saveWatchStarted = true;
                StartCoroutine(WatchForSaveRequest());
            }
            return;
        }

        if (scene.name == "Start") // Main Menu
        {
            var go = GameObject.Find("VersionText");
            var uiStringVar = go.GetComponent<UIStringVariable>();
            string currentText = uiStringVar.stringVariable.GetValue();
            if (currentText.Contains("OrbQoLMod"))
            {
                return;
            }
            uiStringVar.stringVariable.SetValue(currentText + " + OrbQoLMod");
            return;
        }
    }

    private IEnumerator WatchForSaveRequest()
    {
        while (TestSaveMode.Enabled)
        {
            if (TestSaveMode.TryConsumeSaveRequest())
            {
                TestSaveMode.Log("save-request received");
                string path = TestSaveMode.GetSavePath(TestSaveMode.Slot);
                string tempPath = path + ".tmp";
                System.DateTime beforeWrite = File.Exists(path)
                    ? File.GetLastWriteTimeUtc(path)
                    : System.DateTime.MinValue;
                TestSaveMode.SaveNow();

                float waited = 0f;
                while (waited < 5f)
                {
                    bool updated = false;
                    if (File.Exists(path) && !File.Exists(tempPath))
                    {
                        try
                        {
                            updated = File.GetLastWriteTimeUtc(path) > beforeWrite;
                        }
                        catch
                        {
                        }
                    }
                    if (updated)
                    {
                        break;
                    }
                    yield return new WaitForSeconds(0.05f);
                    waited += 0.05f;
                }

                TestSaveMode.Log($"save-complete exists={File.Exists(path)}");
                yield break;
            }

            yield return new WaitForSeconds(0.25f);
        }
    }

    private IEnumerator BootTestSaveScene()
    {
        // Let the initial scene finish loading before swapping to Main.
        yield return null;

        if (!TestSaveMode.Enabled)
        {
            yield break;
        }

        Scene active = SceneManager.GetActiveScene();
        if (active.name == "Main")
        {
            yield break;
        }

        TestSaveMode.Log($"booting into Main scene (from '{active.name}')");
        SceneManager.LoadScene("Main");
    }
}
