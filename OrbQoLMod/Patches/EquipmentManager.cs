using System;
using System.Diagnostics;
using HarmonyLib;

using OrbQoLMod.Helpers;
using Stacked;

namespace OrbQoLMod.Patches
{
    using BigDouble = BreakEternity.BigDouble;

    internal static class EquipmentManager_Helpers
    {
        public static BigDouble GetEquipped(
            EquipmentManager manager, EquipmentSO equipment)
        {
            if (manager?.equippedEquipment == null || equipment == null)
            {
                return BigDouble.Zero;
            }

            AbstractStackedEntry<EquipmentSO> entry =
                manager.equippedEquipment.itemStack.GetEntry(equipment);
            return entry != null
                ? StackSidecar_Helpers.GetEntryQuantity(entry)
                : EquipmentSO_Helpers.GetEquippedLevel(equipment);
        }

        public static void SetEquipped(
            EquipmentManager manager, EquipmentSO equipment, BigDouble level)
        {
            level = BigDouble.Max(level.floor(), BigDouble.Zero);
            if (manager?.equippedEquipment == null || equipment == null)
            {
                return;
            }

            AbstractStackedEntry<EquipmentSO> entry =
                manager.equippedEquipment.itemStack.GetEntry(equipment);
            if (level > 0 && entry == null)
            {
                manager.equippedEquipment.Stack(equipment, 1);
                entry = manager.equippedEquipment.itemStack.GetEntry(equipment);
            }

            if (entry != null)
            {
                StackSidecar_Helpers.SetEntryQuantity(entry, level);
                StackSidecar_Helpers.SetTotal(
                    manager.equippedEquipment.itemStack,
                    StackSidecar_Helpers.GetTotal(manager.equippedEquipment.itemStack));
            }

            EquipmentSO_Helpers.EquipBig(equipment, level);

            if (level <= 0 && manager.equippedEquipment.Contains(equipment))
            {
                manager.equippedEquipment.itemStack.RemoveRecord(equipment);
                manager.equippedEquipment.Remove(equipment);
            }
            manager.stackObserver.RefreshCache();
        }
    }

    [HarmonyPatch(typeof(EquipmentManager), nameof(EquipmentManager.EquipItem), new[] { typeof(EquipmentSO) })]
    internal static class EquipmentManager_EquipItem
    {
        [HarmonyPrefix]
        private static bool Prefix(EquipmentManager __instance, EquipmentSO equipment)
        {
            long start = Stopwatch.GetTimestamp();
            int selection = MultiBuy_Helpers.Selection;

            if (equipment == null
                || !equipment.GetUsageCost().HasEnough()
                || (!__instance.equippedEquipment.Contains(equipment) && __instance.equippedEquipment.IsAtMax()))
            {
                MultiBuy_Helpers.Record("Equipment.Equip", selection, 0, start);
                return false;
            }

            BigDouble equipped = EquipmentManager_Helpers.GetEquipped(__instance, equipment);
            BigDouble levelRoom = BigDouble.Max(
                EquipmentSO_Helpers.GetMaxLevelBig(equipment) - equipped,
                BigDouble.Zero);
            BigDouble costRoom = BigDoubleBridge.ToNew(
                equipment.GetUsageCost().MaximumCostTimes()).floor();
            BigDouble maxAffordable = BigDouble.Max(
                BigDouble.Min(levelRoom, costRoom), BigDouble.Zero);
            BigDouble count = MultiBuy_Helpers.ResolveFloor(maxAffordable);

            if (count > 0)
            {
                EquipmentManager_Helpers.SetEquipped(
                    __instance, equipment, equipped + count);
                if (equipment.GetLevel() == 1)
                {
                    __instance.equipSound.Play();
                }
                if (equipment.GetLevel() > 1)
                {
                    __instance.equipLvSound.Play();
                }
            }

            MultiBuy_Helpers.Record("Equipment.Equip", selection, count.ToInt(), start);
            return false;
        }
    }

    [HarmonyPatch(typeof(EquipmentManager), nameof(EquipmentManager.UnEquipItem), new[] { typeof(EquipmentSO) })]
    internal static class EquipmentManager_UnEquipItem
    {
        [HarmonyPrefix]
        private static bool Prefix(EquipmentManager __instance, EquipmentSO equipment)
        {
            long start = Stopwatch.GetTimestamp();
            int selection = MultiBuy_Helpers.Selection;

            if (equipment == null || !equipment.IsEquipped())
            {
                MultiBuy_Helpers.Record("Equipment.UnEquip", selection, 0, start);
                return false;
            }

            BigDouble equipped = EquipmentManager_Helpers.GetEquipped(__instance, equipment);
            BigDouble count = MultiBuy_Helpers.ResolveFloor(equipped);

            if (count > 0)
            {
                EquipmentManager_Helpers.SetEquipped(
                    __instance, equipment, equipped - count);
                if (equipment.GetLevel() == 0)
                {
                    __instance.unEquipSound.Play();
                }
                if (equipment.GetLevel() > 0)
                {
                    __instance.unEquipLvSound.Play();
                }
            }

            MultiBuy_Helpers.Record("Equipment.UnEquip", selection, count.ToInt(), start);
            return false;
        }
    }

    [HarmonyPatch(typeof(EquipmentManager), "SetupEquipped")]
    internal static class EquipmentManager_SetupEquipped
    {
        [HarmonyPrefix]
        private static bool Prefix(EquipmentManager __instance)
        {
            if (__instance?.allEquipment == null
                || __instance.equippedEquipment == null)
            {
                return false;
            }

            foreach (EquipmentSO item in __instance.allEquipment)
            {
                if (item == null)
                {
                    continue;
                }

                AbstractStackedEntry<EquipmentSO> entry =
                    __instance.equippedEquipment.itemStack.GetEntry(item);
                BigDouble level = entry != null
                    ? StackSidecar_Helpers.GetEntryQuantity(entry)
                    : BigDouble.Zero;
                EquipmentSO_Helpers.EquipBig(item, level);
            }
            return false;
        }
    }

    [HarmonyPatch(typeof(EquipmentManager), "QuickAttune")]
    internal static class EquipmentManager_QuickAttune
    {
        [HarmonyPrefix]
        private static bool Prefix(EquipmentManager __instance)
        {
            if (__instance?.equippedEquipment == null)
            {
                return false;
            }

            foreach (EquipmentSO item in __instance.equippedEquipment)
            {
                if (item != null)
                {
                    item.QuickAttune();
                }
            }
            return false;
        }
    }
}
