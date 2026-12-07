using System;
using System.Diagnostics;
using HarmonyLib;

using OrbQoLMod.Helpers;

namespace OrbQoLMod.Patches
{
    using BigDouble = BreakEternity.BigDouble;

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

            int levelRoom = equipment.GetMaxLevel() - __instance.equippedEquipment.GetStacks(equipment);
            int costRoom = equipment.GetUsageCost().MaximumCostTimes().Floor().ToInt();
            int maxAffordable = Math.Max(0, Math.Min(levelRoom, costRoom));
            int count = MultiBuy_Helpers.Resolve(maxAffordable);

            if (count > 0)
            {
                __instance.equippedEquipment.Stack(equipment, count);
                __instance.stackObserver.RefreshCache();
                equipment.Equip(__instance.equippedEquipment.GetStacks(equipment));
                if (equipment.GetLevel() == 1)
                {
                    __instance.equipSound.Play();
                }
                if (equipment.GetLevel() > 1)
                {
                    __instance.equipLvSound.Play();
                }
            }

            MultiBuy_Helpers.Record("Equipment.Equip", selection, count, start);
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

            int maxAffordable = __instance.equippedEquipment.GetStacks(equipment);
            int count = MultiBuy_Helpers.Resolve(maxAffordable);

            if (count > 0)
            {
                __instance.equippedEquipment.Unstack(equipment, count);
                __instance.stackObserver.RefreshCache();
                equipment.Equip(__instance.equippedEquipment.GetStacks(equipment));
                if (equipment.GetLevel() == 0)
                {
                    __instance.unEquipSound.Play();
                }
                if (equipment.GetLevel() > 0)
                {
                    __instance.unEquipLvSound.Play();
                }
            }

            MultiBuy_Helpers.Record("Equipment.UnEquip", selection, count, start);
            return false;
        }
    }
}
