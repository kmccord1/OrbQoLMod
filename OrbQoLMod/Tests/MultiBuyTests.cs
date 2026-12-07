using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Newtonsoft.Json.Linq;
using OrbQoLMod.CostModels;
using OrbQoLMod.Patches;
using Requirements;
using Stacked;
using TMPro;
using UnityEngine;

using OrbQoLMod.Helpers;

namespace OrbQoLMod.Tests
{
    using BigDouble = BreakEternity.BigDouble;

    internal static class MultiBuyTests
    {
        public static readonly bool Enabled = Environment.GetCommandLineArgs()
            .Any(arg => string.Equals(arg, "-ooc-multibuy-test", StringComparison.OrdinalIgnoreCase))
            || string.Equals(Environment.GetEnvironmentVariable("OOC_MULTIBUY_TEST"), "1", StringComparison.Ordinal);

        private static readonly bool StructureOnly = string.Equals(
            Environment.GetEnvironmentVariable("OOC_MULTIBUY_STRUCTURE"), "1", StringComparison.Ordinal);
        private static readonly bool UpgradeOnly = string.Equals(
            Environment.GetEnvironmentVariable("OOC_MULTIBUY_UPGRADE"), "1", StringComparison.Ordinal);
        private static readonly bool AccuracyOnly = string.Equals(
            Environment.GetEnvironmentVariable("OOC_MULTIBUY_ACCURACY"), "1", StringComparison.Ordinal);
        private static readonly bool ResearchOnly = string.Equals(
            Environment.GetEnvironmentVariable("OOC_MULTIBUY_RESEARCH"), "1", StringComparison.Ordinal);
        private static readonly bool ResearchSidecarOnly = string.Equals(
            Environment.GetEnvironmentVariable("OOC_MULTIBUY_SIDECAR"), "1", StringComparison.Ordinal);
        private static readonly bool ResearchQueueOnly = string.Equals(
            Environment.GetEnvironmentVariable("OOC_MULTIBUY_QUEUE"), "1", StringComparison.Ordinal);
        private static readonly bool ResearchAuditOnly = string.Equals(
            Environment.GetEnvironmentVariable("OOC_MULTIBUY_AUDIT"), "1", StringComparison.Ordinal);
        private static readonly bool SkipExtras = string.Equals(
            Environment.GetEnvironmentVariable("OOC_MULTIBUY_SKIP_EXTRAS"), "1", StringComparison.Ordinal);
        private static readonly bool ResearchQueueComplete = string.Equals(
            Environment.GetEnvironmentVariable("OOC_MULTIBUY_QUEUE_COMPLETE"), "1", StringComparison.Ordinal);
        private static readonly bool ResearchQueueCancel = string.Equals(
            Environment.GetEnvironmentVariable("OOC_MULTIBUY_QUEUE_CANCEL"), "1", StringComparison.Ordinal);

        private static int failures;
        private static int skips;
        private static long runStartedTimestamp;

        private static double ElapsedMs()
        {
            return (System.Diagnostics.Stopwatch.GetTimestamp() - runStartedTimestamp) * 1000.0
                / System.Diagnostics.Stopwatch.Frequency;
        }

        private static void RunStage(string name, Action action)
        {
            long started = System.Diagnostics.Stopwatch.GetTimestamp();
            try
            {
                action();
            }
            finally
            {
                double ms = (System.Diagnostics.Stopwatch.GetTimestamp() - started) * 1000.0
                    / System.Diagnostics.Stopwatch.Frequency;
                string line = $"[MultiBuyTest] stage {name} ms={ms:F1} total={ElapsedMs():F1}";
                Debug.Log(line);
                TestSaveMode.Log(line);
            }
        }

        [HarmonyPatch(typeof(GameManager), nameof(GameManager.InitializeGame))]
        private static class GameManager_InitializeGame_MultiBuyTests
        {
            [HarmonyPostfix]
            [HarmonyPriority(Priority.Last)]
            private static void Postfix()
            {
                if (Enabled)
                {
                    Run();
                }
            }
        }

        private sealed class ResourceSnapshot
        {
            public ResourceSO Resource;
            public global::BigDouble Quantity;
            public global::BigDouble LifetimeQuantity;
            public global::BigDouble MaxQuantity;
            public global::BigDouble Quality;
            public global::BigDouble DecayRatio;
            public global::BigDouble ReplenishRatio;
        }

        private static void Run()
        {
            runStartedTimestamp = System.Diagnostics.Stopwatch.GetTimestamp();
            MultiBuyTestLog.Enabled = true;
            MultiBuyTestLog.Reset();
            failures = 0;
            skips = 0;
            long captureStarted = System.Diagnostics.Stopwatch.GetTimestamp();
            List<ResourceSnapshot> resourceSnapshot = CaptureResources();
            string captureLine = $"[MultiBuyTest] stage capture-resources ms={(System.Diagnostics.Stopwatch.GetTimestamp() - captureStarted) * 1000.0 / System.Diagnostics.Stopwatch.Frequency:F1} total={ElapsedMs():F1}";
            Debug.Log(captureLine);
            TestSaveMode.Log(captureLine);
            Debug.Log("[MultiBuyTest] BEGIN");

            try
            {
                RunStage("resolve-math", TestResolveMath);
                RunStage("achievement-tier-math", TestAchievementTierMath);
                RunStage("achievement-tier-target", TestAchievementTierTarget);
                RunStage("achievement-strength-tooltip", TestAchievementStrengthTooltip);
                RunStage("achievement-extreme", TestAchievementExtremeTiers);
                RunStage("structure-cost-model", TestStructureCostModel);
                RunStage("structure-rank-sync", TestStructureRankAutoSync);
                RunStage("structure-rank-levelup", TestStructureRankLevelUpApplies);
                RunStage("structure-rank-tiny-effect", TestStructureRankTinyEffect);
                RunStage("structure-buy-max", TestStructureBuyMaxUnaffordable);
                RunStage("structure-one-shot-max", TestStructureOneShotMax);
                RunStage("structure-fast-cost-model", TestStructureFastCostModel);
                RunStage("build-time-format", TestBuildTimeFormatting);
                RunStage("bigdouble-layer-multiply", TestBigDoubleLayerMultiply);
                RunStage("cost-scaling-display", TestCostScalingDisplay);
                RunStage("tiny-number-format", TestTinyNumberFormatting);
                RunStage("scribe-profile", TestScribeProfile);
                RunStage("spell-time-format", TestSpellTimeFormatting);
                RunStage("upgrade-requirement-cap", TestUpgradeRequirementCap);
                RunStage("new-patches", TestNewPatchesInstalled);
                RunStage("research-cost-model", TestResearchCostModel);
                RunStage("time-advancement-sidecar", TestTimeAdvancementSidecar);
                RunStage("levelable-sidecars", TestLevelableSidecars);
                RunStage("bulk-max-affordable", TestBulkMaxAffordable);
                RunStage("investment-time-rune-xp", TestInvestmentTimeRuneBulkXp);
                RunStage("investment-time-rune-purchase", TestInvestmentTimeRunePurchasePath);
                if (ResearchAuditOnly)
                {
                    RunStage("research-scaling-audit", TestResearchScalingAudit);
                    RunStage("verify-records", VerifyRecords);
                    return;
                }
                if (ResearchQueueOnly)
                {
                    RunStage("research-queue-only", TestResearchQueueOnly);
                    RunStage("verify-records", VerifyRecords);
                    return;
                }
                if (ResearchSidecarOnly)
                {
                    RunStage("research-sidecar-only", TestResearchBigDoubleFields);
                    RunStage("verify-records", VerifyRecords);
                    return;
                }







                RunStage("orb-effect", TestOrbEffect);
                RunStage("research-real-save", TestResearchRealSave);
                if (ResearchOnly)
                {
                    RunStage("research-selections", TestResearch);
                    RunStage("inflate-resources", InflateResources);
                    RunStage("verify-records", VerifyRecords);
                    return;
                }
                RunStage("real-attribute-single", TestRealAttributeSingle);

                RunStage("accuracy", TestAccuracy);
                if (!SkipExtras)
                {
                    RunStage("research-scaling-accuracy", TestResearchScalingAccuracy);
                    RunStage("upgrade-cost-scaling", TestUpgradeCostScaling);
                    RunStage("research-bonus-levels", TestResearchBonusLevels);
                    RunStage("resource-advancement-caps", TestResourceAdvancementCaps);
                }
                RunStage("inflate-resources", InflateResources);
                if (AccuracyOnly)
                {
                    RunStage("verify-records", VerifyRecords);
                    return;
                }

                if (StructureOnly)
                {
                    RunStage("structures", TestStructures);
                    RunStage("verify-records", VerifyRecords);
                    return;
                }

                if (UpgradeOnly)
                {
                    RunStage("upgrades", TestUpgrades);
                    RunStage("upgrade-sidecar", TestUpgradeBigDoubleFields);
                    RunStage("verify-records", VerifyRecords);
                    return;
                }

                RunStage("alchemy", TestAlchemy);
                RunStage("consumables", TestConsumables);
                RunStage("equipment", TestEquipment);
                RunStage("research-selections", TestResearch);
                RunStage("structures", TestStructures);
                RunStage("upgrades", TestUpgrades);
                RunStage("upgrade-sidecar", TestUpgradeBigDoubleFields);
                RunStage("queue-caps", TestQueueCaps);
                RunStage("queue-percent-basis", TestQueuePercentBasis);
                RunStage("queue-batching", TestQueueBatching);
                RunStage("queue-big", TestQueueBig);
                RunStage("structure-bigdouble-fields", TestStructureBigDoubleFields);
                RunStage("structure-layer-amounts", TestStructureLayerAmounts);
                RunStage("parallel-queue", TestParallelQueue);
                RunStage("echo-power-averages", TestEchoPowerAverages);
                RunStage("echo-power-single-items", TestEchoPowerSingleItems);
                RunStage("crafting-automation", TestCraftingAutomation);
                RunStage("glyphs", TestGlyphs);
                RunStage("harvest", TestHarvest);
                RunStage("plots", TestPlots);
                RunStage("empty-plot-serialization", TestEmptyPlotSerialization);
                RunStage("timer-bulk", TestTimerBulk);
                RunStage("selector-sidecar", TestNumberVariableSelector);
                RunStage("real-attribute-buy-max", TestRealAttributeBuyMax);
                RunStage("structure-big-gains", TestStructureBigGains);
                RunStage("advancement-big", TestAdvancementBigGain);
                RunStage("rating-bigdouble", TestRatingBigDouble);
                RunStage("sliders", TestSliders);
                RunStage("toggle-labels", TestToggleLabels);
                RunStage("world-reset-sidecars", TestWorldResetSidecars);
                RunStage("achievement-unlock", TestAchievementUnlock);
                RunStage("achievement-research-target", TestAchievementResearchTarget);
                RunStage("verify-records", VerifyRecords);
            }
            catch (Exception exception)
            {
                Fail("unhandled " + exception);
            }
            finally
            {
                long restoreStarted = System.Diagnostics.Stopwatch.GetTimestamp();
                RestoreResources(resourceSnapshot);
                double restoreMs = (System.Diagnostics.Stopwatch.GetTimestamp() - restoreStarted) * 1000.0
                    / System.Diagnostics.Stopwatch.Frequency;
                string restoreLine = $"[MultiBuyTest] stage restore-resources ms={restoreMs:F1} total={ElapsedMs():F1}";
                Debug.Log(restoreLine);
                TestSaveMode.Log(restoreLine);
                string doneLine = $"[MultiBuyTest] DONE failures={failures} skips={skips} records={MultiBuyTestLog.Entries.Count} totalMs={ElapsedMs():F1}";
                Debug.Log(doneLine);
                TestSaveMode.Log(doneLine);
            }
        }

        private static string DescribeMod(ValueModifier modifier)
        {
            return (object)modifier == null || modifier.IsEmpty()
                ? "empty"
                : modifier.type + ":" + modifier.GetRealAdjust();
        }

        private static string DescribeMods(ValueModifierList list)
        {
            if (list == null)
            {
                return "null";
            }
            return "mods[" + string.Join("|", list.ComputeModifiers()
                .Where(modifier => (object)modifier != null && !modifier.IsEmpty())
                .Select(DescribeMod)) + "] exponents[" + string.Join("|", (list.exponents ?? new List<ValueModifier>())
                .Where(modifier => (object)modifier != null && !modifier.IsEmpty())
                .Select(DescribeMod)) + "]";
        }

        private static bool ContainsText(List<TooltipNode> nodes, string text)
        {
            if (nodes == null)
            {
                return false;
            }
            foreach (TooltipNode node in nodes)
            {
                if (node == null)
                {
                    continue;
                }
                if (node.text == text || ContainsText(node.children, text))
                {
                    return true;
                }
            }
            return false;
        }

        private static bool ContainsTextPart(List<TooltipNode> nodes, string text)
        {
            if (nodes == null)
            {
                return false;
            }
            foreach (TooltipNode node in nodes)
            {
                if (node == null)
                {
                    continue;
                }
                if (node.text != null && node.text.Contains(text))
                {
                    return true;
                }
                if (ContainsTextPart(node.children, text))
                {
                    return true;
                }
            }
            return false;
        }

        private static void CheckCostsEqual(
            ResourceCostList expected, ResourceCostList actual, string label)
        {
            Dictionary<ResourceSO, BigDouble> expectedValues = SumCosts(expected);
            Dictionary<ResourceSO, BigDouble> actualValues = SumCosts(actual);
            foreach (ResourceSO resource in expectedValues.Keys
                .Union(actualValues.Keys)
                .Where(resource => resource != null))
            {
                BigDouble expectedValue = expectedValues.TryGetValue(resource, out BigDouble e)
                    ? e
                    : BigDouble.Zero;
                BigDouble actualValue = actualValues.TryGetValue(resource, out BigDouble a)
                    ? a
                    : BigDouble.Zero;
                if (expectedValue == 0 && actualValue == 0)
                {
                    continue;
                }
                BigDouble ratio = expectedValue > 0 ? actualValue / expectedValue : BigDouble.Zero;
                Check(ratio > 0.999999 && ratio < 1.000001,
                    $"{label} cost mismatch resource={resource.GetName()} expected={expectedValue} actual={actualValue}");
            }
        }

        private static Dictionary<ResourceSO, BigDouble> SumCosts(ResourceCostList cost)
        {
            Dictionary<ResourceSO, BigDouble> result = new Dictionary<ResourceSO, BigDouble>();
            if (cost?.costs == null)
            {
                return result;
            }
            foreach (ResourceTuple tuple in cost.costs)
            {
                if (tuple.resource == null)
                {
                    continue;
                }
                BigDouble value = BigDoubleBridge.ToNew(tuple.GetValue());
                result[tuple.resource] = result.TryGetValue(tuple.resource, out BigDouble current)
                    ? current + value
                    : value;
            }
            return result;
        }

        private static int FindLargestRequirementLevel(
            LeveledValue value, BigDouble target, int maxSearch, bool rounded = false)
        {
            int level = 0;
            while (level < maxSearch)
            {
                BigDouble next = value.AtLevel(level + 1);
                if (rounded)
                {
                    next = next.round();
                }
                if (!(next <= target))
                {
                    break;
                }
                level++;
            }
            return level;
        }

        private static void TestAchievementTierMath()
        {
            ValueModifier.ValueModifierType[] perTypes =
            {
                ValueModifier.ValueModifierType.Raw,
                ValueModifier.ValueModifierType.MultiDiminishing,
                ValueModifier.ValueModifierType.MultiStacking,
            };
            double[] perAdjusts = { 2.0, 4.0, 3.0 };
            ValueModifier.ValueModifierType[] modTypes =
            {
                ValueModifier.ValueModifierType.Raw,
                ValueModifier.ValueModifierType.Raw,
                ValueModifier.ValueModifierType.MultiDiminishing,
                ValueModifier.ValueModifierType.MultiStacking,
            };
            double[] modAdjusts = { 0.0, 1.0, 2.75, 2.0 };

            for (int p = 0; p < perTypes.Length; p++)
            {
                for (int m = 0; m < modTypes.Length; m++)
                {
                    LeveledValue value = new LeveledValue
                    {
                        baseValue = 10,
                        perLevel = new ValueModifier(perAdjusts[p], perTypes[p]),
                        modPerLevel = new ValueModifier(modAdjusts[m], modTypes[m])
                    };
                    string label = $"per={perTypes[p]}:{perAdjusts[p]} mod={modTypes[m]}:{modAdjusts[m]}";
                    foreach (int level in new[] { 0, 1, 2, 3, 5, 10, 25, 50, 100, 250, 500 })
                    {
                        BigDouble target = value.AtLevel(level);
                        int expected = FindLargestRequirementLevel(value, target, 20000);
                        BigDouble inverse = AchievementTierModel.MaxLevel(value, target);
                        int model = inverse >= int.MaxValue ? int.MaxValue : inverse.floor().ToInt();
                        if (expected >= 20000)
                        {
                            Check(model >= expected, $"{label} level={level} model={model} expected={expected}");
                        }
                        else
                        {
                            Check(model == expected,
                                $"{label} level={level} model={model} expected={expected}");
                            Check(BigDoubleBridge.ToNew(value.AtLevel(model)) <= target,
                                $"{label} level={level} model requirement above target");
                            Check(BigDoubleBridge.ToNew(value.AtLevel(model + 1)) > target,
                                $"{label} level={level} model {model} not maximal");
                        }
                    }
                }
            }

            LeveledValue exponentValue = new LeveledValue
            {
                baseValue = 10,
                perLevel = new ValueModifier(2.0, ValueModifier.ValueModifierType.Exponent),
                modPerLevel = ValueModifier.Raw(0)
            };
            for (int level = 0; level <= 8; level++)
            {
                BigDouble target = exponentValue.AtLevel(level);
                BigDouble inverse = AchievementTierModel.MaxLevel(exponentValue, target);
                int model = inverse.floor().ToInt();
                Check(model == level, $"exponent level={level} model={model}");
            }

            NumberVariable strength = Resources.FindObjectsOfTypeAll<NumberVariable>()
                .FirstOrDefault(x => x != null && x.GetName() == "AchievementStrength");
            if (strength != null)
            {
                BigDouble target = BigDoubleBridge.ToNew((global::BigDouble)strength);
                LeveledValue value = new LeveledValue
                {
                    baseValue = Math.Max(1e-9, target.ToDouble() / 1e6),
                    perLevel = ValueModifier.Raw(2),
                    modPerLevel = ValueModifier.Raw(1)
                };
                NumberRequirement requirement = new NumberRequirement
                {
                    item = strength,
                    reqType = NumberRequirementType.Value,
                    value = value
                };
                int expected = FindLargestRequirementLevel(value, target, 200000);
                int model = AchievementSO_Helpers.GetMaxLevelForCondition(requirement, int.MaxValue - 1, 0);
                Check(model == expected, $"number requirement model={model} expected={expected}");
            }

            ResourceSO orbPoints = Resources.FindObjectsOfTypeAll<ResourceSO>()
                .FirstOrDefault(x => x != null && x.GetName() == "PointsOrb");
            if (orbPoints != null)
            {
                BigDouble target = BigDoubleBridge.ToNew((global::BigDouble)orbPoints.maxQuantity);
                LeveledValue value = new LeveledValue
                {
                    baseValue = Math.Max(1e-9, target.ToDouble() / 1e6),
                    perLevel = ValueModifier.Diminishing(4),
                    modPerLevel = ValueModifier.Diminishing(2.75)
                };
                ResourceRequirement requirement = new ResourceRequirement
                {
                    item = orbPoints,
                    reqType = ResourceRequirementType.MaxQuantity,
                    value = value
                };
                int expected = FindLargestRequirementLevel(value, target, 200000);
                int model = AchievementSO_Helpers.GetMaxLevelForCondition(requirement, int.MaxValue - 1, 0);
                Check(model == expected, $"resource requirement model={model} expected={expected}");
            }

            ResearchSO research = Resources.FindObjectsOfTypeAll<ResearchSO>()
                .FirstOrDefault(x => x != null && x.GetName() == "AscendExpansion");
            if (research != null)
            {
                BigDouble target = research.GetLevel();
                LeveledValue value = new LeveledValue
                {
                    baseValue = 4,
                    perLevel = ValueModifier.Raw(5),
                    modPerLevel = ValueModifier.Raw(1)
                };
                ResearchRequirement requirement = new ResearchRequirement
                {
                    item = research,
                    reqType = UpgradeRequirementType.AtLeast,
                    value = value
                };
                int expected = FindLargestRequirementLevel(value, target, 200000, rounded: true);
                int model = AchievementSO_Helpers.GetMaxLevelForCondition(requirement, int.MaxValue - 1, 0);
                Check(model == expected, $"research requirement model={model} expected={expected}");
            }

            foreach (AchievementSO achievement in Resources.FindObjectsOfTypeAll<AchievementSO>()
                .Where(x => x != null && x.goal != null))
            {
                BigDouble current = AchievementSO_LevelHelpers.GetLevel(achievement);
                if (!AchievementSO_Helpers.IsCompleteAt(achievement, current))
                {
                    continue;
                }

                BigDouble model = AchievementSO_Helpers.GetMaxUnlockLevelBig(achievement);
                if (BigDouble.IsInfinity(model))
                {
                    Check(AchievementSO_Helpers.IsCompleteAt(achievement, current),
                        $"achievement={achievement.GetName()} infinite model is not complete");
                    continue;
                }
                BigDouble cap = achievement.maxLevels > 0
                    ? achievement.maxLevels
                    : BigDouble.Max(model, int.MaxValue - 1);
                BigDouble low = current;
                BigDouble high = cap;
                while (high - low > 1)
                {
                    BigDouble mid = low + ((high - low) / 2).floor();
                    if (AchievementSO_Helpers.IsCompleteAt(achievement, mid))
                    {
                        low = mid;
                    }
                    else
                    {
                        high = mid;
                    }
                }
                BigDouble target = BigDouble.Min(low + 1, cap);
                Check(model == target,
                    $"achievement={achievement.GetName()} model={model} target={target}");
                Check(model == 0 || AchievementSO_Helpers.IsCompleteAt(achievement, model - 1),
                    $"achievement={achievement.GetName()} last tier is not complete");
                if (model < cap)
                {
                    Check(!AchievementSO_Helpers.IsCompleteAt(achievement, model),
                        $"achievement={achievement.GetName()} overshot to {model}");
                }
            }

            AchievementSO specialist = Resources.FindObjectsOfTypeAll<AchievementSO>()
                .FirstOrDefault(x => x != null && x.GetName() == "Specialist");
            if (specialist != null && specialist.goal != null
                && specialist.goal.IsComplete(specialist.level)
                && AchievementSO_Helpers.GetMaxUnlockLevel(specialist) > specialist.level)
            {
                int beforeLevel = specialist.level;
                BigDouble beforeSpecialist = AchievementSO_LevelHelpers.GetTotalStrength(specialist);
                BigDouble beforeTotal = IntVariable_Helpers.GetValue(Player.GetAchievementLevel());
                try
                {
                    specialist.CheckUnlock();
                    int max = AchievementSO_Helpers.GetMaxUnlockLevel(specialist);
                    Check(max <= specialist.level,
                        $"specialist still needs a second fire level={specialist.level} next={max}");
                    BigDouble afterSpecialist = AchievementSO_LevelHelpers.GetTotalStrength(specialist);
                    BigDouble afterTotal = IntVariable_Helpers.GetValue(Player.GetAchievementLevel());
                    Check(specialist.level == max,
                        $"specialist jump level={specialist.level} max={max}");
                    Check(specialist.level == 0
                        || specialist.goal.IsComplete(specialist.level - 1),
                        "specialist did not finish the last completed tier");
                    BigDouble delta = afterSpecialist - beforeSpecialist;
                    BigDouble applied = afterTotal - beforeTotal;
                    Check(applied > 0, $"achievement strength delta not applied {applied}");
                    Check(applied / delta > 0.999 && applied / delta < 1.001,
                        $"achievement strength delta={applied} expected={delta}");
                    IntVariable strengthVariable = Player.GetAchievementLevel();
                    strengthVariable.SetValue(int.MaxValue);
                    Check(IntVariable_Helpers.GetValue(strengthVariable) == afterTotal,
                        "int variable sidecar did not preserve the large value");
                }
                finally
                {
                    specialist.level = beforeLevel;
                    specialist.ApplyEffects();
                }
            }
        }

        private static void TestBigDoubleLayerMultiply()
        {
            // Layer-2 values with negative magnitudes must stay consistent with
            // cmpabs ordering (they compare below every layer >= 0 value) and
            // must never produce NaN when combined with huge layer-2 values.
            BigDouble huge = BigDouble.fromComponents(1, 2, 26.9437614731136);
            BigDouble tiny = BigDouble.fromComponents(1, 2, -611875199891422);
            Check(huge > tiny, "layer ordering broke for negative magnitudes");
            BigDouble product = huge * tiny;
            Check(!BigDouble.IsNaN(product), "layer multiply produced NaN");
            Check(product <= huge,
                $"layer multiply escaped ordering product={product}");
        }

        private static void TestCostScalingDisplay()
        {
            ValueModifier half = new ValueModifier(
                BigDoubleBridge.ToOld(new BigDouble(0.5)),
                ValueModifier.ValueModifierType.MultiStacking);
            Check(half.ToStringValue(false) == "/2",
                $"half multiplier format broke: {half.ToStringValue(false)}");
            ValueModifier quarter = new ValueModifier(
                BigDoubleBridge.ToOld(new BigDouble(0.04)),
                ValueModifier.ValueModifierType.MultiStacking);
            Check(quarter.ToStringValue(false) == "/25",
                $"0.04 multiplier format broke: {quarter.ToStringValue(false)}");
            ValueModifier doubleModifier = new ValueModifier(
                BigDoubleBridge.ToOld(new BigDouble(2)),
                ValueModifier.ValueModifierType.MultiStacking);
            Check(doubleModifier.ToStringValue(false) == "x2",
                $"x2 multiplier format broke: {doubleModifier.ToStringValue(false)}");

            string tiny = UpgradeableObject_Helpers.FormatCostScalingValue(
                BigDoubleBridge.ToOld(BigDouble.Pow(10, -100)));
            Check(tiny == "x1 + e-100",
                $"cost scaling tiny format broke: {tiny}");
            string minuscule = UpgradeableObject_Helpers.FormatCostScalingValue(
                BigDoubleBridge.ToOld(BigDouble.Pow(10, -300)));
            Check(minuscule != null && minuscule.StartsWith("x1 + "),
                $"cost scaling minuscule format broke: {minuscule}");
            string plain = UpgradeableObject_Helpers.FormatCostScalingValue(
                new global::BigDouble(2));
            Check(plain == null,
                $"cost scaling normal value should use the normal path but got {plain}");

            StructureSO structure = Resources.FindObjectsOfTypeAll<StructureSO>()
                .FirstOrDefault(x => x != null && x.structureType != null);
            if (structure == null)
            {
                Skip("cost scaling display target missing");
                return;
            }

            TooltipNode node = structure.GetModifierDisplayNode(
                new UpgradeableObject.ModifierReference(0, "CostScaling"));
            Check(node != null && !node.GetPlainText().Contains("--"),
                "cost scaling display has a doubled minus");

            List<TooltipNode> bonusNodes = structure.GetStatBonusNodes();
            string bonusText = string.Join(" || ",
                bonusNodes.Select(n => n.GetPlainText()));
            Check(bonusText.Contains(GlobalVariables.GetAttribute("CostScaling").GetName()),
                $"attribute popup lost its cost scaling line: {bonusText}");
            Check(!bonusText.Contains("--"),
                $"attribute popup cost scaling has a doubled minus: {bonusText}");
        }

        private static void TestSpellTimeFormatting()
        {
            Check(Spell_Helpers.FormatTime(new global::BigDouble(0.005)) == "200/s",
                "spell time 0.005s did not render as 200/s");
            BigDouble hugeRate = BigDouble.Pow(10, 99500000);
            string expected = Utils.BeautifyNumber(
                BigDoubleBridge.ToOld(hugeRate)) + "/s";
            string actual = Spell_Helpers.FormatTime(
                BigDoubleBridge.ToOld(BigDouble.One / hugeRate));
            Check(actual == expected,
                $"huge spell rate formatted={actual} expected={expected}");
        }

        private static void TestUpgradeRequirementCap()
        {
            UpgradeSO upgrade = Resources.FindObjectsOfTypeAll<UpgradeSO>()
                .FirstOrDefault(x => x != null
                    && x.prerequisitesPerLevel != null
                    && x.prerequisitesPerLevel.prerequisites.Count > 0);
            if (upgrade == null)
            {
                Skip("upgrade requirement target missing");
                return;
            }

            BigDouble start = UpgradeSO_LevelHelpers.GetLevel(upgrade);
            BigDouble capped = UpgradeSO_Helpers.GetMaxWithinLevelRequirements(
                upgrade, start, 1000);
            Check(capped <= 1000,
                $"upgrade requirement cap exceeded cap={capped}");
            if (start <= int.MaxValue
                && !upgrade.HasMetLevelRequirementsAt(start.ToInt()))
            {
                Check(capped == 0,
                    $"upgrade requirement cap ignored at unmet level cap={capped}");
            }
        }

        private static void TestAchievementStrengthTooltip()
        {
            AchievementSO achievement = AchievementSO.All
                .FirstOrDefault(a => a != null
                    && (AchievementSO_LevelHelpers.GetTotalStrength(a) > int.MaxValue
                        || AchievementSO_LevelHelpers.GetNextStrength(a) > int.MaxValue));
            if (achievement == null)
            {
                Skip("achievement strength tooltip target missing");
                return;
            }

            string expectedTotal = "+" + Utils.BeautifyNumber(BigDoubleBridge.ToOld(
                AchievementSO_LevelHelpers.GetTotalStrength(achievement)));
            string expectedNext = "+" + Utils.BeautifyNumber(BigDoubleBridge.ToOld(
                AchievementSO_LevelHelpers.GetNextStrength(achievement)));
            string main = string.Join("|", achievement.GetTooltipNodes()
                .Select(node => node.GetPlainText()));
            string alt = string.Join("|", achievement.GetAltTooltipNodes()
                .Select(node => node.GetPlainText()));
            Check(!main.Contains("+2147483647") && !alt.Contains("+2147483647"),
                $"achievement strength tooltip stayed clamped main={main} alt={alt}");
            Check(main.Contains(expectedNext) || alt.Contains(expectedTotal),
                $"achievement strength tooltip missing formatted value expectedNext={expectedNext} expectedTotal={expectedTotal} main={main} alt={alt}");
        }

        private static void TestAchievementTierTarget()
        {
            IntVariable strength = ScriptableObject.CreateInstance<IntVariable>();
            AchievementSO achievement = ScriptableObject.CreateInstance<AchievementSO>();
            try
            {
                strength.value = new ValueModifierRecord(0.0);
                LeveledValue value = new LeveledValue
                {
                    baseValue = 1,
                    perLevel = ValueModifier.Stacking(9),
                    modPerLevel = ValueModifier.Raw(0)
                };
                NumberRequirement requirement = new NumberRequirement
                {
                    item = strength,
                    reqType = NumberRequirementType.Value,
                    value = value
                };
                ChallengeCondition condition = new ChallengeCondition
                {
                    prerequisites = new Prerequisites.Container(
                        new List<IRequirementCondition> { requirement })
                };
                achievement.maxLevels = 1000;
                achievement.level = 0;
                achievement.goal = new AchievementSO.AchievementGoal();
                AccessTools.Field(typeof(AchievementSO.AchievementGoal), "condition")
                    .SetValue(achievement.goal, condition);

                IntVariable_Helpers.SetValue(strength, 500000);
                Check(achievement.goal.IsComplete(5)
                    && !achievement.goal.IsComplete(6),
                    "synthetic achievement requirement tiers are wrong");
                int target = AchievementSO_Helpers.GetMaxUnlockLevel(achievement);
                Check(target == 6,
                    $"achievement unlock target={target} expected=6");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(achievement);
                UnityEngine.Object.DestroyImmediate(strength);
            }
        }

