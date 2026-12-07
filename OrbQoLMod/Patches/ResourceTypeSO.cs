using System.Runtime.CompilerServices;
using HarmonyLib;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using OrbQoLMod.Helpers;

namespace OrbQoLMod.Patches
{
    using BigDouble = BreakEternity.BigDouble;

    internal static class ResourceTypeSO_LevelHelpers
    {
        public sealed class Pending
        {
            public BigDouble Level;
            public BigDouble Free;
        }

        private sealed class Box
        {
            public BigDouble Level;
            public BigDouble FreeLevels;
        }

        private static readonly ConditionalWeakTable<ResourceTypeSO, Box> Levels = new();

        private static Box GetBox(ResourceTypeSO resourceType)
        {
            return Levels.GetValue(resourceType, static r => new Box
            {
                Level = r.level,
                FreeLevels = r.freeLevels
            });
        }

        public static BigDouble GetPurchasedLevel(ResourceTypeSO resourceType)
        {
            return resourceType == null ? BigDouble.Zero : GetBox(resourceType).Level;
        }

        public static BigDouble GetFreeLevels(ResourceTypeSO resourceType)
        {
            return resourceType == null ? BigDouble.Zero : GetBox(resourceType).FreeLevels;
        }

        public static BigDouble GetTotalLevel(ResourceTypeSO resourceType)
        {
            return GetPurchasedLevel(resourceType) + GetFreeLevels(resourceType);
        }

        public static void SetPurchasedLevelRaw(ResourceTypeSO resourceType, BigDouble value)
        {
            if (resourceType == null)
            {
                return;
            }
            value = Sanitize(value);
            Box box = GetBox(resourceType);
            box.Level = value;
            resourceType.level = value.ToInt();
        }

        public static void SetFreeLevelsRaw(ResourceTypeSO resourceType, BigDouble value)
        {
            if (resourceType == null)
            {
                return;
            }
            value = Sanitize(value);
            Box box = GetBox(resourceType);
            box.FreeLevels = value;
            resourceType.freeLevels = value.ToInt();
        }

        public static void AddPurchasedLevels(ResourceTypeSO resourceType, BigDouble count)
        {
            if (resourceType == null || count <= 0)
            {
                return;
            }
            SetPurchasedLevelRaw(resourceType, GetPurchasedLevel(resourceType) + count);
            resourceType.ApplyLevelEffects();
        }

        public static void AddFreeLevels(ResourceTypeSO resourceType, BigDouble count)
        {
            if (resourceType == null || count <= 0)
            {
                return;
            }
            SetFreeLevelsRaw(resourceType, GetFreeLevels(resourceType) + count);
            resourceType.ApplyLevelEffects();
        }

        public static ResourceCostList GetLevelCostAt(
            ResourceTypeSO resourceType, BigDouble nextLevel)
        {
            return LevelableCost_Helpers.AtLevel(
                resourceType.GetBaseLevelingCost(),
                resourceType.GetLevelingCostPerLevel(),
                nextLevel);
        }

        public static void ApplyCost(ResourceTypeSO resourceType)
        {
            BigDouble purchased = GetPurchasedLevel(resourceType);
            BigDouble free = GetFreeLevels(resourceType);
            if (purchased > 0)
            {
                LevelableCost_Helpers.SumToLevel(
                        resourceType.GetBaseLevelingCost(),
                        resourceType.GetLevelingCostPerLevel(),
                        purchased - BigDouble.One)
                    .PerformUsage(resourceType.GetGuid());
            }
            LevelableCost_Helpers.Multiply(resourceType.GetFreeLevelCost(), free)
                .PerformUsage(resourceType.GetGuid());
        }

        public static BigDouble GetPaidMax(ResourceTypeSO resourceType)
        {
            if (resourceType == null)
            {
                return BigDouble.Zero;
            }
            int start = LevelableBulk_Helpers.ToIntClamped(GetPurchasedLevel(resourceType));
            return BigDoubleBridge.ToNew(resourceType.GetBaseLevelingCost().MaximumCostTimes(
                resourceType.GetLevelingCostPerLevel(), start)).floor();
        }

