using System.Runtime.CompilerServices;
using HarmonyLib;
using Newtonsoft.Json.Linq;

namespace OrbQoLMod.Patches
{
    using BigDouble = BreakEternity.BigDouble;

    internal static class TimeRuneSO_LevelHelpers
    {
        private sealed class LevelBox
        {
            public BigDouble Value;
        }

        private static readonly ConditionalWeakTable<TimeRuneSO, LevelBox> Levels = new();

        public static BigDouble GetMasteryLevel(TimeRuneSO rune)
        {
            if (rune == null)
            {
                return BigDouble.Zero;
            }

            LevelBox box = Levels.GetValue(
                rune, static r => new LevelBox { Value = r.masteryLevel });
            return box.Value;
        }

        public static void SetMasteryLevelRaw(TimeRuneSO rune, BigDouble value)
        {
            if (rune == null)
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

            LevelBox box = Levels.GetValue(rune, static _ => new LevelBox());
            box.Value = value;
            rune.masteryLevel = value.ToInt();
        }

        public static void SyncFromContainer(TimeRuneSO rune)
        {
            if (rune?.xpContainer != null)
            {
                SetMasteryLevelRaw(rune, ExperienceContainer_Helpers.Get(rune.xpContainer));
            }
        }
    }

    [HarmonyPatch(typeof(TimeRuneSO), nameof(TimeRuneSO.Initialize))]
    internal static class TimeRuneSO_Initialize
    {
        [HarmonyPostfix]
        private static void Postfix(TimeRuneSO __instance)
        {
            if (__instance.xpContainer != null)
            {
                ExperienceContainer_Helpers.SetLevel(
                    __instance.xpContainer, TimeRuneSO_LevelHelpers.GetMasteryLevel(__instance), true);
            }

            TimeRuneSO_LevelHelpers.SyncFromContainer(__instance);
        }
    }

    [HarmonyPatch(typeof(TimeRuneSO), "GainMasteryLevels")]
    internal static class TimeRuneSO_GainMasteryLevels
    {
        [HarmonyPrefix]
        private static bool Prefix(TimeRuneSO __instance, int levels)
        {
            BigDouble level = __instance.xpContainer != null
                ? ExperienceContainer_Helpers.Get(__instance.xpContainer)
                : TimeRuneSO_LevelHelpers.GetMasteryLevel(__instance) + levels;

            TimeRuneSO_LevelHelpers.SetMasteryLevelRaw(__instance, level);
            GlobalVariables.GetLevelSfx().Play();
            EventLogManager.CreateLogPopup(TooltipNode.ListNode(
                TooltipNode.CreateReference(__instance), "mastery leveled up!"));
            EventLogManager.CreateLog("Mastered", __instance)
                .SetExtra("Stage " + Utils.BeautifyNumber(level - levels) + " -> " + Utils.BeautifyNumber(level));
            __instance.ApplyMasteryLevels();
            return false;
        }
    }

    [HarmonyPatch(typeof(TimeRuneSO), "ApplyMasteryLevels")]
    internal static class TimeRuneSO_ApplyMasteryLevels
    {
        [HarmonyPrefix]
        private static bool Prefix(TimeRuneSO __instance)
        {
            BigDouble level = __instance.xpContainer != null
                ? ExperienceContainer_Helpers.Get(__instance.xpContainer)
                : TimeRuneSO_LevelHelpers.GetMasteryLevel(__instance);

            if (level <= 0)
            {
                return false;
            }

            ValueModifier masteryMod = ValueModifier.Raw(
                __instance.GetGuid(), BigDoubleBridge.ToOld(level)).SetReference(__instance);
            Player.GetTimeRuneTotalMastery().Add(masteryMod);
            foreach (TimeRuneTypeSO type in __instance.timeRuneTypes)
            {
                type.ApplyMastery(masteryMod);
            }

            return false;
        }
    }

    [HarmonyPatch(typeof(TimeRuneSO), nameof(TimeRuneSO.CollectSaveData))]
    internal static class TimeRuneSO_CollectSaveData
    {
        [HarmonyPostfix]
        private static void Postfix(TimeRuneSO __instance, JsonSaveData __result)
        {
            ExperienceContainer_Helpers.WriteSaveLevel(
                __result, "mastLv",
                TimeRuneSO_LevelHelpers.GetMasteryLevel(__instance));
        }
    }

    [HarmonyPatch(typeof(TimeRuneSO), nameof(TimeRuneSO.LoadSaveData), new[] { typeof(JObject) })]
    internal static class TimeRuneSO_LoadSaveData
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
                    data, "mastLv", out BigDouble level))
            {
                __state = new Pending { Level = level, HasValue = true };
            }
        }

        [HarmonyPostfix]
        private static void Postfix(TimeRuneSO __instance, Pending __state)
        {
            if (__state == null || !__state.HasValue)
            {
                return;
            }

            TimeRuneSO_LevelHelpers.SetMasteryLevelRaw(__instance, __state.Level);
            if (__instance.xpContainer != null)
            {
                ExperienceContainer_Helpers.SetLevel(__instance.xpContainer, __state.Level, true);
            }
        }
    }

    [HarmonyPatch(typeof(TimeRuneSO.TimeRuneSaveData), nameof(TimeRuneSO.TimeRuneSaveData.ApplyTo))]
    internal static class TimeRuneSaveData_ApplyTo
    {
        [HarmonyPostfix]
        private static void Postfix(TimeRuneSO.TimeRuneSaveData __instance, TimeRuneSO timeRune)
        {
            TimeRuneSO_LevelHelpers.SetMasteryLevelRaw(timeRune, __instance.mastLv);
        }
    }

    [HarmonyPatch(typeof(TimeRuneSO), nameof(TimeRuneSO.ResetData))]
    internal static class TimeRuneSO_ResetData
    {
        [HarmonyPostfix]
        private static void Postfix(TimeRuneSO __instance)
        {
            TimeRuneSO_LevelHelpers.SetMasteryLevelRaw(__instance, BigDouble.Zero);
        }
    }
}
