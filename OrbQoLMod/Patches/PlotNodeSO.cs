using System.Runtime.CompilerServices;
using HarmonyLib;
using Newtonsoft.Json.Linq;

namespace OrbQoLMod.Patches
{
    using BigDouble = BreakEternity.BigDouble;

    internal static class PlotNodeSO_LevelHelpers
    {
        private sealed class LevelBox
        {
            public BigDouble Value;
        }

        private static readonly ConditionalWeakTable<PlotNodeSO, LevelBox> Levels = new();

        public static BigDouble GetMasteryLevel(PlotNodeSO node)
        {
            if (node == null)
            {
                return BigDouble.Zero;
            }

            LevelBox box = Levels.GetValue(
                node, static n => new LevelBox { Value = n.masteryLevel });
            return box.Value;
        }

        public static void SetMasteryLevelRaw(PlotNodeSO node, BigDouble value)
        {
            if (node == null)
            {
                return;
            }

            if (BigDouble.IsNaN(value))
            {
                value = BigDouble.Zero;
            }
            else if (BigDouble.IsInfinity(value))
            {
                value = value > 0 ? BigDouble.MaxValue : BigDouble.MinValue;
            }

            LevelBox box = Levels.GetValue(node, static _ => new LevelBox());
            box.Value = value;
            node.masteryLevel = value.ToInt();
        }

        public static void SyncFromContainer(PlotNodeSO node)
        {
            if (node?.experienceContainer != null)
            {
                SetMasteryLevelRaw(node, ExperienceContainer_Helpers.Get(node.experienceContainer));
            }
        }
    }

    [HarmonyPatch(typeof(PlotNodeSO), nameof(PlotNodeSO.Initialize))]
    internal static class PlotNodeSO_Initialize
    {
        [HarmonyPostfix]
        private static void Postfix(PlotNodeSO __instance)
        {
            if (__instance.experienceContainer != null)
            {
                ExperienceContainer_Helpers.SetLevel(
                    __instance.experienceContainer, PlotNodeSO_LevelHelpers.GetMasteryLevel(__instance), true);
            }

            PlotNodeSO_LevelHelpers.SyncFromContainer(__instance);
        }
    }

    [HarmonyPatch(typeof(PlotNodeSO), "LevelMastery")]
    internal static class PlotNodeSO_LevelMastery
    {
        [HarmonyPrefix]
        private static bool Prefix(PlotNodeSO __instance, int times)
        {
            BigDouble level = __instance.experienceContainer != null
                ? ExperienceContainer_Helpers.Get(__instance.experienceContainer)
                : PlotNodeSO_LevelHelpers.GetMasteryLevel(__instance) + times;

            PlotNodeSO_LevelHelpers.SetMasteryLevelRaw(__instance, level);
            GlobalVariables.GetLevelSfx().Play();
            EventLogManager.CreateMousePopup(new TooltipNode(
                LocalizationManager.GetString("HarvestElement", 0, Utils.BeautifyNumber(times), __instance.GetName())));
            EventLogManager.CreateLog("Mastered x" + Utils.BeautifyNumber(times), __instance)
                .SetExtra("Lv " + Utils.BeautifyNumber(level - times) + " -> " + Utils.BeautifyNumber(level));
            __instance.ApplyLevelMastery();
            return false;
        }
    }

    [HarmonyPatch(typeof(PlotNodeSO), "ApplyLevelMastery")]
    internal static class PlotNodeSO_ApplyLevelMastery
    {
        [HarmonyPrefix]
        private static bool Prefix(PlotNodeSO __instance)
        {
            BigDouble level = __instance.experienceContainer != null
                ? ExperienceContainer_Helpers.Get(__instance.experienceContainer)
                : PlotNodeSO_LevelHelpers.GetMasteryLevel(__instance);

            Player.GetTotalAgromancyMastery().Add(
                ValueModifier.Raw(__instance.GetGuid(), BigDoubleBridge.ToOld(level)));
            return false;
        }
    }

    [HarmonyPatch(typeof(PlotNodeSO), nameof(PlotNodeSO.CollectSaveData))]
    internal static class PlotNodeSO_CollectSaveData
    {
        [HarmonyPostfix]
        private static void Postfix(PlotNodeSO __instance, JsonSaveData __result)
        {
            ExperienceContainer_Helpers.WriteSaveLevel(
                __result, "masteryLevel",
                PlotNodeSO_LevelHelpers.GetMasteryLevel(__instance));
        }
    }

    [HarmonyPatch(typeof(PlotNodeSO), nameof(PlotNodeSO.LoadSaveData), new[] { typeof(JObject) })]
    internal static class PlotNodeSO_LoadSaveData
    {
        public sealed class Pending
        {
            public BigDouble Level;
            public bool HasValue;
        }

        [HarmonyPrefix]
        private static void Prefix(JObject data, out Pending __state)
        {
            __state = null;
            if (ExperienceContainer_Helpers.TryReadSaveLevel(
                    data, "masteryLevel", out BigDouble level))
            {
                __state = new Pending { Level = level, HasValue = true };
            }
        }

        [HarmonyPostfix]
        private static void Postfix(PlotNodeSO __instance, Pending __state)
        {
            if (__state == null || !__state.HasValue)
            {
                return;
            }

            PlotNodeSO_LevelHelpers.SetMasteryLevelRaw(__instance, __state.Level);
            if (__instance.experienceContainer != null)
            {
                ExperienceContainer_Helpers.SetLevel(__instance.experienceContainer, __state.Level, true);
            }
        }
    }

    [HarmonyPatch(typeof(PlotNodeSO.PlotNodeSaveData), nameof(PlotNodeSO.PlotNodeSaveData.ApplyTo))]
    internal static class PlotNodeSaveData_ApplyTo
    {
        [HarmonyPostfix]
        private static void Postfix(PlotNodeSO.PlotNodeSaveData __instance, PlotNodeSO plotNode)
        {
            PlotNodeSO_LevelHelpers.SetMasteryLevelRaw(plotNode, __instance.masteryLevel);
        }
    }

    [HarmonyPatch(typeof(PlotNodeSO), nameof(PlotNodeSO.ResetData))]
    internal static class PlotNodeSO_ResetData
    {
        [HarmonyPostfix]
        private static void Postfix(PlotNodeSO __instance)
        {
            PlotNodeSO_LevelHelpers.SetMasteryLevelRaw(__instance, BigDouble.Zero);
        }
    }
}
