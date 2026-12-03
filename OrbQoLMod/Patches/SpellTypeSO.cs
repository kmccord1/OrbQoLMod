using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Newtonsoft.Json.Linq;
using HarmonyLib;

namespace OrbQoLMod.Patches
{
    using BigDouble = BreakEternity.BigDouble;

    internal static class SpellTypeSO_LevelHelpers
    {
        private sealed class LevelBox
        {
            public BigDouble Value;
        }

        private static readonly ConditionalWeakTable<SpellTypeSO, LevelBox> Levels = new();

        public static BigDouble GetTypeLevel(SpellTypeSO spellType)
        {
            if (spellType == null)
            {
                return BigDouble.Zero;
            }

            LevelBox box = Levels.GetValue(
                spellType, static s => new LevelBox { Value = s.typeLevel });
            return box.Value;
        }

        public static void SetTypeLevelRaw(SpellTypeSO spellType, BigDouble value)
        {
            if (spellType == null)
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

            LevelBox box = Levels.GetValue(spellType, static _ => new LevelBox());
            box.Value = value;
            spellType.typeLevel = value.ToInt();
        }

        public static void SyncFromContainer(SpellTypeSO spellType)
        {
            if (spellType?.typeXpContainer != null)
            {
                SetTypeLevelRaw(spellType, ExperienceContainer_Helpers.Get(spellType.typeXpContainer));
            }
        }
    }

    [HarmonyPatch(typeof(SpellTypeSO), nameof(SpellTypeSO.Initialize))]
    internal static class SpellTypeSO_Initialize
    {
        [HarmonyPostfix]
        private static void Postfix(SpellTypeSO __instance)
        {
            if (__instance.typeXpContainer != null)
            {
                ExperienceContainer_Helpers.SetLevel(__instance.typeXpContainer, SpellTypeSO_LevelHelpers.GetTypeLevel(__instance), true);
            }

            SpellTypeSO_LevelHelpers.SyncFromContainer(__instance);
        }
    }

    [HarmonyPatch(typeof(SpellTypeSO), nameof(SpellTypeSO.CheckLevel))]
    internal static class SpellTypeSO_CheckLevel
    {
        [HarmonyPrefix]
        private static bool Prefix(SpellTypeSO __instance, List<TooltipNode> nodes)
        {
            if (__instance.typeXpContainer != null && __instance.typeXpContainer.IsReadyToLevel())
            {
                BigDouble gained = ExperienceContainer_Helpers.GainBigLevels(__instance.typeXpContainer);
                if (gained > 0)
                {
                    BigDouble level = ExperienceContainer_Helpers.Get(__instance.typeXpContainer);
                    SpellTypeSO_LevelHelpers.SetTypeLevelRaw(__instance, level);
                    __instance.ApplyEffects();
                    __instance.effectObserver.RefreshCache();
                    if (nodes == null)
                    {
                        EventLogManager.CreateMousePopup(__instance.CreateTooltipNode(" leveled up!"));
                    }
                    else
                    {
                        nodes.Add(__instance.CreateTooltipNode(" leveled up!"));
                    }
                    EventLogManager.CreateLog("Leveled", __instance)
                        .SetExtra("Lv " + Utils.BeautifyNumber(level - gained) + " -> " + Utils.BeautifyNumber(level));
                }
            }

            __instance.typeXp = __instance.typeXpContainer.GetExperience();
            return false;
        }
    }
    [HarmonyPatch(typeof(SpellTypeSO), nameof(SpellTypeSO.ApplyEffects))]
    internal static class SpellTypeSO_ApplyEffects
    {
        [HarmonyPrefix]
        private static bool Prefix(SpellTypeSO __instance)
        {
            BigDouble level = __instance.typeXpContainer != null
                ? ExperienceContainer_Helpers.Get(__instance.typeXpContainer)
                : SpellTypeSO_LevelHelpers.GetTypeLevel(__instance);

            if (level <= 0)
            {
                return false;
            }

            global::BigDouble scaling = BigDoubleBridge.ToOld(level);
            if (!__instance.powerPerLevel.IsEmpty())
            {
                __instance.GetPowerRecord().Add(__instance.powerPerLevel.MultiplyScalar(scaling).SetReference(__instance));
            }
            if (!__instance.cdSpeedPerLevel.IsEmpty())
            {
                __instance.GetCooldownSpeedRecord().Add(__instance.cdSpeedPerLevel.MultiplyScalar(scaling).SetReference(__instance));
            }
            if (!__instance.costPerLevel.IsEmpty())
            {
                __instance.GetCostRecord().Add(__instance.costPerLevel.MultiplyScalar(scaling).SetReference(__instance));
            }
            PersistentEffectBlock.ApplyEffects(__instance.perLevelEffects, SpellTypeSO_Helpers.GetExecInfo(__instance));
            return false;
        }
    }

