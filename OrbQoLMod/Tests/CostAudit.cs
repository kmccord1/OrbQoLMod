using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using BepInEx;
using HarmonyLib;
using OrbQoLMod.CostModels;
using UnityEngine;

using OrbQoLMod.Helpers;

namespace OrbQoLMod.Tests
{
    internal static class CostAudit
    {
        public static readonly bool Enabled = Environment.GetCommandLineArgs()
            .Any(arg => string.Equals(arg, "-ooc-cost-audit", StringComparison.OrdinalIgnoreCase))
            || string.Equals(Environment.GetEnvironmentVariable("OOC_COST_AUDIT"), "1", StringComparison.Ordinal);

        private static readonly HashSet<string> Seen = new();

        public static void Log(string message)
        {
            if (!Enabled)
            {
                return;
            }

            ModLogger.Info("[CostAudit] " + message);
        }

        public static void Dump()
        {
            if (!Enabled)
            {
                return;
            }

            StringBuilder output = new();
            output.AppendLine("=== GLOBAL VALUES ===");
            DumpGlobalValues(output);
            output.AppendLine("=== EXPERIENCE RESOURCES ===");
            DumpResources(output);
            output.AppendLine("=== EXPERIENCE CONTAINERS ===");
            DumpContainers(output);
            ModLogger.Info("[CostAudit]\n" + output);
            CostModelTests.Run();
        }

        private static void DumpGlobalValues(StringBuilder output)
        {
            GlobalValues values = GlobalValues.instance;
            if (values == null)
            {
                output.AppendLine("GlobalValues.instance = null");
                return;
            }

            DumpList(output, "scalingStandard", values.scalingStandard);
            DumpList(output, "levelingXpStandard", values.levelingXpStandard);
            DumpList(output, "ritualWeightStandard", values.ritualWeightStandard);
            DumpList(output, "structureStandard", values.structureStandard);
            DumpList(output, "spellCooldownStandard", values.spellCooldownStandard);
            DumpList(output, "spellCostStandard", values.spellCostStandard);
            DumpList(output, "spellDurationStandard", values.spellDurationStandard);
            DumpList(output, "spellLevelingStandard", values.spellLevelingStandard);
            DumpList(output, "upgradeStandard", values.upgradeStandard);
            DumpList(output, "alchemyExperienceModifier", values.alchemyExperienceModifier);
            DumpList(output, "alchemyLevelCostModifier", values.alchemyLevelCostModifier);
            DumpRef(output, "druidryRequiredXpPerLevel", values.druidryRequiredXpPerLevel);
            DumpRef(output, "masteryReqModPerLevel", values.masteryReqModPerLevel);
            DumpModifier(output, "timeRunesMasteryXpPerLevel", values.timeRunesMasteryXpPerLevel);
            output.AppendLine($"masteryReqBase={values.masteryReqBase}");
            output.AppendLine($"druidryRequiredXpToLevel={values.druidryRequiredXpToLevel}");
            output.AppendLine($"alchemyMasteryXpBase={values.alchemyMasteryXpBase}");
            output.AppendLine($"timeRunesMasteryXpBase={values.timeRunesMasteryXpBase}");
            output.AppendLine($"spellTypeXpPerMastery={values.spellTypeXpPerMastery}");
        }

        private static void DumpResources(StringBuilder output)
        {
            ResourceSO[] resources = Resources.FindObjectsOfTypeAll<ResourceSO>()
                .Distinct()
                .OrderBy(r => r.GetName())
                .ToArray();
            foreach (ResourceSO resource in resources)
            {
                if (resource == null || resource.maxQuantityLevelMods == null)
                {
                    continue;
                }

                ValueModifierList list = resource.maxQuantityLevelMods.GetValue();
                bool hasLevelMods = list?.modifiers != null && list.modifiers.Count > 0;
                if (!hasLevelMods && resource.resourceType != ResourceSO.ResourceType.Experience)
                {
                    continue;
                }

                output.AppendLine(
                    $"resource={resource.GetName()} type={resource.resourceType} appliedLevels={resource.appliedLevels} " +
                    $"maxBase={resource.maxQuantity.baseValue} maxValue={resource.maxQuantity.GetValue()} " +
                    $"hasLevelMods={hasLevelMods}");
                DumpList(output, "  maxQuantityLevelMods", resource.maxQuantityLevelMods);
                DumpRecordModifiers(output, resource.maxQuantity);
            }
        }

