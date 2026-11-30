using System;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace OrbQoLMod.Patches
{
    using BigDouble = BreakEternity.BigDouble;

    internal static class EquipmentSO_Helpers
    {
        private sealed class Box
        {
            public BigDouble MasteryLevel;
        }

        private static readonly ConditionalWeakTable<EquipmentSO, Box> Levels = new();

        public static BigDouble GetMasteryLevel(EquipmentSO equipment)
        {
            if (equipment == null)
            {
                return BigDouble.Zero;
            }

            Box box = Levels.GetValue(equipment, static e => new Box { MasteryLevel = e.masteryLevel });
            return box.MasteryLevel;
        }

        public static void SetMasteryLevelRaw(EquipmentSO equipment, BigDouble value)
        {
            if (equipment == null)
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

            Box box = Levels.GetValue(equipment, static _ => new Box());
            box.MasteryLevel = value;
            equipment.masteryLevel = value.ToInt();
        }

        public static void SetMasteryLevel(EquipmentSO equipment, BigDouble value)
        {
            SetMasteryLevelRaw(equipment, value);
            if (equipment.experienceContainer != null)
            {
                ExperienceContainer_Helpers.SetLevel(equipment.experienceContainer, value, true);
            }
            equipment.ApplyMasteryLevels();
        }

        public static bool TryReadSaveLevel(JObject data, out BigDouble level)
        {
            level = BigDouble.Zero;
            if (data == null)
            {
                return false;
            }

            JToken token = data["mLv"];
            if (token == null || token.Type == JTokenType.Null)
            {
                return false;
            }

            try
            {
                level = BigDouble.Parse(token.ToString());
                return true;
            }
            catch
            {
                return false;
            }
        }
    }

    [HarmonyPatch(typeof(EquipmentSO), nameof(EquipmentSO.Initialize))]
    public static class EquipmentSO_Initialize
    {
        [HarmonyPostfix]
        public static void Postfix(EquipmentSO __instance)
        {
            BigDouble level = EquipmentSO_Helpers.GetMasteryLevel(__instance);
            EquipmentSO_Helpers.SetMasteryLevelRaw(__instance, level);
            if (__instance.experienceContainer != null)
            {
                ExperienceContainer_Helpers.SetLevel(__instance.experienceContainer, level, true);
            }
            __instance.ApplyMasteryLevels();
        }
    }

    [HarmonyPatch(typeof(EquipmentSO), "GainMasteryLevels")]
    public static class EquipmentSO_GainMasteryLevels
    {
        [HarmonyPrefix]
        public static bool Prefix(EquipmentSO __instance, int levels)
        {
            BigDouble oldLevel = EquipmentSO_Helpers.GetMasteryLevel(__instance);
            BigDouble gained = ExperienceContainer_Helpers.TakeLastGained(__instance.experienceContainer);
            BigDouble newLevel = __instance.experienceContainer != null
                ? ExperienceContainer_Helpers.Get(__instance.experienceContainer)
                : oldLevel + levels;

            if (newLevel <= oldLevel)
            {
                newLevel = oldLevel + gained;
            }
            if (newLevel == oldLevel)
            {
                return false;
            }

            EquipmentSO_Helpers.SetMasteryLevel(__instance, newLevel);

            GlobalVariables.GetLevelSfx().Play();
            EventLogManager.CreateLogPopup(
                TooltipNode.ListNode(TooltipNode.CreateReference(__instance), "mastery leveled up!"));
            EventLogManager.CreateLog("Mastered", __instance)
                .SetExtra("Stage " + oldLevel.ToString() + " -> " + newLevel.ToString());

            return false;
        }
    }

    [HarmonyPatch(typeof(EquipmentSO), "ApplyMasteryLevels")]
    public static class EquipmentSO_ApplyMasteryLevels
    {
        [HarmonyPrefix]
        public static bool Prefix(EquipmentSO __instance)
        {
            Player.GetTotalEquipmentMastery().Add(
                ValueModifier.Raw(__instance.GetGuid(), EquipmentSO_Helpers.GetMasteryLevel(__instance)));
            return false;
        }
    }

    [HarmonyPatch(typeof(EquipmentSO), nameof(EquipmentSO.CollectSaveData))]
    public static class EquipmentSO_CollectSaveData
    {
        [HarmonyPostfix]
        public static void Postfix(EquipmentSO __instance, JsonSaveData __result)
        {
            if (__result?.obj == null)
            {
                return;
            }

            BigDouble level = EquipmentSO_Helpers.GetMasteryLevel(__instance);
            if (level > int.MaxValue || level < int.MinValue)
            {
                __result.obj["mLv"] = level.ToString();
            }
            else
            {
                __result.obj["mLv"] = level.ToInt();
            }
            __result.data = __result.obj.ToString(Formatting.None);
        }
    }

    [HarmonyPatch(typeof(EquipmentSO), nameof(EquipmentSO.LoadSaveData), new[] { typeof(JObject) })]
    public static class EquipmentSO_LoadSaveData
    {
        public sealed class Pending
        {
            public BigDouble Level;
            public bool HasValue;
        }

        [HarmonyPrefix]
        public static void Prefix(JObject data, out Pending __state)
        {
            __state = null;
            if (!EquipmentSO_Helpers.TryReadSaveLevel(data, out BigDouble level))
            {
                return;
            }

            data["mLv"] = level.ToInt();
            __state = new Pending { Level = level, HasValue = true };
        }

        [HarmonyPostfix]
        public static void Postfix(EquipmentSO __instance, Pending __state)
        {
            if (__state != null && __state.HasValue)
            {
                EquipmentSO_Helpers.SetMasteryLevelRaw(__instance, __state.Level);
                if (__instance.experienceContainer != null)
                {
                    ExperienceContainer_Helpers.SetLevel(__instance.experienceContainer, __state.Level, true);
                }
            }
        }
    }

    [HarmonyPatch(typeof(EquipmentSO.EquipmentSaveData), nameof(EquipmentSO.EquipmentSaveData.ApplyTo))]
    public static class EquipmentSaveData_ApplyTo
    {
        [HarmonyPostfix]
        public static void Postfix(EquipmentSO.EquipmentSaveData __instance, EquipmentSO equipment)
        {
            EquipmentSO_Helpers.SetMasteryLevelRaw(equipment, __instance.mLv);
        }
    }

    [HarmonyPatch(typeof(EquipmentSO), nameof(EquipmentSO.ResetData))]
    public static class EquipmentSO_ResetData
    {
        [HarmonyPostfix]
        public static void Postfix(EquipmentSO __instance)
        {
            EquipmentSO_Helpers.SetMasteryLevelRaw(__instance, BigDouble.Zero);
        }
    }
}
