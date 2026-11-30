using System.Collections;
using System.Diagnostics;
using BepInEx;
using HarmonyLib;
using OrbQoLMod.Patches;
using UnityEngine;
using UnityEngine.SceneManagement;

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
        Logger.LogInfo("Start init...");

        TestSaveMode.Configure(Logger);

        HarmonyInstance.PatchAll();
        BigDoublePatch.InitializeStaticValues();
        SceneManager.sceneLoaded += OnSceneLoaded;

        if (TestSaveMode.Enabled)
        {
            testSaveBootStarted = true;
            StartCoroutine(BootTestSaveScene());
        }

        double initTime2 = (Stopwatch.GetTimestamp() - initTime) * 1000.0 / Stopwatch.Frequency;
        Logger.LogInfo($"Init done: {initTime2:F2} ms");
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
                TestSaveMode.SaveNow();
                yield return new WaitForSeconds(3f);

                string path = TestSaveMode.GetSavePath(TestSaveMode.Slot);
                TestSaveMode.Log($"save-complete exists={System.IO.File.Exists(path)}");
                yield break;
            }

            yield return new WaitForSeconds(0.25f);
        }
    }

    private IEnumerator BootTestSaveScene()
    {
        // Let the initial scene finish loading before swapping to Main.
        yield return null;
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