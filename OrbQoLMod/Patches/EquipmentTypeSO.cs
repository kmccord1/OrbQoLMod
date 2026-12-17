using System.Runtime.CompilerServices;
using HarmonyLib;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using OrbQoLMod.Helpers;

namespace OrbQoLMod.Patches
{
    using BigDouble = BreakEternity.BigDouble;

    internal static class EquipmentTypeSO_LevelHelpers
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

        private static readonly ConditionalWeakTable<EquipmentTypeSO, Box> Levels = new();

        private static Box GetBox(EquipmentTypeSO equipmentType)
        {
            return Levels.GetValue(equipmentType, static e => new Box
            {
                Level = e.level,
                FreeLevels = e.freeLevels
            });
        }

        public static BigDouble GetPurchasedLevel(EquipmentTypeSO equipmentType)
        {
            return equipmentType == null ? BigDouble.Zero : GetBox(equipmentType).Level;
        }

        public static BigDouble GetFreeLevels(EquipmentTypeSO equipmentType)
        {
            return equipmentType == null ? BigDouble.Zero : GetBox(equipmentType).FreeLevels;
        }

        public static BigDouble GetTotalLevel(EquipmentTypeSO equipmentType)
        {
            return GetPurchasedLevel(equipmentType) + GetFreeLevels(equipmentType);
        }

        public static void SetPurchasedLevelRaw(EquipmentTypeSO equipmentType, BigDouble value)
        {
            if (equipmentType == null)
            {
                return;
            }
            value = Sanitize(value);
            Box box = GetBox(equipmentType);
            box.Level = value;
            equipmentType.level = value.ToInt();
        }

        public static void SetFreeLevelsRaw(EquipmentTypeSO equipmentType, BigDouble value)
        {
            if (equipmentType == null)
            {
                return;
            }
            value = Sanitize(value);
            Box box = GetBox(equipmentType);
            box.FreeLevels = value;
            equipmentType.freeLevels = value.ToInt();
        }

        public static void AddPurchasedLevels(EquipmentTypeSO equipmentType, BigDouble count)
        {
            if (equipmentType == null || count <= 0)
            {
                return;
            }
            SetPurchasedLevelRaw(equipmentType, GetPurchasedLevel(equipmentType) + count);
            equipmentType.ApplyLevels();
        }

        public static void AddFreeLevels(EquipmentTypeSO equipmentType, BigDouble count)
        {
            if (equipmentType == null || count <= 0)
            {
                return;
            }
            SetFreeLevelsRaw(equipmentType, GetFreeLevels(equipmentType) + count);
            equipmentType.ApplyLevels();
        }

        public static ResourceCostList GetLevelCostAt(
            EquipmentTypeSO equipmentType, BigDouble nextLevel)
        {
            return LevelableCost_Helpers.AtLevel(
                GlobalValues.instance.equipmentLevelCost,
                GlobalValues.instance.equipmentLevelCostPerLevel,
                nextLevel);
        }

        public static void ApplyCost(EquipmentTypeSO equipmentType)
        {
            BigDouble purchased = GetPurchasedLevel(equipmentType);
            BigDouble free = GetFreeLevels(equipmentType);
            if (purchased > 0)
            {
                LevelableCost_Helpers.SumToLevel(
                        GlobalValues.instance.equipmentLevelCost,
                        GlobalValues.instance.equipmentLevelCostPerLevel,
                        purchased - BigDouble.One)
                    .PerformUsage(equipmentType.GetGuid());
            }
            LevelableCost_Helpers.Multiply(
                    equipmentType.GetFreeLevelCost(), free)
                .PerformUsage(equipmentType.GetGuid());
        }

        public static BigDouble GetPaidMax(EquipmentTypeSO equipmentType)
        {
            if (equipmentType == null)
            {
                return BigDouble.Zero;
            }
            int start = LevelableBulk_Helpers.ToIntClamped(GetPurchasedLevel(equipmentType));
            return BigDoubleBridge.ToNew(GlobalValues.instance.equipmentLevelCost.MaximumCostTimes(
                GlobalValues.instance.equipmentLevelCostPerLevel, start)).floor();
        }

        public static ResourceCostList GetBatchCostAt(EquipmentTypeSO equipmentType, BigDouble startOwned, BigDouble count)
        {
            return LevelableCost_Helpers.BatchCost(
                GlobalValues.instance.equipmentLevelCost, GlobalValues.instance.equipmentLevelCostPerLevel, startOwned, count);
        }