        private static void DumpContainers(StringBuilder output)
        {
            foreach (AdvancementSO advancement in Resources.FindObjectsOfTypeAll<AdvancementSO>().Distinct())
            {
                DumpContainer(output, "AdvancementSO", advancement.GetName(), advancement.baseRequiredXp,
                    advancement.xpPerLevel, advancement.xpContainer);
            }

            foreach (SpellTypeSO spellType in Resources.FindObjectsOfTypeAll<SpellTypeSO>().Distinct())
            {
                DumpContainer(output, "SpellTypeSO", spellType.GetName(), spellType.typeXpRequiredBase,
                    spellType.typeXpRequiredPerLevel, spellType.typeXpContainer);
            }

            foreach (AlchemyRecipeSO recipe in Resources.FindObjectsOfTypeAll<AlchemyRecipeSO>().Distinct())
            {
                DumpContainer(output, "AlchemyRecipeSO", recipe.GetName(), GlobalValues.instance?.alchemyMasteryXpBase ?? 0,
                    GlobalValues.instance?.alchemyExperienceModifier, recipe.experienceContainer);
            }

            foreach (EquipmentSO equipment in Resources.FindObjectsOfTypeAll<EquipmentSO>().Distinct())
            {
                DumpContainer(output, "EquipmentSO", equipment.GetName(), 120, null, equipment.experienceContainer);
            }

            foreach (HarvestElementSO harvest in Resources.FindObjectsOfTypeAll<HarvestElementSO>().Distinct())
            {
                DumpContainer(output, "HarvestElementSO", harvest.GetName(), harvest.requiredXpToLevel,
                    new ValueModifierList(harvest.requiredXpPerLevel), harvest.experienceContainer);
            }

            foreach (PlotNodeSO plot in Resources.FindObjectsOfTypeAll<PlotNodeSO>().Distinct())
            {
                DumpContainer(output, "PlotNodeSO", plot.GetName(),
                    GlobalValues.instance?.druidryRequiredXpToLevel ?? 0,
                    GlobalValues.instance?.druidryRequiredXpPerLevel, plot.experienceContainer);
            }

            foreach (SpellRecipeSO spell in Resources.FindObjectsOfTypeAll<SpellRecipeSO>().Distinct())
            {
                DumpContainer(output, "SpellRecipeSO", spell.GetName(),
                    GlobalValues.instance?.masteryReqBase ?? 0,
                    GlobalValues.instance?.masteryReqModPerLevel, spell.masteryXpContainer);
            }

            foreach (TimeRuneSO rune in Resources.FindObjectsOfTypeAll<TimeRuneSO>().Distinct())
            {
                DumpContainer(output, "TimeRuneSO", rune.GetName(),
                    GlobalValues.instance?.timeRunesMasteryXpBase ?? 0,
                    GlobalValues.instance != null
                        ? new ValueModifierList(GlobalValues.instance.timeRunesMasteryXpPerLevel)
                        : null,
                    rune.xpContainer);
            }
        }

        private static void DumpContainer(
            StringBuilder output, string ownerType, string ownerName, double baseValue,
            object listSource, ExperienceContainer container)
        {
            if (container == null)
            {
                output.AppendLine($"{ownerType} {ownerName}: container=null");
                return;
            }

            output.AppendLine(
                $"{ownerType} {ownerName}: base={container.requiredXpBase} listMode={container.listMode} " +
                $"level={container.currentLevel} xp={container.experience} scaling={container.perLevelScaling} " +
                $"custom={container.modifyReqFunc != null} ownBase={baseValue}");
            DumpList(output, "  listRef", listSource);

            if (container.listMode)
            {
                output.AppendLine("  containerList:");
                DumpList(output, "    list", container.requiredXpPerLevelList);
            }
            else
            {
                DumpModifier(output, "  containerSingle", container.requiredXpPerLevel);
            }
        }

        private static void DumpList(StringBuilder output, string label, object listSource)
        {
            switch (listSource)
            {
                case null:
                    output.AppendLine($"{label}=null");
                    return;
                case ModifierListRef listRef:
                    DumpList(output, label, listRef);
                    return;
                case ModifierListVariable variable:
                    DumpList(output, label, variable);
                    return;
                case ValueModifierList list:
                    DumpList(output, label, list);
                    return;
                default:
                    output.AppendLine($"{label}=unsupported({listSource.GetType().Name})");
                    return;
            }
        }

        private static void DumpList(StringBuilder output, string label, ModifierListRef listRef)
        {
            if (listRef == null)
            {
                output.AppendLine($"{label}=null");
                return;
            }

            DumpList(output, label, listRef.GetValue());
        }

        private static void DumpList(StringBuilder output, string label, ModifierListVariable variable)
        {
            if (variable == null)
            {
                output.AppendLine($"{label}=null");
                return;
            }

            DumpList(output, label, variable.value);
        }

        private static void DumpList(StringBuilder output, string label, ValueModifierList list)
        {
            if (list == null)
            {
                output.AppendLine($"{label}=null");
                return;
            }

            string prefix = $"{label} mods=[";
            output.Append(prefix);
            for (int i = 0; i < list.modifiers.Count; i++)
            {
                if (i > 0)
                {
                    output.Append(", ");
                }
                output.Append(FormatModifier(list.modifiers[i]));
            }

            output.Append("] exp=[");
            for (int i = 0; i < list.exponents.Count; i++)
            {
                if (i > 0)
                {
                    output.Append(", ");
                }
                output.Append(FormatModifier(list.exponents[i]));
            }

            output.AppendLine("]");
        }

        private static void DumpRef(StringBuilder output, string label, ModifierListRef listRef)
        {
            if (listRef == null)
            {
                output.AppendLine($"{label}=null");
                return;
            }

            DumpList(output, label, listRef.GetValue());
        }

        private static void DumpModifier(StringBuilder output, string label, ValueModifier modifier)
        {
            output.AppendLine($"{label}={FormatModifier(modifier)}");
        }

        private static void DumpRecordModifiers(StringBuilder output, ValueModifierRecord record)
        {
            StringBuilder line = new("  maxRecord=[");
            bool first = true;
            foreach ((ValueModifier modifier, ModifierRecord.ModifierType type) in record.GetAllModifiersTyped())
            {
                if (!first)
                {
                    line.Append(", ");
                }
                first = false;
                line.Append(type).Append(':').Append(FormatModifier(modifier));
            }

            line.Append(']');
            output.AppendLine(line.ToString());
        }

        private static string FormatModifier(ValueModifier modifier)
        {
            return $"{modifier.type}(real={modifier.adjustReal},raw={modifier.adjust},order={modifier.order},id={modifier.GetGuid()})";
        }

        [HarmonyPatch(typeof(GameManager), nameof(GameManager.InitializeGame))]
        private static class GameManager_InitializeGame_CostAudit
        {
            [HarmonyPostfix]
            [HarmonyPriority(Priority.Last)]
            private static void Postfix()
            {
                Dump();
            }
        }
    }
}


