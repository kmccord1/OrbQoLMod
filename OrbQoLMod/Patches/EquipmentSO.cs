using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Linq;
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
            public BigDouble EquippedLevel;
            public int EquippedMirror;
            public bool EquippedInitialized;
        }

        private static readonly ConditionalWeakTable<EquipmentSO, Box> Levels = new();

        [ThreadStatic]
        private static bool SuppressEquipSync;

        public static BigDouble GetMasteryLevel(EquipmentSO equipment)
        {
            if (equipment == null)
            {
                return BigDouble.Zero;
            }

            Box box = Levels.GetValue(equipment, static e => new Box { MasteryLevel = e.masteryLevel });
            return box.MasteryLevel;
        }

        public static BigDouble GetEquippedLevel(EquipmentSO equipment)
        {
            if (equipment == null)
            {
                return BigDouble.Zero;
            }

            Box box = Levels.GetValue(equipment, static e => new Box
            {
                MasteryLevel = e.masteryLevel,
                EquippedLevel = e.equippedLevel,
                EquippedMirror = e.equippedLevel,
                EquippedInitialized = true
            });
            if (!box.EquippedInitialized)
            {
                box.EquippedLevel = equipment.equippedLevel;
                box.EquippedMirror = equipment.equippedLevel;
                box.EquippedInitialized = true;
            }
            else if (equipment.equippedLevel != box.EquippedMirror)
            {
                box.EquippedLevel = equipment.equippedLevel;
                box.EquippedMirror = equipment.equippedLevel;
            }
            return box.EquippedLevel;
        }

        public static void SetEquippedLevelRaw(EquipmentSO equipment, BigDouble value)
        {
            if (equipment == null)
            {
                return;
            }

            if (BigDouble.IsNaN(value))
            {
                value = BigDouble.Zero;
            }
            value = BigDouble.Max(value, BigDouble.Zero).floor();

            Box box = Levels.GetValue(equipment, static e => new Box
            {
                MasteryLevel = e.masteryLevel,
                EquippedLevel = e.equippedLevel,
                EquippedMirror = e.equippedLevel,
                EquippedInitialized = true
            });
            box.EquippedLevel = value;
            box.EquippedInitialized = true;
            equipment.equippedLevel = value.ToInt();
            box.EquippedMirror = equipment.equippedLevel;
        }

        public static BigDouble GetLevelBig(EquipmentSO equipment)
        {
            if (equipment == null)
            {
                return BigDouble.Zero;
            }

            BigDouble instances = GetEquippedLevel(equipment);
            BigDouble level = BigDoubleBridge.ToNew(
                equipment.instanceScaling.GetLevelMod(BigDoubleBridge.ToOld(instances)).Adjust(1))
                + equipment.GetBaseLevel();
            return BigDouble.Max(level, BigDouble.Zero);
        }

        public static BigDouble GetPowerBig(EquipmentSO equipment)
        {
            if (equipment == null)
            {
                return BigDouble.Zero;
            }

            BigDouble instances = GetEquippedLevel(equipment);
            return BigDoubleBridge.ToNew(equipment.GetBasePower())
                * BigDoubleBridge.ToNew(equipment.instanceScaling.GetPowerPercent(
                    BigDoubleBridge.ToOld(instances), equipment.GetInstanceRarity()));
        }

        public static BigDouble GetMaxLevelBig(EquipmentSO equipment)
        {
            if (equipment == null || equipment.equipmentType == null)
            {
                return BigDouble.Zero;
            }

            ModifierRecord record = new(
                from type in equipment.GetAllGlobalEquipmentTypes()
                select type.GetBonusUsage());
            return BigDoubleBridge.ToNew(record.Adjust(equipment.equipmentType.baseUsage));
        }

        public static void EquipBig(EquipmentSO equipment, BigDouble level)
        {
            if (equipment == null)
            {
                return;
            }

            level = BigDouble.Max(level.floor(), BigDouble.Zero);
            if (GetEquippedLevel(equipment) == level)
            {
                return;
            }

            SetEquippedLevelRaw(equipment, level);
            equipment.equippedLevel = level > 0 ? 0 : 1;
            SuppressEquipSync = true;
            try
            {
                equipment.Equip(level.ToInt());
            }
            finally
            {
                SuppressEquipSync = false;
            }
        }

        public static bool ShouldSyncEquip()
        {
            return !SuppressEquipSync;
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
                .SetExtra("Stage " + Utils.BeautifyNumber(oldLevel) + " -> " + Utils.BeautifyNumber(newLevel));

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


    internal static class EquipmentMastery_Helpers
    {
        public static BigDouble GetWorkshopBonus(IntVariable equipment)
        {
            if (equipment == null)
            {
                return BigDouble.Zero;
            }

            foreach (PersistentEffectBlock block in equipment.persistentEffectBlocks)
            {
                foreach (IPersistentEffectScript script in block.effectScripts)
                {
                    if (script is not UpgradeableObject.UpgradeEffectModifier upgrade || upgrade.modifier.type != ValueModifier.ValueModifierType.Raw)
                    {
                        continue;
                    }

                    UpgradeableObject target = upgrade.upgradeableObject;
                    if (target == null)
                    {
                        continue;
                    }

                    ModifierRecord record = target.GetUpgradeModAccessor(upgrade.ModRef()).modifierRecord;
                    foreach ((ValueModifier modifier, ModifierRecord.ModifierType type) in record.GetAllModifiersTyped())
                    {
                        ITooltipable reference = modifier.GetReference();
                        if (ReferenceEquals(reference, equipment)
                            || (reference is IHasGuid hasGuid && hasGuid.GetGuid() == equipment.GetGuid()))
                        {
                            return BigDoubleBridge.ToNew(modifier.adjustReal);
                        }
                    }
                }
            }

            return BigDouble.Zero;
        }
        public static void Repair(IntVariable equipment)
        {
            if (equipment == null)
            {
                return;
            }

            BigDouble level = BigDoubleBridge.ToNew(equipment.value);
            if (level <= 1)
            {
                return;
            }

            foreach (PersistentEffectBlock block in equipment.persistentEffectBlocks)
            {
                foreach (IPersistentEffectScript script in block.effectScripts)
                {
                    if (script is not UpgradeableObject.UpgradeEffectModifier upgrade || upgrade.modifier.type != ValueModifier.ValueModifierType.Raw)
                    {
                        continue;
                    }

                    UpgradeableObject target = upgrade.upgradeableObject;
                    if (target == null)
                    {
                        continue;
                    }

                    ModifierRecord record = target.GetUpgradeModAccessor(upgrade.ModRef()).modifierRecord;
                    foreach ((ValueModifier modifier, ModifierRecord.ModifierType type) in record.GetAllModifiersTyped().ToList())
                    {
                        ITooltipable reference = modifier.GetReference();
                        if (ReferenceEquals(reference, equipment)
                            || (reference is IHasGuid hasGuid && hasGuid.GetGuid() == equipment.GetGuid()))
                        {
                            record.Remove(modifier.GetGuid(), type);
                        }
                    }

                    ValueModifier bonus = ValueModifier.Raw(equipment.GetGuid(), BigDoubleBridge.ToOld(level * 0.1)).SetReference(equipment);
                    record.Add(bonus, ModifierRecord.ModifierType.Passive);
                }
            }
        }
    }

    [HarmonyPatch(typeof(GameManager), nameof(GameManager.InitializeGame))]
    internal static class EquipmentMastery_RepairModifiers
    {
        [HarmonyPostfix]
        [HarmonyPriority(Priority.Last)]
        private static void Postfix()
        {
            EquipmentMastery_Helpers.Repair(Player.GetTotalEquipmentMastery());
        }
    }

    [HarmonyPatch(typeof(EquipmentSO), nameof(EquipmentSO.Equip))]
    internal static class EquipmentSO_Equip
    {
        [HarmonyPrefix]
        private static bool Prefix(EquipmentSO __instance, int atLevel)
        {
            if (EquipmentSO_Helpers.ShouldSyncEquip())
            {
                EquipmentSO_Helpers.SetEquippedLevelRaw(__instance, atLevel);
            }
            return true;
        }
    }

    [HarmonyPatch(typeof(EquipmentSO), nameof(EquipmentSO.ApplyCost))]
    internal static class EquipmentSO_ApplyCost
    {
        [HarmonyPrefix]
        private static bool Prefix(EquipmentSO __instance)
        {
            BigDouble equipped = EquipmentSO_Helpers.GetEquippedLevel(__instance);
            __instance.usageCost
                .Multiply(__instance.CanUseEffectively() ? 1.0 : 2.0)
                .Multiply(BigDoubleBridge.ToOld(equipped))
                .PerformUsage(__instance.GetGuid());
            return false;
        }
    }

    [HarmonyPatch(typeof(EquipmentSO), nameof(EquipmentSO.GetCurrentScalingInfo))]
    internal static class EquipmentSO_GetCurrentScalingInfo
    {
        [HarmonyPrefix]
        private static bool Prefix(EquipmentSO __instance, ref ScalingInfo __result)
        {
            __result = ScalingInfo.Basic(
                BigDoubleBridge.ToOld(EquipmentSO_Helpers.GetLevelBig(__instance)),
                BigDoubleBridge.ToOld(EquipmentSO_Helpers.GetPowerBig(__instance)));
            return false;
        }
    }

    [HarmonyPatch(typeof(EquipmentSO), nameof(EquipmentSO.GetPower))]
    internal static class EquipmentSO_GetPower
    {
        [HarmonyPrefix]
        private static bool Prefix(EquipmentSO __instance, ref global::BigDouble __result)
        {
            __result = BigDoubleBridge.ToOld(
                EquipmentSO_Helpers.GetPowerBig(__instance));
            return false;
        }
    }



    [HarmonyPatch(typeof(EquipmentSO), "GetLeveledName")]
    internal static class EquipmentSO_GetLeveledName
    {
        [HarmonyPrefix]
        private static bool Prefix(EquipmentSO __instance, ref string __result)
        {
            BigDouble level = EquipmentSO_Helpers.GetEquippedLevel(__instance);
            if (!(level > 1))
            {
                __result = __instance.GetName();
                return false;
            }
            __result = __instance.GetName() + " " + Utils.Colorize(
                $"(+{Utils.BeautifyNumber(BigDoubleBridge.ToOld(level))})",
                GlobalVariables.GetEmphasisColor());
            return false;
        }
    }

    [HarmonyPatch(typeof(EquipmentSO), "GetLeveledDisplayType")]
    internal static class EquipmentSO_GetLeveledDisplayType
    {
        [HarmonyPrefix]
        private static bool Prefix(EquipmentSO __instance, ref string __result)
        {
            __result = "Lv "
                + Utils.BeautifyNumber(BigDoubleBridge.ToOld(
                    EquipmentSO_Helpers.GetEquippedLevel(__instance)))
                + " " + __instance.GetDisplayType();
            return false;
        }
    }

    [HarmonyPatch(typeof(EquipmentSO), "GetLeveledTooltipNodes")]
    internal static class EquipmentSO_GetLeveledTooltipNodes
    {
        [HarmonyPrefix]
        private static bool Prefix(EquipmentSO __instance, ref List<TooltipNode> __result)
        {
            List<TooltipNode> list = new();
            if (__instance.GetMaxLevel() > 1)
            {
                list.Add(__instance.instanceScaling.GetScalingNode(
                    __instance.GetInstanceRarity()));
            }
            if (__instance.discRarityLevel > 0)
            {
                list.Add(GlobalVariables.GetAttribute("EnhancementEquipment")
                    .CreateMultNode(__instance.discRarityLevel)
                    .SetTooltipable(__instance.GetEnhancementTooltip()));
            }
            list.AddRange(EffectBlock.GetAllTooltipNodes(
                __instance.equipEffects,
                __instance.CreateExecInfo(ScalingInfo.Basic(
                    BigDoubleBridge.ToOld(
                        EquipmentSO_Helpers.GetLevelBig(__instance)),
                    BigDoubleBridge.ToOld(
                        EquipmentSO_Helpers.GetPowerBig(__instance))))));
            __result = list;
            return false;
        }
    }

    [HarmonyPatch(typeof(EquipmentSO), nameof(EquipmentSO.CreateEquipTooltip))]
    internal static class EquipmentSO_CreateEquipTooltip
    {
        [HarmonyPrefix]
        private static bool Prefix(
            EquipmentSO __instance,
            EquipmentListVariable equippedItems,
            ref OverwriteTooltip __result)
        {
            __result = new OverwriteTooltip(__instance)
                .SetUpdateTooltipObservable(equippedItems.GetStackObservable())
                .SetDisplayType(() => "Lv " + Utils.BeautifyNumber(
                    BigDoubleBridge.ToOld(EquipmentSO_Helpers.GetEquippedLevel(__instance)))
                    + " " + __instance.GetDisplayType())
                .SetTooltipNodes(() => __instance.GetLeveledTooltipNodes(1))
                .SetRequirements(() => __instance.GetEquipRequirements(equippedItems));
            return false;
        }
    }
}