        public static BigDouble GetFreeMax(EquipmentTypeSO equipmentType)
        {
            if (equipmentType == null)
            {
                return BigDouble.Zero;
            }
            return LevelableCost_Helpers.GetFreeMax(equipmentType.GetFreeLevelCost());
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
                if (data["freeLv"] != null)
                {
                    free = BigDouble.Parse(data["freeLv"].ToString());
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

    [HarmonyPatch(typeof(EquipmentTypeSO), nameof(EquipmentTypeSO.PurchaseLevel))]
    internal static class EquipmentTypeSO_PurchaseLevel
    {
        [HarmonyPrefix]
        private static bool Prefix(EquipmentTypeSO __instance)
        {
            EquipmentTypeSO_LevelHelpers.AddPurchasedLevels(__instance, BigDouble.One);
            return false;
        }
    }

    [HarmonyPatch(typeof(EquipmentTypeSO), nameof(EquipmentTypeSO.PurchaseFreeLevel))]
    internal static class EquipmentTypeSO_PurchaseFreeLevel
    {
        [HarmonyPrefix]
        private static bool Prefix(EquipmentTypeSO __instance)
        {
            EquipmentTypeSO_LevelHelpers.AddFreeLevels(__instance, BigDouble.One);
            return false;
        }
    }

    [HarmonyPatch(typeof(EquipmentTypeSO), nameof(EquipmentTypeSO.GetLevel))]
    internal static class EquipmentTypeSO_GetLevel
    {
        [HarmonyPrefix]
        private static bool Prefix(EquipmentTypeSO __instance, ref int __result)
        {
            __result = EquipmentTypeSO_LevelHelpers.GetTotalLevel(__instance).ToInt();
            return false;
        }
    }

    [HarmonyPatch(typeof(EquipmentTypeSO), nameof(EquipmentTypeSO.GetFreeLevels))]
    internal static class EquipmentTypeSO_GetFreeLevels
    {
        [HarmonyPrefix]
        private static bool Prefix(EquipmentTypeSO __instance, ref int __result)
        {
            __result = EquipmentTypeSO_LevelHelpers.GetFreeLevels(__instance).ToInt();
            return false;
        }
    }

    [HarmonyPatch(typeof(EquipmentTypeSO), nameof(EquipmentTypeSO.GetLevelCost))]
    internal static class EquipmentTypeSO_GetLevelCost
    {
        [HarmonyPrefix]
        private static bool Prefix(EquipmentTypeSO __instance, ref ResourceCostList __result)
        {
            __result = EquipmentTypeSO_LevelHelpers.GetLevelCostAt(
                __instance, EquipmentTypeSO_LevelHelpers.GetPurchasedLevel(__instance) + BigDouble.One);
            return false;
        }
    }

    [HarmonyPatch(typeof(EquipmentTypeSO), "ApplyLevels")]
    internal static class EquipmentTypeSO_ApplyLevels
    {
        [HarmonyPrefix]
        private static bool Prefix(EquipmentTypeSO __instance)
        {
            BigDouble total = EquipmentTypeSO_LevelHelpers.GetTotalLevel(__instance);
            if (total <= 0)
            {
                return false;
            }

            __instance.powerMod.Add(GlobalValues.instance.equipmentPowerPerLevel
                .MultiplyScalar(BigDoubleBridge.ToOld(total))
                .SetGuid(__instance.GetGuid())
                .SetReference(__instance));
            PersistentEffectBlock.ApplyEffects(
                __instance.levelEffects, __instance.GetTotalLevelExecInfo());
            EquipmentTypeSO_LevelHelpers.ApplyCost(__instance);
            return false;
        }
    }

    [HarmonyPatch(typeof(EquipmentTypeSO), nameof(EquipmentTypeSO.CollectSaveData))]
    internal static class EquipmentTypeSO_CollectSaveData
    {
        [HarmonyPostfix]
        private static void Postfix(EquipmentTypeSO __instance, JsonSaveData __result)
        {
            if (__result?.obj == null)
            {
                return;
            }
            __result.obj["lv"] = EquipmentTypeSO_LevelHelpers.GetPurchasedLevel(__instance).ToString();
            __result.obj["freeLv"] = EquipmentTypeSO_LevelHelpers.GetFreeLevels(__instance).ToString();
            __result.data = __result.obj.ToString(Formatting.None);
        }
    }

    [HarmonyPatch(typeof(EquipmentTypeSO), nameof(EquipmentTypeSO.LoadSaveData), new[] { typeof(JObject) })]
    internal static class EquipmentTypeSO_LoadSaveData
    {
        [HarmonyPrefix]
        private static void Prefix(JObject data, out EquipmentTypeSO_LevelHelpers.Pending __state)
        {
            __state = null;
            if (!EquipmentTypeSO_LevelHelpers.TryReadSaveLevels(
                    data, out BigDouble level, out BigDouble free))
            {
                return;
            }
            data["lv"] = level.ToInt();
            data["freeLv"] = free.ToInt();
            __state = new EquipmentTypeSO_LevelHelpers.Pending { Level = level, Free = free };
        }

        [HarmonyPostfix]
        private static void Postfix(
            EquipmentTypeSO __instance, EquipmentTypeSO_LevelHelpers.Pending __state)
        {
            if (__state == null)
            {
                return;
            }
            EquipmentTypeSO_LevelHelpers.SetPurchasedLevelRaw(__instance, __state.Level);
            EquipmentTypeSO_LevelHelpers.SetFreeLevelsRaw(__instance, __state.Free);
        }
    }

    [HarmonyPatch(typeof(EquipmentTypeSO.EquipmentTypeSaveData), nameof(EquipmentTypeSO.EquipmentTypeSaveData.ApplyTo))]
    internal static class EquipmentTypeSaveData_ApplyTo
    {
        [HarmonyPostfix]
        private static void Postfix(
            EquipmentTypeSO.EquipmentTypeSaveData __instance, EquipmentTypeSO equipmentType)
        {
            EquipmentTypeSO_LevelHelpers.SetPurchasedLevelRaw(equipmentType, __instance.lv);
            EquipmentTypeSO_LevelHelpers.SetFreeLevelsRaw(equipmentType, __instance.freeLv);
        }
    }

    [HarmonyPatch(typeof(EquipmentTypeSO), nameof(EquipmentTypeSO.ResetData))]
    internal static class EquipmentTypeSO_ResetData
    {
        [HarmonyPostfix]
        private static void Postfix(EquipmentTypeSO __instance)
        {
            EquipmentTypeSO_LevelHelpers.SetPurchasedLevelRaw(__instance, BigDouble.Zero);
            EquipmentTypeSO_LevelHelpers.SetFreeLevelsRaw(__instance, BigDouble.Zero);
        }
    }
    [HarmonyPatch(typeof(EquipmentTypeSO), nameof(EquipmentTypeSO.GetScalingInfo))]
    internal static class EquipmentTypeSO_GetScalingInfo
    {
        [HarmonyPrefix]
        private static bool Prefix(EquipmentTypeSO __instance, ref ScalingInfo __result)
        {
            __result = ScalingInfo.Basic(
                BigDoubleBridge.ToOld(EquipmentTypeSO_LevelHelpers.GetTotalLevel(__instance)), 100);
            return false;
        }
    }

    [HarmonyPatch(typeof(EquipmentTypeSO), nameof(EquipmentTypeSO.GetTotalScalingInfo))]
    internal static class EquipmentTypeSO_GetTotalScalingInfo
    {
        [HarmonyPrefix]
        private static bool Prefix(EquipmentTypeSO __instance, ref ScalingInfo __result)
        {
            BigDouble total = EquipmentTypeSO_LevelHelpers.GetTotalLevel(__instance);
            __result = new ScalingInfo
            {
                Level = BigDoubleBridge.ToOld(total),
                TotalEffectLevel = BigDoubleBridge.ToOld(total)
            };
            return false;
        }
    }

    [HarmonyPatch(typeof(EquipmentTypeSO), nameof(EquipmentTypeSO.GetNextScalingInfo))]
    internal static class EquipmentTypeSO_GetNextScalingInfo
    {
        [HarmonyPrefix]
        private static bool Prefix(EquipmentTypeSO __instance, ref ScalingInfo __result)
        {
            BigDouble total = EquipmentTypeSO_LevelHelpers.GetTotalLevel(__instance) + BigDouble.One;
            __result = new ScalingInfo
            {
                Level = BigDoubleBridge.ToOld(total),
                TotalEffectLevel = BigDoubleBridge.ToOld(total)
            };
            return false;
        }
    }    [HarmonyPatch(typeof(EquipmentTypeSO), nameof(EquipmentTypeSO.GetBonusUsage))]
    internal static class EquipmentTypeSO_GetBonusUsage
    {
        [HarmonyPrefix]
        private static bool Prefix(
            EquipmentTypeSO __instance, ref ValueModifier __result)
        {
            __result = __instance.usagePerLevel.MultiplyScalar(
                BigDoubleBridge.ToOld(
                    EquipmentTypeSO_LevelHelpers.GetTotalLevel(__instance)));
            return false;
        }
    }
}
