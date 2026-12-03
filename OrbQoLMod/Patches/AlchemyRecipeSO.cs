using System.Runtime.CompilerServices;
using HarmonyLib;
using Newtonsoft.Json.Linq;

namespace OrbQoLMod.Patches
{
    using BigDouble = BreakEternity.BigDouble;

    internal static class AlchemyRecipeSO_LevelHelpers
    {
        private sealed class LevelBox
        {
            public BigDouble Value;
        }

        private static readonly ConditionalWeakTable<AlchemyRecipeSO, LevelBox> Levels = new();

        public static BigDouble GetMasteryLevel(AlchemyRecipeSO recipe)
        {
            if (recipe == null)
            {
                return BigDouble.Zero;
            }

            LevelBox box = Levels.GetValue(
                recipe, static r => new LevelBox { Value = r.masteryLevel });
            return box.Value;
        }

        public static void SetMasteryLevelRaw(AlchemyRecipeSO recipe, BigDouble value)
        {
            if (recipe == null)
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

            LevelBox box = Levels.GetValue(recipe, static _ => new LevelBox());
            box.Value = value;
            recipe.masteryLevel = value.ToInt();
        }

        public static void SyncFromContainer(AlchemyRecipeSO recipe)
        {
            if (recipe?.experienceContainer != null)
            {
                SetMasteryLevelRaw(recipe, ExperienceContainer_Helpers.Get(recipe.experienceContainer));
            }
        }
    }

    [HarmonyPatch(typeof(AlchemyRecipeSO), nameof(AlchemyRecipeSO.Initialize))]
    internal static class AlchemyRecipeSO_Initialize
    {
        [HarmonyPostfix]
        private static void Postfix(AlchemyRecipeSO __instance)
        {
            if (__instance.experienceContainer != null)
            {
                ExperienceContainer_Helpers.SetLevel(
                    __instance.experienceContainer, AlchemyRecipeSO_LevelHelpers.GetMasteryLevel(__instance), true);
            }

            AlchemyRecipeSO_LevelHelpers.SyncFromContainer(__instance);
        }
    }

    [HarmonyPatch(typeof(AlchemyRecipeSO), nameof(AlchemyRecipeSO.GainMasteryXp))]
    internal static class AlchemyRecipeSO_GainMasteryXp
    {
        [HarmonyPrefix]
        private static bool Prefix(AlchemyRecipeSO __instance, BigDouble exp)
        {
            ExperienceContainer container = __instance.experienceContainer;
            if (container == null)
            {
                return false;
            }

            container.GainExperience(exp);
            __instance.masteryXp = container.GetExperience();
            if (!container.IsReadyToLevel())
            {
                return false;
            }

            BigDouble oldLevel = ExperienceContainer_Helpers.Get(container);
            BigDouble gained = ExperienceContainer_Helpers.GainBigLevels(container);
            if (gained <= 0)
            {
                return false;
            }

            __instance.masteryXp = container.GetExperience();
            BigDouble newLevel = ExperienceContainer_Helpers.Get(container);
            AlchemyRecipeSO_LevelHelpers.SetMasteryLevelRaw(__instance, newLevel);

            EventLogManager.CreateLogPopup(TooltipNode.ListNode(
                __instance.CreateTooltipNode(), "mastery leveled up!"));
            EventLogManager.CreateLog("Mastered", __instance)
                .SetExtra("Mastery " + Utils.BeautifyNumber(oldLevel) + " -> " + Utils.BeautifyNumber(newLevel));
            GlobalVariables.GetLevelSfx().Play();
            __instance.ApplyMastery();
            return false;
        }

        [HarmonyPostfix]
        private static void Postfix(AlchemyRecipeSO __instance)
        {
            if (__instance.experienceContainer != null)
            {
                AlchemyRecipeSO_LevelHelpers.SyncFromContainer(__instance);
            }
        }
    }

    [HarmonyPatch(typeof(AlchemyRecipeSO), nameof(AlchemyRecipeSO.ApplyMastery))]
    internal static class AlchemyRecipeSO_ApplyMastery
    {
        [HarmonyPrefix]
        private static bool Prefix(AlchemyRecipeSO __instance)
        {
            BigDouble level = __instance.experienceContainer != null
                ? ExperienceContainer_Helpers.Get(__instance.experienceContainer)
                : AlchemyRecipeSO_LevelHelpers.GetMasteryLevel(__instance);

            foreach (AlchemyTypeSO alchemyType in __instance.alchemyTypes)
            {
                alchemyType.IncrementLevel(ValueModifier.Raw(__instance.GetGuid(), BigDoubleBridge.ToOld(level)));
            }

            return false;
        }
    }