    internal static class SpellTypeSO_Helpers
    {
        public static EffectExecutionInfo GetExecInfo(SpellTypeSO spellType)
        {
            BigDouble level = spellType.typeXpContainer != null
                ? ExperienceContainer_Helpers.Get(spellType.typeXpContainer)
                : SpellTypeSO_LevelHelpers.GetTypeLevel(spellType);

            global::BigDouble scaling = BigDoubleBridge.ToOld(level);
            return EffectExecutionInfo.CreatePersistent(ScalingInfo.Basic(scaling, 100).SetRatio(scaling))
                .SetOwner(spellType).SetVerbose();
        }
    }

    [HarmonyPatch(typeof(SpellTypeSO), nameof(SpellTypeSO.GetExecInfo))]
    internal static class SpellTypeSO_GetExecInfo
    {
        [HarmonyPrefix]
        private static bool Prefix(SpellTypeSO __instance, ref EffectExecutionInfo __result)
        {
            __result = SpellTypeSO_Helpers.GetExecInfo(__instance);
            return false;
        }
    }

    [HarmonyPatch(typeof(SpellTypeSO), nameof(SpellTypeSO.GetAltTooltipNodes))]
    internal static class SpellTypeSO_GetAltTooltipNodes
    {
        [HarmonyPrefix]
        private static bool Prefix(SpellTypeSO __instance, ref List<TooltipNode> __result)
        {
            List<TooltipNode> list = new();
            if (__instance.powerPerLevel.IsEmpty()
                && __instance.cdSpeedPerLevel.IsEmpty()
                && (__instance.perLevelEffects == null || __instance.perLevelEffects.Count == 0))
            {
                __result = list;
                return false;
            }

            BigDouble level = __instance.typeXpContainer != null
                ? ExperienceContainer_Helpers.Get(__instance.typeXpContainer)
                : SpellTypeSO_LevelHelpers.GetTypeLevel(__instance);
            global::BigDouble scaling = BigDoubleBridge.ToOld(level);
            List<TooltipNode> list2 = new()
            {
                ("-" + LocalizationManager.GetString("PerLevelText", 1) + "-",
                    GlobalVariables.GetEmphasisColor())
            };
            if (!__instance.powerPerLevel.IsEmpty())
            {
                list2.AddRange(__instance.GetUpgradeModifierNodes(
                    "Power", __instance.powerPerLevel.MultiplyScalar(scaling)));
            }
            if (!__instance.cdSpeedPerLevel.IsEmpty())
            {
                list2.AddRange(__instance.GetUpgradeModifierNodes(
                    "CooldownSpeed", __instance.cdSpeedPerLevel.MultiplyScalar(scaling)));
            }
            if (!__instance.costPerLevel.IsEmpty())
            {
                list2.AddRange(__instance.GetUpgradeModifierNodes(
                    "Cost", __instance.costPerLevel.MultiplyScalar(scaling)));
            }
            if (__instance.perLevelEffects != null && __instance.perLevelEffects.Count > 0)
            {
                list2.AddRange(EffectBlock.GetAllTooltipNodes(
                    __instance.perLevelEffects, SpellTypeSO_Helpers.GetExecInfo(__instance)));
            }
            list.AddRange(list2);
            __result = list;
            return false;
        }
    }

