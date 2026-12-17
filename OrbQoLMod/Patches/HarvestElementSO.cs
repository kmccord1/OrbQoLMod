using System;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Newtonsoft.Json.Linq;

namespace OrbQoLMod.Patches
{
    using BigDouble = BreakEternity.BigDouble;

    internal static class HarvestElementSO_LevelHelpers
    {
        private sealed class LevelBox
        {
            public BigDouble Value;
        }

        private static readonly ConditionalWeakTable<HarvestElementSO, LevelBox> Levels = new();

        public static BigDouble GetMasteryLevel(HarvestElementSO element)
        {
            if (element == null)
            {
                return BigDouble.Zero;
            }

            LevelBox box = Levels.GetValue(
                element, static e => new LevelBox { Value = e.masteryLevel });
            return box.Value;
        }

        public static void SetMasteryLevelRaw(HarvestElementSO element, BigDouble value)
        {
            if (element == null)
            {
                return;
            }

            if (BigDouble.IsNaN(value))
            {
                value = BigDouble.Zero;
            }

            LevelBox box = Levels.GetValue(element, static _ => new LevelBox());
            box.Value = value;
            element.masteryLevel = value.ToInt();
        }

        public static void SyncFromContainer(HarvestElementSO element)
        {
            if (element?.experienceContainer != null)
            {
                SetMasteryLevelRaw(element, ExperienceContainer_Helpers.Get(element.experienceContainer));
            }
        }
    }

    [HarmonyPatch(typeof(HarvestElementSO), nameof(HarvestElementSO.Initialize))]
    internal static class HarvestElementSO_Initialize
    {
        [HarmonyPostfix]
        private static void Postfix(HarvestElementSO __instance)
        {
            if (__instance.experienceContainer != null)
            {
                ExperienceContainer_Helpers.SetLevel(__instance.experienceContainer, HarvestElementSO_LevelHelpers.GetMasteryLevel(__instance), true);
            }

            HarvestElementSO_LevelHelpers.SyncFromContainer(__instance);
        }
    }

    [HarmonyPatch(typeof(HarvestElementSO), nameof(HarvestElementSO.AddInstances))]
    internal static class HarvestElementSO_AddInstances
    {
        [HarmonyPrefix]
        private static bool Prefix(
            HarvestElementSO __instance, Guid guid, global::BigDouble value)
        {
            BigDouble amount = BigDoubleBridge.ToNew(value);
            __instance.instances.Add(ValueModifier.Raw(guid, BigDoubleBridge.ToOld(amount)));
            __instance.CalculateRate();
            __instance.ToggleEffects();
            BigDouble total = BigDoubleBridge.ToNew(__instance.instances.GetValue());
            __instance.usageCost.Multiply(BigDoubleBridge.ToOld(total))
                .PerformUsage(__instance.GetGuid());
            return false;
        }
    }

    [HarmonyPatch(typeof(HarvestElementSO), "LevelMastery")]
    internal static class HarvestElementSO_LevelMastery
    {
        [HarmonyPrefix]
        private static bool Prefix(HarvestElementSO __instance, int times)
        {
            BigDouble level = __instance.experienceContainer != null
                ? ExperienceContainer_Helpers.Get(__instance.experienceContainer)
                : BigDoubleBridge.ToNew(__instance.masteryLevel) + times;

            HarvestElementSO_LevelHelpers.SetMasteryLevelRaw(__instance, level);
            GlobalVariables.GetLevelSfx().Play();
            EventLogManager.CreateMousePopup(new TooltipNode(
                LocalizationManager.GetString("HarvestElement", 0, Utils.BeautifyNumber(times), __instance.GetName())));
            EventLogManager.CreateLog("Mastered x" + Utils.BeautifyNumber(times), __instance)
                .SetExtra("Lv " + Utils.BeautifyNumber(level - times) + " -> " + Utils.BeautifyNumber(level));
            __instance.ApplyLevelMastery();
            return false;
        }
    }

    [HarmonyPatch(typeof(HarvestElementSO), "ApplyLevelMastery")]
    internal static class HarvestElementSO_ApplyLevelMastery
    {
        [HarmonyPrefix]
        private static bool Prefix(HarvestElementSO __instance)
        {
            BigDouble level = __instance.experienceContainer != null
                ? ExperienceContainer_Helpers.Get(__instance.experienceContainer)
                : HarvestElementSO_LevelHelpers.GetMasteryLevel(__instance);

            foreach (HarvestTypeSO harvestType in __instance.harvestTypes)
            {
                harvestType.AddToLevel(ValueModifier.Raw(__instance.GetGuid(), BigDoubleBridge.ToOld(level)));
            }

            return false;
        }
    }

    [HarmonyPatch(typeof(HarvestElementSO), nameof(HarvestElementSO.CollectSaveData))]
    internal static class HarvestElementSO_CollectSaveData
    {
        [HarmonyPostfix]
        private static void Postfix(HarvestElementSO __instance, JsonSaveData __result)
        {
            ExperienceContainer_Helpers.WriteSaveLevel(
                __result, "mLv",
                HarvestElementSO_LevelHelpers.GetMasteryLevel(__instance));
        }
    }

    [HarmonyPatch(typeof(HarvestElementSO), nameof(HarvestElementSO.LoadSaveData), new[] { typeof(JObject) })]
    internal static class HarvestElementSO_LoadSaveData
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
                    data, "mLv", out BigDouble level))
            {
                __state = new Pending { Level = level, HasValue = true };
            }
        }

        [HarmonyPostfix]
        private static void Postfix(HarvestElementSO __instance, Pending __state)
        {
            if (__state == null || !__state.HasValue)
            {
                return;
            }

            HarvestElementSO_LevelHelpers.SetMasteryLevelRaw(__instance, __state.Level);
            if (__instance.experienceContainer != null)
            {
                ExperienceContainer_Helpers.SetLevel(__instance.experienceContainer, __state.Level, true);
            }
        }
    }

    [HarmonyPatch(typeof(HarvestElementSO.HarvestElementSaveData), nameof(HarvestElementSO.HarvestElementSaveData.ApplyTo))]
    internal static class HarvestElementSaveData_ApplyTo
    {
        [HarmonyPostfix]
        private static void Postfix(HarvestElementSO.HarvestElementSaveData __instance, HarvestElementSO harvestElement)
        {
            HarvestElementSO_LevelHelpers.SetMasteryLevelRaw(harvestElement, __instance.mLv);
        }
    }

    [HarmonyPatch(typeof(HarvestElementSO), nameof(HarvestElementSO.ResetData))]
    internal static class HarvestElementSO_ResetData
    {
        [HarmonyPostfix]
        private static void Postfix(HarvestElementSO __instance)
        {
            HarvestElementSO_LevelHelpers.SetMasteryLevelRaw(__instance, BigDouble.Zero);
        }
    }
}