    [HarmonyPatch(typeof(AlchemyRecipeSO), nameof(AlchemyRecipeSO.MeetsLevelingLevels))]
    internal static class AlchemyRecipeSO_MeetsLevelingLevels
    {
        [HarmonyPrefix]
        private static bool Prefix(AlchemyRecipeSO __instance, ref bool __result)
        {
            __result = AlchemyRecipeSO_LevelHelpers.GetMasteryLevel(__instance) + 1 > __instance.maxLevel;
            return false;
        }
    }

    [HarmonyPatch(typeof(AlchemyRecipeSO), nameof(AlchemyRecipeSO.CanUseAtLevel))]
    internal static class AlchemyRecipeSO_CanUseAtLevel
    {
        [HarmonyPrefix]
        private static bool Prefix(AlchemyRecipeSO __instance, int nextLevel, ref bool __result)
        {
            __result = !__instance.GetCoreType().maxUsageByMastery
                || nextLevel <= AlchemyRecipeSO_LevelHelpers.GetMasteryLevel(__instance) + 1;
            return false;
        }
    }

    [HarmonyPatch(typeof(AlchemyRecipeSO), nameof(AlchemyRecipeSO.GetMaxUsageSlots))]
    internal static class AlchemyRecipeSO_GetMaxUsageSlots
    {
        [HarmonyPrefix]
        private static bool Prefix(AlchemyRecipeSO __instance, ref int __result)
        {
            if (!__instance.GetCoreType().maxUsageByMastery)
            {
                return true;
            }

            BigDouble slots = AlchemyRecipeSO_LevelHelpers.GetMasteryLevel(__instance) + 1;
            __result = slots > int.MaxValue ? int.MaxValue : slots.ToInt();
            return false;
        }
    }

    [HarmonyPatch(typeof(AlchemyRecipeSO), nameof(AlchemyRecipeSO.GetExperienceLevel))]
    internal static class AlchemyRecipeSO_GetExperienceLevel
    {
        [HarmonyPrefix]
        private static bool Prefix(AlchemyRecipeSO __instance, ref int __result)
        {
            __result = AlchemyRecipeSO_LevelHelpers.GetMasteryLevel(__instance).ToInt();
            return false;
        }
    }

    [HarmonyPatch(typeof(AlchemyRecipeSO), nameof(AlchemyRecipeSO.CollectSaveData))]
    internal static class AlchemyRecipeSO_CollectSaveData
    {
        [HarmonyPostfix]
        private static void Postfix(AlchemyRecipeSO __instance, JsonSaveData __result)
        {
            ExperienceContainer_Helpers.WriteSaveLevel(
                __result, "masteryLevel",
                AlchemyRecipeSO_LevelHelpers.GetMasteryLevel(__instance));
        }
    }

    [HarmonyPatch(typeof(AlchemyRecipeSO), nameof(AlchemyRecipeSO.LoadSaveData), new[] { typeof(JObject) })]
    internal static class AlchemyRecipeSO_LoadSaveData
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
        private static void Postfix(AlchemyRecipeSO __instance, Pending __state)
        {
            if (__state == null || !__state.HasValue)
            {
                return;
            }

            AlchemyRecipeSO_LevelHelpers.SetMasteryLevelRaw(__instance, __state.Level);
            if (__instance.experienceContainer != null)
            {
                ExperienceContainer_Helpers.SetLevel(__instance.experienceContainer, __state.Level, true);
            }
        }
    }

    [HarmonyPatch(typeof(AlchemyRecipeSO.AlchemyRecipeSaveData), nameof(AlchemyRecipeSO.AlchemyRecipeSaveData.ApplyTo))]
    internal static class AlchemyRecipeSaveData_ApplyTo
    {
        [HarmonyPostfix]
        private static void Postfix(AlchemyRecipeSO.AlchemyRecipeSaveData __instance, AlchemyRecipeSO recipe)
        {
            AlchemyRecipeSO_LevelHelpers.SetMasteryLevelRaw(recipe, __instance.masteryLevel);
        }
    }

    [HarmonyPatch(typeof(AlchemyRecipeSO), nameof(AlchemyRecipeSO.ResetData))]
    internal static class AlchemyRecipeSO_ResetData
    {
        [HarmonyPostfix]
        private static void Postfix(AlchemyRecipeSO __instance)
        {
            AlchemyRecipeSO_LevelHelpers.SetMasteryLevelRaw(__instance, BigDouble.Zero);
        }
    }
}