    [HarmonyPatch(typeof(SpellTypeSO), nameof(SpellTypeSO.GetScalingInfo))]
    internal static class SpellTypeSO_GetScalingInfo
    {
        [HarmonyPrefix]
        private static bool Prefix(SpellTypeSO __instance, ref ScalingInfo __result)
        {
            BigDouble level = __instance.typeXpContainer != null
                ? ExperienceContainer_Helpers.Get(__instance.typeXpContainer)
                : SpellTypeSO_LevelHelpers.GetTypeLevel(__instance);
            __result = ScalingInfo.Basic(BigDoubleBridge.ToOld(level), 100);
            return false;
        }
    }

    [HarmonyPatch(typeof(SpellTypeSO), "GainTypeLevels")]
    internal static class SpellTypeSO_GainTypeLevels
    {
        [HarmonyPrefix]
        private static bool Prefix(SpellTypeSO __instance, int levels, List<TooltipNode> nodes)
        {
            BigDouble level = __instance.typeXpContainer != null
                ? ExperienceContainer_Helpers.Get(__instance.typeXpContainer)
                : SpellTypeSO_LevelHelpers.GetTypeLevel(__instance) + levels;

            SpellTypeSO_LevelHelpers.SetTypeLevelRaw(__instance, level);
            __instance.ApplyEffects();
            __instance.effectObserver.RefreshCache();
            if (nodes == null)
            {
                EventLogManager.CreateMousePopup(__instance.CreateTooltipNode(" leveled up!"));
            }
            else
            {
                nodes.Add(__instance.CreateTooltipNode(" leveled up!"));
            }

            EventLogManager.CreateLog("Leveled", __instance)
                .SetExtra("Lv " + Utils.BeautifyNumber(level - levels) + " -> " + Utils.BeautifyNumber(level));
            return false;
        }
    }

    [HarmonyPatch(typeof(SpellTypeSO), nameof(SpellTypeSO.CollectSaveData))]
    internal static class SpellTypeSO_CollectSaveData
    {
        [HarmonyPostfix]
        private static void Postfix(SpellTypeSO __instance, JsonSaveData __result)
        {
            ExperienceContainer_Helpers.WriteSaveLevel(
                __result, "typeLevel",
                SpellTypeSO_LevelHelpers.GetTypeLevel(__instance));
        }
    }

    [HarmonyPatch(typeof(SpellTypeSO), nameof(SpellTypeSO.LoadSaveData), new[] { typeof(JObject) })]
    internal static class SpellTypeSO_LoadSaveData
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
                    data, "typeLevel", out BigDouble level))
            {
                __state = new Pending { Level = level, HasValue = true };
            }
        }

        [HarmonyPostfix]
        private static void Postfix(SpellTypeSO __instance, Pending __state)
        {
            if (__state == null || !__state.HasValue)
            {
                return;
            }

            SpellTypeSO_LevelHelpers.SetTypeLevelRaw(__instance, __state.Level);
            if (__instance.typeXpContainer != null)
            {
                ExperienceContainer_Helpers.SetLevel(__instance.typeXpContainer, __state.Level, true);
            }
        }
    }

    [HarmonyPatch(typeof(SpellTypeSO.SpellTypeSaveData), nameof(SpellTypeSO.SpellTypeSaveData.ApplyTo))]
    internal static class SpellTypeSaveData_ApplyTo
    {
        [HarmonyPostfix]
        private static void Postfix(SpellTypeSO.SpellTypeSaveData __instance, SpellTypeSO spellType)
        {
            SpellTypeSO_LevelHelpers.SetTypeLevelRaw(spellType, __instance.typeLevel);
        }
    }

    [HarmonyPatch(typeof(SpellTypeSO), nameof(SpellTypeSO.ResetData))]
    internal static class SpellTypeSO_ResetData
    {
        [HarmonyPostfix]
        private static void Postfix(SpellTypeSO __instance)
        {
            SpellTypeSO_LevelHelpers.SetTypeLevelRaw(__instance, BigDouble.Zero);
        }
    }
}