        public static ResourceCostList GetBatchCostAt(ResourceTypeSO resourceType, BigDouble startOwned, BigDouble count)
        {
            return LevelableCost_Helpers.BatchCost(
                resourceType.GetBaseLevelingCost(), resourceType.GetLevelingCostPerLevel(), startOwned, count);
        }

        public static BigDouble GetFreeMax(ResourceTypeSO resourceType)
        {
            if (resourceType == null)
            {
                return BigDouble.Zero;
            }
            return LevelableCost_Helpers.GetFreeMax(resourceType.GetFreeLevelCost());
        }

        private static BigDouble Sanitize(BigDouble value)
        {
            if (BigDouble.IsNaN(value))
            {
                return BigDouble.Zero;
            }
            return value < 0 ? BigDouble.Zero : value;
        }

        public static bool TryReadSaveLevels(
            JObject data, out BigDouble level, out BigDouble free)
        {
            level = BigDouble.Zero;
            free = BigDouble.Zero;
            if (data == null)
            {
                return false;
            }
            try
            {
                bool found = false;
                if (data["lv"] != null)
                {
                    level = BigDouble.Parse(data["lv"].ToString());
                    found = true;
                }
                if (data["fLv"] != null)
                {
                    free = BigDouble.Parse(data["fLv"].ToString());
                    found = true;
                }
                return found;
            }
            catch
            {
                return false;
            }
        }
    }

    [HarmonyPatch(typeof(ResourceTypeSO), nameof(ResourceTypeSO.PurchaseLevel))]
    internal static class ResourceTypeSO_PurchaseLevel
    {
        [HarmonyPrefix]
        private static bool Prefix(ResourceTypeSO __instance)
        {
            ResourceTypeSO_LevelHelpers.AddPurchasedLevels(__instance, BigDouble.One);
            return false;
        }
    }

    [HarmonyPatch(typeof(ResourceTypeSO), nameof(ResourceTypeSO.PurchaseFreeLevel))]
    internal static class ResourceTypeSO_PurchaseFreeLevel
    {
        [HarmonyPrefix]
        private static bool Prefix(ResourceTypeSO __instance)
        {
            ResourceTypeSO_LevelHelpers.AddFreeLevels(__instance, BigDouble.One);
            return false;
        }
    }

    [HarmonyPatch(typeof(ResourceTypeSO), nameof(ResourceTypeSO.GetLevel))]
    internal static class ResourceTypeSO_GetLevel
    {
        [HarmonyPrefix]
        private static bool Prefix(ResourceTypeSO __instance, ref int __result)
        {
            __result = ResourceTypeSO_LevelHelpers.GetTotalLevel(__instance).ToInt();
            return false;
        }
    }

    [HarmonyPatch(typeof(ResourceTypeSO), nameof(ResourceTypeSO.GetFreeLevels))]
    internal static class ResourceTypeSO_GetFreeLevels
    {
        [HarmonyPrefix]
        private static bool Prefix(ResourceTypeSO __instance, ref int __result)
        {
            __result = ResourceTypeSO_LevelHelpers.GetFreeLevels(__instance).ToInt();
            return false;
        }
    }

    [HarmonyPatch(typeof(ResourceTypeSO), nameof(ResourceTypeSO.GetLevelCost))]
    internal static class ResourceTypeSO_GetLevelCost
    {
        [HarmonyPrefix]
        private static bool Prefix(ResourceTypeSO __instance, ref ResourceCostList __result)
        {
            __result = ResourceTypeSO_LevelHelpers.GetLevelCostAt(
                __instance, ResourceTypeSO_LevelHelpers.GetPurchasedLevel(__instance) + BigDouble.One);
            return false;
        }
    }