        private static void TestAchievementExtremeTiers()
        {
            (string Name, BigDouble Value)[] targets =
            {
                ("1e10", BigDouble.fromMantissaExponent(1, 10)),
                ("1e1000", BigDouble.fromComponents(1, 1, 1000)),
                ("eee1000", BigDouble.fromComponents(1, 3, 1000)),
                ("F100", BigDouble.fromComponents(1, 100, 1)),
                ("F1e308", BigDouble.fromComponents(1, 1e308, 1)),
            };
            int cap = int.MaxValue - 1;
            IntVariable strength = ScriptableObject.CreateInstance<IntVariable>();
            strength.value = new ValueModifierRecord(0.0);
            try
            {
                LeveledValue value = new LeveledValue
                {
                    baseValue = 1,
                    perLevel = new ValueModifier(10, ValueModifier.ValueModifierType.MultiStacking),
                    modPerLevel = ValueModifier.Raw(0)
                };
                NumberRequirement requirement = new NumberRequirement
                {
                    item = strength,
                    reqType = NumberRequirementType.Value,
                    value = value
                };

                foreach ((string name, BigDouble target) in targets)
                {
                    IntVariable_Helpers.SetValue(strength, target);
                    long started = System.Diagnostics.Stopwatch.GetTimestamp();
                    int max = AchievementSO_Helpers.GetMaxLevelForCondition(
                        requirement, cap, 0);
                    double elapsedMs = (System.Diagnostics.Stopwatch.GetTimestamp() - started)
                        * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
                    Check(elapsedMs < 250.0,
                        $"achievement extreme {name} slow ms={elapsedMs:F3}");
                    Check(BigDoubleBridge.ToNew(value.AtLevel(max)) <= target,
                        $"achievement extreme {name} max={max} requirement above target");
                    if (max < cap)
                    {
                        Check(BigDoubleBridge.ToNew(value.AtLevel(max + 1)) > target,
                            $"achievement extreme {name} max={max} not maximal");
                    }
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(strength);
            }

            AchievementSO bounty = Resources.FindObjectsOfTypeAll<AchievementSO>()
                .FirstOrDefault(x => x != null && x.GetName() == "Bounty Board");
            if (bounty != null)
            {
                int bountyCap = bounty.maxLevels > 0 ? bounty.maxLevels : cap;
                int max = AchievementSO_Helpers.GetMaxUnlockLevel(bounty);
                Check(max <= bountyCap,
                    $"bounty extreme max={max} exceeded cap={bountyCap}");
                if (max < bountyCap && bounty.goal.IsComplete(max))
                {
                    Check(!bounty.goal.IsComplete(max + 1),
                        $"bounty extreme max={max} not maximal");
                }
            }

            AchievementSO specialist = Resources.FindObjectsOfTypeAll<AchievementSO>()
                .FirstOrDefault(x => x != null && x.GetName() == "Specialist");
            ResourceSO points = Resources.FindObjectsOfTypeAll<ResourceSO>()
                .FirstOrDefault(x => x != null && x.GetName() == "PointsOrb");
            if (specialist != null && points != null)
            {
                Guid guid = Guid.NewGuid();
                BigDouble beforeLevel = AchievementSO_LevelHelpers.GetLevel(specialist);
                BigDouble beforeTotal = IntVariable_Helpers.GetValue(Player.GetAchievementLevel());
                points.maxQuantity.Add(ValueModifier.Raw(
                    guid, BigDoubleBridge.ToOld(BigDouble.fromComponents(1, 100, 1))));
                try
                {
                    Check(AchievementSO_Helpers.IsCompleteAt(
                            specialist, beforeLevel),
                        "specialist extreme target did not complete the goal");
                    BigDouble expected = AchievementSO_Helpers.GetMaxUnlockLevelBig(specialist);
                    Check(expected > int.MaxValue,
                        $"specialist extreme max={expected}");
                    long started = System.Diagnostics.Stopwatch.GetTimestamp();
                    specialist.CheckUnlock();
                    double elapsedMs = (System.Diagnostics.Stopwatch.GetTimestamp() - started)
                        * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
                    Check(AchievementSO_LevelHelpers.GetLevel(specialist) == expected,
                        $"specialist extreme jump={AchievementSO_LevelHelpers.GetLevel(specialist)} expected={expected}");
                    Check(AchievementSO_Helpers.IsCompleteAt(
                            specialist, AchievementSO_LevelHelpers.GetLevel(specialist)),
                        "specialist extreme jump not complete");
                    Check(elapsedMs < 2000.0,
                        $"specialist extreme jump slow ms={elapsedMs:F3}");
                    Check(IntVariable_Helpers.GetValue(Player.GetAchievementLevel()) > beforeTotal,
                        "specialist extreme strength not applied");
                    string oldTotal = "+" + specialist.GetTotalAchievementStrength();
                    string oldNext = "+" + specialist.GetNextAchievementStrength();
                    Check(!ContainsText(specialist.GetAltTooltipNodes(), oldTotal),
                        "achievement total strength tooltip was not upgraded");
                    Check(!ContainsText(specialist.GetTooltipNodes(), oldNext),
                        "achievement next strength tooltip was not upgraded");
                    string formattedTier = Utils.BeautifyNumber(BigDoubleBridge.ToOld(
                        AchievementSO_LevelHelpers.GetLevel(specialist)));
                    Check(ContainsTextPart(specialist.GetTooltipNodes(), formattedTier),
                        $"achievement tier tooltip not formatted level={formattedTier}");
                }
                finally
                {
                    points.maxQuantity.Remove(guid);
                    AchievementSO_LevelHelpers.SetLevel(specialist, beforeLevel);
                    specialist.ApplyEffects();
                    IntVariable_Helpers.SetValue(
                        Player.GetAchievementLevel(), beforeTotal);
                }
            }
        }

        private static void TestStructureCostModel()
        {
            StructureSO structure = Resources.FindObjectsOfTypeAll<StructureSO>()
                .FirstOrDefault(x => x != null
                    && x.structureType != null
                    && x.baseCost != null
                    && x.baseCost.costs.Count > 0
                    && x.GetName() == "Wisdom")
                ?? Resources.FindObjectsOfTypeAll<StructureSO>()
                    .FirstOrDefault(x => x != null
                        && x.structureType != null
                        && x.baseCost != null
                        && x.baseCost.costs.Count > 0);
            if (structure == null)
            {
                Skip("structure cost target missing");
                return;
            }

            BigDouble originalQuantity = StructureSO_LevelHelpers.GetQuantity(structure);
            BigDouble originalQueued = StructureSO_LevelHelpers.GetQueuedQuantity(structure);
            int rankSize = structure.structureType.overrideRankDefault
                ? Math.Max(1, structure.structureType.overrideRank)
                : Math.Max(1, GlobalValues.instance.structureLevelsPerRank);
            try
            {
                foreach (int start in new[]
                {
                    0, 1, rankSize - 1, rankSize, rankSize + 1,
                    rankSize * 2 + 3, rankSize * 10 + 7, rankSize * 100 + 11
                })
                {
                    if (start < 0)
                    {
                        continue;
                    }
                    StructureSO_LevelHelpers.SetQuantity(structure, start);
                    StructureSO_LevelHelpers.SetQueuedQuantity(structure, BigDouble.Zero);
                    structure.ApplyRankCostMods();

                    ResourceCostList gameNext = structure.GetNextCost();
                    ResourceCostList modelNext = StructureSO_Helpers.GetNextCostAt(structure, start);
                    CheckCostsEqual(gameNext, modelNext, $"structure-next start={start}");

                    foreach (int count in new[] { 1, 2, 3, rankSize, rankSize + 3 })
                    {
                        if (count <= 0)
                        {
                            continue;
                        }
                        ResourceCostList batch = StructureSO_Helpers.GetBatchCost(structure, start, count);
                        ResourceCostList exact = new ResourceCostList();
                        for (int i = 0; i < count; i++)
                        {
                            exact = exact.Add(StructureSO_Helpers.GetNextCostAt(structure, start + i));
                        }
                        CheckCostsEqual(exact, batch,
                            $"structure-batch start={start} count={count} name={structure.GetName()}");
                    }
                }

                foreach (BigDouble highStart in new BigDouble[] { 1e10, 1e12, 1e14 })
                {
                    StructureSO_LevelHelpers.SetQuantity(structure, highStart);
                    StructureSO_LevelHelpers.SetQueuedQuantity(structure, BigDouble.Zero);
                    structure.ApplyRankCostMods();
                    int highCount = Math.Min(rankSize, 50);
                    ResourceCostList batch = StructureSO_Helpers.GetBatchCost(
                        structure, highStart, highCount);
                    ResourceCostList exact = new ResourceCostList();
                    for (int i = 0; i < highCount; i++)
                    {
                        exact = exact.Add(StructureSO_Helpers.GetNextCostAt(
                            structure, highStart + i));
                    }
                    CheckCostsEqual(exact, batch,
                        $"structure-high-batch start={highStart} name={structure.GetName()}");
                }
                Guid rankEffectGuid = Guid.NewGuid();
                structure.attributeRankEffectMod.Add(
                    ValueModifier.Raw(rankEffectGuid, 100));
                try
                {
                    StructureSO_LevelHelpers.SetQuantity(structure, rankSize * 2 + 3);
                    StructureSO_LevelHelpers.SetQueuedQuantity(structure, BigDouble.Zero);
                    structure.ApplyRankCostMods();
                    ResourceCostList batch = StructureSO_Helpers.GetBatchCost(
                        structure, rankSize * 2 + 3, rankSize);
                    ResourceCostList exact = new ResourceCostList();
                    for (int i = 0; i < rankSize; i++)
                    {
                        exact = exact.Add(StructureSO_Helpers.GetNextCostAt(
                            structure, rankSize * 2 + 3 + i));
                    }
                    CheckCostsEqual(exact, batch,
                        $"structure-rank-effect-batch name={structure.GetName()}");
                    CheckCostsEqual(
                        structure.GetNextCost(),
                        StructureSO_Helpers.GetNextCostAt(structure, rankSize * 2 + 3),
                        "structure-rank-effect-next");
                }
                finally
                {
                    structure.attributeRankEffectMod.Remove(rankEffectGuid);
                }
            }
            finally
            {
                StructureSO_LevelHelpers.SetQuantity(structure, originalQuantity);
                StructureSO_LevelHelpers.SetQueuedQuantity(structure, originalQueued);
                structure.ApplyRankCostMods();
            }
        }

        private static void TestStructureRankAutoSync()
        {
            StructureSO structure = Resources.FindObjectsOfTypeAll<StructureSO>()
                .FirstOrDefault(x => x != null
                    && x.structureType != null
                    && x.baseCost != null
                    && x.baseCost.costs.Count > 0);
            if (structure == null)
            {
                Skip("structure rank target missing");
                return;
            }

            BigDouble originalQuantity = StructureSO_LevelHelpers.GetQuantity(structure);
            BigDouble originalQueued = StructureSO_LevelHelpers.GetQueuedQuantity(structure);
            int rankSize = Math.Max(1, structure.structureType.overrideRankDefault
                ? structure.structureType.overrideRank
                : GlobalValues.instance.structureLevelsPerRank);
            AttributeSO rankAttr = GlobalVariables.GetStructureRankAttr();
            try
            {
                StructureSO_LevelHelpers.SetQueuedQuantity(structure, BigDouble.Zero);
                for (int ranks = 3; ranks <= 4; ranks++)
                {
                    BigDouble level = rankSize * ranks + 1;
                    StructureSO_LevelHelpers.SetQuantity(structure, level);

                    BigDouble applied = StructureSO_LevelHelpers.GetRanks(
                        structure, level);
                    Check(applied == ranks,
                        $"structure rank sync expected {ranks} got {applied}");

                    ValueModifier expectedCost = StructureSO_LevelHelpers
                        .CalculateCostModRank(structure, applied);
                    ValueModifier actualCost = structure.passiveCostMod
                        .GetAllModifiers()
                        .FirstOrDefault(modifier => (object)modifier.GetReference() == rankAttr);
                    Check(!expectedCost.IsEmpty(),
                        "structure rank cost modifier unexpectedly empty");
                    Check((object)actualCost.GetReference() == rankAttr,
                        "structure rank cost modifier missing after quantity change");
                    Check(BigDoubleBridge.ToNew(actualCost.GetRealAdjust())
                        == BigDoubleBridge.ToNew(expectedCost.GetRealAdjust()),
                        "structure rank cost modifier did not follow the quantity");

                    List<ValueModifier> expectedScaling = StructureSO_LevelHelpers
                        .CalculateCostScalingModRank(structure, applied)
                        .ComputeModifiers()
                        .ToList();
                    List<ValueModifier> actualScaling = structure.costScalingMod
                        .GetAllModifiers()
                        .Where(modifier => (object)modifier.GetReference() == rankAttr)
                        .ToList();
                    foreach (ValueModifier expected in expectedScaling)
                    {
                        BigDouble expectedAdjust = BigDoubleBridge.ToNew(
                            expected.GetRealAdjust());
                        Check(actualScaling.Any(modifier =>
                                BigDoubleBridge.ToNew(modifier.GetRealAdjust())
                                    == expectedAdjust),
                            $"structure rank cost scaling {expectedAdjust} missing after quantity change");
                    }
                }

                BigDouble[] hugeLevels =
                {
                    BigDouble.Pow(10, 24),
                    BigDouble.fromComponents(1, 1, 1000)
                };
                foreach (BigDouble hugeLevel in hugeLevels)
                {
                    StructureSO_LevelHelpers.SetQuantity(structure, hugeLevel);
                    BigDouble hugeRanks = StructureSO_LevelHelpers.GetRanks(
                        structure, hugeLevel);
                    ValueModifier hugeRankCost = StructureSO_LevelHelpers
                        .GetCostModRankCached(structure, hugeRanks);
                    Check(BigDoubleBridge.ToNew(hugeRankCost.Adjust(100))
                            > BigDouble.One,
                        $"structure rank cost effect vanished at huge level {hugeLevel}");
                    ValueModifier hugeCost = structure.passiveCostMod
                        .GetAllModifiers()
                        .FirstOrDefault(modifier => (object)modifier.GetReference() == rankAttr);
                    Check((object)hugeCost.GetReference() == rankAttr,
                        $"structure rank cost modifier missing at huge level {hugeLevel}");
                    Check(!BigDouble.IsNaN(BigDoubleBridge.ToNew(hugeCost.GetRealAdjust())),
                        $"structure rank cost modifier is NaN at huge level {hugeLevel}");
                    Check(structure.costScalingMod.GetAllModifiers()
                            .Any(modifier => (object)modifier.GetReference() == rankAttr),
                        $"structure rank cost scaling missing at huge level {hugeLevel}");
                    ResourceCostList hugeNext = structure.GetNextCost();
                    Check(hugeNext != null && hugeNext.costs.All(cost =>
                            !BigDouble.IsNaN(BigDoubleBridge.ToNew(cost.GetValue()))),
                        $"structure next cost is NaN at huge level {hugeLevel}");
                    Check(ContainsText(
                            structure.passiveCostMod.GetBonusesReferenceNodes(),
                            rankAttr.GetName()),
                        $"structure cost tooltip lost the rank row at huge level {hugeLevel}");
                    Check(ContainsText(
                            structure.costScalingMod.GetBonusesReferenceNodes(),
                            rankAttr.GetName()),
                        $"structure cost scaling tooltip lost the rank row at huge level {hugeLevel}");
                }
            }
            catch (Exception exception)
            {
                Fail("structure rank auto sync threw " + exception);
            }
            finally
            {
                StructureSO_LevelHelpers.SetQuantity(structure, originalQuantity);
                StructureSO_LevelHelpers.SetQueuedQuantity(structure, originalQueued);
                structure.ApplyRankEffects();
                structure.ApplyRankCostMods();
            }
        }

        private static void TestStructureRankLevelUpApplies()
        {
            StructureSO structure = Resources.FindObjectsOfTypeAll<StructureSO>()
                .Where(x => x != null && x.structureType != null)
                .OrderByDescending(x => StructureSO_LevelHelpers.GetQuantity(x))
                .FirstOrDefault();
            if (structure == null)
            {
                Skip("structure rank target missing");
                return;
            }

            BigDouble originalQuantity = StructureSO_LevelHelpers.GetQuantity(structure);
            BigDouble originalQueued = StructureSO_LevelHelpers.GetQueuedQuantity(structure);
            AttributeSO rankAttr = GlobalVariables.GetStructureRankAttr();
            try
            {
                int rankSize = Math.Max(1, structure.structureType.overrideRankDefault
                    ? structure.structureType.overrideRank
                    : GlobalValues.instance.structureLevelsPerRank);
                BigDouble beforeRanks = StructureSO_LevelHelpers.GetRanks(
                    structure, originalQuantity + originalQueued);
                BigDouble leveled = originalQuantity > 0
                    ? originalQuantity * 2 + rankSize * 2 + 1
                    : rankSize * 2 + 1;
                StructureSO_LevelHelpers.SetQuantity(structure, leveled);
                BigDouble afterRanks = StructureSO_LevelHelpers.GetRanks(
                    structure, leveled + StructureSO_LevelHelpers.GetQueuedQuantity(structure));
                Check(afterRanks > beforeRanks,
                    $"structure rank did not advance q={originalQuantity} ranks={beforeRanks}->{afterRanks}");

                ValueModifier expectedCost = StructureSO_LevelHelpers
                    .GetCostModRankCached(structure, afterRanks);
                Check(!expectedCost.IsEmpty(),
                    "structure rank cost modifier unexpectedly empty");
                ValueModifierList expectedScaling = StructureSO_LevelHelpers
                    .GetCostScalingModRankCached(structure, afterRanks);
                Check(expectedScaling.ComputeModifiers().Any(m => !m.IsEmpty()),
                    "structure rank cost scaling unexpectedly empty");

                ValueModifier appliedCost = structure.passiveCostMod
                    .GetAllModifiers()
                    .FirstOrDefault(m => (object)m.GetReference() == rankAttr);
                Check((object)appliedCost.GetReference() == rankAttr,
                    $"rank cost modifier missing from {structure.GetName()} after leveling up");
                Check(BigDoubleBridge.ToNew(appliedCost.GetRealAdjust())
                        == BigDoubleBridge.ToNew(expectedCost.GetRealAdjust()),
                    $"rank cost modifier is stale on {structure.GetName()} applied={BigDoubleBridge.ToNew(appliedCost.GetRealAdjust())} expected={BigDoubleBridge.ToNew(expectedCost.GetRealAdjust())}");

                foreach (ValueModifier expected in expectedScaling.ComputeModifiers())
                {
                    if (expected.IsEmpty())
                    {
                        continue;
                    }
                    BigDouble expectedAdjust = BigDoubleBridge.ToNew(expected.GetRealAdjust());
                    Check(structure.costScalingMod.GetAllModifiers().Any(m =>
                            (object)m.GetReference() == rankAttr
                            && BigDoubleBridge.ToNew(m.GetRealAdjust()) == expectedAdjust),
                        $"rank cost scaling is stale on {structure.GetName()} expected={expectedAdjust}");
                }

                // Presence + freshness is the assertion: at extreme magnitudes
                // the combined record value can saturate (the rank factor is
                // thousands of orders below the dominant terms, past what
                // double-precision log intermediates can represent), but the
                // modifier itself must be current.
                // (Verified separately during development: stripping the rank
                // modifier leaves the combined value bit-identical here, while
                // the applied modifier equals a freshly calculated one.)

                JsonSaveData saved = structure.CollectSaveData();
                StructureSO_LevelHelpers.SetQuantity(structure, originalQuantity);
                structure.LoadSaveData(saved.obj);
                Check(StructureSO_LevelHelpers.GetQuantity(structure) == leveled,
                    $"save load lost leveled quantity on {structure.GetName()}");
                Check(StructureSO_LevelHelpers.GetRanks(
                        structure,
                        StructureSO_LevelHelpers.GetQuantity(structure)
                            + StructureSO_LevelHelpers.GetQueuedQuantity(structure))
                    == afterRanks,
                    $"save load lost rank state on {structure.GetName()}");
                Check(structure.passiveCostMod.GetAllModifiers()
                        .Any(m => (object)m.GetReference() == rankAttr),
                    $"save load lost rank cost modifier on {structure.GetName()}");
                Check(structure.costScalingMod.GetAllModifiers()
                        .Any(m => (object)m.GetReference() == rankAttr),
                    $"save load lost rank cost scaling on {structure.GetName()}");
            }
            catch (Exception exception)
            {
                Fail("structure rank level-up threw " + exception);
            }
            finally
            {
                StructureSO_LevelHelpers.SetQuantity(structure, originalQuantity);
                StructureSO_LevelHelpers.SetQueuedQuantity(structure, originalQueued);
                structure.ApplyRankEffects();
                structure.ApplyRankCostMods();
            }
        }

        private static void TestStructureRankTinyEffect()
        {
            StructureSO structure = Resources.FindObjectsOfTypeAll<StructureSO>()
                .FirstOrDefault(x => x != null
                    && x.structureType != null
                    && x.attributeRankEffectMod != null);
            if (structure == null)
            {
                Skip("structure rank tiny effect target missing");
                return;
            }

            BigDouble originalQuantity = StructureSO_LevelHelpers.GetQuantity(structure);
            BigDouble originalQueued = StructureSO_LevelHelpers.GetQueuedQuantity(structure);
            Guid tinyGuid = Guid.NewGuid();
            structure.attributeRankEffectMod.Add(new ValueModifier(
                BigDoubleBridge.ToOld(BigDouble.Pow(10, -15)),
                ValueModifier.ValueModifierType.MultiStacking,
                tinyGuid));
            try
            {
                StructureSO_LevelHelpers.SetQuantity(structure, BigDouble.Pow(10, 30));
                StructureSO_LevelHelpers.SetQueuedQuantity(structure, BigDouble.Zero);
                structure.ApplyRankEffects();
                structure.ApplyRankCostMods();

                BigDouble ranks = StructureSO_LevelHelpers.GetRanks(
                    structure, StructureSO_LevelHelpers.GetQuantity(structure));
                ValueModifier cost = StructureSO_LevelHelpers.GetCostModRankCached(
                    structure, ranks);
                Check(!cost.IsEmpty() && BigDoubleBridge.ToNew(cost.GetRealAdjust()) > 1,
                    $"tiny rank effect dropped the cost multiplier on {structure.GetName()}");
                List<ValueModifier> scaling = StructureSO_LevelHelpers
                    .GetCostScalingModRankCached(structure, ranks)
                    .ComputeModifiers()
                    .Where(modifier => !modifier.IsEmpty())
                    .ToList();
                Check(scaling.Any(modifier =>
                        modifier.type == ValueModifier.ValueModifierType.MultiStacking
                        && BigDoubleBridge.ToNew(modifier.GetRealAdjust()) > 1),
                    $"tiny rank effect dropped a cost scaling multiplier on {structure.GetName()}");
                ValueModifier levels = StructureSO_LevelHelpers.CalculateEffectLevelsRank(
                    structure, ranks);
                Check(!levels.IsEmpty()
                    && BigDoubleBridge.ToNew(levels.GetRealAdjust()) > 0,
                    $"tiny rank effect dropped effect levels on {structure.GetName()}");

                AttributeSO rankAttr = GlobalVariables.GetStructureRankAttr();
                if (rankAttr != null)
                {
                    Check(ContainsText(structure.passiveCostMod.GetBonusesReferenceNodes(),
                            rankAttr.GetName()),
                        $"tiny rank effect lost the cost reference on {structure.GetName()}");
                    Check(ContainsText(structure.costScalingMod.GetBonusesReferenceNodes(),
                            rankAttr.GetName()),
                        $"tiny rank effect lost the cost scaling reference on {structure.GetName()}");
                    Check(ContainsText(structure.effectLevels.GetBonusesReferenceNodes(),
                            rankAttr.GetName()),
                        $"tiny rank effect lost the effect level reference on {structure.GetName()}");
                }
            }
            catch (Exception exception)
            {
                Fail("structure rank tiny effect threw " + exception);
            }
            finally
            {
                structure.attributeRankEffectMod.Remove(tinyGuid);
                StructureSO_LevelHelpers.SetQuantity(structure, originalQuantity);
                StructureSO_LevelHelpers.SetQueuedQuantity(structure, originalQueued);
                structure.ApplyRankEffects();
                structure.ApplyRankCostMods();
            }
        }

        private static void TestStructureBuyMaxUnaffordable()
        {
            StructureSO structure = Resources.FindObjectsOfTypeAll<StructureSO>()
                .FirstOrDefault(x => x != null && x.GetName() == "Wisdom");
            if (structure == null)
            {
                Skip("wisdom missing");
                return;
            }

            List<ResourceSnapshot> snapshot = CaptureResources();
            int originalSelection = GlobalVariables.GetMultiBuy().AsInt();
            BigDouble originalQuantity = StructureSO_LevelHelpers.GetQuantity(structure);
            BigDouble originalQueued = StructureSO_LevelHelpers.GetQueuedQuantity(structure);
            try
            {
                StructureSO_LevelHelpers.SetQuantity(structure, originalQuantity);
                StructureSO_LevelHelpers.SetQueuedQuantity(structure, originalQueued);
                structure.ApplyRankCostMods();
                ResourceCostList first = StructureSO_Helpers.GetNextCostAt(
                    structure, originalQuantity + originalQueued);
                if (first.costs.Count == 0 || first.costs.All(cost => cost.GetValue() <= 0))
                {
                    Skip("wisdom cost is zero");
                    return;
                }
                if (first.HasEnough())
                {
                    Skip("wisdom currently affordable");
                    return;
                }

                ResetActionQueue();
                GlobalVariables.GetMultiBuy().SetValue(MultiBuy_Helpers.MaxOption);
                structure.Purchase(false);
                Check(StructureSO_LevelHelpers.GetQueuedQuantity(structure) == originalQueued,
                    "wisdom buy max queued an unaffordable level");
                Check(StructureSO_LevelHelpers.GetQuantity(structure) == originalQuantity,
                    "wisdom buy max changed quantity");
                CheckCostsEqual(
                    first,
                    StructureSO_Helpers.GetNextCostAt(
                        structure, StructureSO_LevelHelpers.GetQuantity(structure)
                            + StructureSO_LevelHelpers.GetQueuedQuantity(structure)),
                    "wisdom cost display after buy max");
            }
            finally
            {
                GlobalVariables.GetMultiBuy().SetValue(originalSelection);
                ResetActionQueue();
                RestoreResources(snapshot);
                StructureSO_LevelHelpers.SetQuantity(structure, originalQuantity);
                StructureSO_LevelHelpers.SetQueuedQuantity(structure, originalQueued);
                structure.ApplyRankCostMods();
            }
        }

        private static void TestNewPatchesInstalled()
        {
            void CheckPatch(Type type, string name, Type[] args, bool prefix)
            {
                MethodBase method = AccessTools.Method(type, name, args);
                Check(method != null, $"patch target {type.Name}.{name} missing");
                var patches = Harmony.GetPatchInfo(method);
                IEnumerable<Patch> set = prefix
                    ? (IEnumerable<Patch>)patches?.Prefixes
                    : patches?.Postfixes;
                Check(set != null && set.Any(patch => patch.owner == "OrbQoLMod"),
                    $"patch {type.Name}.{name} was not installed");
            }

            CheckPatch(typeof(CraftingRecipeTypeSO), "SetStartingLevel",
                new[] { typeof(int) }, true);
            CheckPatch(typeof(CraftingRecipeTypeSO), "SetMaxStartingLevel",
                new[] { typeof(int) }, true);
            CheckPatch(typeof(CraftingRecipeTypeSO), "CollectSaveData",
                Type.EmptyTypes, false);
            CheckPatch(typeof(CraftingRecipeTypeSO), "LoadSaveData",
                new[] { typeof(JObject) }, true);
            CheckPatch(typeof(CraftingRecipeTypeSO), "LoadSaveData",
                new[] { typeof(string) }, true);
            CheckPatch(typeof(CraftingRecipeSO), "GetStartingQuantity",
                Type.EmptyTypes, true);
            CheckPatch(typeof(CraftingRecipeSO), "PurchaseQuantity",
                new[] { typeof(global::BigDouble), typeof(global::BigDouble) }, false);
            CheckPatch(typeof(UICraftingPage), "UIStart", Type.EmptyTypes, false);
            CheckPatch(typeof(UICraftingPage), "UIUpdate", Type.EmptyTypes, false);
            CheckPatch(typeof(StructureSO), "GetStatBonusNodes",
                Type.EmptyTypes, true);
            CheckPatch(typeof(UIGlyphListItem), "GetRenderQuantityStr",
                new[] { typeof(int) }, true);
            CheckPatch(typeof(GlyphSO), "GetLevelDetailNodes",
                Type.EmptyTypes, true);
            CheckPatch(typeof(UICraftingRecipe), "RenderResourceCost",
                Type.EmptyTypes, true);
            CheckPatch(typeof(Spell), "GetExtraNodes", Type.EmptyTypes, false);
            CheckPatch(typeof(Spell), "GetBriefExtraNodes", Type.EmptyTypes, false);
            CheckPatch(typeof(SpellRecipeSO), "GetRealTooltipNodes",
                new[] { typeof(Spell) }, false);
            CheckPatch(typeof(AttributeSO), "CreateMultNode",
                new[] { typeof(int) }, true);
            CheckPatch(typeof(UIDiscoverableItem), "PostSetup", Type.EmptyTypes, false);
            CheckPatch(typeof(UIEquipmentItem), "GetQuantityString",
                new[] { typeof(int) }, true);
        }

        private static void TestStructureOneShotMax()
        {
            StructureSO structure = Resources.FindObjectsOfTypeAll<StructureSO>()
                .FirstOrDefault(x => x != null
                    && x.structureType != null
                    && x.baseCost != null
                    && x.baseCost.costs.Count > 0);
            if (structure == null)
            {
                Skip("structure one-shot target missing");
                return;
            }

            BigDouble originalQuantity = StructureSO_LevelHelpers.GetQuantity(structure);
            BigDouble originalQueued = StructureSO_LevelHelpers.GetQueuedQuantity(structure);
            List<ResourceSnapshot> snapshot = CaptureResources();
            int rankSize = Math.Max(1, structure.structureType.overrideRankDefault
                ? structure.structureType.overrideRank
                : GlobalValues.instance.structureLevelsPerRank);
            try
            {
                foreach (BigDouble start in new BigDouble[]
                {
                    BigDouble.Zero,
                    rankSize - 2,
                    rankSize * 3 - 1,
                    1e10
                })
                {
                    StructureSO_LevelHelpers.SetQuantity(structure, start);
                    StructureSO_LevelHelpers.SetQueuedQuantity(structure, BigDouble.Zero);
                    structure.ApplyRankCostMods();

                    const int cap = 128;
                    ResourceCostList three = StructureSO_Helpers.GetBatchCost(
                        structure, start, 3);
                    if (three.costs.Count == 0)
                    {
                        continue;
                    }
                    foreach (ResourceTuple tuple in three.costs)
                    {
                        if (tuple.resource != null)
                        {
                            tuple.resource.quantity = tuple.GetValue();
                        }
                    }
                    if (!StructureSO_Helpers.GetBatchCost(structure, start, 3).HasEnough())
                    {
                        continue;
                    }

                    int max = StructureSO_Helpers.GetMaxAffordableCountOneShot(
                        structure, start, cap);
                    Check(max >= 0 && max <= cap,
                        $"structure one-shot max out of range max={max} start={start}");
                    if (max > 0)
                    {
                        Check(StructureSO_Helpers.GetBatchCost(structure, start, max)
                                .HasEnough(),
                            $"structure one-shot max={max} is unaffordable start={start}");
                        Check(StructureSO_Helpers.GetNextCostAt(
                                structure, start + BigDouble.Max(0, max - 1))
                                .HasEnough(),
                            $"structure one-shot last level unaffordable max={max} start={start}");
                    }
                    else
                    {
                        Fail($"structure one-shot max=0 while three levels are affordable start={start}");
                    }
                }

                BigDouble bulkStart = BigDouble.Pow(10, 10);
                StructureSO_LevelHelpers.SetQuantity(structure, bulkStart);
                StructureSO_LevelHelpers.SetQueuedQuantity(structure, BigDouble.Zero);
                structure.ApplyRankCostMods();
                ResourceCostList bulkBudget = StructureSO_Helpers.GetBatchCost(
                    structure, bulkStart, 500000, allowFastModel: false);
                if (bulkBudget.costs.Count > 0)
                {
                    foreach (ResourceTuple tuple in bulkBudget.costs)
                    {
                        if (tuple.resource != null)
                        {
                            tuple.resource.quantity = tuple.GetValue();
                        }
                    }
                    int bulkMax = StructureSO_Helpers.GetMaxAffordableCountOneShot(
                        structure, bulkStart, 1000000);
                    Check(bulkMax > 0,
                        "structure bulk one-shot max=0 with a 500k budget");
                    if (bulkMax > 0)
                    {
                        Check(StructureSO_Helpers.GetNextCostAt(
                                structure, bulkStart + BigDouble.Max(0, bulkMax - 1))
                                .HasEnough(),
                            $"structure bulk one-shot last level unaffordable max={bulkMax}");
                    }
                }
            }
            catch (Exception exception)
            {
                Fail("structure one-shot max threw " + exception);
            }
            finally
            {
                StructureSO_LevelHelpers.SetQuantity(structure, originalQuantity);
                StructureSO_LevelHelpers.SetQueuedQuantity(structure, originalQueued);
                structure.ApplyRankCostMods();
                RestoreResources(snapshot);
            }
        }

        private static void TestStructureFastCostModel()
        {
            StructureSO structure = Resources.FindObjectsOfTypeAll<StructureSO>()
                .Where(x => x != null
                    && x.structureType != null
                    && x.baseCost != null
                    && x.baseCost.costs.Count > 0
                    && HasPositiveNextCost(x))
                .OrderByDescending(StructureSO_LevelHelpers.GetQuantity)
                .FirstOrDefault();
            if (structure == null)
            {
                Skip("structure fast cost model target missing");
                return;
            }

            BigDouble originalQuantity = StructureSO_LevelHelpers.GetQuantity(structure);
            BigDouble originalQueued = StructureSO_LevelHelpers.GetQueuedQuantity(structure);
            List<ResourceSnapshot> snapshot = CaptureResources();
            try
            {
                BigDouble start = BigDouble.Max(originalQuantity, BigDouble.One);
                StructureSO_LevelHelpers.SetQuantity(structure, start);
                StructureSO_LevelHelpers.SetQueuedQuantity(structure, BigDouble.Zero);
                structure.ApplyRankCostMods();

                ResourceCostList budget = StructureSO_Helpers.GetBatchCost(
                    structure, start, 5000, allowFastModel: false);
                if (budget.costs.Count == 0
                    || !budget.costs.Any(cost => cost.resource != null
                        && cost.GetValue() > 0))
                {
                    Skip("structure fast cost model has no cost");
                    return;
                }
                foreach (ResourceTuple tuple in budget.costs)
                {
                    if (tuple.resource != null)
                    {
                        tuple.resource.quantity = tuple.GetValue();
                    }
                }

                const int probeCap = 20000;
                int exactBoundary = FindExactBoundary(
                    structure, start, probeCap);
                long started = System.Diagnostics.Stopwatch.GetTimestamp();
                int max = StructureSO_Helpers.GetMaxAffordableCountOneShot(
                    structure, start, probeCap);
                double elapsedMs = (System.Diagnostics.Stopwatch.GetTimestamp() - started)
                    * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
                Check(max > 0,
                    "structure fast cost model returned 0");
                Check(elapsedMs < 100.0,
                    $"structure fast cost model slow ms={elapsedMs:F1}");
                Check(max >= exactBoundary * 0.9,
                    $"structure fast cost model underbuys max={max} exact={exactBoundary}");
                Check(max <= exactBoundary + 2,
                    $"structure fast cost model overbuys max={max} exact={exactBoundary}");
                Check(StructureSO_Helpers.GetBatchCost(
                        structure, start, max, allowFastModel: false).HasEnough(),
                    $"structure fast cost boundary is unaffordable max={max}");

                RestoreResources(snapshot);
                StructureSO_LevelHelpers.SetQuantity(structure, originalQuantity);
                StructureSO_LevelHelpers.SetQueuedQuantity(structure, originalQueued);
                structure.ApplyRankCostMods();

                ResourceCostList hugeBudget = StructureSO_Helpers.GetBatchCost(
                    structure, originalQuantity, 500000, allowFastModel: false);
                if (!hugeBudget.costs.Any(cost => cost.resource != null
                        && cost.GetValue() > 0))
                {
                    Skip("structure fast cost model huge budget missing");
                    return;
                }
                foreach (ResourceTuple tuple in hugeBudget.costs)
                {
                    if (tuple.resource != null)
                    {
                        tuple.resource.quantity = tuple.GetValue();
                    }
                }

                started = System.Diagnostics.Stopwatch.GetTimestamp();
                int hugeMax = StructureSO_Helpers.GetMaxAffordableCountOneShot(
                    structure, originalQuantity, 1000000);
                elapsedMs = (System.Diagnostics.Stopwatch.GetTimestamp() - started)
                    * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
                if (hugeMax <= 0)
                {
                    Skip("structure fast cost model huge boundary unavailable");
                    return;
                }
                Check(hugeMax > 1000,
                    $"structure fast cost model huge underbuys max={hugeMax}");
                Check(elapsedMs < 100.0,
                    $"structure fast cost model huge slow ms={elapsedMs:F1}");
                Check(StructureSO_Helpers.GetNextCostAt(
                        structure, originalQuantity + hugeMax - 1).HasEnough(),
                    $"structure fast cost model huge last level unaffordable max={hugeMax}");
            }
            catch (Exception exception)
            {
                Fail("structure fast cost model threw " + exception);
            }
            finally
            {
                StructureSO_LevelHelpers.SetQuantity(structure, originalQuantity);
                StructureSO_LevelHelpers.SetQueuedQuantity(structure, originalQueued);
                structure.ApplyRankCostMods();
                RestoreResources(snapshot);
            }
        }

        private static bool HasPositiveNextCost(StructureSO structure)
        {
            ResourceCostList cost = StructureSO_Helpers.GetNextCostAt(
                structure, StructureSO_LevelHelpers.GetQuantity(structure));
            return cost.costs.Any(tuple => tuple.resource != null
                && tuple.GetValue() > 0);
        }

        private static int FindExactBoundary(
            StructureSO structure, BigDouble start, int cap)
        {
            int lo = 0;
            int hi = cap;
            while (lo + 1 < hi)
            {
                int mid = lo + (hi - lo) / 2;
                if (StructureSO_Helpers.GetBatchCost(
                        structure, start, mid, allowFastModel: false).HasEnough())
                {
                    lo = mid;
                }
                else
                {
                    hi = mid;
                }
            }
            return lo;
        }

        private static void TestTinyNumberFormatting()
        {
            Check(FormatTiny(BigDouble.Pow(10, -100)) == "e-100",
                "tiny 1e-100 format broke");
            Check(FormatTiny(BigDouble.Pow(10, -612)) == "e-612",
                "tiny 1e-612 format broke");
            Check(!FormatTiny(BigDouble.fromComponents(1, 2, -18.9)).Contains("--"),
                "layer-2 negative mag has a doubled minus");
            Check(!FormatTiny(BigDouble.fromComponents(1, 2, -611875199891422)).Contains("--"),
                "huge layer-2 negative mag has a doubled minus");

            foreach (StructureSO structure in Resources.FindObjectsOfTypeAll<StructureSO>())
            {
                if (structure == null)
                {
                    continue;
                }
                foreach (ValueModifier modifier in structure.passiveCostMod.GetAllModifiers()
                    .Concat(structure.costScalingMod.GetAllModifiers())
                    .Concat(structure.effectLevels.GetAllModifiers()))
                {
                    string text = modifier.ToStringValue();
                    Check(!text.Contains("--"),
                        $"doubled minus in {structure.GetName()} modifier {text}");
                }
            }

            AttributeSO anyAttribute = Resources.FindObjectsOfTypeAll<AttributeSO>()
                .FirstOrDefault(x => x != null);
            if (anyAttribute != null)
            {
                string multNode = anyAttribute.CreateMultNode(10631).GetPlainText();
                Check(multNode.Contains("10.6") && !multNode.Contains("10631"),
                    $"mult node did not compact the rarity count: {multNode}");
            }
        }

        private static string FormatTiny(BigDouble value)
        {
            return Utils.BeautifyNumber(BigDoubleBridge.ToOld(value));
        }

        private static void TestScribeProfile()
        {
            CraftingRecipeSO recipe = Resources.FindObjectsOfTypeAll<CraftingRecipeSO>()
                .FirstOrDefault(x => x != null && x.useQuantityAsLevel);
            if (recipe == null)
            {
                Skip("scribe profile found no level recipes");
                return;
            }

            BigDouble fresh = BigDoubleBridge.ToNew(
                CraftingRecipeSO_Helpers.GetPurchaseQuantity(recipe, 0));
            BigDouble cached = BigDoubleBridge.ToNew(
                CraftingRecipeSO_Helpers.GetPurchaseQuantityCached(recipe, 0));
            BigDouble cachedAgain = BigDoubleBridge.ToNew(
                CraftingRecipeSO_Helpers.GetPurchaseQuantityCached(recipe, 0));
            Check(cached == fresh,
                $"scribe cached purchase diverged cached={cached} fresh={fresh}");
            Check(cachedAgain == cached,
                "scribe cached purchase is not stable");
        }

        private static void TestBuildTimeFormatting()
        {
            Check(StructureSO_Helpers.FormatBuildTime(0.05) == "20/s",
                "build time 0.05s did not render as 20/s");
            Check(StructureSO_Helpers.FormatBuildTime(0.01) == "100/s",
                "build time 0.01s did not render as 100/s");
            Check(StructureSO_Helpers.FormatBuildTime(0.2).EndsWith("s")
                && !StructureSO_Helpers.FormatBuildTime(0.2).EndsWith("/s"),
                "build time 0.2s did not render as a duration");

            BigDouble hugeRate = BigDouble.Pow(10, 99500000);
            string expected = Utils.BeautifyNumber(
                BigDoubleBridge.ToOld(hugeRate)) + "/s";
            string actual = StructureSO_Helpers.FormatBuildTime(
                BigDouble.One / hugeRate);
            Check(actual == expected,
                $"huge build rate formatted={actual} expected={expected}");
            Check(actual.EndsWith("/s"), "huge build rate lost its /s suffix");

            StructureSO structure = Resources.FindObjectsOfTypeAll<StructureSO>()
                .FirstOrDefault(x => x != null && x.structureType != null);
            if (structure != null)
            {
                Guid guid = Guid.NewGuid();
                Player.GetBuildSpeed().value.Add(ValueModifier.Raw(
                    guid, BigDoubleBridge.ToOld(BigDouble.Pow(10, 20))));
                try
                {
                    List<TooltipNode> nodes = structure.GetStatBonusNodes();
                    string text = nodes.FirstOrDefault()?.GetPlainText() ?? string.Empty;
                    Check(text.Contains("Build Speed:") && text.Contains("/s"),
                        $"build speed tooltip did not switch to a rate: {text}");
                }
                finally
                {
                    Player.GetBuildSpeed().value.Remove(guid);
                }
            }
        }

        private static void TestTimeAdvancementSidecar()
        {
            PersistentResetManager manager = PersistentResetManager.instance;
            if (manager == null)
            {
                Skip("persistent reset manager missing");
                return;
            }

            BigDouble oldValue = IntVariable_Helpers.GetValue(manager.persistValue);
            BigDouble oldNew = IntVariable_Helpers.GetValue(manager.persistValueNew);
            BigDouble oldLast = IntVariable_Helpers.GetValue(manager.persistValueLast);
            BigDouble oldCount = IntVariable_Helpers.GetValue(manager.persistentResetCount);
            try
            {
                BigDouble huge = BigDouble.fromMantissaExponent(1, 1000);
                IntVariable_Helpers.SetValue(manager.persistValue, huge);
                IntVariable_Helpers.SetValue(manager.persistValueLast, BigDouble.One);
                IntVariable_Helpers.SetValue(manager.persistValueNew, BigDouble.Zero);
                manager.UpdateValues();
                BigDouble difference = IntVariable_Helpers.GetValue(manager.persistValueNew);
                Check(difference > huge / 2,
                    $"time advancement difference={difference} expected={huge}");
                Check(TimeAdvancement_Helpers.Format(difference).Contains("e"),
                    "time advancement was not formatted");

                manager.persistValue.SetValue(int.MaxValue);
                Check(IntVariable_Helpers.GetValue(manager.persistValue) > int.MaxValue,
                    "time advancement int-clamp overwrote the large value");
                IntVariable_Helpers.SetValue(manager.persistValueLast, huge * 2);
                manager.UpdateValues();
                Check(IntVariable_Helpers.GetValue(manager.persistValueNew) < 0,
                    "time advancement gain should preserve a real negative difference");
            }
            finally
            {
                IntVariable_Helpers.SetValue(manager.persistValue, oldValue);
                IntVariable_Helpers.SetValue(manager.persistValueNew, oldNew);
                IntVariable_Helpers.SetValue(manager.persistValueLast, oldLast);
                IntVariable_Helpers.SetValue(manager.persistentResetCount, oldCount);
                manager.UpdateValues();
            }
        }

        private static void TestLevelableSidecars()
        {
            GlyphSO glyph = Resources.FindObjectsOfTypeAll<GlyphSO>()
                .FirstOrDefault(x => x != null);
            if (glyph != null)
            {
                BigDouble oldLevel = GlyphSO_LevelHelpers.GetPurchasedLevel(glyph);
                BigDouble oldFree = GlyphSO_LevelHelpers.GetFreeLevels(glyph);
                try
                {
                    GlyphSO_LevelHelpers.SetPurchasedLevelRaw(glyph, 1000);
                    GlyphSO_LevelHelpers.SetFreeLevelsRaw(glyph, 5);
                    Check(GlyphSO_LevelHelpers.GetTotalLevel(glyph) == 1005,
                        "glyph level sidecar failed");
                    ResourceCostList glyphBatch = GlyphSO_LevelHelpers.GetBatchCostAt(
                        glyph, 1000, 3);
                    ResourceCostList glyphExact = new ResourceCostList();
                    for (int i = 0; i < 3; i++)
                    {
                        glyphExact = glyphExact.Add(
                            GlyphSO_LevelHelpers.GetLevelCostAt(glyph, 1001 + i));
                    }
                    CheckCostsEqual(glyphExact, glyphBatch, "glyph batch cost");
                    JsonSaveData save = glyph.CollectSaveData();
                    Check(save?.obj?["lv"]?.Type == JTokenType.String,
                        "glyph level was not saved as a string");
                    JObject roundTrip = (JObject)save.obj.DeepClone();
                    GlyphSO_LevelHelpers.SetPurchasedLevelRaw(glyph, BigDouble.Zero);
                    GlyphSO_LevelHelpers.SetFreeLevelsRaw(glyph, BigDouble.Zero);
                    glyph.LoadSaveData(roundTrip);
                    Check(GlyphSO_LevelHelpers.GetPurchasedLevel(glyph) == 1000
                        && GlyphSO_LevelHelpers.GetFreeLevels(glyph) == 5,
                        "glyph save round trip lost the sidecar levels");
                    GlyphSO_LevelHelpers.AddPurchasedLevels(glyph, 2);
                    Check(GlyphSO_LevelHelpers.GetPurchasedLevel(glyph) == 1002,
                        "glyph bulk level failed");
                    GlyphSO_LevelHelpers.AddFreeLevels(glyph, 2);
                    Check(GlyphSO_LevelHelpers.GetFreeLevels(glyph) == 7,
                        "glyph bulk free level failed");
                    Check(GlyphSO_LevelHelpers.GetFreeMax(glyph) > 0
                        || !glyph.GetFreeLevelCost().HasEnough(),
                        "glyph free bulk max collapsed after adding free levels");
                }
                finally
                {
                    GlyphSO_LevelHelpers.SetPurchasedLevelRaw(glyph, oldLevel);
                    GlyphSO_LevelHelpers.SetFreeLevelsRaw(glyph, oldFree);
                    glyph.ApplyLevels();
                }
            }

            EquipmentTypeSO equipmentType = Resources.FindObjectsOfTypeAll<EquipmentTypeSO>()
                .FirstOrDefault(x => x != null);
            if (equipmentType != null)
            {
                BigDouble oldLevel = EquipmentTypeSO_LevelHelpers.GetPurchasedLevel(equipmentType);
                BigDouble oldFree = EquipmentTypeSO_LevelHelpers.GetFreeLevels(equipmentType);
                try
                {
                    EquipmentTypeSO_LevelHelpers.SetPurchasedLevelRaw(equipmentType, 1000);
                    EquipmentTypeSO_LevelHelpers.SetFreeLevelsRaw(equipmentType, 5);
                    Check(EquipmentTypeSO_LevelHelpers.GetTotalLevel(equipmentType) == 1005,
                        "equipment type level sidecar failed");
                    BigDouble equipmentFreeMax = EquipmentTypeSO_LevelHelpers.GetFreeMax(equipmentType);
                    Check(equipmentFreeMax > 0 || !equipmentType.GetFreeLevelCost().HasEnough(),
                        "equipment free bulk max was zero while free level cost was affordable");
                    JsonSaveData save = equipmentType.CollectSaveData();
                    Check(save?.obj?["freeLv"]?.Type == JTokenType.String,
                        "equipment type free level was not saved as a string");
                    JObject roundTrip = (JObject)save.obj.DeepClone();
                    EquipmentTypeSO_LevelHelpers.SetPurchasedLevelRaw(
                        equipmentType, BigDouble.Zero);
                    EquipmentTypeSO_LevelHelpers.SetFreeLevelsRaw(
                        equipmentType, BigDouble.Zero);
                    equipmentType.LoadSaveData(roundTrip);
                    Check(EquipmentTypeSO_LevelHelpers.GetPurchasedLevel(equipmentType) == 1000
                        && EquipmentTypeSO_LevelHelpers.GetFreeLevels(equipmentType) == 5,
                        "equipment type save round trip lost the sidecar levels");
                }
                finally
                {
                    EquipmentTypeSO_LevelHelpers.SetPurchasedLevelRaw(equipmentType, oldLevel);
                    EquipmentTypeSO_LevelHelpers.SetFreeLevelsRaw(equipmentType, oldFree);
                }
            }

            ResourceTypeSO resourceType = Resources.FindObjectsOfTypeAll<ResourceTypeSO>()
                .FirstOrDefault(x => x != null);
            if (resourceType != null)
            {
                BigDouble oldLevel = ResourceTypeSO_LevelHelpers.GetPurchasedLevel(resourceType);
                BigDouble oldFree = ResourceTypeSO_LevelHelpers.GetFreeLevels(resourceType);
                try
                {
                    ResourceTypeSO_LevelHelpers.SetPurchasedLevelRaw(resourceType, 1000);
                    ResourceTypeSO_LevelHelpers.SetFreeLevelsRaw(resourceType, 5);
                    Check(ResourceTypeSO_LevelHelpers.GetTotalLevel(resourceType) == 1005,
                        "resource type level sidecar failed");
                    JsonSaveData save = resourceType.CollectSaveData();
                    Check(save?.obj?["fLv"]?.Type == JTokenType.String,
                        "resource type free level was not saved as a string");
                    JObject roundTrip = (JObject)save.obj.DeepClone();
                    ResourceTypeSO_LevelHelpers.SetPurchasedLevelRaw(
                        resourceType, BigDouble.Zero);
                    ResourceTypeSO_LevelHelpers.SetFreeLevelsRaw(
                        resourceType, BigDouble.Zero);
                    resourceType.LoadSaveData(roundTrip);
                    Check(ResourceTypeSO_LevelHelpers.GetPurchasedLevel(resourceType) == 1000
                        && ResourceTypeSO_LevelHelpers.GetFreeLevels(resourceType) == 5,
                        "resource type save round trip lost the sidecar levels");
                }
                finally
                {
                    ResourceTypeSO_LevelHelpers.SetPurchasedLevelRaw(resourceType, oldLevel);
                    ResourceTypeSO_LevelHelpers.SetFreeLevelsRaw(resourceType, oldFree);
                }
            }

            TimeRuneSO timeRune = Resources.FindObjectsOfTypeAll<TimeRuneSO>()
                .FirstOrDefault(x => x != null);
            if (timeRune != null)
            {
                BigDouble oldLevel = TimeRuneSO_LevelHelpers.GetRuneLevel(timeRune);
                try
                {
                    TimeRuneSO_LevelHelpers.SetRuneLevelRaw(timeRune, 1000);
                    Check(TimeRuneSO_LevelHelpers.GetRuneLevel(timeRune) == 1000,
                        "time rune level sidecar failed");
                    Guid freeGuid = Guid.NewGuid();
                    timeRune.freeUsages.Add(ValueModifier.Raw(freeGuid, 1000));
                    try
                    {
                        TimeRuneSO_LevelHelpers.SetRuneLevelRaw(timeRune, BigDouble.Zero);
                        BigDouble freeMax = TimeRuneSO_LevelHelpers.GetPaidMax(timeRune);
                        Check(freeMax >= 1001,
                            $"time rune free levels not included in bulk max={freeMax}");
                        ResourceCostList freeCost = TimeRuneSO_LevelHelpers.GetResourceCostAt(
                            timeRune, BigDouble.Zero);
                        Check(freeCost.costs.Count > 0
                            && freeCost.costs.All(cost => cost.GetValue() == 0),
                            "free time rune lost its zero-cost icon");
                    }
                    finally
                    {
                        timeRune.freeUsages.Remove(freeGuid);
                        TimeRuneSO_LevelHelpers.SetRuneLevelRaw(timeRune, 1000);
                    }
                    JsonSaveData save = timeRune.CollectSaveData();
                    Check(save?.obj?["level"]?.Type == JTokenType.String,
                        "time rune level was not saved as a string");
                    JObject roundTrip = (JObject)save.obj.DeepClone();
                    TimeRuneSO_LevelHelpers.SetRuneLevelRaw(timeRune, BigDouble.Zero);
                    timeRune.LoadSaveData(roundTrip);
                    Check(TimeRuneSO_LevelHelpers.GetRuneLevel(timeRune) == 1000,
                        "time rune save round trip lost the sidecar level");
                }
                finally
                {
                    TimeRuneSO_LevelHelpers.SetRuneLevelRaw(timeRune, oldLevel);
                }
            }

            CraftingRecipeTypeSO craftingType = Resources
                .FindObjectsOfTypeAll<CraftingRecipeTypeSO>()
                .FirstOrDefault(x => x != null && x.isLevelType);
            if (craftingType != null)
            {
                BigDouble oldStarting = CraftingRecipeTypeSO_LevelHelpers
                    .GetStartingLevel(craftingType);
                BigDouble oldMax = CraftingRecipeTypeSO_LevelHelpers
                    .GetMaxStartingLevel(craftingType);
                try
                {
                    CraftingRecipeTypeSO_LevelHelpers.SetRaw(
                        craftingType, 50000, 100000);
                    Check(CraftingRecipeTypeSO_LevelHelpers.GetStartingLevel(craftingType) == 50000
                        && CraftingRecipeTypeSO_LevelHelpers.GetMaxStartingLevel(craftingType) == 100000,
                        "crafting starting level sidecar failed");
                    JsonSaveData save = craftingType.CollectSaveData();
                    Check(save?.obj?["maxLv"]?.Type == JTokenType.String
                        && save?.obj?["strLv"]?.Type == JTokenType.String,
                        "crafting starting level was not saved as a string");
                    JObject roundTrip = (JObject)save.obj.DeepClone();
                    CraftingRecipeTypeSO_LevelHelpers.Clear(craftingType);
                    craftingType.LoadSaveData(roundTrip);
                    Check(CraftingRecipeTypeSO_LevelHelpers.GetStartingLevel(craftingType) == 50000
                        && CraftingRecipeTypeSO_LevelHelpers.GetMaxStartingLevel(craftingType) == 100000,
                        "crafting starting level save round trip lost the sidecar values");

                    BigDouble bigStarting = BigDouble.Pow(10, 11);
                    BigDouble bigMax = BigDouble.Pow(10, 12);
                    CraftingRecipeTypeSO_LevelHelpers.SetRaw(
                        craftingType, bigStarting, bigMax);
                    save = craftingType.CollectSaveData();
                    roundTrip = (JObject)save.obj.DeepClone();
                    CraftingRecipeTypeSO_LevelHelpers.Clear(craftingType);
                    craftingType.LoadSaveData(roundTrip);
                    Check(CraftingRecipeTypeSO_LevelHelpers.GetStartingLevel(craftingType) == bigStarting
                        && CraftingRecipeTypeSO_LevelHelpers.GetMaxStartingLevel(craftingType) == bigMax,
                        "crafting starting level sidecar lost a layer-1 value");

                    CraftingRecipeSO levelRecipe = Resources
                        .FindObjectsOfTypeAll<CraftingRecipeSO>()
                        .FirstOrDefault(recipe => recipe != null
                            && recipe.useQuantityAsLevel
                            && recipe.GetMainType() == craftingType);
                    if (levelRecipe != null)
                    {
                        Check(BigDoubleBridge.ToNew(levelRecipe.GetStartingQuantity())
                            == bigStarting,
                            "crafting recipe did not read the starting level sidecar");
                    }
                }
                finally
                {
                    CraftingRecipeTypeSO_LevelHelpers.SetRaw(
                        craftingType, oldStarting, oldMax);
                }
            }
        }

        private static void TestBulkMaxAffordable()
        {
            List<ResourceSnapshot> snapshot = CaptureResources();
            try
            {
                ResourceSO probe = Resources.FindObjectsOfTypeAll<ResourceSO>()
                    .FirstOrDefault(x => x != null && !x.bandwidthResource);
                if (probe != null)
                {
                    global::BigDouble oldQuantity = probe.quantity;
                    try
                    {
                        probe.quality = new ValueModifierRecord(100.0);
                        probe.quantity = new global::BigDouble(10);
                        ResourceCostList unitCost = new ResourceCostList();
                        unitCost.costs.Add(
                            new ResourceTuple(probe, new global::BigDouble(1)));
                        BigDouble clamped = LevelableCost_Helpers.ClampToAffordable(
                            11, count => LevelableCost_Helpers.Multiply(unitCost, count));
                        Check(clamped == 10,
                            $"affordable clamp expected 10 got {clamped}");
                        BigDouble overestimated = LevelableCost_Helpers.ClampToAffordable(
                            1000000, count => LevelableCost_Helpers.Multiply(unitCost, count));
                        Check(overestimated > 0 && overestimated <= 10,
                            $"affordable clamp overshoot got {overestimated}");
                    }
                    finally
                    {
                        probe.quantity = oldQuantity;
                    }
                }

                GlyphSO glyph = Resources.FindObjectsOfTypeAll<GlyphSO>()
                    .FirstOrDefault(x => x != null
                        && x.levelingCost != null
                        && x.levelingCost.costs.Count > 0);
                if (glyph != null)
                {
                    BigDouble oldLevel = GlyphSO_LevelHelpers.GetPurchasedLevel(glyph);
                    BigDouble oldFree = GlyphSO_LevelHelpers.GetFreeLevels(glyph);
                    try
                    {
                        GlyphSO_LevelHelpers.SetPurchasedLevelRaw(glyph, BigDouble.Zero);
                        GlyphSO_LevelHelpers.SetFreeLevelsRaw(glyph, BigDouble.Zero);
                        ResourceCostList two = GlyphSO_LevelHelpers.GetBatchCostAt(
                            glyph, BigDouble.Zero, 2);
                        if (PrimeResourcesForCost(two))
                        {
                            BigDouble max = LevelableBulk_Helpers.GetPaidMax(glyph);
                            Check(LevelableBulk_Helpers.GetBatchCost(glyph, max).HasEnough(),
                                $"glyph bulk max={max} display cost is unaffordable");
                        }
                    }
                    finally
                    {
                        GlyphSO_LevelHelpers.SetPurchasedLevelRaw(glyph, oldLevel);
                        GlyphSO_LevelHelpers.SetFreeLevelsRaw(glyph, oldFree);
                        glyph.ApplyLevels();
                    }
                }

                EquipmentTypeSO equipmentType = Resources.FindObjectsOfTypeAll<EquipmentTypeSO>()
                    .FirstOrDefault(x => x != null);
                if (equipmentType != null)
                {
                    BigDouble oldLevel = EquipmentTypeSO_LevelHelpers
                        .GetPurchasedLevel(equipmentType);
                    BigDouble oldFree = EquipmentTypeSO_LevelHelpers
                        .GetFreeLevels(equipmentType);
                    try
                    {
                        EquipmentTypeSO_LevelHelpers.SetPurchasedLevelRaw(
                            equipmentType, BigDouble.Zero);
                        EquipmentTypeSO_LevelHelpers.SetFreeLevelsRaw(
                            equipmentType, BigDouble.Zero);
                        ResourceCostList two = EquipmentTypeSO_LevelHelpers.GetBatchCostAt(
                            equipmentType, BigDouble.Zero, 2);
                        if (PrimeResourcesForCost(two))
                        {
                            BigDouble max = LevelableBulk_Helpers.GetPaidMax(equipmentType);
                            Check(LevelableBulk_Helpers.GetBatchCost(equipmentType, max).HasEnough(),
                                $"equipment bulk max={max} display cost is unaffordable");
                        }
                    }
                    finally
                    {
                        EquipmentTypeSO_LevelHelpers.SetPurchasedLevelRaw(
                            equipmentType, oldLevel);
                        EquipmentTypeSO_LevelHelpers.SetFreeLevelsRaw(
                            equipmentType, oldFree);
                    }
                }

                UpgradeSO upgrade = Resources.FindObjectsOfTypeAll<UpgradeSO>()
                    .FirstOrDefault(x => x != null
                        && x.resourceCost != null
                        && x.resourceCost.costs.Count > 0);
                if (upgrade != null)
                {
                    BigDouble start = UpgradeSO_LevelHelpers.GetLevel(upgrade);
                    ResourceCostList two = UpgradeSO_Helpers.GetBatchCost(upgrade, start, 2);
                    if (PrimeResourcesForCost(two))
                    {
                        BigDouble max = UpgradeSO_Helpers.GetMaxAffordable(
                            upgrade, start, 1000);
                        Check(UpgradeSO_Helpers.GetBatchCost(upgrade, start, max).HasEnough(),
                            $"upgrade bulk max={max} display cost is unaffordable");
                    }
                }

                CraftingRecipeSO recipe = Resources.FindObjectsOfTypeAll<CraftingRecipeSO>()
                    .FirstOrDefault(x => x != null
                        && x.useQuantityAsLevel
                        && x.GetCachedBaseCost() != null
                        && x.GetCachedBaseCost().costs.Count > 0);
                if (recipe != null)
                {
                    ResourceCostList two = CraftingRecipeSO_Helpers.GetTotalCost(
                        recipe, BigDouble.Zero, 2);
                    if (PrimeResourcesForCost(two))
                    {
                        BigDouble max = CraftingRecipeSO_Helpers.GetMaxAffordable(
                            recipe, BigDouble.Zero);
                        Check(max > 0,
                            "crafting bulk max collapsed with funded costs");
                        Check(CraftingRecipeSO_Helpers.GetTotalCost(
                                recipe, BigDouble.Zero, max).HasEnough(),
                            $"crafting bulk max={max} display cost is unaffordable");
                    }
                }
            }
            catch (Exception exception)
            {
                Fail("bulk max affordability threw " + exception);
            }
            finally
            {
                RestoreResources(snapshot);
            }
        }

        private static bool PrimeResourcesForCost(ResourceCostList cost)
        {
            if (cost?.costs == null || cost.costs.Count == 0)
            {
                return false;
            }

            SetResources(BigDouble.Zero, includeExperience: true);
            bool primed = false;
            foreach (ResourceTuple tuple in cost.costs)
            {
                if (tuple.resource == null || tuple.GetValue() <= 0)
                {
                    continue;
                }
                tuple.resource.quantity = tuple.GetValue();
                primed = true;
            }
            return primed;
        }

        private static void TestInvestmentTimeRuneBulkXp()
        {
            TimeRuneSO investment = Resources.FindObjectsOfTypeAll<TimeRuneSO>()
                .FirstOrDefault(x => x != null
                    && x.GetName().IndexOf("Material Persist", StringComparison.OrdinalIgnoreCase) >= 0)
                ?? Resources.FindObjectsOfTypeAll<TimeRuneSO>()
                    .FirstOrDefault(x => x != null
                        && x.GetName().IndexOf("Glyphic Persist", StringComparison.OrdinalIgnoreCase) >= 0);
            AdvancementSO.AdvancementInstantEffect effect = investment?.onLevelEffects
                .SelectMany(block => block.effectScripts)
                .OfType<AdvancementSO.AdvancementInstantEffect>()
                .FirstOrDefault(script => script.effectType == "GainXp"
                    && script.advancement != null);
            if (effect == null)
            {
                Skip("investment time rune xp effect missing");
                return;
            }

            BigDouble oldRuneLevel = TimeRuneSO_LevelHelpers.GetRuneLevel(investment);
            JsonSaveData advancementSave = effect.advancement.CollectSaveData();
            global::BigDouble savedLevels = effect.advancement.levels;
            global::BigDouble savedXp = effect.advancement.xp;
            int savedContainerLevel = effect.advancement.xpContainer.GetExperienceLevel();
            global::BigDouble savedContainerXp = effect.advancement.xpContainer.GetExperience();

            void Restore()
            {
                effect.advancement.LoadSaveData((JObject)advancementSave.obj.DeepClone());
                effect.advancement.levels = savedLevels;
                effect.advancement.xp = savedXp;
                ExperienceContainer_Helpers.SetLevel(
                    effect.advancement.xpContainer,
                    BigDoubleBridge.ToNew(savedLevels),
                    true);
                BigDouble containerXp = BigDoubleBridge.ToNew(
                    effect.advancement.xpContainer.GetExperience());
                effect.advancement.xpContainer.GainExperience(
                    BigDoubleBridge.ToOld(BigDoubleBridge.ToNew(savedContainerXp) - containerXp));
                effect.advancement.ApplyEffects();
                TimeRuneSO_LevelHelpers.SetRuneLevelRaw(investment, oldRuneLevel);
                investment.ApplyEffects();
            }

            void Prepare()
            {
                Restore();
                effect.advancement.xpContainer.SetLevel(1_000_000_000);
            }

            try
            {
                Prepare();
                TimeRuneSO_LevelHelpers.SetRuneLevelRaw(investment, 592);
                investment.ApplyEffects();
                List<BigDouble> expectedSingles = new List<BigDouble>();
                List<BigDouble> actualSingles = new List<BigDouble>();
                for (int i = 0; i < 5; i++)
                {
                    expectedSingles.Add(TimeRuneSO_LevelHelpers.GetOnLevelXpAmount(
                        investment, effect));
                    BigDouble before = BigDoubleBridge.ToNew(effect.advancement.GetCurrentXp());
                    TimeRuneSO_LevelHelpers.AddRuneLevels(investment, BigDouble.One);
                    BigDouble after = BigDoubleBridge.ToNew(effect.advancement.GetCurrentXp());
                    actualSingles.Add(after - before);
                }

                Prepare();
                TimeRuneSO_LevelHelpers.SetRuneLevelRaw(investment, 592);
                investment.ApplyEffects();
                BigDouble bulkBefore = BigDoubleBridge.ToNew(effect.advancement.GetCurrentXp());
                TimeRuneSO_LevelHelpers.AddRuneLevels(investment, 5);
                BigDouble bulkAfter = BigDoubleBridge.ToNew(effect.advancement.GetCurrentXp());
                BigDouble actualBulk = bulkAfter - bulkBefore;
                BigDouble expectedBulk = expectedSingles.Aggregate(
                    BigDouble.Zero, (sum, value) => sum + value);

                Check(actualSingles.Skip(1).All(value => value > 0),
                    "investment time rune single xp effect was zero after level 0");
                Check(actualSingles[4] > actualSingles[1],
                    $"investment time rune xp did not scale level={oldRuneLevel} "
                    + $"first={actualSingles[1]} fifth={actualSingles[4]}");
                for (int i = 0; i < actualSingles.Count; i++)
                {
                    Check(expectedSingles[i] <= 0
                        ? actualSingles[i] <= 0
                        : actualSingles[i] / expectedSingles[i] > 0.999
                            && actualSingles[i] / expectedSingles[i] < 1.001,
                        $"investment time rune single {i} xp={actualSingles[i]} "
                        + $"expected={expectedSingles[i]} level={oldRuneLevel + i}");
                }
                Check(actualBulk / expectedBulk > 0.999
                    && actualBulk / expectedBulk < 1.001,
                    $"investment time rune bulk xp={actualBulk} expected={expectedBulk}");
            }
            finally
            {
                Restore();
            }
        }
        private static void TestInvestmentTimeRunePurchasePath()
        {
            TimeRuneSO rune = Resources.FindObjectsOfTypeAll<TimeRuneSO>()
                .FirstOrDefault(x => x != null && x.GetName() == "Persist Persist");
            AdvancementSO.AdvancementInstantEffect effect = rune?.onLevelEffects
                .SelectMany(block => block.effectScripts)
                .OfType<AdvancementSO.AdvancementInstantEffect>()
                .FirstOrDefault(script => script.effectType == "GainXp"
                    && script.advancement != null);
            if (rune == null || effect == null)
            {
                Skip("Persist Persist purchase effect missing");
                return;
            }

            BigDouble oldRuneLevel = TimeRuneSO_LevelHelpers.GetRuneLevel(rune);
            int oldMirrorLevel = rune.level;
            double savedEffectValue = effect.effectValue;
            JsonSaveData advancementSave = effect.advancement.CollectSaveData();
            global::BigDouble savedLevels = effect.advancement.levels;
            global::BigDouble savedXp = effect.advancement.xp;
            int savedContainerLevel = effect.advancement.xpContainer.GetExperienceLevel();
            global::BigDouble savedContainerXp = effect.advancement.xpContainer.GetExperience();

            void Restore()
            {
                effect.advancement.LoadSaveData((JObject)advancementSave.obj.DeepClone());
                effect.advancement.levels = savedLevels;
                effect.advancement.xp = savedXp;
                ExperienceContainer_Helpers.SetLevel(
                    effect.advancement.xpContainer,
                    BigDoubleBridge.ToNew(savedLevels),
                    true);
                BigDouble containerXp = BigDoubleBridge.ToNew(
                    effect.advancement.xpContainer.GetExperience());
                effect.advancement.xpContainer.GainExperience(
                    BigDoubleBridge.ToOld(BigDoubleBridge.ToNew(savedContainerXp) - containerXp));
                effect.effectValue = savedEffectValue;
                effect.advancement.ApplyEffects();
                TimeRuneSO_LevelHelpers.SetRuneLevelRaw(rune, oldRuneLevel);
                rune.level = oldMirrorLevel;
                rune.ApplyEffects();
            }

            void Prepare()
            {
                Restore();
                effect.advancement.xpContainer.SetLevel(1_000_000_000);
            }

            try
            {
                Prepare();
                BigDouble currentExpected = TimeRuneSO_LevelHelpers.GetOnLevelXpAmount(
                    rune, effect);
                BigDouble currentBefore = BigDoubleBridge.ToNew(
                    effect.advancement.GetCurrentXp());
                rune.PurchaseLevel();
                BigDouble currentActual = BigDoubleBridge.ToNew(
                    effect.advancement.GetCurrentXp()) - currentBefore;
                Check(currentActual / currentExpected > 0.999
                    && currentActual / currentExpected < 1.001,
                    $"current level tooltip xp={currentActual} expected={currentExpected}");

                Prepare();
                TimeRuneSO_LevelHelpers.SetRuneLevelRaw(rune, BigDouble.Zero);
                rune.level = 31;
                BigDouble staleExpected = TimeRuneSO_LevelHelpers.GetOnLevelXpAmount(
                    rune, effect);
                BigDouble staleBefore = BigDoubleBridge.ToNew(effect.advancement.GetCurrentXp());
                rune.PurchaseLevel();
                BigDouble staleActual = BigDoubleBridge.ToNew(effect.advancement.GetCurrentXp())
                    - staleBefore;
                Check(TimeRuneSO_LevelHelpers.GetRuneLevel(rune) == 32,
                    $"stale sidecar did not advance level={TimeRuneSO_LevelHelpers.GetRuneLevel(rune)}");
                Check(staleActual / staleExpected > 0.999 && staleActual / staleExpected < 1.001,
                    $"stale sidecar xp={staleActual} expected={staleExpected}");

                Prepare();
                TimeRuneSO_LevelHelpers.SetRuneLevelRaw(rune, 167);
                rune.ApplyEffects();
                List<BigDouble> expected = new List<BigDouble>();
                List<BigDouble> actual = new List<BigDouble>();
                List<BigDouble> levels = new List<BigDouble>();
                for (int i = 0; i < 5; i++)
                {
                    expected.Add(TimeRuneSO_LevelHelpers.GetOnLevelXpAmount(rune, effect));
                    BigDouble before = BigDoubleBridge.ToNew(effect.advancement.GetCurrentXp());
                    rune.PurchaseLevel();
                    BigDouble after = BigDoubleBridge.ToNew(effect.advancement.GetCurrentXp());
                    actual.Add(after - before);
                    levels.Add(TimeRuneSO_LevelHelpers.GetRuneLevel(rune));
                }

                for (int i = 0; i < actual.Count; i++)
                {
                    Check(levels[i] == 168 + i,
                        $"purchase path level {i} sidecar={levels[i]} expected={168 + i}");
                    Check(expected[i] <= 0
                        ? actual[i] <= 0
                        : actual[i] / expected[i] > 0.999 && actual[i] / expected[i] < 1.001,
                        $"purchase path xp {i}={actual[i]} expected={expected[i]}");
                }
                Check(actual[4] > actual[1],
                    $"purchase path xp did not scale first={actual[1]} fifth={actual[4]}");

                Prepare();
                TimeRuneSO_LevelHelpers.SetRuneLevelRaw(rune, 167);
                rune.ApplyEffects();
                BigDouble liveExpected = TimeRuneSO_LevelHelpers.GetOnLevelXpAmount(rune, effect);
                BigDouble liveBefore = BigDoubleBridge.ToNew(effect.advancement.GetCurrentXp());
                rune.PurchaseLevel();
                BigDouble liveActual = BigDoubleBridge.ToNew(effect.advancement.GetCurrentXp())
                    - liveBefore;
                Check(liveActual / liveExpected > 0.999 && liveActual / liveExpected < 1.001,
                    $"live tooltip xp={liveActual} expected={liveExpected}");
                Prepare();
                TimeRuneSO_LevelHelpers.SetRuneLevelRaw(rune, 27);
                rune.ApplyEffects();
                BigDouble level27Expected = TimeRuneSO_LevelHelpers.GetOnLevelXpAmount(rune, effect);
                BigDouble level27Before = BigDoubleBridge.ToNew(effect.advancement.GetCurrentXp());
                rune.PurchaseLevel();
                BigDouble level27Actual = BigDoubleBridge.ToNew(effect.advancement.GetCurrentXp())
                    - level27Before;
                Check(level27Actual / level27Expected > 0.999
                    && level27Actual / level27Expected < 1.001,
                    $"level 27 tooltip xp={level27Actual} expected={level27Expected}");

                Prepare();
                TimeRuneSO_LevelHelpers.SetRuneLevelRaw(rune, 167);
                rune.ApplyEffects();
                BigDouble bulkBefore = BigDoubleBridge.ToNew(effect.advancement.GetCurrentXp());
                TimeRuneSO_LevelHelpers.AddRuneLevels(rune, 5);
                BigDouble bulkActual = BigDoubleBridge.ToNew(effect.advancement.GetCurrentXp())
                    - bulkBefore;
                BigDouble bulkExpected = expected.Aggregate(
                    BigDouble.Zero, (sum, value) => sum + value);
                Check(bulkActual / bulkExpected > 0.999 && bulkActual / bulkExpected < 1.001,
                    $"purchase path bulk xp={bulkActual} expected={bulkExpected}");

                Restore();
                rune.ApplyEffects();
                BigDouble bulkStartLevels = BigDoubleBridge.ToNew(effect.advancement.levels);
                TimeRuneSO_LevelHelpers.AddRuneLevels(rune, 100);
                BigDouble bulkLevelGain = BigDoubleBridge.ToNew(effect.advancement.levels)
                    - bulkStartLevels;
                BigDouble bulkFinalXp = BigDoubleBridge.ToNew(effect.advancement.GetCurrentXp());
                Restore();
                rune.ApplyEffects();
                for (int i = 0; i < 100; i++)
                {
                    TimeRuneSO_LevelHelpers.AddRuneLevels(rune, BigDouble.One);
                }
                BigDouble singleLevelGain = BigDoubleBridge.ToNew(effect.advancement.levels)
                    - bulkStartLevels;
                BigDouble singleFinalXp = BigDoubleBridge.ToNew(effect.advancement.GetCurrentXp());
                Check(singleLevelGain == bulkLevelGain
                    && singleFinalXp / bulkFinalXp > 0.999
                    && singleFinalXp / bulkFinalXp < 1.001,
                    $"bulk power parity levels={bulkLevelGain}/{singleLevelGain} "
                    + $"xp={bulkFinalXp}/{singleFinalXp}");

            }
            finally
            {
                Restore();
            }
        }

        private static void TestResearchCostModel()
        {
            List<ResearchSO> researches = Resources.FindObjectsOfTypeAll<ResearchSO>()
                .Where(x => x != null && x.researchCost != null)
                .ToList();
            foreach (ResearchSO research in researches)
            {
                foreach (int level in new[] { 1, 2, 3, 10, 100, 1000 })
                {
                    ResourceCostList raw = research.researchCost
                        .SetToLevel(research.researchCostPerLevel, level);
                    if (research.researchCostWedges != null)
                    {
                        raw = raw.Add(ResourceCostWedge.CombineNext(
                            research.researchCostWedges, level));
                    }
                    ResourceCostList model = ResearchSO_Helpers.GetDevelopmentCostAtLevelBig(
                        research, level);
                    CheckCostsEqual(raw, model,
                        $"research-level name={research.GetName()} level={level}");
                }

                foreach (int count in new[] { 1, 2, 3, 7 })
                {
                    ResourceCostList raw = research.researchCost
                        .SetToLevelSum(research.researchCostPerLevel, count - 1);
                    if (research.researchCostWedges != null)
                    {
                        raw = raw.Add(ResourceCostWedge.CombineTotal(
                            research.researchCostWedges, count));
                    }
                    ResourceCostList model = ResearchSO_Helpers.GetBatchDevelopmentCostBig(
                        research, BigDouble.Zero, count);
                    CheckCostsEqual(raw, model,
                        $"research-batch name={research.GetName()} count={count}");
                }
            }

            ResearchSO ascend = Resources.FindObjectsOfTypeAll<ResearchSO>()
                .FirstOrDefault(x => x != null && x.GetName() == "AscendExpansion");
            if (ascend != null)
            {
                Check(ResearchSO_Helpers.GetDevelopmentCostLevelBig(ascend)
                        == ResearchSO_LevelHelpers.GetPurchasedLevels(ascend),
                    "ascend development cost level does not match purchased level");
                BigDouble originalQueued = ResearchSO_LevelHelpers.GetQueuedLevels(ascend);
                try
                {
                    ResearchSO_LevelHelpers.SetQueuedLevels(ascend, originalQueued + BigDouble.One);
                    BigDouble expectedLevel = ResearchSO_LevelHelpers.GetQueuedPurchasedLevel(ascend)
                        + BigDouble.One;
                    CheckCostsEqual(
                        ResearchSO_Helpers.GetDevelopmentCostAtLevelBig(ascend, expectedLevel),
                        ResearchSO_Helpers.GetDevelopmentCostBig(ascend),
                        "research queued cost display");
                }
                finally
                {
                    ResearchSO_LevelHelpers.SetQueuedLevels(ascend, originalQueued);
                }
            }
        }

        private static void TestCostRefresh()
        {
            StructureSO structure = Resources.FindObjectsOfTypeAll<StructureSO>()
                .FirstOrDefault(x => x != null
                    && x.structureType != null
                    && x.baseCost != null
                    && x.baseCost.costs.Count > 0);
            if (structure != null)
            {
                BigDouble originalQuantity = StructureSO_LevelHelpers.GetQuantity(structure);
                BigDouble originalQueued = StructureSO_LevelHelpers.GetQueuedQuantity(structure);
                int rankSize = structure.structureType.overrideRankDefault
                    ? Math.Max(1, structure.structureType.overrideRank)
                    : Math.Max(1, GlobalValues.instance.structureLevelsPerRank);
                try
                {
                    StructureSO_LevelHelpers.SetQuantity(structure, rankSize + 1);
                    StructureSO_LevelHelpers.SetQueuedQuantity(structure, BigDouble.Zero);
                    ResourceCostList next = structure.GetNextCost();
                    CheckCostsEqual(
                        StructureSO_Helpers.GetNextCostAt(structure, rankSize + 1),
                        next,
                        "structure rank refresh");
                    BigDouble before = StructureSO_LevelHelpers.GetQuantity(structure);
                    StructureSO_LevelHelpers.SetQuantity(structure, rankSize * 2 + 1);
                    ResourceCostList refreshed = structure.GetNextCost();
                    Check(before != StructureSO_LevelHelpers.GetQuantity(structure),
                        "structure quantity did not change");
                    CheckCostsEqual(
                        StructureSO_Helpers.GetNextCostAt(structure, rankSize * 2 + 1),
                        refreshed,
                        "structure cost refresh after level change");
                }
                finally
                {
                    StructureSO_LevelHelpers.SetQuantity(structure, originalQuantity);
                    StructureSO_LevelHelpers.SetQueuedQuantity(structure, originalQueued);
                    structure.ApplyRankCostMods();
                }
            }

            StructureSO purchaseStructure = Resources.FindObjectsOfTypeAll<StructureSO>()
                .FirstOrDefault(x => x != null
                    && x.structureType != null
                    && x.baseCost != null
                    && x.baseCost.costs.Count > 0);
            if (purchaseStructure != null)
            {
                List<ResourceSnapshot> snapshot = CaptureResources();
                int originalSelection = GlobalVariables.GetMultiBuy().AsInt();
                BigDouble originalQuantity = StructureSO_LevelHelpers.GetQuantity(purchaseStructure);
                BigDouble originalQueued = StructureSO_LevelHelpers.GetQueuedQuantity(purchaseStructure);
                BigDouble originalStructureCost = BigDoubleBridge.ToNew(
                    Player.GetStructureCost().value);
                try
                {
                    ResetActionQueue();
                    SetResources(16);
                    Player.GetStructureCost().SetValue(100.0);
                    StructureSO_LevelHelpers.SetQuantity(purchaseStructure, BigDouble.Zero);
                    StructureSO_LevelHelpers.SetQueuedQuantity(purchaseStructure, BigDouble.Zero);
                    purchaseStructure.ApplyRankCostMods();
                    GlobalVariables.GetMultiBuy().SetValue(5);
                    ResourceCostList before = purchaseStructure.GetNextCost();
                    purchaseStructure.Purchase(false);
                    BigDouble total = StructureSO_LevelHelpers.GetQuantity(purchaseStructure)
                        + StructureSO_LevelHelpers.GetQueuedQuantity(purchaseStructure);
                    Check(total > 0, "structure purchase queued nothing");
                    ResourceCostList after = purchaseStructure.GetNextCost();
                    CheckCostsEqual(
                        StructureSO_Helpers.GetNextCostAt(purchaseStructure, total),
                        after,
                        "structure cost refresh after purchase");
                    CheckCostsEqual(before, after, "structure cost changed after purchase");
                }
                finally
                {
                    GlobalVariables.GetMultiBuy().SetValue(originalSelection);
                    ResetActionQueue();
                    RestoreResources(snapshot);
                    Player.GetStructureCost().SetValue(originalStructureCost);
                    StructureSO_LevelHelpers.SetQuantity(purchaseStructure, originalQuantity);
                    StructureSO_LevelHelpers.SetQueuedQuantity(purchaseStructure, originalQueued);
                    purchaseStructure.ApplyRankCostMods();
                }
            }

            ResearchSO research = Resources.FindObjectsOfTypeAll<ResearchSO>()
                .FirstOrDefault(x => x != null && x.GetName() == "AscendExpansion");
            if (research != null)
            {
                BigDouble originalQueued = ResearchSO_LevelHelpers.GetQueuedLevels(research);
                try
                {
                    ObservingCache cache = new ObservingCache(
                        research.GetDevelopCostObservers()).EnsureUpdate();
                    ResearchSO_LevelHelpers.SetQueuedLevels(
                        research, originalQueued + BigDouble.One);
                    Check(cache.IsUpdated(), "research cost observer did not refresh");
                }
                finally
                {
                    ResearchSO_LevelHelpers.SetQueuedLevels(research, originalQueued);
                }
            }
        }

        private static void TestRealAttributeSingle()
        {
            StructureSO structure = Resources.FindObjectsOfTypeAll<StructureSO>()
                .FirstOrDefault(x => x != null && x.GetName().IndexOf("Wisdom", StringComparison.OrdinalIgnoreCase) >= 0)
                ?? Resources.FindObjectsOfTypeAll<StructureSO>().FirstOrDefault(x => x != null && x.structureType != null);
            if (structure == null)
            {
                Skip("real attribute target missing");
                return;
            }

            BigDouble originalQuantity = StructureSO_LevelHelpers.GetQuantity(structure);
            BigDouble originalQueued = StructureSO_LevelHelpers.GetQueuedQuantity(structure);
            int originalEcho = structure.queuedEchos;
            int originalCompleted = structure.completedEchos;
            BigDouble originalSelfBonus = StructureSO_LevelHelpers.GetSelfBonusLevels(structure);
            global::BigDouble originalBuildSpeed = structure.buildSpeed.GetValue();
            global::BigDouble originalPlayerSpeed = Player.GetBuildSpeed().value.GetValue();
            int originalBonusMax = GlobalValues.instance.structureStackBonusSpeedMax;
            try
            {
                ResetActionQueue();
                StructureSO_LevelHelpers.SetQuantity(structure, originalQuantity);
                StructureSO_LevelHelpers.SetQueuedQuantity(structure, 0);
                structure.queuedEchos = 0;
                structure.completedEchos = 0;
                GlobalValues.instance.structureStackBonusSpeedMax = 0;
                structure.buildSpeed.Clear();
                structure.buildSpeed.SetBase(100.0);
                Player.GetBuildSpeed().value.Clear();
                Player.GetBuildSpeed().value.SetBase(100.0);
                structure.QueueBuild(1);
                structure.currentBuildTime = new global::BigDouble(0.001);
                structure.queueTimeLeft = structure.currentBuildTime;
                long started = System.Diagnostics.Stopwatch.GetTimestamp();
                ActionManager.instance.actionableItems.Increment(1.0f);
                double ms = (System.Diagnostics.Stopwatch.GetTimestamp() - started) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
                Check(StructureSO_LevelHelpers.GetQuantity(structure) >= originalQuantity + 1,
                    $"real attribute did not complete q={StructureSO_LevelHelpers.GetQuantity(structure)}");
                Check(ms < 250.0, $"real attribute single slow={ms:F1}ms");
                Debug.Log($"[MultiBuyTest] real-attribute-single name={structure.GetName()} q={StructureSO_LevelHelpers.GetQuantity(structure)} echo={structure.queuedEchos} powerBonus={StructureSO_LevelHelpers.GetSelfBonusLevels(structure)} ms={ms:F3}");
            }
            catch (Exception exception)
            {
                Fail("real attribute single threw " + exception);
            }
            finally
            {
                ResetActionQueue();
                StructureSO_LevelHelpers.SetQuantity(structure, originalQuantity);
                StructureSO_LevelHelpers.SetQueuedQuantity(structure, originalQueued);
                structure.queuedEchos = originalEcho;
                structure.completedEchos = originalCompleted;
                StructureSO_LevelHelpers.SetSelfBonusLevels(structure, originalSelfBonus);
                structure.ApplyRankEffects();
                structure.ApplyRankCostMods();
                structure.ApplyDrain();
                structure.buildSpeed.Clear();
                structure.buildSpeed.SetBase(originalBuildSpeed);
                Player.GetBuildSpeed().value.Clear();
                Player.GetBuildSpeed().value.SetBase(originalPlayerSpeed);
                GlobalValues.instance.structureStackBonusSpeedMax = originalBonusMax;
            }
        }
        private static void TestResearchRealSave()
        {
            string[] targets = { "Expert Wizardry", "Expert Alchemy", "Ascend Mysticism", "Ascend Alchemy", "Improved Study" };
            foreach (string target in targets)
            {
                ResearchSO research = Resources.FindObjectsOfTypeAll<ResearchSO>()
                    .FirstOrDefault(x => x != null
                        && x.researchCost != null
                        && x.researchCost.costs.Count > 0
                        && x.GetName().IndexOf(target, StringComparison.OrdinalIgnoreCase) >= 0);
                if (research == null)
                {
                    Skip("real-save research missing " + target);
                    continue;
                }

                RunStage("research-real:" + target, () => RunRealResearch(research, target));
            }

            RunStage("research-bulk", TestResearchBulkLayers);
            RunStage("research-sidecar", TestResearchBigDoubleFields);
        }

        private static void RunRealResearch(ResearchSO research, string label)
        {
            BigDouble originalLevel = ResearchSO_LevelHelpers.GetPurchasedLevels(research);
            BigDouble originalQueued = ResearchSO_LevelHelpers.GetQueuedLevelsRaw(research);
            BigDouble originalSelfBonus = ResearchSO_LevelHelpers.GetSelfBonusLevels(research);
            bool originalDeveloping = research.isDeveloping;
            bool originalActive = research.isActive;
            BigDouble maxQueued = BigDouble.Zero;
            try
            {
                foreach (int selection in new[] { 5, 25, 1000 })
                {
                    SetSelection(selection);
                    ResearchSO_LevelHelpers.SetLevel(research, originalLevel);
                    ResearchSO_LevelHelpers.SetQueuedLevels(research, BigDouble.Zero);
                    research.isDeveloping = false;
                    research.isActive = false;
                    BigDouble startLevel = ResearchSO_LevelHelpers.GetPurchasedLevels(research)
                        + ResearchSO_LevelHelpers.GetQueuedLevels(research);
                    BigDouble levelCap = research.HasMaxLevel()
                        ? BigDouble.Max(research.maxLevel - startLevel, BigDouble.Zero)
                        : BigDouble.PositiveInfinity;
                    BigDouble upperBound = ResearchSO_Helpers.GetMaxAffordableByCost(
                        research, startLevel, levelCap);
                    BigDouble range = ResearchSO_Helpers.GetMaxWithinDevelopRange(
                        research, startLevel, levelCap);
                    BigDouble expectedMax = BigDouble.Min(
                        BigDouble.Min(MultiBuy_Helpers.ResolveFloor(upperBound), range), levelCap).floor();
                    maxQueued = BigDouble.Max(maxQueued, expectedMax);
                    long started = System.Diagnostics.Stopwatch.GetTimestamp();
                    research.QueueDevelopment();
                    BigDouble queued = ResearchSO_LevelHelpers.GetQueuedLevels(research);
                    double ms = (System.Diagnostics.Stopwatch.GetTimestamp() - started) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
                    Check(queued <= BigDouble.Max(expectedMax, BigDouble.One),
                        $"real research overflow {label} queued={queued} expected={expectedMax}");
                    Debug.Log($"[MultiBuyTest] research-real name={research.GetName()} selection={selection} queued={queued} expectedMax={expectedMax} ms={ms:F3}");
                }
            }
            catch (Exception exception)
            {
                Fail($"real-save research {label} threw " + exception);
            }
            finally
            {
                if (!originalDeveloping && research.IsDeveloping())
                {
                    research.CancelDevelopment();
                }
                if (!originalDeveloping)
                {
                }
                ResearchSO_LevelHelpers.SetLevel(research, originalLevel);
                ResearchSO_LevelHelpers.SetQueuedLevels(research, originalQueued);
                ResearchSO_LevelHelpers.SetSelfBonusLevels(research, originalSelfBonus);
                research.isDeveloping = originalDeveloping;
                research.isActive = originalActive;
            }

            if (label.IndexOf("Expert Wizardry", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                Debug.Log($"[MultiBuyTest] research-real max={maxQueued} for {label}");
            }
        }

        private static void TestResearchRepeatedFivePercent(ResearchSO research)
        {
            SetResources(1000, true);
            foreach (ResourceSO resource in Resources.FindObjectsOfTypeAll<ResourceSO>().Distinct())
            {
                resource.ClearUsage();
                if (resource.bandwidthResource)
                {
                    resource.maxQuantity = new ValueModifierRecord(1000.0);
                    resource.quantity = global::BigDouble.Zero;
                }
                else
                {
                    resource.quantity = BigDoubleBridge.ToOld(BigDouble.Pow(10, 3));
                }
            }

            ResearchSO_LevelHelpers.SetLevel(research, BigDouble.Zero);
            ResearchSO_LevelHelpers.SetQueuedLevels(research, BigDouble.Zero);
            research.isDeveloping = false;
            research.isActive = false;
            SetSelection(5);
            BigDouble totalQueued = BigDouble.Zero;
            bool exhausted = false;
            for (int i = 0; i < 200; i++)
            {
                BigDouble before = ResearchSO_LevelHelpers.GetQueuedLevels(research);
                research.QueueDevelopment();
                BigDouble after = ResearchSO_LevelHelpers.GetQueuedLevels(research);
                BigDouble added = after - before;
                totalQueued += added;
                if (added <= 0)
                {
                    exhausted = true;
                    break;
                }
            }

            ResourceTuple cost = research.GetDevelopmentCostAtLevel(
                research.GetLevel() + research.GetQueuedLevels() + 1).costs.FirstOrDefault();
            if (research.IsDeveloping())
            {
                research.CancelDevelopment();
            }
            Check(totalQueued > 0, "repeated research queued nothing");
            Check(totalQueued <= 1100, $"repeated research overspent total={totalQueued}");
            Check(exhausted || (cost.resource != null && cost.resource.GetMissing() <= 0), $"repeated research did not exhaust advances total={totalQueued} missing={cost.resource?.GetMissing()}");
            Debug.Log($"[MultiBuyTest] research-repeat total={totalQueued} exhausted={exhausted} missing={cost.resource?.GetMissing()}");
        }
        private static void TestResearchBulkLayers()
        {
            ResearchSO research = Resources.FindObjectsOfTypeAll<ResearchSO>()
                .FirstOrDefault(x => x != null
                    && x.researchCost != null
                    && x.researchCost.costs.Count > 0
                    && x.GetName().IndexOf("Expert Wizardry", StringComparison.OrdinalIgnoreCase) >= 0);
            if (research == null)
            {
                Skip("bulk research target missing");
                return;
            }

            BigDouble originalLevel = ResearchSO_LevelHelpers.GetPurchasedLevels(research);
            BigDouble originalQueued = ResearchSO_LevelHelpers.GetQueuedLevelsRaw(research);
            BigDouble originalSelfBonus = ResearchSO_LevelHelpers.GetSelfBonusLevels(research);
            bool originalDeveloping = research.isDeveloping;
            bool originalActive = research.isActive;
            int originalMaxLevel = research.maxLevel;
            global::BigDouble originalLeeway = research.leewayPoints.GetValue();
            var originalPrerequisites = research.levelPrerequisites?.prerequisites?.ToList();
            var originalTypeLevels = research.researchTypes
                .Select(type => (Type: type, Value: type.maxInvestmentLevel.GetValue()))
                .ToList();
            var originalBandwidth = Resources.FindObjectsOfTypeAll<ResourceSO>()
                .Where(resource => resource != null && resource.bandwidthResource)
                .Distinct()
                .Select(resource => (Resource: resource, Value: resource.maxQuantity.GetValue()))
                .ToList();
            try
            {
                research.maxLevel = 0;
                research.leewayPoints.Clear();
                research.leewayPoints.SetBase(1000000);
                research.levelPrerequisites?.prerequisites?.Clear();
                foreach (ResearchTypeSO type in research.researchTypes)
                {
                    type.maxInvestmentLevel.Clear();
                    type.maxInvestmentLevel.SetBase(1000000);
                }

                TestResearchRepeatedFivePercent(research);
                var scales = new (string Name, BigDouble Value)[]
                {
                    ("1e6", BigDouble.Pow(10, 6)),
                    ("eee1000", new BigDouble("eee1000")),
                    ("F10", new BigDouble("10^^10")),
                    ("F1000", new BigDouble("10^^1000")),
                    ("F1e308", new BigDouble("10^^1e308"))
                };

                foreach ((string scaleName, BigDouble value) in scales)
                {
                    research.leewayPoints.Clear();
                    research.leewayPoints.SetBase(BigDoubleBridge.ToOld(value));
                    foreach (ResearchTypeSO type in research.researchTypes)
                    {
                        type.maxInvestmentLevel.Clear();
                        type.maxInvestmentLevel.SetBase(BigDoubleBridge.ToOld(value));
                    }

                    foreach (int selection in new[] { 5, 25, 1000 })
                    {
                        SetResources(value, true);
                        SetBandwidthMax(value);
            ResearchSO_LevelHelpers.SetQueuedLevels(research, BigDouble.Zero);
            research.isDeveloping = false;
            research.isActive = false;
                        SetSelection(selection);

                        BigDouble startLevel = ResearchSO_LevelHelpers.GetPurchasedLevels(research)
                            + ResearchSO_LevelHelpers.GetQueuedLevels(research);
                        BigDouble maxAffordable = ResearchSO_Helpers.GetMaxAffordableByCost(
                            research, startLevel, BigDouble.PositiveInfinity);
                        BigDouble expected = BigDouble.Min(
                            MultiBuy_Helpers.ResolveFloor(maxAffordable),
                            ResearchSO_Helpers.GetMaxWithinDevelopRange(
                                research, startLevel, BigDouble.PositiveInfinity)).floor();

                        long started = System.Diagnostics.Stopwatch.GetTimestamp();
                        research.QueueDevelopment();
                        BigDouble queued = ResearchSO_LevelHelpers.GetQueuedLevels(research);
                        double ms = (System.Diagnostics.Stopwatch.GetTimestamp() - started) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
                        Check(queued > 0, $"bulk research queued 0 at {scaleName} selection={selection}");
                        BigDouble difference = queued - expected;
                        Check(BigDouble.Abs(difference) <= BigDouble.One,
                            $"bulk research mismatch {scaleName} selection={selection} queued={queued} expected={expected}");
                        Check(ms < 25, $"bulk research slow {ms:F1}ms");
                        Debug.Log($"[MultiBuyTest] research-bulk name={research.GetName()} scale={scaleName} selection={selection} queued={queued} expected={expected} ms={ms:F3}");
                    }
                }

                    BigDouble completionScale = new BigDouble("10^^1e308");
                    SetResources(completionScale, true);
                    SetBandwidthMax(completionScale);
                    ResearchSO_LevelHelpers.SetLevel(research, BigDouble.Zero);
                    ResearchSO_LevelHelpers.SetQueuedLevels(research, BigDouble.Zero);
                    research.isDeveloping = false;
                    research.isActive = false;
                    SetSelection(5);
                    research.QueueDevelopment();
                    BigDouble completionQueue = ResearchSO_LevelHelpers.GetQueuedLevels(research);
                    long completionStarted = System.Diagnostics.Stopwatch.GetTimestamp();
                    research.IncrementResearchStage();
                    double completionMs = (System.Diagnostics.Stopwatch.GetTimestamp() - completionStarted) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
                    BigDouble completedLevel = ResearchSO_LevelHelpers.GetLevel(research);
                    Check(completedLevel >= completionQueue,
                        $"bulk research completion level={completedLevel} queued={completionQueue}");
                    Check(completionMs < 1000.0,
                        $"bulk research completion slow {completionMs:F1}ms queued={completionQueue}");
                    Debug.Log($"[MultiBuyTest] research-complete queued={completionQueue} level={completedLevel} ms={completionMs:F3}");

                    SetResources(completionScale, true);
                    SetBandwidthMax(completionScale);
                    foreach (ResourceTuple cost in research.researchCost.costs)
                    {
                        cost.resource?.ClearUsage();
                    }
                    ResearchSO_LevelHelpers.SetLevel(research, BigDouble.Zero);
                    ResearchSO_LevelHelpers.SetQueuedLevels(research, BigDouble.Zero);
                    research.isDeveloping = false;
                    research.isActive = false;
                    research.QueueDevelopment();
                    BigDouble secondQueue = ResearchSO_LevelHelpers.GetQueuedLevels(research);
                    completionStarted = System.Diagnostics.Stopwatch.GetTimestamp();
                    research.IncrementResearchStage();
                    completionMs = (System.Diagnostics.Stopwatch.GetTimestamp() - completionStarted) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
                    Check(completionMs < 5.0, $"warm bulk research completion slow {completionMs:F3}ms");
                    Debug.Log($"[MultiBuyTest] research-complete-warm queued={secondQueue} level={ResearchSO_LevelHelpers.GetLevel(research)} ms={completionMs:F3}");
            }
            catch (Exception exception)
            {
                Fail("bulk research threw " + exception);
            }
            finally
            {
                if (research.IsDeveloping())
                {
                    research.CancelDevelopment();
                }
                ResearchSO_LevelHelpers.SetLevel(research, originalLevel);
                ResearchSO_LevelHelpers.SetQueuedLevels(research, originalQueued);
                ResearchSO_LevelHelpers.SetSelfBonusLevels(research, originalSelfBonus);
                research.isDeveloping = originalDeveloping;
                research.isActive = originalActive;
                research.maxLevel = originalMaxLevel;
                research.leewayPoints.Clear();
                research.leewayPoints.SetBase(originalLeeway);
                if (research.levelPrerequisites?.prerequisites != null)
                {
                    research.levelPrerequisites.prerequisites.Clear();
                    if (originalPrerequisites != null)
                    {
                        research.levelPrerequisites.prerequisites.AddRange(originalPrerequisites);
                    }
                }
                research.ApplyEffects();
                foreach ((ResearchTypeSO type, BigDouble value) in originalTypeLevels)
                {
                    type.maxInvestmentLevel.Clear();
                    type.maxInvestmentLevel.SetBase(value);
                }
                foreach ((ResourceSO resource, global::BigDouble value) in originalBandwidth)
                {
                    resource.maxQuantity.Clear();
                    resource.maxQuantity.SetBase(value);
                }
                InflateResources();
            }
        }
        private static void TestResearchBigDoubleFields()
        {
            ResearchSO research = Resources.FindObjectsOfTypeAll<ResearchSO>()
                .FirstOrDefault(x => x != null && x.researchCost != null && x.researchCost.costs.Count > 0);
            if (research == null)
            {
                Skip("research sidecar target missing");
                return;
            }

            BigDouble originalLevel = ResearchSO_LevelHelpers.GetPurchasedLevels(research);
            BigDouble originalQueued = ResearchSO_LevelHelpers.GetQueuedLevelsRaw(research);
            BigDouble originalSelfBonus = ResearchSO_LevelHelpers.GetSelfBonusLevels(research);
            try
            {
                BigDouble huge = BigDouble.Pow(10, 400);
                ResearchSO_LevelHelpers.SetLevel(research, huge);
                ResearchSO_LevelHelpers.SetQueuedLevels(research, huge + 123);
                ResearchSO_LevelHelpers.SetSelfBonusLevels(research, huge + 456);

                Check(ResearchSO_LevelHelpers.GetPurchasedLevels(research) == huge, "research level sidecar");
                Check(ResearchSO_LevelHelpers.GetQueuedLevelsRaw(research) == huge + 123, "research queue sidecar");
                Check(ResearchSO_LevelHelpers.GetSelfBonusLevels(research) == huge + 456, "research self bonus sidecar");
                Check(ResearchSO_LevelHelpers.GetLevel(research) >= huge, "research level getter sidecar");
                Check(research.GetDisplayType().Contains("Lv"), "research display sidecar");
                Check(research.GetLevelFrac().Contains("e"), "research level frac sidecar");
                ResourceCostList devCost = research.GetDevelopmentCost();
                Check(devCost.costs.Count > 0, "research cost sidecar empty");
                foreach (ResourceTuple cost in devCost.costs)
                {
                    BigDouble value = BigDoubleBridge.ToNew(cost.GetValue());
                    Check(!BigDouble.IsNaN(value) && !BigDouble.IsInfinity(value)
                        && value >= 0, $"research cost sidecar bad {value}");
                }
                Debug.Log($"[MultiBuyTest] research-cost level={ResearchSO_LevelHelpers.GetPurchasedLevels(research)} first={BigDoubleBridge.ToNew(devCost.costs[0].GetValue())}");

                JsonSaveData save = research.CollectSaveData();
                Check(BigDouble.Parse(save.obj["level"].ToString()) == huge, "research save level");
                Check(BigDouble.Parse(save.obj["queuedLevels"].ToString()) == huge + 123, "research save queue");
                Check(BigDouble.Parse(save.obj["selfBonusLevels"].ToString()) == huge + 456, "research save self bonus");

                ResearchSO_LevelHelpers.SetLevel(research, BigDouble.Zero);
                ResearchSO_LevelHelpers.SetQueuedLevels(research, BigDouble.Zero);
                ResearchSO_LevelHelpers.SetSelfBonusLevels(research, BigDouble.Zero);
                ResearchSO_LoadSaveData.ApplyPending(
                    research, ResearchSO_LoadSaveData.ReadPending(save.obj));
                Check(ResearchSO_LevelHelpers.GetPurchasedLevels(research) == huge, "research load level");
                Check(ResearchSO_LevelHelpers.GetQueuedLevelsRaw(research) == huge + 123, "research load queue");
                Check(ResearchSO_LevelHelpers.GetSelfBonusLevels(research) == huge + 456, "research load self bonus");

                Debug.Log($"[MultiBuyTest] research-sidecar level={ResearchSO_LevelHelpers.GetPurchasedLevels(research)} queued={ResearchSO_LevelHelpers.GetQueuedLevelsRaw(research)} self={ResearchSO_LevelHelpers.GetSelfBonusLevels(research)} display={research.GetDisplayType()}");
            }
            catch (Exception exception)
            {
                Fail("research sidecar threw " + exception);
            }
            finally
            {
                ResearchSO_LevelHelpers.SetLevel(research, originalLevel);
                ResearchSO_LevelHelpers.SetQueuedLevels(research, originalQueued);
                ResearchSO_LevelHelpers.SetSelfBonusLevels(research, originalSelfBonus);
            }
        }
        private static void TestOrbEffect()
        {
            ResourceSO orb = ResourceSO.All.FirstOrDefault(x => x != null
                && (x.GetName() ?? string.Empty).IndexOf("Orb Advancement", StringComparison.OrdinalIgnoreCase) >= 0);
            ResourceSO orbXp = ResourceSO.All.FirstOrDefault(x => x != null
                && (x.GetName() ?? string.Empty).IndexOf("Orb Xp", StringComparison.OrdinalIgnoreCase) >= 0);
            if (orb == null || orbXp == null)
            {
                Skip("orb effect target missing");
                return;
            }

            BigDouble originalApplied = ResourceSO_Helpers.GetAppliedLevels(orbXp);
            BigDouble originalMax = BigDoubleBridge.ToNew(orb.maxQuantity.GetValue());
            try
            {
                ResourceSO_Helpers.SetAppliedLevels(orbXp, BigDouble.Pow(10, 10));
                orb.maxQuantity.SetBase(originalMax.ToDouble());
                orbXp.ApplyLevels();
                BigDouble after = BigDoubleBridge.ToNew(orb.maxQuantity.GetValue());
                Debug.Log($"[OrbEffect] before={originalMax} after={after} applied={ResourceSO_Helpers.GetAppliedLevels(orbXp)}");
                Check(after > originalMax + 1000000000.0,
                    $"orb effect gain failed {originalMax} -> {after}");
            }
            catch (Exception exception)
            {
                Fail("orb effect threw " + exception);
            }
            finally
            {
                ResourceSO_Helpers.SetAppliedLevels(orbXp, originalApplied);
                orb.maxQuantity.SetBase(originalMax.ToDouble());
                orbXp.ApplyLevels();
            }
        }

        private static void TestAccuracy()
        {
            StructureSO structure = Resources.FindObjectsOfTypeAll<StructureSO>()
                .FirstOrDefault(x => x != null && x.baseCost != null && x.baseCost.costs.Count > 0);
            UpgradeSO upgrade = Resources.FindObjectsOfTypeAll<UpgradeSO>()
                .FirstOrDefault(x => x != null && x.resourceCost != null && x.resourceCost.costs.Count > 0);
            ResearchSO research = Resources.FindObjectsOfTypeAll<ResearchSO>()
                .FirstOrDefault(x => x != null && x.researchCost != null && x.researchCost.costs.Count > 0);

            if (structure == null || upgrade == null || research == null)
            {
                Skip("accuracy targets missing");
                return;
            }

            Player.GetStructureCost().SetValue(100.0);
            int originalResearchMaxLevel = research.maxLevel;
            global::BigDouble originalResearchLeeway = research.leewayPoints.GetValue();
            var originalResearchPrerequisites = research.levelPrerequisites?.prerequisites?.ToList();
            research.maxLevel = 100000;
            research.leewayPoints.SetBase(1000000);
            research.levelPrerequisites?.prerequisites?.Clear();

            var scales = new (string Name, BigDouble Value)[]
            {
                ("1", BigDouble.One),
                ("10", BigDouble.Pow(10, 1)),
                ("100", BigDouble.Pow(10, 2)),
                ("1e3", BigDouble.Pow(10, 3)),
                ("1e4", BigDouble.Pow(10, 4)),
                ("1e5", BigDouble.Pow(10, 5)),
                ("1e6", BigDouble.Pow(10, 6)),
                ("1e9", BigDouble.Pow(10, 9)),
                ("1e12", BigDouble.Pow(10, 12)),
                ("1e18", BigDouble.Pow(10, 18)),
                ("1e39", BigDouble.Pow(10, 39)),
                ("1e40", BigDouble.Pow(10, 40)),
                ("1e41", BigDouble.Pow(10, 41)),
                ("1e48", BigDouble.Pow(10, 48)),
                ("1e96", BigDouble.Pow(10, 96)),
                ("1e192", BigDouble.Pow(10, 192)),
                ("1e308", BigDouble.Pow(10, 308)),
                ("1e1e308", BigDouble.Pow(10, BigDouble.Pow(10, 308))),
                ("eee1000", new BigDouble("eee1000")),
                ("F10", new BigDouble("10^^10")),
                ("F1000", new BigDouble("10^^1000")),
                ("F1e308", new BigDouble("10^^1e308"))
            };

            try
            {
                foreach ((string name, BigDouble value) in scales)
                {
                    SetResources(value, true);
                    VerifyStructureAccuracy(structure, name, value);
                    SetResources(value, true);
                    VerifyUpgradeAccuracy(upgrade, name, value);
                    SetResources(value, true);
                    VerifyResearchAccuracy(research, name, value);
                }
            }
            finally
            {
                research.maxLevel = originalResearchMaxLevel;
                research.leewayPoints.Clear();
                research.leewayPoints.SetBase(originalResearchLeeway);
                if (research.levelPrerequisites?.prerequisites != null)
                {
                    research.levelPrerequisites.prerequisites.Clear();
                    if (originalResearchPrerequisites != null)
                    {
                        research.levelPrerequisites.prerequisites.AddRange(originalResearchPrerequisites);
                    }
                }
                InflateResources();
            }
        }

        private static void VerifyStructureAccuracy(StructureSO structure, string scaleName, BigDouble scale)
        {
            long started = System.Diagnostics.Stopwatch.GetTimestamp();
            int originalQuantity = structure.quantity;
            int originalQueued = structure.queuedQuantity;
            try
            {
                SetResources(scale, true);
                Player.GetStructureCost().SetValue(100.0);
                StructureSO_LevelHelpers.SetQuantity(structure, 0);
                StructureSO_LevelHelpers.SetQueuedQuantity(structure, 0);
                structure.ApplyRankCostMods();
                ResourceCostList first = structure.GetNextCost();
                int vanilla = VanillaStructureMax(structure, 1000);

                SetResources(scale, true);
                Player.GetStructureCost().SetValue(100.0);
                StructureSO_LevelHelpers.SetQuantity(structure, 0);
                StructureSO_LevelHelpers.SetQueuedQuantity(structure, 0);
                structure.ApplyRankCostMods();
                ResourceCostList oursCost = StructureSO_Helpers.GetBatchCost(structure, 0, 1000);
                int ours = MultiBuy_Helpers.FindMaxAffordable(1000, count =>
                    count == 0 || StructureSO_Helpers.GetBatchCost(structure, 0, count).HasEnough());

                bool capped = vanilla >= 1000;
                Check(capped ? ours >= 1000 : Math.Abs(ours - vanilla) <= 1,
                    $"accuracy structure scale={scaleName} vanilla={vanilla} ours={ours} target={structure.GetName()} base={structure.baseCost.Print()} first={first.Print()} ours1000={oursCost.Print()}");
                double ms = (System.Diagnostics.Stopwatch.GetTimestamp() - started) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
                Debug.Log($"[MultiBuyAccuracy] structure scale={scaleName} vanilla={vanilla} ours={ours} ms={ms:F3}");
            }
            finally
            {
                structure.quantity = originalQuantity;
                structure.queuedQuantity = originalQueued;
                StructureSO_LevelHelpers.ReadMirrors(structure);
                structure.ApplyRankCostMods();
            }
        }

        private static int VanillaStructureMax(StructureSO structure, int max)
        {
            int count = 0;
            for (int i = 0; i < max; i++)
            {
                ResourceCostList cost = structure.GetNextCost();
                if (!cost.HasEnough())
                {
                    break;
                }

                cost.PerformCost();
                structure.queuedQuantity++;
                structure.ApplyRankCostMods();
                count++;
            }
            return count;
        }

        private static void VerifyUpgradeAccuracy(UpgradeSO upgrade, string scaleName, BigDouble scale)
        {
            long started = System.Diagnostics.Stopwatch.GetTimestamp();
            int originalLevel = upgrade.level;
            int originalQueued = upgrade.queuedLevels;
            int originalMaxLevel = upgrade.maxLevel;
            int originalCachedLevel = upgrade.cachedCostLevel;
            try
            {
                SetResources(scale, true);
                upgrade.level = 0;
                upgrade.queuedLevels = 0;
                upgrade.maxLevel = 0;
                upgrade.cachedCostLevel = -1;
                int vanilla = VanillaUpgradeMax(upgrade, 1000);

                SetResources(scale, true);
                upgrade.level = 0;
                upgrade.queuedLevels = 0;
                upgrade.maxLevel = 0;
                upgrade.cachedCostLevel = -1;
                int ours = UpgradeSO_Helpers.GetMaxAffordable(upgrade, 0, 1000).ToInt();

                bool capped = vanilla >= 1000;
                Check(capped ? ours >= 1000 : Math.Abs(ours - vanilla) <= 1,
                    $"accuracy upgrade scale={scaleName} vanilla={vanilla} ours={ours}");
                double ms = (System.Diagnostics.Stopwatch.GetTimestamp() - started) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
                Debug.Log($"[MultiBuyAccuracy] upgrade scale={scaleName} vanilla={vanilla} ours={ours} ms={ms:F3}");
            }
            finally
            {
                upgrade.level = originalLevel;
                upgrade.queuedLevels = originalQueued;
                upgrade.maxLevel = originalMaxLevel;
                upgrade.cachedCostLevel = originalCachedLevel;
            }
        }

        private static int VanillaUpgradeMax(UpgradeSO upgrade, int max)
        {
            int count = 0;
            for (int i = 0; i < max; i++)
            {
                ResourceCostList cost = upgrade.GetLeveledCostList(0);
                if (!cost.HasEnough())
                {
                    break;
                }

                cost.PerformCost();
                upgrade.queuedLevels++;
                count++;
            }
            return count;
        }

        private static int ActualResearchMax(ResearchSO research, int startLevel, int cap)
        {
            ResourceCostList total = new ResourceCostList();
            int count = 0;
            for (int i = 0; i < cap; i++)
            {
                total = total.Add(research.GetDevelopmentCostAtLevel(startLevel + i + 1));
                if (!total.HasEnough())
                {
                    break;
                }
                count++;
            }
            return count;
        }

        private static bool CostListsClose(ResourceCostList actual, ResourceCostList model, double tolerance)
        {
            foreach (ResourceTuple cost in actual.costs)
            {
                BigDouble expected = BigDoubleBridge.ToNew(cost.GetValue());
                BigDouble modeled = BigDouble.Zero;
                foreach (ResourceTuple candidate in model.costs)
                {
                    if (ReferenceEquals(candidate.resource, cost.resource))
                    {
                        modeled = BigDoubleBridge.ToNew(candidate.GetValue());
                        break;
                    }
                }
                BigDouble scale = BigDouble.Max(BigDouble.Max(BigDouble.Abs(expected), BigDouble.Abs(modeled)), BigDouble.One);
                if (BigDouble.Abs(expected - modeled) / scale > tolerance)
                {
                    return false;
                }
            }
            return true;
        }
        private static void TestUpgradeCostScaling()
        {
            int batchMismatches = 0;
            int maxMismatches = 0;
            foreach (UpgradeSO upgrade in UpgradeSO.All
                .Where(x => x != null && x.resourceCost != null && x.resourceCost.costs.Count > 0)
                .OrderBy(x => x.GetName()))
            {
                int start = upgrade.level + upgrade.queuedLevels;
                if (start >= int.MaxValue)
                {
                    Debug.Log($"[UpgradeScaling] skipped-int-capped name={upgrade.GetName()} level={upgrade.level} queued={upgrade.queuedLevels}");
                    continue;
                }
                int batchCount = upgrade.HasFiniteLevels()
                    ? Math.Max(0, Math.Min(50, upgrade.maxLevel - start))
                    : 50;
                ResourceCostList actual50 = new ResourceCostList();
                for (int i = 0; i < batchCount; i++)
                {
                    actual50 = actual50.Add(upgrade.GetLeveledCostList(i));
                }
                ResourceCostList model50 = UpgradeSO_Helpers.GetBatchCost(upgrade, start, batchCount);
                if (!CostListsClose(actual50, model50, 0.05))
                {
                    batchMismatches++;
                    Debug.Log($"[UpgradeScaling] batch mismatch name={upgrade.GetName()} start={start} maxLevel={upgrade.maxLevel} finite={upgrade.HasFiniteLevels()} count={batchCount} actual={actual50.Print()} model={model50.Print()} per={upgrade.resourceCostModPerLevel.GetValue().modifiers.Select(m=>$"{m.type}:{m.GetRealAdjust()}:{m.order}").Aggregate((a,b)=>a+","+b)} base={upgrade.resourceCost.Print()} first={upgrade.GetLeveledCostList(0).Print()}");
                }

                int maxCount = upgrade.HasFiniteLevels()
                    ? Math.Max(0, Math.Min(256, upgrade.maxLevel - start))
                    : 256;
                int actualMax = 0;
                ResourceCostList total = new ResourceCostList();
                for (int i = 0; i < maxCount; i++)
                {
                    total = total.Add(upgrade.GetLeveledCostList(i));
                    if (!total.HasEnough())
                    {
                        break;
                    }
                    actualMax++;
                }
                int modelMax = UpgradeSO_Helpers.GetMaxAffordable(upgrade, start, maxCount).ToInt();
                if (Math.Abs(actualMax - modelMax) > 1)
                {
                    maxMismatches++;
                    Debug.Log($"[UpgradeScaling] max mismatch name={upgrade.GetName()} start={start} maxLevel={upgrade.maxLevel} finite={upgrade.HasFiniteLevels()} actual={actualMax} model={modelMax}");
                }
            }
            Check(batchMismatches == 0, $"upgrade batch cost mismatches={batchMismatches}");
            Check(maxMismatches == 0, $"upgrade max cost mismatches={maxMismatches}");
        }

        private static void TestResearchScalingAccuracy()
        {
            int batchMismatches = 0;
            foreach (ResearchSO research in Resources.FindObjectsOfTypeAll<ResearchSO>()
                .Where(x => x != null && x.researchCost != null && x.researchCost.costs.Count > 0)
                .OrderBy(x => x.GetName()))
            {
                int level = ResearchSO_LevelHelpers.GetPurchasedLevels(research).ToInt();
                if (level > int.MaxValue - 64)
                {
                    continue;
                }
                ResourceCostList actual50 = new ResourceCostList();
                for (int i = 0; i < 50; i++)
                {
                    actual50 = actual50.Add(research.GetDevelopmentCostAtLevel(level + 1 + i));
                }
                ResourceCostList model50 = ResearchSO_Helpers.GetBatchDevelopmentCostBig(
                    research, level, 50);
                if (actual50.Print() == model50.Print())
                {
                    continue;
                }
                batchMismatches++;
                Debug.Log($"[ResearchScaling] batch mismatch name={research.GetName()} level={level} actual50={actual50.Print()} model50={model50.Print()} types={string.Join(",", research.researchTypes.Select(t => t?.GetName()))}");
            }
            Check(batchMismatches == 0, $"research 50-level batch mismatches={batchMismatches}");

            var scales = new[]
            {
                ("1e6", BigDouble.Pow(10, 6)),
                ("1e12", BigDouble.Pow(10, 12))
            };
            int mismatches = 0;
                foreach ((string scaleName, BigDouble scale) in scales)
                {
                    SetResources(scale, true);
                    int diagnosed = 0;
                    foreach (ResearchSO research in Resources.FindObjectsOfTypeAll<ResearchSO>()
                    .Where(x => x != null && x.researchCost != null && x.researchCost.costs.Count > 0)
                    .OrderBy(x => x.GetName()))
                {
                    int startLevel = ResearchSO_LevelHelpers.GetPurchasedLevels(research).ToInt()
                        + ResearchSO_LevelHelpers.GetQueuedLevels(research).ToInt();
                    if (startLevel > int.MaxValue - 300)
                    {
                        continue;
                    }
                    int actual = ActualResearchMax(research, startLevel, 256);
                    int ours = ResearchSO_Helpers.GetMaxAffordableByCost(
                        research, startLevel, 256).ToInt();
                    if (Math.Abs(ours - actual) <= 1)
                    {
                        continue;
                    }
                    mismatches++;
                    Debug.Log($"[ResearchScaling] mismatch name={research.GetName()} scale={scaleName} start={startLevel} actual={actual} ours={ours} types={string.Join(",", research.researchTypes.Select(t => t?.GetName()))}");
                    if (diagnosed++ < 3)
                    {
                        ResourceCostList one = ResearchSO_Helpers.GetBatchDevelopmentCostBig(research, startLevel, BigDouble.One);
                        ResourceCostList two = ResearchSO_Helpers.GetBatchDevelopmentCostBig(research, startLevel, BigDouble.Two);
                        Debug.Log($"[ResearchScaling] diag one={one.Print()} two={two.Print()} vanillaNext={research.GetDevelopmentCostAtLevel(startLevel + 1).Print()} perLevel={research.researchCostPerLevel} perLevelEmpty={research.researchCostPerLevel.IsEmpty()}");
                        foreach (ResourceTuple cost in research.researchCost.costs)
                        {
                            Debug.Log($"[ResearchScaling] diag resource={cost.resource.GetName()} bw={cost.resource.bandwidthResource} qty={BigDoubleBridge.ToNew(cost.resource.quantity)} missing={BigDoubleBridge.ToNew(cost.resource.GetMissing())} qual={BigDoubleBridge.ToNew(cost.resource.quality.AsPercent())} spend={BigDoubleBridge.ToNew(cost.resource.GetTrueSpend(cost.GetValue()))} maxSpends={cost.resource.GetMaxSpends(cost.GetValue())}");
                        }
                        if (research.researchCostWedges != null)
                        {
                            foreach (ResourceCostWedge wedge in research.researchCostWedges)
                            {
                                Debug.Log($"[ResearchScaling] diag wedge max={wedge.HasMax()} costs={wedge.costList?.Print() ?? "null"}");
                            }
                        }
                    }
                }
            }
            Check(mismatches == 0, $"research scaling mismatches={mismatches}");

            int requirementMismatches = 0;
            const int RequirementWindow = 256;
            foreach (ResearchSO research in Resources.FindObjectsOfTypeAll<ResearchSO>()
                .Where(x => x != null && x.levelPrerequisites?.prerequisites?.Count > 0)
                .OrderBy(x => x.GetName()))
            {
                int start = ResearchSO_LevelHelpers.GetPurchasedLevels(research).ToInt();
                if (start > int.MaxValue - RequirementWindow - 2)
                {
                    continue;
                }
                int forwardMax = start;
                for (int i = 0; i <= RequirementWindow; i++)
                {
                    if (!ResearchSO_Helpers.MeetsLevelRequirementsAt(research, start + i))
                    {
                        break;
                    }
                    forwardMax = start + i + 1;
                }

                BigDouble exclusiveMax = ResearchSO_Helpers.GetRequirementExclusiveMax(research, start);
                if (forwardMax == start)
                {
                    if (exclusiveMax <= start)
                    {
                        continue;
                    }
                }
                else if (!BigDouble.IsInfinity(exclusiveMax)
                    && Math.Abs(exclusiveMax.ToInt() - forwardMax) <= 1)
                {
                    continue;
                }
                if (forwardMax >= start + RequirementWindow
                    && (BigDouble.IsInfinity(exclusiveMax) || exclusiveMax > start + RequirementWindow))
                {
                    continue;
                }

                requirementMismatches++;
                Debug.Log($"[ResearchScaling] requirement mismatch name={research.GetName()} start={start} forwardMax={forwardMax} exclusiveMax={exclusiveMax} types={string.Join(",", research.researchTypes.Select(t => t?.GetName()))}");
            }
            Check(requirementMismatches == 0, $"research requirement mismatches={requirementMismatches}");
        }

        private static void TestResearchBonusLevels()
        {
            ResearchSO research = Resources.FindObjectsOfTypeAll<ResearchSO>()
                .FirstOrDefault(x => x != null
                    && x.GetName().IndexOf("Expert Wizardry", StringComparison.OrdinalIgnoreCase) >= 0
                    && x.researchCost != null
                    && x.researchCost.costs.Count > 0);
            if (research == null)
            {
                Skip("bonus-level research target missing");
                return;
            }

            BigDouble originalLevel = ResearchSO_LevelHelpers.GetPurchasedLevels(research);
            BigDouble originalQueued = ResearchSO_LevelHelpers.GetQueuedLevelsRaw(research);
            bool originalDeveloping = research.isDeveloping;
            bool originalActive = research.isActive;
            int originalMaxLevel = research.maxLevel;
            global::BigDouble originalBase = research.baseLevels.GetValue();
            global::BigDouble originalBonus = research.bonusLevels.GetValue();
            global::BigDouble originalLeeway = research.leewayPoints.GetValue();
            global::BigDouble originalMaxLevelCap = research.maxLevelCap.GetValue();
            var originalTypeLevels = research.researchTypes
                .Select(type => (Type: type, Value: type.maxInvestmentLevel.GetValue()))
                .ToList();
            try
            {
                SetResources(1000000, true);
                research.maxLevel = 0;
                research.baseLevels.Clear();
                research.baseLevels.SetBase(1000);
                research.bonusLevels.Clear();
                research.bonusLevels.SetBase(500);
                research.leewayPoints.Clear();
                research.leewayPoints.SetBase(2000);
                research.maxLevelCap.Clear();
                research.maxLevelCap.SetBase(0);
                foreach (ResearchTypeSO type in research.researchTypes)
                {
                    type.maxInvestmentLevel.Clear();
                    type.maxInvestmentLevel.SetBase(1000);
                }

                ResearchSO_LevelHelpers.SetLevel(research, BigDouble.Zero);
                ResearchSO_LevelHelpers.SetQueuedLevels(research, BigDouble.Zero);
                research.isDeveloping = false;
                research.isActive = false;
                SetSelection(1000);
                research.QueueDevelopment();
                BigDouble queued = ResearchSO_LevelHelpers.GetQueuedLevels(research);
                BigDouble displayedLevel = ResearchSO_LevelHelpers.GetLevel(research);
                Check(queued == 2000,
                    $"bonus-level queue purchased start mismatch queued={queued} displayed={displayedLevel}");
                Check(displayedLevel == 1500,
                    $"bonus-level display mismatch displayed={displayedLevel}");
                Check(ResearchSO_LevelHelpers.GetQueuedTotalLevel(research) == 3500,
                    $"bonus-level queued total mismatch total={ResearchSO_LevelHelpers.GetQueuedTotalLevel(research)}");
                Debug.Log($"[MultiBuyTest] research-bonus queued={queued} displayed={displayedLevel} total={ResearchSO_LevelHelpers.GetQueuedTotalLevel(research)}");
            }
            catch (Exception exception)
            {
                Fail("bonus-level research threw " + exception);
            }
            finally
            {
                if (research.IsDeveloping())
                {
                    research.CancelDevelopment();
                }
                ResearchSO_LevelHelpers.SetLevel(research, originalLevel);
                ResearchSO_LevelHelpers.SetQueuedLevels(research, originalQueued);
                research.isDeveloping = originalDeveloping;
                research.isActive = originalActive;
                research.maxLevel = originalMaxLevel;
                research.baseLevels.Clear();
                research.baseLevels.SetBase(originalBase);
                research.bonusLevels.Clear();
                research.bonusLevels.SetBase(originalBonus);
                research.leewayPoints.Clear();
                research.leewayPoints.SetBase(originalLeeway);
                research.maxLevelCap.Clear();
                research.maxLevelCap.SetBase(originalMaxLevelCap);
                foreach ((ResearchTypeSO type, BigDouble value) in originalTypeLevels)
                {
                    type.maxInvestmentLevel.Clear();
                    type.maxInvestmentLevel.SetBase(value);
                }
                InflateResources();
            }
        }

        private static void TestResourceAdvancementCaps()
        {
            ResourceSO source = Resources.FindObjectsOfTypeAll<ResourceSO>()
                .FirstOrDefault(x => x != null
                    && x.resourceType == ResourceSO.ResourceType.Experience
                    && x.maxQuantityLevelMods != null
                    && x.GetName().IndexOf("Wizardry Xp", StringComparison.OrdinalIgnoreCase) >= 0);
            if (source == null)
            {
                Skip("advancement cap target missing");
                return;
            }

            ResourceSO probe = ScriptableObject.CreateInstance<ResourceSO>();
            probe.name = "AdvancementCapProbe";
            probe.maxQuantityLevelMods = source.maxQuantityLevelMods;
            probe.maxQuantity = new ValueModifierRecord(0.001);
            var caps = new (string Name, BigDouble Value)[]
            {
                ("x0.01", new BigDouble(0.01)),
                ("x10", new BigDouble(10)),
                ("x1e-100", BigDouble.Pow(10, -100)),
                ("x1e-300", BigDouble.Pow(10, -300)),
                ("xF1e-300", new BigDouble("10^^1e-300"))
            };

            try
            {
                foreach ((string name, BigDouble cap) in caps)
                {
                    Guid capGuid = Guid.NewGuid();
                    probe.maxQuantity.Add(capGuid, ValueModifier.StackingRaw(capGuid, cap).SetOrder(1));
                    BigDouble maxQuantity = probe.maxQuantity.GetValue();
                    BigDouble quantity = maxQuantity * 100;
                    ScalingModel model = ScalingModel.TryCreateForResource(probe, maxQuantity, "advance-test");
                    Check(model != null, $"advancement cap {name} model missing max={maxQuantity}");
                    if (model != null)
                    {
                        BigDouble gainedLevels = model.FindAffordable(
                            BigDouble.Zero, quantity, BigDouble.PositiveInfinity).Count;
                        Check(gainedLevels > 0,
                            $"advancement cap {name} gained no levels max={maxQuantity} quantity={quantity}");
                        Debug.Log($"[MultiBuyTest] advancement-cap {name} max={maxQuantity} gained={gainedLevels}");
                    }
                    probe.maxQuantity.Remove(capGuid);
                }
            }
            finally
            {
                UnityEngine.Object.Destroy(probe);
            }
        }
        private static void VerifyResearchAccuracy(ResearchSO research, string scaleName, BigDouble scale)
        {
            long started = System.Diagnostics.Stopwatch.GetTimestamp();
            BigDouble originalLevel = ResearchSO_LevelHelpers.GetPurchasedLevels(research);
            BigDouble originalQueued = ResearchSO_LevelHelpers.GetQueuedLevelsRaw(research);
            bool originalDeveloping = research.isDeveloping;
            try
            {
                SetResources(scale, true);
                ResearchSO_LevelHelpers.SetLevel(research, BigDouble.Zero);
                ResearchSO_LevelHelpers.SetQueuedLevels(research, BigDouble.Zero);
                research.isDeveloping = false;
                int vanilla = VanillaResearchMax(research, 1000);

                SetResources(scale, true);
                ResearchSO_LevelHelpers.SetLevel(research, BigDouble.Zero);
                ResearchSO_LevelHelpers.SetQueuedLevels(research, BigDouble.Zero);
                research.isDeveloping = false;
                BigDouble oursDouble = ResearchSO_Helpers.GetMaxAffordableByCost(
                    research, ResearchSO_LevelHelpers.GetPurchasedLevels(research), 1000);
                int ours = oursDouble.ToInt();

                bool capped = vanilla >= 1000;
                Check(capped ? ours >= 1000 : Math.Abs(ours - vanilla) <= 1,
                    $"accuracy research scale={scaleName} vanilla={vanilla} ours={ours}");
                double ms = (System.Diagnostics.Stopwatch.GetTimestamp() - started) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
                Debug.Log($"[MultiBuyAccuracy] research scale={scaleName} vanilla={vanilla} ours={ours} ms={ms:F3}");
            }
            finally
            {
                ResearchSO_LevelHelpers.SetLevel(research, originalLevel);
                ResearchSO_LevelHelpers.SetQueuedLevels(research, originalQueued);
                research.isDeveloping = originalDeveloping;
            }
        }

        private static int VanillaResearchMax(ResearchSO research, int max)
        {
            ResourceCostList total = new ResourceCostList();
            int count = 0;
            for (int i = 0; i < max; i++)
            {
                int level = ResearchSO_LevelHelpers.GetPurchasedLevels(research).ToInt()
                    + research.GetQueuedLevels() + i;
                total = total.Add(research.GetDevelopmentCostAtLevel(level + 1));
                if (!total.HasEnough())
                {
                    break;
                }
                count++;
            }
            return count;
        }

        private static void TestResolveMath()
        {
            int original = MultiBuy_Helpers.Selection;
            try
            {
                SetSelection(1);
                Check(MultiBuy_Helpers.Resolve(1000) == 1, "resolve 1");
                SetSelection(5);
                Check(MultiBuy_Helpers.Resolve(1000) == 50, "resolve 5%");
                SetSelection(25);
                Check(MultiBuy_Helpers.Resolve(1000) == 250, "resolve 25%");
                SetSelection(1000);
                Check(MultiBuy_Helpers.Resolve(1000) == 1000, "resolve max");
                Check(MultiBuy_Helpers.Resolve(0) == 0, "resolve zero");
                Check(MultiBuy_Helpers.Resolve(1) == 1, "resolve one");
                SetSelection(5);
                Check(MultiBuy_Helpers.ResolveFloor(1000) == 50, "resolve floor 5%");
                Check(MultiBuy_Helpers.ResolveFloor(19) == 0, "resolve floor fractional percent");
                SetSelection(25);
                Check(MultiBuy_Helpers.ResolveFloor(10) == 2, "resolve floor 25%");
                SetSelection(1000);
                Check(MultiBuy_Helpers.ResolveFloor(19.9) == 19, "resolve floor max");
                SetSelection(1);
                Check(MultiBuy_Helpers.ResolveFloor(0.5) == 0, "resolve floor one unaffordable");
            }
            finally
            {
                SetSelection(original);
            }
        }

        private static void InflateResources()
        {
            SetResources(3);
        }

        private static List<ResourceSnapshot> CaptureResources()
        {
            List<ResourceSnapshot> snapshot = new List<ResourceSnapshot>();
            foreach (ResourceSO resource in Resources.FindObjectsOfTypeAll<ResourceSO>().Distinct())
            {
                if (resource == null)
                {
                    continue;
                }
                snapshot.Add(new ResourceSnapshot
                {
                    Resource = resource,
                    Quantity = resource.quantity,
                    LifetimeQuantity = resource.lifetimeQuantity,
                    MaxQuantity = resource.maxQuantity.GetValue(),
                    Quality = resource.quality.GetValue(),
                    DecayRatio = resource.decayRatio.GetValue(),
                    ReplenishRatio = resource.replenishRatio.GetValue()
                });
            }
            return snapshot;
        }

        private static void RestoreResources(List<ResourceSnapshot> snapshot)
        {
            foreach (ResourceSnapshot state in snapshot)
            {
                ResourceSO resource = state.Resource;
                if (resource == null)
                {
                    continue;
                }
                resource.quantity = state.Quantity;
                resource.lifetimeQuantity = state.LifetimeQuantity;
                RestoreRecord(resource.maxQuantity, state.MaxQuantity);
                RestoreRecord(resource.quality, state.Quality);
                RestoreRecord(resource.decayRatio, state.DecayRatio);
                RestoreRecord(resource.replenishRatio, state.ReplenishRatio);
            }
        }

        private static void RestoreRecord(ValueModifierRecord record, global::BigDouble value)
        {
            if (record == null)
            {
                return;
            }
            record.Clear();
            record.SetBase(value);
        }

        private static void SetBandwidthMax(BigDouble value)
        {
            foreach (ResourceSO resource in Resources.FindObjectsOfTypeAll<ResourceSO>().Distinct())
            {
                if (resource == null || !resource.bandwidthResource)
                {
                    continue;
                }
                resource.maxQuantity.Clear();
                resource.maxQuantity.SetBase(1.0);
                if (value > 1)
                {
                    resource.maxQuantity.SetBaseCalc(BigDoubleBridge.ToOld(value));
                }
                resource.quantity = global::BigDouble.Zero;
            }
        }

        private static void SetResources(int exponent, bool includeExperience = false)
        {
            SetResources(BigDouble.Pow(10, exponent), includeExperience);
        }

        private static void SetResources(BigDouble value, bool includeExperience)
        {
            global::BigDouble huge = BigDoubleBridge.ToOld(value);
            foreach (ResourceSO resource in Resources.FindObjectsOfTypeAll<ResourceSO>().Distinct())
            {
                if (resource == null || (!includeExperience && resource.resourceType == ResourceSO.ResourceType.Experience))
                {
                    continue;
                }

                resource.quality = new ValueModifierRecord(100.0);
                resource.decayRatio = new ValueModifierRecord(0.0);
                resource.replenishRatio = new ValueModifierRecord(0.0);
                if (resource.bandwidthResource)
                {
                    resource.maxQuantity = new ValueModifierRecord(1000000000.0);
                    resource.quantity = global::BigDouble.Zero;
                }
                else
                {
                    resource.quantity = huge;
                }
            }
        }

        private static void TestAlchemy()
        {
            AlchemyInstanceListVariable list = Resources.FindObjectsOfTypeAll<AlchemyInstanceListVariable>()
                .FirstOrDefault(x => x != null);
            AlchemyRecipeSO recipe = Resources.FindObjectsOfTypeAll<AlchemyRecipeSO>()
                .FirstOrDefault(x => x != null && x.GetUsageCost() != null);
            if (list == null || recipe == null)
            {
                Skip("alchemy target missing");
                return;
            }

            RunSelections("Alchemy.Engage", selection => list.EngageAlchemy(recipe));
            RunSelections("Alchemy.Disengage", selection => list.DisengageAlchemy(recipe));
        }

        private static void TestConsumables()
        {
            ConsumableSO consumable = Resources.FindObjectsOfTypeAll<ConsumableSO>()
                .FirstOrDefault(x => x != null && x.consumableCounts != null && x.consumableCounts.Count > 0);
            if (consumable == null)
            {
                Skip("consumable target missing");
                return;
            }

            consumable.quantity = 10000;
            ConsumableCount count = consumable.consumableCounts[0];
            count.qa = 10000;
            count.fr = 0;

            RunSelections("Consumable.SelectAndFire", selection =>
            {
                consumable.queuedQuantity = 0;
                consumable.SelectAndFire();
            });

            consumable.quantity = 10000;
            count.qa = 10000;
            count.fr = 0;
            consumable.queuedQuantity = 0;
            RunSelections("Consumable.Discard", selection => consumable.Discard(selection));
        }

        private static void TestEquipment()
        {
            EquipmentManager manager = EquipmentManager.instance ?? Resources.FindObjectsOfTypeAll<EquipmentManager>().FirstOrDefault();
            EquipmentSO equipment = manager?.equippedEquipment.ToList()
                .FirstOrDefault(x => x != null && manager.equippedEquipment.GetStacks(x) > 0);
            equipment ??= Resources.FindObjectsOfTypeAll<EquipmentSO>()
                .FirstOrDefault(x => x != null && x.GetUsageCost() != null);
            if (manager == null || equipment == null)
            {
                Skip("equipment target missing");
                return;
            }

            RunSelections("Equipment.UnEquip", selection => manager.UnEquipItem(equipment));
            RunSelections("Equipment.Equip", selection => manager.EquipItem(equipment));
        }

        private static string DescribeLeveledValue(LeveledValue value)
        {
            if (value == null)
            {
                return "null";
            }
            string perLevel = ReferenceEquals(value.perLevel, null)
                ? "null"
                : $"{value.perLevel.type}:{value.perLevel.GetRealAdjust()}";
            string modPerLevel = ReferenceEquals(value.modPerLevel, null)
                ? "null"
                : $"{value.modPerLevel.type}:{value.modPerLevel.GetRealAdjust()}";
            return $"base={value.baseValue} per={perLevel} mod={modPerLevel}";
        }

        private static void TestResearchScalingAudit()
        {
            foreach (ResearchSO research in Resources.FindObjectsOfTypeAll<ResearchSO>()
                .Where(x => x != null && x.researchCost != null && x.researchCost.costs.Count > 0)
                .OrderBy(x => x.GetName()))
            {
                int level = research.GetPurchasedLevels();
                ResourceCostList next = research.GetDevelopmentCostAtLevel(level + 1);
                ResourceCostList actual50 = new ResourceCostList();
                for (int i = 0; i < 50; i++)
                {
                    actual50 = actual50.Add(research.GetDevelopmentCostAtLevel(level + 1 + i));
                }
                ResourceCostList model50 = ResearchSO_Helpers.GetBatchDevelopmentCostBig(research, level, 50);

                string types = string.Join(",", research.researchTypes.Select(t => t?.GetName() ?? "null"));
                string mods = string.Join(",", research.GetRequirementLevelMod().GetAllModifiers()
                    .Where(m => !ReferenceEquals(m, null) && !m.IsEmpty())
                    .Select(m => $"{m.type}:{m.GetRealAdjust()}"));
                Debug.Log($"[ResearchAudit] name={research.GetName()} types={types} purchased={ResearchSO_LevelHelpers.GetPurchasedLevels(research)} base={ResearchSO_LevelHelpers.GetBaseLevel(research)} bonus={ResearchSO_LevelHelpers.GetBonusLevels(research)} level={level} cost={research.researchCostPerLevel.type}:{research.researchCostPerLevel.GetRealAdjust()} baseCost={research.researchCost.Print()} reqMods=[{mods}] next={next.Print()} actual50={actual50.Print()} model50={model50.Print()} equal={actual50.Print() == model50.Print()}");
                if (research.researchCostWedges != null)
                {
                    foreach (ResourceCostWedge wedge in research.researchCostWedges)
                    {
                        Debug.Log($"[ResearchAudit]   wedge mod={wedge.perLevelMod.type}:{wedge.perLevelMod.GetRealAdjust()} max={wedge.HasMax()} until={wedge.untilLevel} cost={wedge.costList.Print()}");
                    }
                }

                Prerequisites.Container prerequisites = research.levelPrerequisites;
                if (prerequisites?.prerequisites == null)
                {
                    continue;
                }
                foreach (IRequirementCondition prerequisite in prerequisites.prerequisites)
                {
                    if (prerequisite is ResearchRequirement researchRequirement)
                    {
                        Debug.Log($"[ResearchAudit]   req=Research item={researchRequirement.item?.GetName()} type={researchRequirement.reqType} value={DescribeLeveledValue(researchRequirement.value)}");
                    }
                    else if (prerequisite is ResearchTypeRequirement typeRequirement)
                    {
                        Debug.Log($"[ResearchAudit]   req=ResearchType item={typeRequirement.item?.GetName()} type={typeRequirement.reqType} value={DescribeLeveledValue(typeRequirement.value)}");
                    }
                    else
                    {
                        Debug.Log($"[ResearchAudit]   req={prerequisite.GetType().Name}");
                    }
                }
            }
        }

        private static void TestResearchQueueOnly()
        {
            ResearchSO research = Resources.FindObjectsOfTypeAll<ResearchSO>()
                .FirstOrDefault(x => x != null
                    && x.researchCost != null
                    && x.researchCost.costs.Count > 0
                    && x.GetName().IndexOf("Expert Wizardry", StringComparison.OrdinalIgnoreCase) >= 0);
            if (research == null)
            {
                Skip("queue-only research target missing");
                return;
            }

            BigDouble huge = new BigDouble("10^^1e308");
            research.maxLevel = 0;
            research.leewayPoints.Clear();
            research.leewayPoints.SetBase(1.0);
            research.leewayPoints.SetBaseCalc(BigDoubleBridge.ToOld(huge));
            research.levelPrerequisites?.prerequisites?.Clear();
            foreach (ResearchTypeSO type in research.researchTypes)
            {
                type.maxInvestmentLevel.Clear();
                type.maxInvestmentLevel.SetBase(1.0);
                type.maxInvestmentLevel.SetBaseCalc(BigDoubleBridge.ToOld(huge));
            }
            ResearchSO_LevelHelpers.SetLevel(research, BigDouble.Zero);
            ResearchSO_LevelHelpers.SetQueuedLevels(research, BigDouble.Zero);
            research.isDeveloping = false;
            research.isActive = false;
            SetSelection(1000);
            research.QueueDevelopment();
            BigDouble queued = ResearchSO_LevelHelpers.GetQueuedLevels(research);
            Debug.Log($"[MultiBuyTest] queue-only name={research.GetName()} queued={queued} level={ResearchSO_LevelHelpers.GetLevel(research)}");
            if (ResearchQueueComplete)
            {
                long started = System.Diagnostics.Stopwatch.GetTimestamp();
                research.IncrementResearchStage();
                double ms = (System.Diagnostics.Stopwatch.GetTimestamp() - started) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
                Debug.Log($"[MultiBuyTest] queue-complete queued={queued} level={ResearchSO_LevelHelpers.GetLevel(research)} ms={ms:F3}");
            }
            else if (ResearchQueueCancel)
            {
                research.CancelDevelopment();
                Debug.Log($"[MultiBuyTest] queue-cancel queued={ResearchSO_LevelHelpers.GetQueuedLevels(research)} level={ResearchSO_LevelHelpers.GetLevel(research)}");
            }
        }

        private static void TestResearch()
        {
            ResearchSO research = Resources.FindObjectsOfTypeAll<ResearchSO>()
                .FirstOrDefault(x => x != null && x.researchCost != null && x.researchCost.costs.Count > 0);
            if (research == null)
            {
                Skip("research target missing");
                return;
            }

            BigDouble originalLevel = ResearchSO_LevelHelpers.GetPurchasedLevels(research);
            BigDouble originalQueued = ResearchSO_LevelHelpers.GetQueuedLevelsRaw(research);
            bool originalDeveloping = research.isDeveloping;
            bool originalActive = research.isActive;
            int originalMaxLevel = research.maxLevel;
            global::BigDouble originalLeeway = research.leewayPoints.GetValue();
            var originalPrerequisites = research.levelPrerequisites?.prerequisites?.ToList();
            try
            {
                research.maxLevel = Math.Max(research.maxLevel, 5000);
                RunSelections("Research.QueueDevelopment", selection => research.QueueDevelopment(), () =>
                {
                    ResearchSO_LevelHelpers.SetLevel(research, BigDouble.Zero);
                    ResearchSO_LevelHelpers.SetQueuedLevels(research, BigDouble.Zero);
                    research.isDeveloping = false;
                    research.isActive = false;
                    research.maxLevel = 5000;
                    research.leewayPoints.SetBase(100000);
                    research.levelPrerequisites?.prerequisites?.Clear();
                    SetResources(300, true);
                });
            }
            finally
            {
                if (!originalDeveloping && research.IsDeveloping())
                {
                    research.CancelDevelopment();
                }
                ResearchSO_LevelHelpers.SetLevel(research, originalLevel);
                ResearchSO_LevelHelpers.SetQueuedLevels(research, originalQueued);
                research.isDeveloping = originalDeveloping;
                research.isActive = originalActive;
                research.maxLevel = originalMaxLevel;
                research.leewayPoints.Clear();
                research.leewayPoints.SetBase(originalLeeway);
                if (research.levelPrerequisites?.prerequisites != null)
                {
                    research.levelPrerequisites.prerequisites.Clear();
                    if (originalPrerequisites != null)
                    {
                        research.levelPrerequisites.prerequisites.AddRange(originalPrerequisites);
                    }
                }
            }
        }

        private static void TestStructures()
        {
            StructureSO[] structures = Resources.FindObjectsOfTypeAll<StructureSO>()
                .Where(x => x != null && x.structureType != null && x.baseCost != null && x.baseCost.costs.Count > 0)
                .ToArray();
            StructureSO structure = structures.FirstOrDefault(x =>
                x.baseCost.costs.Any(cost => cost.GetValue() > 10000000)) ?? structures.FirstOrDefault();
            if (structure == null)
            {
                Skip("structure target missing");
                return;
            }

            RunSelections("Structure.Purchase", selection =>
            {

                int room = Math.Max(0, ActionManager.GetRemainingRoom());
                int before = structure.queuedQuantity;
                structure.Purchase(false);

                int added = structure.queuedQuantity - before;
                Check(added <= room, $"structure queue cap added={added} room={room}");
                Check(ActionManager.GetRemainingRoom() >= 0, "structure room non-negative");
            }, () =>
            {

                ResetActionQueue();

                SetResources(16);

                Player.GetStructureCost().SetValue(100.0);
                StructureSO_LevelHelpers.SetQuantity(structure, 0);
                StructureSO_LevelHelpers.SetQueuedQuantity(structure, 0);

                structure.ApplyRankCostMods();
            });

            ResetActionQueue();
            StructureSO_LevelHelpers.SetQueuedQuantity(structure, 0);
        }

        private static void TestUpgrades()
        {
            UpgradeSO upgrade = Resources.FindObjectsOfTypeAll<UpgradeSO>()
                .FirstOrDefault(x => x != null && x.resourceCost != null && x.resourceCost.costs.Count > 0);
            if (upgrade == null)
            {
                Skip("upgrade target missing");
                return;
            }

            RunSelections("Upgrade.Purchase", selection =>
            {
                int room = Math.Max(0, ActionManager.GetRemainingRoom());
                int before = upgrade.queuedLevels;
                upgrade.Purchase();
                int added = upgrade.queuedLevels - before;
                Check(added <= room, $"upgrade queue cap added={added} room={room}");
                Check(ActionManager.GetRemainingRoom() >= 0, "upgrade room non-negative");
            }, () =>
            {
                ResetActionQueue();
                SetResources(40);
                upgrade.level = 0;
                upgrade.queuedLevels = 0;
                upgrade.maxLevel = 0;
                upgrade.cachedCostLevel = -1;
            });
        }

        private static void TestUpgradeBigDoubleFields()
        {
            UpgradeSO upgrade = Resources.FindObjectsOfTypeAll<UpgradeSO>()
                .FirstOrDefault(x => x != null
                    && x.resourceCost != null
                    && x.resourceCost.costs.Count > 0
                    && x.permanentEffects != null
                    && x.permanentEffects.numberVariableEffects.Count > 0
                    && x.GetName().IndexOf("Output", StringComparison.OrdinalIgnoreCase) >= 0)
                ?? Resources.FindObjectsOfTypeAll<UpgradeSO>()
                    .FirstOrDefault(x => x != null
                        && x.resourceCost != null
                        && x.resourceCost.costs.Count > 0
                        && x.permanentEffects != null
                        && x.permanentEffects.numberVariableEffects.Count > 0)
                ?? Resources.FindObjectsOfTypeAll<UpgradeSO>()
                    .FirstOrDefault(x => x != null && x.resourceCost != null && x.resourceCost.costs.Count > 0);
            if (upgrade == null)
            {
                Skip("upgrade sidecar target missing");
                return;
            }

            BigDouble originalLevel = UpgradeSO_LevelHelpers.GetLevel(upgrade);
            BigDouble originalQueued = UpgradeSO_LevelHelpers.GetQueuedLevels(upgrade);
            try
            {
                ResetActionQueue();
                BigDouble huge = BigDouble.Pow(10, 400);
                UpgradeSO_LevelHelpers.SetLevel(upgrade, huge);
                UpgradeSO_LevelHelpers.SetQueuedLevels(upgrade, huge + 123);
                Check(UpgradeSO_LevelHelpers.GetLevel(upgrade) == huge, "upgrade level sidecar");
                Check(UpgradeSO_LevelHelpers.GetQueuedLevels(upgrade) == huge + 123, "upgrade queue sidecar");
                Check(upgrade.GetPurchaseLevel() != 0, "upgrade purchase level mirror");
                Check(upgrade.GetAltTooltipNodes().Count > 0, "upgrade tooltip sidecar");

                JsonSaveData save = upgrade.CollectSaveData();
                Check(BigDouble.Parse(save.obj["level"].ToString()) == huge, "upgrade save level");
                Check(BigDouble.Parse(save.obj["queuedLevels"].ToString()) == huge + 123, "upgrade save queue");

                UpgradeSO_LevelHelpers.SetLevel(upgrade, BigDouble.Zero);
                UpgradeSO_LevelHelpers.SetQueuedLevels(upgrade, BigDouble.Zero);
                upgrade.LoadSaveData(save.obj);
                Check(UpgradeSO_LevelHelpers.GetLevel(upgrade) == huge, "upgrade load level");
                Check(UpgradeSO_LevelHelpers.GetQueuedLevels(upgrade) == huge + 123, "upgrade load queue");
                if (upgrade.permanentEffects.numberVariableEffects.Count > 0)
                {
                    NumberVariable target = upgrade.permanentEffects.numberVariableEffects[0].item;
                    BigDouble targetValue = BigDoubleBridge.ToNew(target.value);
                    Check(targetValue > int.MaxValue, "upgrade permanent effect BE");
                    Debug.Log($"[MultiBuyTest] upgrade effect target={target.GetName()} value={targetValue}");
                }

                UpgradeSO_LevelHelpers.SetLevel(upgrade, huge);
                UpgradeSO_LevelHelpers.SetQueuedLevels(upgrade, BigDouble.Zero);
                upgrade.QueueAction(10);
                Check(UpgradeSO_LevelHelpers.GetQueuedLevels(upgrade) == 10, "upgrade queue action sidecar");
                UpgradeSO_QueueHelpers.CompleteBatch(upgrade, 10);
                Check(UpgradeSO_LevelHelpers.GetLevel(upgrade) == huge + 10, "upgrade completion sidecar");
                Check(UpgradeSO_LevelHelpers.GetQueuedLevels(upgrade) == BigDouble.Zero, "upgrade completion queue sidecar");
                Debug.Log($"[MultiBuyTest] upgrade-sidecar name={upgrade.GetName()} level={UpgradeSO_LevelHelpers.GetLevel(upgrade)} display={upgrade.GetDisplayType()}");
            }
            catch (Exception exception)
            {
                Fail("upgrade sidecar threw " + exception);
            }
            finally
            {
                ResetActionQueue();
                UpgradeSO_LevelHelpers.SetLevel(upgrade, originalLevel);
                UpgradeSO_LevelHelpers.SetQueuedLevels(upgrade, originalQueued);
                upgrade.ApplyPermanentEffects();
            }
        }

        private static void TestQueueBig()
        {
            if (ActionManager.instance == null)
            {
                Skip("queue big target missing");
                return;
            }

            ActionableListVariable list = ActionManager.instance.actionableItems;
            IntVariable maxQueued = list.maxQueuedItems;
            BigDouble originalMax = maxQueued == null
                ? BigDouble.Zero
                : BigDoubleBridge.ToNew(maxQueued.value);
            StructureSO structure = Resources.FindObjectsOfTypeAll<StructureSO>()
                .Where(x => x != null && x.structureType != null)
                .OrderBy(x => x.baseCost == null || x.baseCost.costs.Count == 0 ? 0 : 1)
                .FirstOrDefault();
            if (maxQueued == null || structure == null)
            {
                Skip("queue big setup missing");
                return;
            }

            BigDouble originalQuantity = StructureSO_LevelHelpers.GetQuantity(structure);
            BigDouble originalQueued = StructureSO_LevelHelpers.GetQueuedQuantity(structure);
            int originalSelection = GlobalVariables.GetMultiBuy().AsInt();
            List<ResourceSnapshot> resourceSnapshot = null;
            try
            {
                ResetActionQueue();
                resourceSnapshot = CaptureResources();
                InflateResources();
                SetResources(BigDouble.Pow(10, BigDouble.Pow(10, 230)), false);
                BigDouble targetMax = 2700000000.0;
                UINumberVariableAdjuster_Helpers.SetValue(maxQueued, targetMax);
                BigDouble max = ActionableListVariable_Helpers.GetMaxQueued(list).floor();
                Check(max > int.MaxValue,
                    $"queue big max actual={max} expected>{int.MaxValue}");
                Check(ActionableListVariable_Helpers.GetRemainingRoom(list).floor() == max,
                    $"queue big room actual={ActionableListVariable_Helpers.GetRemainingRoom(list)} expected={max}");

                Guid rankEffectGuid = Guid.NewGuid();
                structure.attributeRankEffectMod.Add(
                    ValueModifier.Raw(rankEffectGuid, -100));
                try
                {
                    structure.ApplyRankEffects();
                    structure.ApplyRankCostMods();
                    StructureSO_LevelHelpers.SetQuantity(structure, BigDouble.Zero);
                    StructureSO_LevelHelpers.SetQueuedQuantity(structure, BigDouble.Zero);
                    GlobalVariables.GetMultiBuy().SetValue(MultiBuy_Helpers.MaxOption);
                    structure.Purchase(false);
                }
                finally
                {
                    structure.attributeRankEffectMod.Remove(rankEffectGuid);
                    structure.ApplyRankEffects();
                    structure.ApplyRankCostMods();
                }
                Check(StructureSO_LevelHelpers.GetQueuedQuantity(structure) == max,
                    $"queue big purchase actual={StructureSO_LevelHelpers.GetQueuedQuantity(structure)} expected={max}");
                Check(ActionableListVariable_Helpers.GetTotal(list) == max,
                    $"queue big total actual={ActionableListVariable_Helpers.GetTotal(list)} expected={max}");
                Check(StackableListVariable_Helpers.GetStacksBig(list, structure) == max,
                    $"queue big stacks actual={StackableListVariable_Helpers.GetStacksBig(list, structure)} expected={max}");
                Check(ActionableListVariable_Helpers.GetRemainingRoom(list) < BigDouble.One,
                    $"queue big full actual={ActionableListVariable_Helpers.GetRemainingRoom(list)}");

                JsonSaveData saved = list.CollectSaveData();
                SaveStateManager.SaveInfo info = new SaveStateManager.SaveInfo
                {
                    savedData = new List<JsonSaveData> { saved }
                };
                SaveStateManager_QueueSidecar.WriteSaveInfo(info);
                JArray savedStack = saved.obj["stack"]?["list"] as JArray;
                Check(savedStack != null && savedStack.Count > 0
                    && BigDouble.Parse(savedStack[0]["q"].ToString()) == max,
                    "queue big save sidecar");

                StructureSO_Helpers.SetBuffer(structure, BigDouble.Zero);
                StackedIdEntry<IActionable> entry = list.itemStack.GetEntry(structure)
                    as StackedIdEntry<IActionable>;
                QueueStack_Helpers.SetEntryQuantity(entry, BigDouble.Zero);
                QueueStack_Helpers.SetTotal(list.itemStack, BigDouble.Zero);
                SaveStateManager.SaveInfo originalInfo = SaveStateManager.instance.saveInfo;
                SaveStateManager.instance.saveInfo = info;
                try
                {
                    SaveStateManager_QueueSidecar.PrepareLoad(SaveStateManager.instance);
                    SaveStateManager_QueueSidecar.ApplyLoad(SaveStateManager.instance);
                }
                finally
                {
                    SaveStateManager.instance.saveInfo = originalInfo;
                }
                Check(ActionableListVariable_Helpers.GetTotal(list) == max,
                    "queue big load sidecar");
                Debug.Log($"[MultiBuyTest] queue-big total={ActionableListVariable_Helpers.GetTotal(list)} queued={StructureSO_LevelHelpers.GetQueuedQuantity(structure)} room={ActionableListVariable_Helpers.GetRemainingRoom(list)}");
            }
            catch (Exception exception)
            {
                Fail("queue big threw " + exception);
            }
            finally
            {
                ResetActionQueue();
                GlobalVariables.GetMultiBuy().SetValue(originalSelection);
                UINumberVariableAdjuster_Helpers.SetValue(maxQueued, originalMax);
                StructureSO_LevelHelpers.SetQuantity(structure, originalQuantity);
                StructureSO_LevelHelpers.SetQueuedQuantity(structure, originalQueued);
                if (resourceSnapshot != null)
                {
                    RestoreResources(resourceSnapshot);
                }
            }
        }

        private static void TestQueueCaps()
        {
            if (ActionManager.instance == null)
            {
                Skip("queue cap target missing");
                return;
            }

            ValueModifierRecord maxRecord = ActionManager.instance.actionableItems.maxQueuedItems.value;
            global::BigDouble originalMax = maxRecord.GetValue();
            int originalSelection = MultiBuy_Helpers.Selection;
            try
            {
                maxRecord.Clear();
                maxRecord.SetBase(3);
                SetSelection(1000);

                StructureSO structure = Resources.FindObjectsOfTypeAll<StructureSO>()
                    .Where(x => x != null && x.baseCost != null && x.baseCost.costs.Count > 0)
                    .FirstOrDefault(x => x.baseCost.costs.Any(cost => cost.GetValue() > 10000000));
                if (structure != null)
                {
                    ResetActionQueue();
                    SetResources(16);
                    Player.GetStructureCost().SetValue(100.0);
                    StructureSO_LevelHelpers.SetQuantity(structure, 0);
                    StructureSO_LevelHelpers.SetQueuedQuantity(structure, 0);
                    structure.ApplyRankCostMods();
                    structure.Purchase(false);
                    Check(structure.queuedQuantity <= 3, $"structure queue cap actual={structure.queuedQuantity}");
                }

                UpgradeSO upgrade = Resources.FindObjectsOfTypeAll<UpgradeSO>()
                    .FirstOrDefault(x => x != null && x.resourceCost != null && x.resourceCost.costs.Count > 0);
                if (upgrade != null)
                {
                    ResetActionQueue();
                    SetResources(40);
                    upgrade.level = 0;
                    upgrade.queuedLevels = 0;
                    upgrade.maxLevel = 0;
                    upgrade.cachedCostLevel = -1;
                    upgrade.Purchase();
                    Check(upgrade.queuedLevels <= 3, $"upgrade queue cap actual={upgrade.queuedLevels}");
                }
            }
            finally
            {
                maxRecord.Clear();
                maxRecord.SetBase(originalMax);
                ResetActionQueue();
                SetSelection(originalSelection);
                SetResources(60);
            }
        }

        private static void TestQueuePercentBasis()
        {
            if (ActionManager.instance == null)
            {
                Skip("queue percent target missing");
                return;
            }

            ValueModifierRecord maxRecord = ActionManager.instance.actionableItems.maxQueuedItems.value;
            global::BigDouble originalMax = maxRecord.GetValue();
            int originalSelection = MultiBuy_Helpers.Selection;
            try
            {
                maxRecord.Clear();
                maxRecord.SetBase(1000);
                SetSelection(5);
                SetResources(1000, true);

                StructureSO structure = Resources.FindObjectsOfTypeAll<StructureSO>()
                    .Where(x => x != null && x.baseCost != null && x.baseCost.costs.Count > 0)
                    .FirstOrDefault(x => x.baseCost.costs.Any(cost => cost.GetValue() > 10000000));
                if (structure != null)
                {
                    ResetActionQueue();
                    SetResources(1000, true);
                    Player.GetStructureCost().SetValue(100.0);
                    StructureSO_LevelHelpers.SetQuantity(structure, 0);
                    StructureSO_LevelHelpers.SetQueuedQuantity(structure, 0);
                    structure.ApplyRankCostMods();
                    structure.Purchase(false);
                    Check(structure.queuedQuantity == 50,
                        $"structure 5% of queue expected=50 actual={structure.queuedQuantity}");
                }

                UpgradeSO upgrade = Resources.FindObjectsOfTypeAll<UpgradeSO>()
                    .FirstOrDefault(x => x != null && x.resourceCost != null && x.resourceCost.costs.Count > 0);
                if (upgrade != null)
                {
                    ResetActionQueue();
                    SetResources(1000, true);
                    upgrade.level = 0;
                    upgrade.queuedLevels = 0;
                    upgrade.maxLevel = 0;
                    upgrade.cachedCostLevel = -1;
                    upgrade.Purchase();
                    Check(upgrade.queuedLevels == 50,
                        $"upgrade 5% of queue expected=50 actual={upgrade.queuedLevels}");
                }
            }
            finally
            {
                maxRecord.Clear();
                maxRecord.SetBase(originalMax);
                ResetActionQueue();
                SetSelection(originalSelection);
                SetResources(60);
            }
        }

        private static void TestQueueBatching()
        {
            if (ActionManager.instance == null)
            {
                Skip("queue batching target missing");
                return;
            }

            StructureSO structure = Resources.FindObjectsOfTypeAll<StructureSO>()
                .FirstOrDefault(x => x != null && x.structureType != null);
            UpgradeSO upgrade = Resources.FindObjectsOfTypeAll<UpgradeSO>()
                .FirstOrDefault(x => x != null);
            if (structure == null || upgrade == null)
            {
                Skip("queue batching target missing");
                return;
            }

            IntVariable bulkVariable = Player.GetBulkDevelopment();
            int originalBulk = bulkVariable.AsInt();
            int originalBonusMax = GlobalValues.instance.structureStackBonusSpeedMax;
            global::BigDouble originalStructureSpeed = structure.buildSpeed.GetValue();
            global::BigDouble originalPlayerSpeed = Player.GetBuildSpeed().value.GetValue();
            global::BigDouble originalUpgradeSpeed = Player.GetUpgradeBuildSpeed().value.GetValue();
            double originalDevelopmentTime = upgrade.developmentTime;
            double originalBaseBuildTime = structure.structureType.baseBuildTime;
            ModifierListRef originalBuildTimePerLevel = structure.structureType.buildTimePerLevel;

            try
            {
                GlobalValues.instance.structureStackBonusSpeedMax = 0;
                QueueBatchTestHooks.UseVanilla = false;
                SetEchoPowerZero(structure);

                TestStructureQueueCase(structure, "slow", 2000, 0.25, 100, 1, 1.0f, true);
                TestStructureQueueCase(structure, "fast", 2000, 0.01, 100, 1, 1.005f, true);
                TestStructureQueueCase(structure, "huge", 2000, 0.01, 100000000000.0, 1, 1.0f, true);
                TestStructureQueueCase(structure, "bulk", 10000, 0.01, 100, 1000, 1.0f, false);
                TestStructureQueueCase(structure, "million", 1000000, 0.01, 100000000000.0, 1, 1.0f, false);
                TestStructureQueueCase(structure, "layer", 1000000, 0.01, double.MaxValue, 1, 1.0f, false);
                Player.GetEchoBuildRating().value.Clear();
                Player.GetEchoBuildRating().value.SetBase(100.0);
                Player.GetPowerBuildRating().value.Clear();
                Player.GetPowerBuildRating().value.SetBase(100.0);
                TestStructureQueueCase(structure, "attribute-max", 22000, 0.01, double.MaxValue, 1, 1.0f, false);

                TestUpgradeQueueCase(upgrade, "upgrade-slow", 1000, 0.25, 100, 1, 1.0f, true);
                TestUpgradeQueueCase(upgrade, "upgrade-fast", 1000, 0.01, 100, 1000, 1.005f, true);
                TestUpgradeQueueCase(upgrade, "upgrade-million", 1000000, 0.01, 100000000000.0, 1, 1.0f, false);
                TestUpgradeQueueCase(upgrade, "upgrade-layer", 1000000, 0.01, double.MaxValue, 1, 1.0f, false);
            }
            catch (Exception exception)
            {
                Fail("queue batching threw " + exception);
            }
            finally
            {
                QueueBatchTestHooks.UseVanilla = false;
                bulkVariable.SetValue(originalBulk);
                GlobalValues.instance.structureStackBonusSpeedMax = originalBonusMax;
                structure.buildSpeed.Clear();
                structure.buildSpeed.SetBase(originalStructureSpeed);
                Player.GetBuildSpeed().value.Clear();
                Player.GetBuildSpeed().value.SetBase(originalPlayerSpeed);
                Player.GetUpgradeBuildSpeed().value.Clear();
                Player.GetUpgradeBuildSpeed().value.SetBase(originalUpgradeSpeed);
                upgrade.developmentTime = originalDevelopmentTime;
                structure.structureType.baseBuildTime = originalBaseBuildTime;
                structure.structureType.buildTimePerLevel = originalBuildTimePerLevel;
                ResetActionQueue();
            }
        }

        private static void SetEchoPowerZero(StructureSO structure)
        {
            structure.echoBuildRating.Clear();
            structure.echoBuildRating.SetBase(0.0);
            structure.powerBuildRating.Clear();
            structure.powerBuildRating.SetBase(0.0);
            Player.GetEchoBuildRating().value.Clear();
            Player.GetEchoBuildRating().value.SetBase(0.0);
            Player.GetPowerBuildRating().value.Clear();
            Player.GetPowerBuildRating().value.SetBase(0.0);
        }

        private static void SetBulkDevelopment(int bulk)
        {
            ValueModifierRecord record = Player.GetBulkDevelopment().value;
            record.Clear();
            record.SetBase(bulk);
        }

        private static void PrepareStructureQueue(StructureSO structure, int queue, double buildTime, double speed, int bulk)
        {
            ResetActionQueue();
            if (structure.structureType != null)
            {
                structure.structureType.baseBuildTime = buildTime;
                structure.structureType.buildTimePerLevel = new ModifierListRef();
            }
            StructureSO_LevelHelpers.SetQuantity(structure, 0);
            StructureSO_LevelHelpers.SetQueuedQuantity(structure, 0);
            structure.queuedEchos = 0;
            structure.completedEchos = 0;
            StructureSO_LevelHelpers.SetSelfBonusLevels(structure, 0);
            structure.bufferDevelopedQuantity = 0;
            structure.buildSpeed.Clear();
            structure.buildSpeed.SetBase(BigDoubleBridge.ToOld(new BigDouble(speed)));
            Player.GetBuildSpeed().value.Clear();
            Player.GetBuildSpeed().value.SetBase(100.0);
            SetBulkDevelopment(bulk);
            structure.QueueBuild(queue);
            structure.currentBuildTime = new global::BigDouble(buildTime);
            structure.queueTimeLeft = structure.currentBuildTime;
        }

        private static void TestStructureQueueCase(
            StructureSO structure, string name, int queue, double buildTime, double speed, int bulk, float delta, bool compareVanilla)
        {
            PrepareStructureQueue(structure, queue, buildTime, speed, bulk);
            QueueBatchTestHooks.UseVanilla = true;
            int vanillaQuantity = 0;
            if (compareVanilla)
            {
                ActionManager.instance.actionableItems.Increment(delta);
                vanillaQuantity = structure.quantity;
            }

            PrepareStructureQueue(structure, queue, buildTime, speed, bulk);
            QueueBatchTestHooks.UseVanilla = false;
            long start = System.Diagnostics.Stopwatch.GetTimestamp();
            ActionManager.instance.actionableItems.Increment(delta);
            double ms = (System.Diagnostics.Stopwatch.GetTimestamp() - start) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            int quantity = structure.quantity;
            if (compareVanilla)
            {
                Check(quantity == vanillaQuantity, $"queue structure {name} vanilla={vanillaQuantity} new={quantity}");
            }
            Check(quantity > 0, $"queue structure {name} did nothing");
            Check(ms < 250.0, $"queue structure {name} slow={ms:F1}ms");
            Debug.Log($"[MultiBuyTest] queue-structure {name} vanilla={vanillaQuantity} new={quantity} queued={structure.queuedQuantity} listCount={ActionManager.instance.actionableItems.Count} total={ActionableListVariable_Helpers.GetTotal(ActionManager.instance.actionableItems)} stacks={StackableListVariable_Helpers.GetStacksBig(ActionManager.instance.actionableItems, structure)} ms={ms:F3}");
        }

        private static void PrepareUpgradeQueue(UpgradeSO upgrade, int queue, double buildTime, double speed, int bulk)
        {
            ResetActionQueue();
            upgrade.level = 0;
            upgrade.queuedLevels = 0;
            upgrade.developmentTime = buildTime;
            upgrade.cachedCostLevel = -1;
            Player.GetUpgradeBuildSpeed().value.Clear();
            Player.GetUpgradeBuildSpeed().value.SetBase(BigDoubleBridge.ToOld(new BigDouble(speed)));
            SetBulkDevelopment(bulk);
            upgrade.QueueAction(queue);
        }

        private static void TestUpgradeQueueCase(
            UpgradeSO upgrade, string name, int queue, double buildTime, double speed, int bulk, float delta, bool compareVanilla)
        {
            PrepareUpgradeQueue(upgrade, queue, buildTime, speed, bulk);
            QueueBatchTestHooks.UseVanilla = true;
            int vanillaLevel = 0;
            if (compareVanilla)
            {
                ActionManager.instance.actionableItems.Increment(delta);
                vanillaLevel = upgrade.level;
            }

            PrepareUpgradeQueue(upgrade, queue, buildTime, speed, bulk);
            QueueBatchTestHooks.UseVanilla = false;
            long start = System.Diagnostics.Stopwatch.GetTimestamp();
            ActionManager.instance.actionableItems.Increment(delta);
            double ms = (System.Diagnostics.Stopwatch.GetTimestamp() - start) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            int level = upgrade.level;
            if (compareVanilla)
            {
                Check(level == vanillaLevel, $"queue upgrade {name} vanilla={vanillaLevel} new={level} bulk={bulk}");
            }
            Check(level > 0, $"queue upgrade {name} did nothing");
            Check(ms < 250.0, $"queue upgrade {name} slow={ms:F1}ms");
            Debug.Log($"[MultiBuyTest] queue-upgrade {name} vanilla={vanillaLevel} new={level} queued={upgrade.queuedLevels} listCount={ActionManager.instance.actionableItems.Count} total={ActionableListVariable_Helpers.GetTotal(ActionManager.instance.actionableItems)} stacks={StackableListVariable_Helpers.GetStacksBig(ActionManager.instance.actionableItems, upgrade)} ms={ms:F3}");
        }
        private static void TestParallelQueue()
        {
            if (ActionManager.instance == null)
            {
                Skip("parallel queue target missing");
                return;
            }

            StructureSO[] structures = Resources.FindObjectsOfTypeAll<StructureSO>()
                .Where(x => x != null && x.structureType != null)
                .Take(2)
                .ToArray();
            if (structures.Length < 2)
            {
                Skip("parallel queue targets missing");
                return;
            }

            IntVariable parallelVariable = ActionManager.instance.actionableItems.queueListVariable.maxSizeVariable;
            int originalParallel = parallelVariable == null ? 0 : parallelVariable.AsInt();
            int originalBulk = Player.GetBulkDevelopment().AsInt();
            try
            {
                if (parallelVariable != null)
                {
                    parallelVariable.value.Clear();
                    parallelVariable.value.SetBase(2);
                }

                foreach (StructureSO target in structures)
                {
                    SetEchoPowerZero(target);
                }
                SetBulkDevelopment(1);
                QueueBatchTestHooks.UseVanilla = true;
                PrepareParallel(structures, 200);
                ActionManager.instance.actionableItems.Increment(1.0f);
                int[] vanilla = structures.Select(x => x.quantity).ToArray();

                QueueBatchTestHooks.UseVanilla = false;
                PrepareParallel(structures, 200);
                ActionManager.instance.actionableItems.Increment(1.0f);
                int[] current = structures.Select(x => x.quantity).ToArray();

                for (int i = 0; i < structures.Length; i++)
                {
                    Check(current[i] == vanilla[i], $"parallel queue {i} vanilla={vanilla[i]} new={current[i]}");
                }
                Debug.Log($"[MultiBuyTest] parallel-queue vanilla={vanilla[0]},{vanilla[1]} new={current[0]},{current[1]}");
            }
            catch (Exception exception)
            {
                Fail("parallel queue threw " + exception);
            }
            finally
            {
                QueueBatchTestHooks.UseVanilla = false;
                SetBulkDevelopment(originalBulk);
                if (parallelVariable != null)
                {
                    parallelVariable.value.Clear();
                    parallelVariable.value.SetBase(originalParallel);
                }
                ResetActionQueue();
            }
        }

        private static void PrepareParallel(StructureSO[] structures, int queue)
        {
            ResetActionQueue();
            for (int i = 0; i < structures.Length; i++)
            {
                StructureSO structure = structures[i];
                StructureSO_LevelHelpers.SetQuantity(structure, 0);
                StructureSO_LevelHelpers.SetQueuedQuantity(structure, 0);
                structure.queuedEchos = 0;
                structure.completedEchos = 0;
                StructureSO_LevelHelpers.SetSelfBonusLevels(structure, 0);
                structure.bufferDevelopedQuantity = 0;
                structure.buildSpeed.Clear();
                structure.buildSpeed.SetBase(100.0);
                if (structure.structureType != null)
                {
                    structure.structureType.baseBuildTime = 0.25;
                    structure.structureType.buildTimePerLevel = new ModifierListRef();
                }
                structure.QueueBuild(queue);
                structure.currentBuildTime = new global::BigDouble(0.25);
                structure.queueTimeLeft = structure.currentBuildTime;
            }
            Player.GetBuildSpeed().value.Clear();
            Player.GetBuildSpeed().value.SetBase(100.0);
        }
        private static void TestStructureBigDoubleFields()
        {
            StructureSO structure = Resources.FindObjectsOfTypeAll<StructureSO>()
                .FirstOrDefault(x => x != null && x.structureType != null);
            if (structure == null)
            {
                Skip("structure big field target missing");
                return;
            }

            BigDouble originalQuantity = StructureSO_LevelHelpers.GetQuantity(structure);
            BigDouble originalQueued = StructureSO_LevelHelpers.GetQueuedQuantity(structure);
            BigDouble originalSelfBonus = StructureSO_LevelHelpers.GetSelfBonusLevels(structure);
            try
            {
                BigDouble huge = BigDouble.Pow(10, 400);
                StructureSO_LevelHelpers.SetQuantity(structure, huge);
                StructureSO_LevelHelpers.SetQueuedQuantity(structure, huge + 123);
                StructureSO_LevelHelpers.SetSelfBonusLevels(structure, huge + 456);
                Check(StructureSO_LevelHelpers.GetQuantity(structure) == huge, "structure quantity sidecar");
                Check(StructureSO_LevelHelpers.GetQueuedQuantity(structure) == huge + 123, "structure queued sidecar");
                Check(BigDoubleBridge.ToNew(structure.GetTotalLevel()) >= huge, "structure total level sidecar");
                Check(BigDoubleBridge.ToNew(structure.GetNextTotalQuantity()) >= huge, "structure next total sidecar");
                Check(!structure.GetPowerBuildBonus().IsEmpty(), "structure bonus sidecar");
                structure.ApplyRankEffects();
                structure.ApplyRankCostMods();
                structure.ApplyDrain();
                Check(!structure.effectLevels.IsEmpty(), "structure rank effects sidecar");
                Check(StructureSO_LevelHelpers.GetRanks(structure, huge) > int.MaxValue,
                    "structure rank sidecar");
                Check(BigDoubleBridge.ToNew(structure.effectLevels.GetValue()) > int.MaxValue,
                    "structure rank effect value sidecar");
                Check(structure.GetDisplayType().Contains("Lv"), "structure display sidecar");
                Debug.Log($"[MultiBuyTest] structure-sidecar q={StructureSO_LevelHelpers.GetQuantity(structure)} qq={StructureSO_LevelHelpers.GetQueuedQuantity(structure)} total={structure.GetTotalLevel()} display={structure.GetDisplayType()}");
            }
            catch (Exception exception)
            {
                Fail("structure sidecar threw " + exception);
            }
            finally
            {
                StructureSO_LevelHelpers.SetQuantity(structure, originalQuantity);
                StructureSO_LevelHelpers.SetQueuedQuantity(structure, originalQueued);
                StructureSO_LevelHelpers.SetSelfBonusLevels(structure, originalSelfBonus);
                structure.ApplyRankEffects();
                structure.ApplyRankCostMods();
                structure.ApplyDrain();
            }
        }
        private static void TestEchoPowerSingleItems()
        {
            StructureSO structure = Resources.FindObjectsOfTypeAll<StructureSO>()
                .FirstOrDefault(x => x != null && x.structureType != null);
            if (structure == null)
            {
                Skip("echo single target missing");
                return;
            }

            global::BigDouble originalEcho = structure.echoBuildRating.GetValue();
            global::BigDouble originalPower = structure.powerBuildRating.GetValue();
            global::BigDouble originalPlayerEcho = Player.GetEchoBuildRating().value.GetValue();
            global::BigDouble originalPlayerPower = Player.GetPowerBuildRating().value.GetValue();
            try
            {
                structure.echoBuildRating.Clear();
                structure.echoBuildRating.SetBase(0.0);
                structure.powerBuildRating.Clear();
                structure.powerBuildRating.SetBase(0.0);
                Player.GetEchoBuildRating().value.Clear();
                Player.GetEchoBuildRating().value.SetBase(100.0);
                Player.GetPowerBuildRating().value.Clear();
                Player.GetPowerBuildRating().value.SetBase(100.0);

                int echoHits = 0;
                int powerHits = 0;
                bool sawZeroEcho = false;
                bool sawPositiveEcho = false;
                for (int i = 0; i < 80; i++)
                {
                    StructureSO_Helpers.SampleEchoPowerForTest(structure, 1, out BigDouble echo, out BigDouble power);
                    echoHits += echo > 0 ? 1 : 0;
                    powerHits += power > 0 ? 1 : 0;
                    sawZeroEcho |= echo == 0;
                    sawPositiveEcho |= echo > 0;
                }

                Check(echoHits > 0 && echoHits < 80, "single echo did not vary");
                Check(powerHits > 0, "single power never fired");
                Check(sawZeroEcho && sawPositiveEcho, "single echo did not use chance");
                Debug.Log($"[MultiBuyTest] echo-single echoHits={echoHits}/80 powerHits={powerHits}/80");
            }
            catch (Exception exception)
            {
                Fail("echo single threw " + exception);
            }
            finally
            {
                structure.echoBuildRating.Clear();
                structure.echoBuildRating.SetBase(originalEcho);
                structure.powerBuildRating.Clear();
                structure.powerBuildRating.SetBase(originalPower);
                Player.GetEchoBuildRating().value.Clear();
                Player.GetEchoBuildRating().value.SetBase(originalPlayerEcho);
                Player.GetPowerBuildRating().value.Clear();
                Player.GetPowerBuildRating().value.SetBase(originalPlayerPower);
            }
        }
        private static void TestStructureLayerAmounts()
        {
            StructureSO structure = Resources.FindObjectsOfTypeAll<StructureSO>()
                .FirstOrDefault(x => x != null && x.structureType != null);
            if (structure == null)
            {
                Skip("structure layer target missing");
                return;
            }

            BigDouble originalQuantity = StructureSO_LevelHelpers.GetQuantity(structure);
            BigDouble originalQueued = StructureSO_LevelHelpers.GetQueuedQuantity(structure);
            BigDouble originalSelfBonus = StructureSO_LevelHelpers.GetSelfBonusLevels(structure);
            try
            {
                var scales = new (string Name, BigDouble Value)[]
                {
                    ("ee2", new BigDouble("ee2")),
                    ("ee10", new BigDouble("ee10")),
                    ("ee1000", new BigDouble("ee1000")),
                    ("ee1e308", new BigDouble("ee1e308"))
                };
                foreach ((string name, BigDouble value) in scales)
                {
                    long started = System.Diagnostics.Stopwatch.GetTimestamp();
                    StructureSO_LevelHelpers.SetQuantity(structure, value);
                    StructureSO_LevelHelpers.SetQueuedQuantity(structure, value);
                    StructureSO_LevelHelpers.SetSelfBonusLevels(structure, value);
                    structure.ApplyRankEffects();
                    structure.ApplyRankCostMods();
                    structure.ApplyDrain();
                    structure.GetTotalLevel();
                    structure.GetDisplayType();
                    double ms = (System.Diagnostics.Stopwatch.GetTimestamp() - started) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
                    Check(ms < 250.0, $"structure layer {name} slow={ms:F1}ms");
                    Debug.Log($"[MultiBuyTest] structure-layer {name} q={StructureSO_LevelHelpers.GetQuantity(structure)} total={structure.GetTotalLevel()} ms={ms:F3}");
                }
            }
            catch (Exception exception)
            {
                Fail("structure layer threw " + exception);
            }
            finally
            {
                StructureSO_LevelHelpers.SetQuantity(structure, originalQuantity);
                StructureSO_LevelHelpers.SetQueuedQuantity(structure, originalQueued);
                StructureSO_LevelHelpers.SetSelfBonusLevels(structure, originalSelfBonus);
                structure.ApplyRankEffects();
                structure.ApplyRankCostMods();
                structure.ApplyDrain();
            }
        }
        private static void TestEchoPowerAverages()
        {
            StructureSO structure = Resources.FindObjectsOfTypeAll<StructureSO>()
                .FirstOrDefault(x => x != null && x.structureType != null);
            if (structure == null)
            {
                Skip("echo power target missing");
                return;
            }

            global::BigDouble originalEcho = structure.echoBuildRating.GetValue();
            global::BigDouble originalPower = structure.powerBuildRating.GetValue();
            global::BigDouble originalPlayerEcho = Player.GetEchoBuildRating().value.GetValue();
            global::BigDouble originalPlayerPower = Player.GetPowerBuildRating().value.GetValue();
            try
            {
                structure.echoBuildRating.Clear();
                structure.echoBuildRating.SetBase(0.0);
                structure.powerBuildRating.Clear();
                structure.powerBuildRating.SetBase(0.0);
                Player.GetEchoBuildRating().value.Clear();
                Player.GetEchoBuildRating().value.SetBase(100.0);
                Player.GetPowerBuildRating().value.Clear();
                Player.GetPowerBuildRating().value.SetBase(100.0);

                const int items = 5000;
                const int trials = 8;
                BigDouble vanillaEcho = BigDouble.Zero;
                BigDouble vanillaPower = BigDouble.Zero;
                for (int trial = 0; trial < trials; trial++)
                {
                    structure.completedEchos = 0;
                    structure.queuedEchos = 0;
                    StructureSO_Helpers.SimulateEchoPowerForTest(structure, items, out BigDouble echo, out BigDouble power);
                    vanillaEcho += echo;
                    vanillaPower += power;
                }

                const int estimateTrials = 32;
                BigDouble sampledEcho = BigDouble.Zero;
                BigDouble sampledPower = BigDouble.Zero;
                for (int trial = 0; trial < estimateTrials; trial++)
                {
                    StructureSO_Helpers.SampleEchoPowerForTest(structure, items, out BigDouble echo, out BigDouble power);
                    sampledEcho += echo;
                    sampledPower += power;
                }
                double averageEcho = vanillaEcho.ToDouble() / trials;
                double averagePower = vanillaPower.ToDouble() / trials;
                double estimatedEcho = sampledEcho.ToDouble() / estimateTrials;
                double estimatedPower = sampledPower.ToDouble() / estimateTrials;
                Check(estimatedEcho >= averageEcho * 0.75 - 2 && estimatedEcho <= averageEcho * 1.25 + 2,
                    $"echo average mismatch vanilla={averageEcho:F1} estimate={estimatedEcho:F1}");
                Check(estimatedPower >= averagePower * 0.9 - 2 && estimatedPower <= averagePower * 1.1 + 2,
                    $"power average mismatch vanilla={averagePower:F1} estimate={estimatedPower:F1}");
                Debug.Log($"[MultiBuyTest] echo-power items={items} echoVanilla={averageEcho:F1} echoEstimate={estimatedEcho:F1} powerVanilla={averagePower:F1} powerEstimate={estimatedPower:F1}");
            }
            catch (Exception exception)
            {
                Fail("echo power test threw " + exception);
            }
            finally
            {
                structure.echoBuildRating.Clear();
                structure.echoBuildRating.SetBase(originalEcho);
                structure.powerBuildRating.Clear();
                structure.powerBuildRating.SetBase(originalPower);
                Player.GetEchoBuildRating().value.Clear();
                Player.GetEchoBuildRating().value.SetBase(originalPlayerEcho);
                Player.GetPowerBuildRating().value.Clear();
                Player.GetPowerBuildRating().value.SetBase(originalPlayerPower);
            }
        }
        private static void TestCraftingAutomation()
        {
            CraftingRecipeSO recipe = Resources.FindObjectsOfTypeAll<CraftingRecipeSO>()
                .FirstOrDefault(x => x != null && x.GetCachedBaseCost() != null);
            if (recipe == null)
            {
                Skip("crafting target missing");
                return;
            }

            global::BigDouble maxQuantity = CraftingRecipeSO_Helpers.GetMaxAffordable(recipe, 0);
            int maxInstances = CraftingRecipeSO.CalcAutomatedQuantity(maxQuantity);
            int original = MultiBuy_Helpers.Selection;
            try
            {
                SetSelection(5);
                int five = MultiBuy_Helpers.Resolve(maxInstances);
                SetSelection(25);
                int twentyFive = MultiBuy_Helpers.Resolve(maxInstances);
                SetSelection(1000);
                int max = MultiBuy_Helpers.Resolve(maxInstances);
                Check(five <= twentyFive && twentyFive <= max, "crafting automation ordering");
            }
            finally
            {
                SetSelection(original);
            }
        }

        private static void TestGlyphs()
        {
            UIGlyphList list = Resources.FindObjectsOfTypeAll<UIGlyphList>()
                .FirstOrDefault(x => x != null && x.selectedGlyphs != null);
            GlyphSO glyph = Resources.FindObjectsOfTypeAll<GlyphSO>().FirstOrDefault(x => x != null);
            if (list == null || glyph == null)
            {
                Skip("glyph target missing");
                return;
            }

            RunSelections("Glyph.SelectGlyph", selection => list.SelectGlyph(glyph));

            string formatted = UIGlyphListItem_Helpers.FormatQuantity(20402998, 1254966);
            Check(formatted == Utils.FractionStr(
                    Utils.BeautifyNumber(20402998), Utils.BeautifyNumber(1254966)),
                $"glyph quantity formatted={formatted}");
            Check(!formatted.Contains("20402998")
                && !formatted.Contains("1254966"),
                $"glyph quantity was not shortened {formatted}");

            UIGlyphListItem item = Resources.FindObjectsOfTypeAll<UIGlyphListItem>()
                .FirstOrDefault(x => x != null);
            MethodInfo renderQuantity = AccessTools.Method(
                typeof(UIGlyphListItem), "GetRenderQuantityStr");
            if (item != null && renderQuantity != null)
            {
                item.item = glyph;
                item.stackEntryMode = StackEntryMode.Add;
                string rendered = (string)renderQuantity.Invoke(
                    item, new object[] { 20402998 });
                Check(rendered == UIGlyphListItem_Helpers.FormatQuantity(
                        20402998, glyph.GetMaxUsages()),
                    $"glyph list rendering bypassed formatting rendered={rendered}");
            }
        }

        private static void TestHarvest()
        {
            UIHarvestList list = Resources.FindObjectsOfTypeAll<UIHarvestList>().FirstOrDefault();
            HarvestElementSO element = Resources.FindObjectsOfTypeAll<HarvestElementSO>()
                .FirstOrDefault(x => x != null && x.availableActions != null && x.availableActions.Count > 0);
            if (list == null || element == null)
            {
                Skip("harvest target missing");
                return;
            }

            element.masteryLevel = 10000;
            RunSelections("Harvest.OnHarvestClick", selection => list.OnHarvestClick(element));

            UIHarvestActionList actionList = Resources.FindObjectsOfTypeAll<UIHarvestActionList>().FirstOrDefault();
            if (actionList == null)
            {
                Skip("harvest action UI missing");
                return;
            }

            HarvestActionInstance source = new HarvestActionInstance(element, element.availableActions[0].action);
            source.Initialize();
            HarvestActionInstanceListVariable instances = ScriptableObject.CreateInstance<HarvestActionInstanceListVariable>();
            instances.value = new List<HarvestActionInstance>();
            instances.maxSizeVariable = null;

            actionList.actionListVariable = instances;
            actionList.listVariable = instances;
            RunSelections("HarvestAction.Add", selection => actionList.OnActionClick(source), () =>
            {
                foreach (HarvestActionInstance existing in instances.ToList())
                {
                    existing.Disengage();
                }
                instances.Empty();
            });

            HarvestActionInstance added = instances.ToList().FirstOrDefault(x => x != null && !x.IsEmpty());
            if (added != null)
            {
                actionList.actionListVariable = null;
                actionList.listVariable = instances;
                RunSelections("HarvestAction.Remove", selection => actionList.OnActionClick(added));
            }
        }

        private static void TestPlots()
        {
            UIPlotNodeActionList ui = Resources.FindObjectsOfTypeAll<UIPlotNodeActionList>().FirstOrDefault();
            PlotNodeSO node = Resources.FindObjectsOfTypeAll<PlotNodeSO>()
                .FirstOrDefault(x => x != null && x.availableActions != null && x.availableActions.Count > 0);
            PlotNodeActionSO action = node?.availableActions.FirstOrDefault();
            if (ui == null || node == null || action == null)
            {
                Skip("plot target missing");
                return;
            }

            action.elementCost = 0;
            PlotNodeActionInstance source = new PlotNodeActionInstance(node, action);
            source.Initialize();
            PlotNodeActionInstanceListVariable instances = ScriptableObject.CreateInstance<PlotNodeActionInstanceListVariable>();
            instances.value = new List<PlotNodeActionInstance> { new PlotNodeActionInstance() };
            instances.maxSizeVariable = null;

            ui.actionListVariable = instances;
            ui.listVariable = instances;
            RunSelections("PlotNodeAction.Add", selection => ui.OnActionClick(source), () =>
            {
                foreach (PlotNodeActionInstance existing in instances.ToList())
                {
                    existing.Destroy();
                }
                instances.Empty();
                instances.value.Add(new PlotNodeActionInstance());
            });

            ui.actionListVariable = null;
            ui.listVariable = instances;
            PlotNodeActionInstance current = null;
            RunSelections("PlotNodeAction.Remove", selection => ui.OnActionClick(current), () =>
            {
                foreach (PlotNodeActionInstance existing in instances.ToList())
                {
                    existing.Destroy();
                }
                instances.Empty();
                instances.value.Add(new PlotNodeActionInstance());
                instances.AddInstance(source, 1000);
                current = instances.ToList().FirstOrDefault(x => x != null && !x.IsEmpty());
            });
        }
        private static void TestEmptyPlotSerialization()
        {
            PlotNodeSO empty = Resources.FindObjectsOfTypeAll<PlotNodeSO>()
                .FirstOrDefault(x => x != null && x.noSizeDisplay);
            if (empty == null)
            {
                Skip("empty plot target missing");
                return;
            }

            global::BigDouble originalSizeLevel = empty.sizeLevel;
            List<global::BigDouble> originalSizeMods = empty.sizeMods;
            JsonSaveData originalSave = empty.CollectSaveData();
            try
            {
                BigDouble huge = BigDouble.Pow(10, 400);
                empty.sizeLevel = BigDoubleBridge.ToOld(huge);
                empty.GainSizeLevels(huge);
                empty.ApplySizeLevel();
                empty.AddSizeMod(150, 1000000);
                empty.UpdateSizeMods(150, 1000000);
                empty.UpdateSizeMods(150);
                empty.RotateSizeMods(1000000, false);
                empty.InitializeSizeMods();

                Check(empty.sizeMods.Count == 0, "empty plot added size mods");
                Check(BigDoubleBridge.ToNew(empty.sizeLevel) == BigDouble.Zero, "empty plot size level");
                JsonSaveData save = empty.CollectSaveData();
                JArray sizes = save.obj["sizes"] as JArray;
                Check(sizes == null || sizes.Count == 0, "empty plot serialized size mods");
                Check(BigDouble.Parse(save.obj["sizeLevel"].ToString()) == BigDouble.Zero,
                    "empty plot serialized size level");
                Check(save.data.Length < 4096, "empty plot save entry huge");
                Check(save.data.Contains("\"sizes\":[]"), "empty plot serialized data keeps sizes");

                JObject dirty = (JObject)save.obj.DeepClone();
                dirty["sizes"] = JArray.FromObject(Enumerable.Repeat(150.0, 1000));
                dirty["sizeLevel"] = "1e400";
                empty.LoadSaveData(dirty);
                Check(empty.sizeMods.Count == 0, "empty plot loaded size mods");
                Check(BigDoubleBridge.ToNew(empty.sizeLevel) == BigDouble.Zero, "empty plot loaded size level");

                empty.LoadSaveData(originalSave.obj);
                Debug.Log($"[MultiBuyTest] empty-plot sizes={empty.sizeMods.Count} saveLen={save.obj.ToString().Length}");
            }
            catch (Exception exception)
            {
                Fail("empty plot serialization threw " + exception);
            }
            finally
            {
                empty.sizeLevel = originalSizeLevel;
                empty.sizeMods = originalSizeMods;
                empty.ApplySizeLevel();
            }
        }

        private static void TestTimerBulk()
        {
            try
            {
                TimerList timers = new TimerList();
                timers.Setup(TimerList.TimerType.Single, 40);
                timers.SetQuantity(1000000000);
                Check(timers.GetCount() == 1000000000, "timer bulk set");

                long started = System.Diagnostics.Stopwatch.GetTimestamp();
                timers.Increment(new global::BigDouble(40000000001.0));
                double ms = (System.Diagnostics.Stopwatch.GetTimestamp() - started) * 1000.0
                    / System.Diagnostics.Stopwatch.Frequency;
                Check(timers.GetCount() == 0, $"timer bulk count={timers.GetCount()}");
                Check(timers.GetExpiredThisFrame() == 1000000000,
                    $"timer bulk expired={timers.GetExpiredThisFrame()}");
                Check(ms < 25.0, $"timer bulk slow={ms:F1}ms");

                timers.Setup(TimerList.TimerType.Single, 40);
                timers.SetQuantity(1000000);
                timers.Increment(new global::BigDouble(100.0));
                Check(timers.GetCount() == 999998, $"timer partial count={timers.GetCount()}");
                Check(timers.GetExpiredThisFrame() == 2,
                    $"timer partial expired={timers.GetExpiredThisFrame()}");
                Debug.Log($"[MultiBuyTest] timer-bulk ms={ms:F3} partialQ={timers.GetCount()}");
            }
            catch (Exception exception)
            {
                Fail("timer bulk threw " + exception);
            }
        }

        private static void TestNumberVariableSelector()
        {
            UINumberVariableAdjuster adjuster = Resources.FindObjectsOfTypeAll<UINumberVariableAdjuster>()
                .FirstOrDefault(x => x != null
                    && x.valueSelectButton != null
                    && x.item is IntVariable
                    && x.valueSelectButton.textElement != null);
            if (adjuster == null)
            {
                Skip("number variable selector missing");
                return;
            }

            IntVariable variable = (IntVariable)adjuster.item;
            UIValueSelectButton button = adjuster.valueSelectButton;
            BigDouble originalValue = BigDoubleBridge.ToNew(variable.value);
            BigDouble originalMin = UIValueSelectButton_Helpers.GetMin(button);
            BigDouble originalMax = UIValueSelectButton_Helpers.GetMax(button);
            int originalSelection = GlobalVariables.GetMultiBuy().AsInt();
            try
            {
                GlobalVariables.GetMultiBuy().SetValue(MultiBuy_Helpers.MaxOption);
                button.textPrefix = "Output Lv";
                BigDouble huge = BigDouble.Pow(10, 400);
                UIValueSelectButton_Helpers.SetBigOnChange(button, value =>
                    UINumberVariableAdjuster_Helpers.SetValue(variable, value));
                UIValueSelectButton_Helpers.SetClamp(button, BigDouble.Zero, huge);
                UIValueSelectButton_Helpers.SetValue(button, BigDouble.Zero);

                UIValueSelectButton_Helpers.Increment(button);
                Check(UIValueSelectButton_Helpers.GetValue(button) == huge, "selector buy max plus");
                Check(BigDoubleBridge.ToNew(variable.value) == huge, "selector real item buy max plus");

                UIValueSelectButton_Helpers.Decrement(button);
                Check(UIValueSelectButton_Helpers.GetValue(button) == BigDouble.Zero, "selector buy max minus");
                Check(BigDoubleBridge.ToNew(variable.value) == BigDouble.Zero, "selector real item buy max minus");

                GlobalVariables.GetMultiBuy().SetValue(10);
                UIValueSelectButton_Helpers.SetClamp(button, BigDouble.Zero, 1000);
                UIValueSelectButton_Helpers.SetValue(button, BigDouble.Zero);
                UIValueSelectButton_Helpers.Increment(button);
                Check(UIValueSelectButton_Helpers.GetValue(button) == 100, "selector percent step");
                Check(BigDoubleBridge.ToNew(variable.value) == 100, "selector real item percent step");

                UIValueSelectButton_Helpers.SetValue(button, huge);
                UIValueSelectButton_Helpers.Render(button);
                Check(button.textElement.text.Contains(Utils.BeautifyNumber(BigDoubleBridge.ToOld(huge))),
                    "selector BigDouble formatting");
                Debug.Log($"[MultiBuyTest] selector item={variable.GetName()} value={variable.GetDisplayType()} text={button.textElement.text}");
            }
            catch (Exception exception)
            {
                Fail("selector sidecar threw " + exception);
            }
            finally
            {
                GlobalVariables.GetMultiBuy().SetValue(originalSelection);
                UINumberVariableAdjuster_Helpers.SetValue(variable, originalValue);
                UIValueSelectButton_Helpers.SetClamp(button, originalMin, originalMax);
                UIValueSelectButton_Helpers.SetValue(button, originalValue);
            }
        }

        private static void TestRealAttributeBuyMax()
        {
            int originalSelection = GlobalVariables.GetMultiBuy().AsInt();
            int checkedCount = 0;
            int hugeCount = 0;
            try
            {
                GlobalVariables.GetMultiBuy().SetValue(MultiBuy_Helpers.MaxOption);
                foreach (UINumberVariableAdjuster adjuster in
                    Resources.FindObjectsOfTypeAll<UINumberVariableAdjuster>())
                {
                    if (adjuster == null
                        || adjuster.valueSelectButton == null
                        || !(adjuster.item is IntVariable variable))
                    {
                        continue;
                    }

                    BigDouble originalValue = BigDoubleBridge.ToNew(variable.value);
                    UIValueSelectButton button = adjuster.valueSelectButton;
                    BigDouble originalMin = UIValueSelectButton_Helpers.GetMin(button);
                    BigDouble originalMax = UIValueSelectButton_Helpers.GetMax(button);
                    BigDouble max = UINumberVariableAdjuster_Helpers.GetMax(adjuster);
                    if (!(max > 0))
                    {
                        continue;
                    }

                    try
                    {
                        UIValueSelectButton_Helpers.SetBigOnChange(button, value =>
                            UINumberVariableAdjuster_Helpers.SetValue(variable, value));
                        UIValueSelectButton_Helpers.SetClamp(button, BigDouble.Zero, max);
                        UIValueSelectButton_Helpers.SetValue(button, BigDouble.Zero);
                        UIValueSelectButton_Helpers.Increment(button);
                        BigDouble actual = BigDoubleBridge.ToNew(variable.value);
                        if (actual == max)
                        {
                            checkedCount++;
                            if (max > int.MaxValue)
                            {
                                hugeCount++;
                            }
                        }
                        else
                        {
                            Check(false, $"real attribute buy max {variable.GetName()} {actual}/{max}");
                        }
                    }
                    finally
                    {
                        UINumberVariableAdjuster_Helpers.SetValue(variable, originalValue);
                        UIValueSelectButton_Helpers.SetClamp(button, originalMin, originalMax);
                        UIValueSelectButton_Helpers.SetValue(button, originalValue);
                    }
                }

                Check(checkedCount > 0, "real attribute selectors checked");
                Debug.Log($"[MultiBuyTest] real-attribute-buy-max checked={checkedCount} huge={hugeCount}");
            }
            catch (Exception exception)
            {
                Fail("real attribute buy max threw " + exception);
            }
            finally
            {
                GlobalVariables.GetMultiBuy().SetValue(originalSelection);
            }
        }

        private static void TestStructureBigGains()
        {
            StructureSO structure = Resources.FindObjectsOfTypeAll<StructureSO>()
                .FirstOrDefault(x => x != null
                    && x.structureType != null
                    && x.GetName().IndexOf("Wisdom", StringComparison.OrdinalIgnoreCase) >= 0)
                ?? Resources.FindObjectsOfTypeAll<StructureSO>()
                    .FirstOrDefault(x => x != null && x.structureType != null);
            if (structure == null)
            {
                Skip("structure gains target missing");
                return;
            }

            BigDouble originalQuantity = StructureSO_LevelHelpers.GetQuantity(structure);
            BigDouble originalQueued = StructureSO_LevelHelpers.GetQueuedQuantity(structure);
            BigDouble originalBuffer = StructureSO_Helpers.GetBuffer(structure);
            NumberVariable attributesDeveloped = Player.GetAttributesDeveloped();
            BigDouble originalAttributes = BigDoubleBridge.ToNew(attributesDeveloped.value);
            ResourceSO wizardryXp = Resources.FindObjectsOfTypeAll<ResourceSO>()
                .FirstOrDefault(x => x != null
                    && (x.GetName() ?? string.Empty).IndexOf("Wizardry Xp", StringComparison.OrdinalIgnoreCase) >= 0);
            BigDouble originalWizardryXp = wizardryXp == null
                ? BigDouble.Zero
                : BigDoubleBridge.ToNew(wizardryXp.quantity);
            AchievementSO statBlock = AchievementSO.All.FirstOrDefault(x => x != null
                && (x.GetName() ?? string.Empty).Replace(" ", string.Empty)
                    .IndexOf("StatBlock", StringComparison.OrdinalIgnoreCase) >= 0);
            int originalStatLevel = statBlock?.level ?? 0;
            bool originalStatSeen = statBlock?.seen ?? false;
            var statBefore = statBlock?.GetCurrentProgress();
            var advancementSnapshots = AdvancementSO.All
                .Where(x => x != null)
                .Select(x => new
                {
                    Advancement = x,
                    Xp = BigDoubleBridge.ToNew(x.xp),
                    Levels = BigDoubleBridge.ToNew(x.levels),
                    ContainerXp = BigDoubleBridge.ToNew(x.xpContainer.GetExperience()),
                    ContainerLevel = x.xpContainer.GetExperienceLevel()
                })
                .ToList();
            List<ResourceSnapshot> resourceSnapshot = null;
            try
            {
                resourceSnapshot = CaptureResources();
                InflateResources();
                ResetActionQueue();
                attributesDeveloped.SetValue(BigDoubleBridge.ToOld(BigDouble.Zero));
                BigDouble attributesBefore = BigDoubleBridge.ToNew(attributesDeveloped.value);
                statBefore = statBlock?.GetCurrentProgress();
                StructureSO_LevelHelpers.SetQuantity(structure, BigDouble.Zero);
                StructureSO_LevelHelpers.SetQueuedQuantity(structure, BigDouble.Zero);
                StructureSO_Helpers.SetBuffer(structure, BigDouble.Zero);
                if (wizardryXp != null)
                {
                    wizardryXp.quantity = BigDouble.Zero;
                }

                BigDouble amount = BigDouble.Pow(10, 12) * 5;
                StructureSO_Helpers.IncrementQuantityBig(structure, amount);
                if (StructureSO_Helpers.GetBuffer(structure) > 0)
                {
                    structure.ClearBufferDevelopedQuantity();
                }

                BigDouble attributesAfter = BigDoubleBridge.ToNew(attributesDeveloped.value);
                BigDouble attributeGain = attributesAfter - attributesBefore;
                Check(attributeGain >= amount * 0.99,
                    $"attributes developed gain {attributeGain} expected {amount}");
                Check(attributesAfter > int.MaxValue, $"attributes developed capped {attributesAfter}");

                if (wizardryXp != null)
                {
                    BigDouble xpAfter = BigDoubleBridge.ToNew(wizardryXp.quantity);
                    Debug.Log($"[MultiBuyTest] wizardry-xp value={xpAfter}");
                    Check(xpAfter >= amount * 0.99,
                        $"wizardry xp gain {xpAfter} expected {amount}");
                    Check(xpAfter > int.MaxValue, $"wizardry xp capped {xpAfter}");
                }

                if (statBlock != null && statBefore.HasValue)
                {
                    var statAfter = statBlock.GetCurrentProgress();
                    BigDouble statGain = statAfter.GetCurrent() - statBefore.Value.GetCurrent();
                    Check(statGain >= amount * 0.99,
                        $"stat block gain {statGain} expected {amount}");
                    Check(statAfter.GetCurrent() > int.MaxValue,
                        $"stat block capped {statAfter.GetCurrent()}");
                }

                foreach (var snapshot in advancementSnapshots)
                {
                    BigDouble gain = BigDoubleBridge.ToNew(snapshot.Advancement.xp) - snapshot.Xp;
                    if (gain > 0)
                    {
                        Debug.Log($"[MultiBuyTest] progression {snapshot.Advancement.GetName()} +{gain}");
                    }
                }

                var wizardry = advancementSnapshots.FirstOrDefault(x =>
                    x.Advancement.GetName().IndexOf("Wizardry", StringComparison.OrdinalIgnoreCase) >= 0);
                if (wizardry != null)
                {
                    BigDouble gain = BigDoubleBridge.ToNew(wizardry.Advancement.xp) - wizardry.Xp;
                    Check(gain > int.MaxValue, $"wizardry xp capped {gain}");
                }

                Debug.Log($"[MultiBuyTest] structure-gains attr={attributesAfter} gain={attributeGain} stat={statBlock?.GetCurrentProgress().GetCurrent()}");
            }
            catch (Exception exception)
            {
                Fail("structure gains threw " + exception);
            }
            finally
            {
                ResetActionQueue();
                StructureSO_LevelHelpers.SetQuantity(structure, originalQuantity);
                StructureSO_LevelHelpers.SetQueuedQuantity(structure, originalQueued);
                StructureSO_Helpers.SetBuffer(structure, originalBuffer);
                structure.ApplyDrain();
                structure.ApplyRankEffects();
                structure.ApplyRankCostMods();
                UINumberVariableAdjuster_Helpers.SetValue(attributesDeveloped, originalAttributes);
                if (wizardryXp != null)
                {
                    wizardryXp.quantity = BigDoubleBridge.ToOld(originalWizardryXp);
                    wizardryXp.lifetimeQuantity = BigDoubleBridge.ToOld(originalWizardryXp);
                }
                foreach (var snapshot in advancementSnapshots)
                {
                    AdvancementSO advancement = snapshot.Advancement;
                    advancement.levels = BigDoubleBridge.ToOld(snapshot.Levels);
                    advancement.xp = BigDoubleBridge.ToOld(snapshot.Xp);
                    advancement.xpContainer.SetLevel(snapshot.ContainerLevel);
                    BigDouble current = BigDoubleBridge.ToNew(
                        advancement.xpContainer.GetExperience());
                    advancement.xpContainer.GainExperience(
                        BigDoubleBridge.ToOld(snapshot.ContainerXp - current));
                    advancement.ApplyEffects();
                }
                if (statBlock != null)
                {
                    statBlock.level = originalStatLevel;
                    statBlock.seen = originalStatSeen;
                }
                if (resourceSnapshot != null)
                {
                    RestoreResources(resourceSnapshot);
                }
            }
        }

        private static void TestAdvancementBigGain()
        {
            AdvancementSO advancement = AdvancementSO.All
                .FirstOrDefault(x => x != null && x.advancementEffects != null
                    && x.advancementEffects.Count > 0)
                ?? AdvancementSO.All.FirstOrDefault(x => x != null);
            if (advancement == null)
            {
                Skip("advancement target missing");
                return;
            }

            BigDouble originalLevels = BigDoubleBridge.ToNew(advancement.levels);
            BigDouble originalXp = BigDoubleBridge.ToNew(advancement.xp);
            int originalContainerLevel = advancement.xpContainer.GetExperienceLevel();
            try
            {
                BigDouble gain = BigDouble.Pow(10, 12);
                advancement.GainXp(gain);
                BigDouble levels = BigDoubleBridge.ToNew(advancement.levels);
                BigDouble xp = BigDoubleBridge.ToNew(advancement.xp);
                Check(levels - originalLevels > int.MaxValue
                    || xp - originalXp > 0,
                    $"advancement gain lost levels={levels} xp={xp}");
                Check(levels >= originalLevels, $"advancement levels decreased {levels}");
                Debug.Log($"[MultiBuyTest] advancement {advancement.GetName()} levels={levels} xp={xp}");

                advancement.levels = BigDoubleBridge.ToOld(int.MaxValue);
                advancement.xp = BigDoubleBridge.ToOld(BigDouble.Zero);
                advancement.xpContainer.SetLevel(int.MaxValue);
                advancement.GainXp(BigDouble.Pow(10, 400));
                BigDouble highLevels = BigDoubleBridge.ToNew(advancement.levels);
                Check(highLevels >= int.MaxValue,
                    $"advancement high level overflow {highLevels}");
                Debug.Log($"[MultiBuyTest] advancement high levels={highLevels} xp={BigDoubleBridge.ToNew(advancement.xp)}");
            }
            catch (Exception exception)
            {
                Fail("advancement big threw " + exception);
            }
            finally
            {
                advancement.levels = BigDoubleBridge.ToOld(originalLevels);
                advancement.xp = BigDoubleBridge.ToOld(originalXp);
                advancement.xpContainer.SetLevel(originalContainerLevel);
                BigDouble current = BigDoubleBridge.ToNew(
                    advancement.xpContainer.GetExperience());
                advancement.xpContainer.GainExperience(
                    BigDoubleBridge.ToOld(originalXp - current));
                advancement.ApplyEffects();
            }
        }

        private static void TestRatingBigDouble()
        {
            try
            {
                RatingReport baseline = RatingReport.Create(
                    BigDouble.Pow(10, 1000), 100, BigDouble.Pow(10, -10));
                BigDouble baselineFires = RatingReport_Helpers.CalculateNumberOfFiresBig(baseline, 0.01f);
                Check(baselineFires > 0, "rating baseline fires");

                BigDouble rating = BigDouble.Pow(10, 1000000000L);
                RatingReport report = RatingReport.Create(rating, 100, BigDouble.Pow(10, -10));
                BigDouble fires = RatingReport_Helpers.CalculateNumberOfFiresBig(report, 0.01f);
                Check(fires > int.MaxValue, $"rating fires not BE: {fires}");
                Check(RatingReport_Helpers.CalculateNumberOfFires(report, 0.01f) == int.MaxValue,
                    "rating int wrapper clamp");

                BigDouble layerRating = BigDouble.Pow(10,
                    BigDouble.Pow(10, BigDouble.Pow(10, 3)));
                RatingReport layerReport = RatingReport.Create(
                    layerRating, 100, BigDouble.Pow(10, -10));
                BigDouble layerFires = RatingReport_Helpers.CalculateNumberOfFiresBig(
                    layerReport, 0.01f);
                Check(layerFires > fires, "rating layer fires");
                Check(layerFires > 1000000000000.0, "rating layer trillion fires");
                Check(!BigDouble.IsNaN(layerFires), "rating layer NaN");

                BigDouble extremeRating = BigDouble.Pow(10, BigDouble.Pow(10,
                    BigDouble.Pow(10, BigDouble.Pow(10, 100))));
                RatingReport extremeReport = RatingReport.Create(
                    extremeRating, 100, BigDouble.Pow(10, -1000));
                BigDouble extremeFires = RatingReport_Helpers.CalculateNumberOfFiresBig(
                    extremeReport, 0.01f);
                Check(extremeFires > layerFires, "rating extreme fires");
                Check(extremeFires > BigDouble.Pow(10, 100), "rating extreme magnitude");
                Check(!BigDouble.IsNaN(extremeFires), "rating extreme NaN");
                Check(!BigDouble.IsInfinity(extremeFires), "rating extreme infinity");
                BigDouble penaltyLimitLow = BigDouble.Pow(10, 1001);
                BigDouble penaltyLimitHigh = BigDouble.Pow(10, 1003);
                Check(extremeFires > penaltyLimitLow, "rating extreme penalty-limited low");
                Check(extremeFires < penaltyLimitHigh, "rating extreme penalty-limited high");

                RatingReport fractionReport = RatingReport.Create(
                    extremeRating, 100, BigDouble.Pow(10, -998));
                BigDouble fractionFires = RatingReport_Helpers.CalculateNumberOfFiresBig(
                    fractionReport, 0.01f);
                Check(fractionFires > BigDouble.Pow(10, 999)
                    && fractionFires < BigDouble.Pow(10, 1001),
                    "rating fractional penalty fires");

                BigDouble halfPenalty = RatingReport_Helpers.GetPenaltyPercent(50);
                Check(halfPenalty == 0.5, "rating penalty multiplier");
                for (int step = 1; step <= 8; step++)
                {
                    double expected = Math.Pow(0.5, step - 1);
                    double actual = RatingReport_Helpers.GetPenaltyFactor(50, step).ToDouble();
                    Check(Math.Abs(actual - expected) <= expected * 1e-9,
                        $"rating penalty factor step={step} {actual}/{expected}");
                }

                long fired = 0;
                long statStart = System.Diagnostics.Stopwatch.GetTimestamp();
                for (int i = 0; i < 2000; i++)
                {
                    fired += RatingReport_Helpers.CalculateNumberOfFiresBig(
                        extremeReport, 0.01f).ToInt();
                }
                double statMs = (System.Diagnostics.Stopwatch.GetTimestamp() - statStart)
                    * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
                Check(statMs < 100.0, $"rating extreme slow={statMs:F1}ms");
                Debug.Log($"[MultiBuyTest] rating extreme statMs={statMs:F2}");

                Debug.Log($"[MultiBuyTest] rating baseline={baselineFires} fires={fires} layer={layerFires} extreme={extremeFires} extremeLog={extremeFires.log10()} fraction={fractionFires}");
            }
            catch (Exception exception)
            {
                Fail("rating BigDouble threw " + exception);
            }
        }

        private static void TestSliders()
        {
            MethodInfo getChange = AccessTools.Method(typeof(UIValueSelectButton), "GetChange");
            UIValueSelectButton[] sliders = Resources.FindObjectsOfTypeAll<UIValueSelectButton>()
                .Where(x => x != null && x.useMultiBuy)
                .ToArray();
            if (sliders.Length == 0)
            {
                Skip("multi-buy slider missing");
                return;
            }

            int original = MultiBuy_Helpers.Selection;
            try
            {
                foreach (UIValueSelectButton slider in sliders)
                {
                    SetSelection(1);
                    Check((int)getChange.Invoke(slider, null) == 1, "slider step 1");
                    SetSelection(5);
                    int five = (int)getChange.Invoke(slider, null);
                    Check(five == Math.Max(1, (int)Math.Ceiling(slider.maxValue * 0.05)), "slider step 5%");
                    SetSelection(25);
                    int twentyFive = (int)getChange.Invoke(slider, null);
                    Check(twentyFive == Math.Max(1, (int)Math.Ceiling(slider.maxValue * 0.25)), "slider step 25%");
                    SetSelection(1000);
                    int max = (int)getChange.Invoke(slider, null);
                    Check(max == Math.Max(1, slider.maxValue - slider.minValue), "slider step max");
                }
            }
            finally
            {
                SetSelection(original);
            }
        }

        private static void TestToggleLabels()
        {
            MethodInfo start = AccessTools.Method(typeof(UINumberToggleButton), "Start");
            UINumberToggleButton[] buttons = Resources.FindObjectsOfTypeAll<UINumberToggleButton>()
                .Where(x => x != null)
                .ToArray();
            if (buttons.Length == 0)
            {
                Skip("multi-buy toggle buttons missing");
                return;
            }

            foreach (UINumberToggleButton button in buttons)
            {
                start?.Invoke(button, null);
                TextMeshProUGUI text = button.GetComponentInChildren<TextMeshProUGUI>(true);
                if (text == null)
                {
                    continue;
                }

                if (Math.Abs(button.targetValue - 5) < 0.01)
                {
                    Check(text.text == "5%", "label 5%");
                }
                else if (Math.Abs(button.targetValue - 25) < 0.01)
                {
                    Check(text.text == "25%", "label 25%");
                }
            }
        }

        private static void VerifyRecords()
        {
            foreach (MultiBuyTestLog.Entry entry in MultiBuyTestLog.Entries)
            {
                Check(entry.Ms < 250, $"{entry.Site} selection={entry.Selection} slow ms={entry.Ms:F1}");
            }
        }

        private static void RunSelections(string site, Action<int> action, Action prepare = null)
        {
            foreach (int selection in new[] { 5, 25, 1000 })
            {
                int original = MultiBuy_Helpers.Selection;
                try
                {
                    prepare?.Invoke();
                    SetSelection(selection);
                    action(selection);
                }
                catch (Exception exception)
                {
                    Fail($"{site} selection={selection} threw {exception}");
                }
                finally
                {
                    SetSelection(original);
                }
            }
        }

        private static void ResetActionQueue()
        {
            if (ActionManager.instance != null)
            {
                ActionManager.instance.actionableItems.Empty();
            }
        }

        private static void SetSelection(int selection)
        {
            GlobalVariables.GetMultiBuy().SetValue(selection);
        }

        private static void Check(bool condition, string message)
        {
            if (!condition)
            {
                Fail(message);
            }
        }

        private static void Fail(string message)
        {
            failures++;
            Debug.LogError("[MultiBuyTest] FAIL " + message);
            TestSaveMode.Log("[MultiBuyTest] FAIL " + message);
        }

        private static void Skip(string message)
        {
            skips++;
            Debug.Log("[MultiBuyTest] SKIP " + message);
        }

        private static void TestAchievementUnlock()
        {
            foreach (AchievementSO achievement in AchievementSO.All
                .Where(x => x != null && x.goal != null).Distinct())
            {
                if (achievement.IsAllLevelsUnlocked()
                    || !achievement.goal.IsComplete(achievement.level))
                {
                    continue;
                }
                int max = AchievementSO_Helpers.GetMaxUnlockLevel(achievement);
                Check(max > achievement.level,
                    $"achievement unlock did not advance name={achievement.GetName()} "
                    + $"level={achievement.level} max={max}");
                BigDouble oldLevel = AchievementSO_LevelHelpers.GetLevel(achievement);
                try
                {
                    achievement.CheckUnlock();
                    Check(AchievementSO_LevelHelpers.GetLevel(achievement) > oldLevel,
                        $"achievement CheckUnlock did not fire name={achievement.GetName()}");
                }
                finally
                {
                    AchievementSO_LevelHelpers.SetLevel(achievement, oldLevel);
                    achievement.ApplyEffects();
                    AchievementManager.UpdateAchievementLevel();
                }
            }
        }

        private static void TestAchievementResearchTarget()
        {
            foreach (AchievementSO achievement in AchievementSO.All
                .Where(x => x != null && x.goal != null).Distinct())
            {
                ResearchRequirement requirement = achievement.goal.condition?
                    .prerequisites?.prerequisites?
                    .OfType<ResearchRequirement>()
                    .FirstOrDefault(x => x.item != null
                        && x.reqType == UpgradeRequirementType.AtLeast);
                if (requirement == null)
                {
                    continue;
                }

                BigDouble oldLevel = ResearchSO_LevelHelpers.GetLevel(requirement.item);
                try
                {
                    PrerequisiteProgress progress = achievement.goal.GetProgress(
                        achievement.level);
                    BigDouble goal = BigDoubleBridge.ToNew(progress.GetGoal());
                    if (goal <= 0)
                    {
                        continue;
                    }
                    ResearchSO_LevelHelpers.SetLevel(
                        requirement.item, goal * 2 + 1);
                    Check(achievement.goal.IsComplete(achievement.level),
                        $"achievement research goal incomplete name={achievement.GetName()} "
                        + $"research={requirement.item.GetName()} goal={goal}");
                    int max = AchievementSO_Helpers.GetMaxUnlockLevel(achievement);
                    Check(max > achievement.level,
                        $"achievement research target did not advance name={achievement.GetName()} "
                        + $"level={achievement.level} max={max} researchLevel={goal * 2 + 1}");
                }
                finally
                {
                    ResearchSO_LevelHelpers.SetLevel(requirement.item, oldLevel);
                }
                return;
            }
            Skip("achievement research target missing");
        }

        private static void TestWorldResetSidecars()
        {
            PersistentResetManager manager = PersistentResetManager.instance;
            if (manager != null)
            {
                AttributeSO cycleAttribute = GlobalVariables.GetAttribute(
                    "Alert:WorldResetComplete");
                if (cycleAttribute == null)
                {
                    Skip("starting time cycle attribute missing");
                    return;
                }
                BigDouble oldCount = IntVariable_Helpers.GetValue(
                    manager.persistentResetCount);
                bool oldCycle = manager.hasCompleteWorldCycle.GetValue();
                try
                {
                    manager.hasCompleteWorldCycle.SetValue(true);
                    IntVariable_Helpers.SetValue(
                        manager.persistentResetCount, 7);
                    manager.SetupPersistentValues();
                    manager.SetupPersistentValues();
                    int resetMods = manager.persistValue.value.GetAllModifiers()
                        .Count(modifier => ReferenceEquals(
                            modifier.GetReference(), manager.persistentResetCount));
                    Check(resetMods == 1,
                        $"starting time advancement reset modifiers duplicated={resetMods}");
                    int cycleMods = manager.persistValue.value.GetAllModifiers()
                        .Count(modifier => ReferenceEquals(
                            modifier.GetReference(), cycleAttribute));
                    Check(cycleMods == 1,
                        $"starting time advancement cycle modifiers duplicated={cycleMods}");
                    manager.SetPersistentResource();
                    manager.SetPersistentResource();
                    int capMods = manager.persistentResource.maxQuantity
                        .GetAllModifiers()
                        .Count(modifier => ReferenceEquals(
                            modifier.GetReference(), manager.persistValue));
                    Check(capMods == 1,
                        $"starting time advancement cap modifiers duplicated={capMods}");
                }
                finally
                {
                    IntVariable_Helpers.SetValue(
                        manager.persistentResetCount, oldCount);
                    manager.hasCompleteWorldCycle.SetValue(oldCycle);
                    manager.SetupPersistentValues();
                    manager.SetPersistentResource();
                }
            }

            GlyphSO glyph = Resources.FindObjectsOfTypeAll<GlyphSO>()
                .FirstOrDefault(x => x != null);
            EquipmentTypeSO equipmentType = Resources.FindObjectsOfTypeAll<EquipmentTypeSO>()
                .FirstOrDefault(x => x != null);
            ResourceTypeSO resourceType = Resources.FindObjectsOfTypeAll<ResourceTypeSO>()
                .FirstOrDefault(x => x != null);
            TimeRuneSO timeRune = Resources.FindObjectsOfTypeAll<TimeRuneSO>()
                .FirstOrDefault(x => x != null);
            UpgradeSO upgrade = Resources.FindObjectsOfTypeAll<UpgradeSO>()
                .FirstOrDefault(x => x != null);
            ResearchSO research = Resources.FindObjectsOfTypeAll<ResearchSO>()
                .FirstOrDefault(x => x != null);

            if (glyph != null)
            {
                GlyphSO_LevelHelpers.SetPurchasedLevelRaw(glyph, 1000);
                GlyphSO_LevelHelpers.SetFreeLevelsRaw(glyph, 5);
            }
            if (equipmentType != null)
            {
                EquipmentTypeSO_LevelHelpers.SetPurchasedLevelRaw(equipmentType, 1000);
                EquipmentTypeSO_LevelHelpers.SetFreeLevelsRaw(equipmentType, 5);
            }
            if (resourceType != null)
            {
                ResourceTypeSO_LevelHelpers.SetPurchasedLevelRaw(resourceType, 1000);
                ResourceTypeSO_LevelHelpers.SetFreeLevelsRaw(resourceType, 5);
            }
            if (timeRune != null)
            {
                TimeRuneSO_LevelHelpers.SetRuneLevelRaw(timeRune, 1000);
            }
            if (upgrade != null)
            {
                UpgradeSO_LevelHelpers.SetLevel(upgrade, 1000);
            }
            if (research != null)
            {
                ResearchSO_LevelHelpers.SetLevel(research, 1000);
            }

            GameManager.PersistentResetGameState();

            if (glyph != null)
            {
                Check(GlyphSO_LevelHelpers.GetPurchasedLevel(glyph) == 0
                    && GlyphSO_LevelHelpers.GetFreeLevels(glyph) == 0,
                    "glyph sidecar did not reset");
            }
            if (equipmentType != null)
            {
                Check(EquipmentTypeSO_LevelHelpers.GetPurchasedLevel(equipmentType) == 0
                    && EquipmentTypeSO_LevelHelpers.GetFreeLevels(equipmentType) == 0,
                    "equipment type sidecar did not reset");
            }
            if (resourceType != null)
            {
                Check(ResourceTypeSO_LevelHelpers.GetPurchasedLevel(resourceType) == 0
                    && ResourceTypeSO_LevelHelpers.GetFreeLevels(resourceType) == 0,
                    "resource type sidecar did not reset");
            }
            if (timeRune != null)
            {
                Check(TimeRuneSO_LevelHelpers.GetRuneLevel(timeRune) == 0,
                    "time rune sidecar did not reset");
            }
            if (upgrade != null)
            {
                Check(UpgradeSO_LevelHelpers.GetLevel(upgrade) == 0,
                    "upgrade sidecar did not reset");
            }
            if (research != null)
            {
                Check(ResearchSO_LevelHelpers.GetPurchasedLevels(research) == 0,
                    "research sidecar did not reset");
            }
        }
    }
}





























