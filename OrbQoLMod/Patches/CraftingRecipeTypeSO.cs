using System;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Newtonsoft.Json.Linq;

namespace OrbQoLMod.Patches
{
    using BigDouble = BreakEternity.BigDouble;

    internal static class CraftingRecipeTypeSO_LevelHelpers
    {
        private sealed class Box
        {
            public BigDouble StartingLevel;
            public BigDouble MaxStartingLevel;
            public int MirrorStarting;
            public int MirrorMax;
        }

        private static readonly ConditionalWeakTable<CraftingRecipeTypeSO, Box> Levels = new();

        private static Box GetBox(CraftingRecipeTypeSO type)
        {
            Box box = Levels.GetValue(type, static value => new Box
            {
                StartingLevel = value.startingLevel,
                MaxStartingLevel = value.maxStartingLevel,
                MirrorStarting = value.startingLevel,
                MirrorMax = value.maxStartingLevel
            });

            if (type.startingLevel != box.MirrorStarting)
            {
                box.StartingLevel = type.startingLevel;
                box.MirrorStarting = type.startingLevel;
            }
            if (type.maxStartingLevel != box.MirrorMax)
            {
                box.MaxStartingLevel = type.maxStartingLevel;
                box.MirrorMax = type.maxStartingLevel;
            }
            return box;
        }

        public static BigDouble GetStartingLevel(CraftingRecipeTypeSO type)
        {
            return type == null ? BigDouble.One : GetBox(type).StartingLevel;
        }

        public static BigDouble GetMaxStartingLevel(CraftingRecipeTypeSO type)
        {
            return type == null ? BigDouble.One : GetBox(type).MaxStartingLevel;
        }

        public static void SetStartingLevel(CraftingRecipeTypeSO type, BigDouble value)
        {
            if (type == null)
            {
                return;
            }

            value = Sanitize(value);
            Box box = GetBox(type);
            box.StartingLevel = BigDouble.Min(value, box.MaxStartingLevel);
            type.startingLevel = box.StartingLevel.ToInt();
            box.MirrorStarting = type.startingLevel;
        }

        public static void SetMaxStartingLevel(CraftingRecipeTypeSO type, BigDouble value)
        {
            if (type == null)
            {
                return;
            }

            Box box = GetBox(type);
            box.MaxStartingLevel = BigDouble.Max(box.MaxStartingLevel, Sanitize(value));
            type.maxStartingLevel = box.MaxStartingLevel.ToInt();
            box.MirrorMax = type.maxStartingLevel;
        }

        public static void Clear(CraftingRecipeTypeSO type)
        {
            SetRaw(type, BigDouble.One, BigDouble.One);
        }

        public static void SetRaw(
            CraftingRecipeTypeSO type, BigDouble starting, BigDouble max)
        {
            if (type == null)
            {
                return;
            }

            Box box = GetBox(type);
            box.MaxStartingLevel = Sanitize(max);
            box.StartingLevel = BigDouble.Min(Sanitize(starting), box.MaxStartingLevel);
            type.maxStartingLevel = box.MaxStartingLevel.ToInt();
            type.startingLevel = box.StartingLevel.ToInt();
            box.MirrorMax = type.maxStartingLevel;
            box.MirrorStarting = type.startingLevel;
        }

        public static void LoadFromJObject(CraftingRecipeTypeSO type, JObject data)
        {
            if (type == null || data == null)
            {
                return;
            }

            BigDouble starting = BigDouble.One;
            BigDouble max = BigDouble.One;
            bool hasStarting = ExperienceContainer_Helpers.TryReadSaveLevel(
                data, "strLv", out starting);
            bool hasMax = ExperienceContainer_Helpers.TryReadSaveLevel(
                data, "maxLv", out max);

            data.ToObject<CraftingRecipeTypeSO.CraftingRecipeTypeSaveData>().ApplyTo(type);
            if (!hasStarting)
            {
                starting = type.startingLevel;
            }
            if (!hasMax)
            {
                max = type.maxStartingLevel;
            }
            SetRaw(type, starting, max);
        }

        private static BigDouble Sanitize(BigDouble value)
        {
            if (BigDouble.IsNaN(value))
            {
                return BigDouble.One;
            }
            return BigDouble.Max(value, BigDouble.Zero);
        }
    }

    [HarmonyPatch(typeof(CraftingRecipeTypeSO), nameof(CraftingRecipeTypeSO.SetStartingLevel))]
    internal static class CraftingRecipeTypeSO_SetStartingLevel
    {
        [HarmonyPrefix]
        private static bool Prefix(CraftingRecipeTypeSO __instance, int startingLevelN)
        {
            CraftingRecipeTypeSO_LevelHelpers.SetStartingLevel(__instance, startingLevelN);
            return false;
        }
    }

    [HarmonyPatch(typeof(CraftingRecipeTypeSO), nameof(CraftingRecipeTypeSO.SetMaxStartingLevel))]
    internal static class CraftingRecipeTypeSO_SetMaxStartingLevel
    {
        [HarmonyPrefix]
        private static bool Prefix(CraftingRecipeTypeSO __instance, int maxStartingLevelN)
        {
            CraftingRecipeTypeSO_LevelHelpers.SetMaxStartingLevel(__instance, maxStartingLevelN);
            return false;
        }
    }

    [HarmonyPatch(typeof(CraftingRecipeTypeSO), nameof(CraftingRecipeTypeSO.CollectSaveData))]
    internal static class CraftingRecipeTypeSO_CollectSaveData
    {
        [HarmonyPostfix]
        private static void Postfix(CraftingRecipeTypeSO __instance, JsonSaveData __result)
        {
            ExperienceContainer_Helpers.WriteSaveLevel(
                __result, "maxLv",
                CraftingRecipeTypeSO_LevelHelpers.GetMaxStartingLevel(__instance));
            ExperienceContainer_Helpers.WriteSaveLevel(
                __result, "strLv",
                CraftingRecipeTypeSO_LevelHelpers.GetStartingLevel(__instance));
        }
    }

    [HarmonyPatch(typeof(CraftingRecipeTypeSO), nameof(CraftingRecipeTypeSO.LoadSaveData), new[] { typeof(JObject) })]
    internal static class CraftingRecipeTypeSO_LoadSaveData
    {
        [HarmonyPrefix]
        private static bool Prefix(CraftingRecipeTypeSO __instance, JObject data)
        {
            CraftingRecipeTypeSO_LevelHelpers.LoadFromJObject(__instance, data);
            return false;
        }
    }

    [HarmonyPatch(typeof(CraftingRecipeTypeSO), nameof(CraftingRecipeTypeSO.LoadSaveData), new[] { typeof(string) })]
    internal static class CraftingRecipeTypeSO_LoadSaveDataString
    {
        [HarmonyPrefix]
        private static bool Prefix(CraftingRecipeTypeSO __instance, string data)
        {
            CraftingRecipeTypeSO_LevelHelpers.LoadFromJObject(
                __instance, JObject.Parse(data));
            return false;
        }
    }

    [HarmonyPatch(typeof(CraftingRecipeTypeSO), nameof(CraftingRecipeTypeSO.ResetData))]
    internal static class CraftingRecipeTypeSO_ResetData
    {
        [HarmonyPostfix]
        private static void Postfix(CraftingRecipeTypeSO __instance)
        {
            CraftingRecipeTypeSO_LevelHelpers.Clear(__instance);
        }
    }
}
