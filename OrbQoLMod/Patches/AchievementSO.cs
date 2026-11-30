using HarmonyLib;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace OrbQoLMod.Patches
{
    // achievement tweaks
    [HarmonyPatch(typeof(AchievementSO), "Initialize", [])]
    public static class AchievementSO_Initialize
    {
        private static readonly HashSet<AchievementSO> initialized = new HashSet<AchievementSO>();
        public static void Prefix(AchievementSO __instance)
        {
            if (initialized.Contains(__instance))
            {
                return;
            }
            initialized.Add(__instance);
            if (__instance.name == "OrbularGrowth")
            {
                __instance.maxLevels = 60;
                if (__instance.maxLevels != -1 && __instance.level > __instance.maxLevels)
                {
                    __instance.level = __instance.maxLevels;
                }
                return;
            }
            if (__instance.name == "RestoreTheWorld")
            {
                if (__instance.maxLevels != -1 && __instance.level > __instance.maxLevels)
                {
                    __instance.level = __instance.maxLevels;
                }
                return;
            }
            if (__instance.name == "OrbMinimalism")
            {
                if (__instance.maxLevels != -1 && __instance.level > __instance.maxLevels)
                {
                    __instance.level = __instance.maxLevels;
                }
                return;
            }
            if (__instance.name == "ChallengeSavant")
            {
                __instance.maxLevels = 23;
                if (__instance.maxLevels != -1 && __instance.level > __instance.maxLevels)
                {
                    __instance.level = __instance.maxLevels;
                }
                return;
            }
            if (__instance.name == "PerfectLuck")
            {
                __instance.completionEffects[0].effectScripts.Add(new UpgradeableObject.UpgradeEffectModifier
                {
                    upgradeableObject = AttributeGroupSO.All.First(x => x.name == "LuckPenaltyGroup"),
                    propertyType = "MergingRecord",
                    modifier = ValueModifier.Reduction(0.02).SetOrder(-1)
                });
                __instance.completionEffects[0].effectScripts.Add(new UpgradeableObject.UpgradeEffectModifier
                {
                    upgradeableObject = AttributeGroupSO.All.First(x => x.name == "LuckLimitGroup"),
                    propertyType = "MergingRecord",
                    modifier = ValueModifier.Raw(1)
                });
            }
            __instance.maxLevels = -1;
        }
    }
    // fix steam unlock
    [HarmonyPatch(typeof(AchievementSO), "HasCompletedSteamAchievement", [])]
    public static class AchievementSO_HasCompletedSteamAchievement
    {
        public static bool Prefix(AchievementSO __instance, ref bool __result)
        {
            if (__instance.name == "Spellslinger")
            {
                __result = __instance.level >= 5;
                return false;
            }
            if (__instance.name == "OrbularGrowth")
            {
                __result = __instance.level >= 1;
                return false;
            }
            if (__instance.name == "ChallengeSavant")
            {
                __result = __instance.level >= 3;
                return false;
            }
            if (__instance.name == "BountyBoard")
            {
                __result = __instance.level >= 3;
                return false;
            }
            return true;
        }
    }
}