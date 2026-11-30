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

    private void Awake()
    {
        long initTime = Stopwatch.GetTimestamp();
        Logger.LogInfo("Start init...");

        HarmonyInstance.PatchAll();
        BigDoublePatch.InitializeStaticValues();
        SceneManager.sceneLoaded += OnSceneLoaded;

        double initTime2 = (Stopwatch.GetTimestamp() - initTime) * 1000.0 / Stopwatch.Frequency;
        Logger.LogInfo($"Init done: {initTime2:F2} ms");
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {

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
}