    [HarmonyPatch(typeof(ResourceTypeSO), "ApplyLevelEffects")]
    internal static class ResourceTypeSO_ApplyLevelEffects
    {
        [HarmonyPrefix]
        private static bool Prefix(ResourceTypeSO __instance)
        {
            BigDouble total = ResourceTypeSO_LevelHelpers.GetTotalLevel(__instance);
            if (total <= 0)
            {
                return false;
            }

            ResourceTypeSO_LevelHelpers.ApplyCost(__instance);
            __instance.qualityMod.Add(__instance.GetLevelQuality()
                .MultiplyScalar(BigDoubleBridge.ToOld(total))
                .SetReference(__instance));
            __instance.gainRateMod.Add(__instance.GetLevelGainRate()
                .MultiplyScalar(BigDoubleBridge.ToOld(total))
                .SetReference(__instance));
            __instance.rateMod.Add(__instance.GetLevelRate()
                .MultiplyScalar(BigDoubleBridge.ToOld(total))
                .SetReference(__instance));
            ScalingInfo scaling = ScalingInfo.Basic(BigDoubleBridge.ToOld(total), 100)
                .SetTotalEffectLevel(BigDoubleBridge.ToOld(total));
            PersistentEffectBlock.ApplyEffects(
                __instance.levelEffects,
                EffectExecutionInfo.CreatePersistent(scaling).SetOwner(__instance));
            return false;
        }
    }

    [HarmonyPatch(typeof(ResourceTypeSO), nameof(ResourceTypeSO.CollectSaveData))]
    internal static class ResourceTypeSO_CollectSaveData
    {
        [HarmonyPostfix]
        private static void Postfix(ResourceTypeSO __instance, JsonSaveData __result)
        {
            if (__result?.obj == null)
            {
                return;
            }
            __result.obj["lv"] = ResourceTypeSO_LevelHelpers.GetPurchasedLevel(__instance).ToString();
            __result.obj["fLv"] = ResourceTypeSO_LevelHelpers.GetFreeLevels(__instance).ToString();
            __result.data = __result.obj.ToString(Formatting.None);
        }
    }

    [HarmonyPatch(typeof(ResourceTypeSO), nameof(ResourceTypeSO.LoadSaveData), new[] { typeof(JObject) })]
    internal static class ResourceTypeSO_LoadSaveData
    {
        [HarmonyPrefix]
        private static void Prefix(JObject data, out ResourceTypeSO_LevelHelpers.Pending __state)
        {
            __state = null;
            if (!ResourceTypeSO_LevelHelpers.TryReadSaveLevels(
                    data, out BigDouble level, out BigDouble free))
            {
                return;
            }
            data["lv"] = level.ToInt();
            data["fLv"] = free.ToInt();
            __state = new ResourceTypeSO_LevelHelpers.Pending { Level = level, Free = free };
        }

        [HarmonyPostfix]
        private static void Postfix(
            ResourceTypeSO __instance, ResourceTypeSO_LevelHelpers.Pending __state)
        {
            if (__state == null)
            {
                return;
            }
            ResourceTypeSO_LevelHelpers.SetPurchasedLevelRaw(__instance, __state.Level);
            ResourceTypeSO_LevelHelpers.SetFreeLevelsRaw(__instance, __state.Free);
        }
    }

    [HarmonyPatch(typeof(ResourceTypeSO.EquipmentTypeSaveData), nameof(ResourceTypeSO.EquipmentTypeSaveData.ApplyTo))]
    internal static class ResourceTypeSaveData_ApplyTo
    {
        [HarmonyPostfix]
        private static void Postfix(
            ResourceTypeSO.EquipmentTypeSaveData __instance, ResourceTypeSO resourceType)
        {
            ResourceTypeSO_LevelHelpers.SetPurchasedLevelRaw(resourceType, __instance.lv);
            ResourceTypeSO_LevelHelpers.SetFreeLevelsRaw(resourceType, __instance.fLv);
        }
    }

    [HarmonyPatch(typeof(ResourceTypeSO), nameof(ResourceTypeSO.ResetData))]
    internal static class ResourceTypeSO_ResetData
    {
        [HarmonyPostfix]
        private static void Postfix(ResourceTypeSO __instance)
        {
            ResourceTypeSO_LevelHelpers.SetPurchasedLevelRaw(__instance, BigDouble.Zero);
            ResourceTypeSO_LevelHelpers.SetFreeLevelsRaw(__instance, BigDouble.Zero);
        }
    }
}







