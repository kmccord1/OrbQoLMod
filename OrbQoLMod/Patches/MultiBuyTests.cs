using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using TMPro;
using UnityEngine;

namespace OrbQoLMod.Patches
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

        private static int failures;
        private static int skips;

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

        [HarmonyPatch(typeof(StructureSO), nameof(StructureSO.CompleteQueuedQuantity))]
        private static class StructureSO_CompleteQueuedQuantity_MultiBuyTests
        {
            [HarmonyPrefix]
            private static bool Prefix()
            {
                return !Enabled;
            }
        }

        private static void Run()
        {
            MultiBuyTestLog.Enabled = true;
            MultiBuyTestLog.Reset();
            failures = 0;
            skips = 0;
            Debug.Log("[MultiBuyTest] BEGIN");

            try
            {
                TestResolveMath();
                TestResearchRealSave();
                TestAccuracy();
                InflateResources();
                if (AccuracyOnly)
                {
                    VerifyRecords();
                    return;
                }

                if (StructureOnly)
                {
                    TestStructures();
                    VerifyRecords();
                    return;
                }

                if (UpgradeOnly)
                {
                    TestUpgrades();
                    VerifyRecords();
                    return;
                }

                TestAlchemy();
                TestConsumables();
                TestEquipment();
                TestResearch();
                TestStructures();
                TestUpgrades();
                TestQueueCaps();
                TestQueuePercentBasis();
                TestCraftingAutomation();
                TestGlyphs();
                TestHarvest();
                TestPlots();
                TestSliders();
                TestToggleLabels();
                VerifyRecords();
            }
            catch (Exception exception)
            {
                Fail("unhandled " + exception);
            }
            finally
            {
                Debug.Log($"[MultiBuyTest] DONE failures={failures} skips={skips} records={MultiBuyTestLog.Entries.Count}");
            }
        }

        private static void TestResearchRealSave()
        {
            string[] targets = { "Expert Wizardry", "Expert Alchemy", "Ascend Mysticism" };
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

                RunRealResearch(research, target);
            }

            TestResearchBulkLayers();
        }

        private static void RunRealResearch(ResearchSO research, string label)
        {
            int originalLevel = research.level;
            int originalQueued = research.queuedLevels;
            bool originalDeveloping = research.isDeveloping;
            bool originalActive = research.isActive;
            int maxQueued = 0;
            try
            {
                foreach (int selection in new[] { 5, 25, 1000 })
                {
                    SetSelection(selection);
                    research.level = originalLevel;
                    research.queuedLevels = 0;
                    research.isDeveloping = false;
                    research.isActive = false;
                    int startLevel = research.level + research.GetQueuedLevels();
                    int upperBound = ResearchSO_Helpers.GetAffordabilityUpperBound(
                        research, startLevel, int.MaxValue - startLevel);
                    int range = ResearchSO_Helpers.GetMaxWithinDevelopRange(research, startLevel, upperBound);
                    int expectedMax = Math.Min(upperBound, range);
                    maxQueued = Math.Max(maxQueued, expectedMax);
                    long started = System.Diagnostics.Stopwatch.GetTimestamp();
                    research.QueueDevelopment();
                    int queued = research.queuedLevels + (research.isDeveloping ? 1 : 0);
                    double ms = (System.Diagnostics.Stopwatch.GetTimestamp() - started) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
                    Check(queued <= Math.Max(expectedMax, 1), $"real research overflow {label} queued={queued} expected={expectedMax}");
                    Debug.Log($"[MultiBuyTest] research-real name={research.GetName()} selection={selection} queued={queued} expectedMax={expectedMax} ms={ms:F3}");
                }
            }
            catch (Exception exception)
            {
                Fail($"real-save research {label} threw " + exception);
            }
            finally
            {
                research.level = originalLevel;
                research.queuedLevels = originalQueued;
                research.isDeveloping = originalDeveloping;
                research.isActive = originalActive;
            }

            if (label.IndexOf("Expert Wizardry", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                Check(maxQueued > 0, "expert wizardry had no affordable levels");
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

            research.level = 0;
            research.queuedLevels = 0;
            research.isDeveloping = false;
            research.isActive = false;
            SetSelection(5);
            int totalQueued = 0;
            bool exhausted = false;
            for (int i = 0; i < 200; i++)
            {
                int before = research.queuedLevels + (research.isDeveloping ? 1 : 0);
                research.QueueDevelopment();
                int after = research.queuedLevels + (research.isDeveloping ? 1 : 0);
                int added = after - before;
                totalQueued += added;
                if (added <= 0)
                {
                    exhausted = true;
                    break;
                }
            }

            ResourceTuple cost = research.GetDevelopmentCostAtLevel(research.level + research.GetQueuedLevels() + 1).costs.FirstOrDefault();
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

            int originalLevel = research.level;
            int originalQueued = research.queuedLevels;
            bool originalDeveloping = research.isDeveloping;
            bool originalActive = research.isActive;
            int originalMaxLevel = research.maxLevel;
            var originalTypeLevels = research.researchTypes
                .Select(type => (Type: type, Value: type.maxInvestmentLevel.GetValue()))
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
                    foreach (int selection in new[] { 5, 25, 1000 })
                    {
                        SetResources(value, true);
                        research.level = originalLevel;
                        research.queuedLevels = 0;
                        research.isDeveloping = false;
                        research.isActive = false;
                        SetSelection(selection);
                        long started = System.Diagnostics.Stopwatch.GetTimestamp();
                        research.QueueDevelopment();
                        int queued = research.queuedLevels + (research.isDeveloping ? 1 : 0);
                        double ms = (System.Diagnostics.Stopwatch.GetTimestamp() - started) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
                        Check(queued > 0, $"bulk research queued 0 at {scaleName} selection={selection}");
                        Check(queued <= 100000, $"bulk research overflow {queued}");
                        Check(ms < 250, $"bulk research slow {ms:F1}ms");
                        Debug.Log($"[MultiBuyTest] research-bulk name={research.GetName()} scale={scaleName} selection={selection} queued={queued} ms={ms:F3}");
                    }
                }
            }
            catch (Exception exception)
            {
                Fail("bulk research threw " + exception);
            }
            finally
            {
                research.level = originalLevel;
                research.queuedLevels = originalQueued;
                research.isDeveloping = originalDeveloping;
                research.isActive = originalActive;
                research.maxLevel = originalMaxLevel;
                foreach ((ResearchTypeSO type, BigDouble value) in originalTypeLevels)
                {
                    type.maxInvestmentLevel.Clear();
                    type.maxInvestmentLevel.SetBase(value);
                }
                InflateResources();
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

            foreach ((string name, BigDouble value) in scales)
            {
                SetResources(value, true);
                VerifyStructureAccuracy(structure, name, value);
                SetResources(value, true);
                VerifyUpgradeAccuracy(upgrade, name, value);
                SetResources(value, true);
                VerifyResearchAccuracy(research, name, value);
            }

            InflateResources();
        }

        private static void VerifyStructureAccuracy(StructureSO structure, string scaleName, BigDouble scale)
        {
            int originalQuantity = structure.quantity;
            int originalQueued = structure.queuedQuantity;
            try
            {
                SetResources(scale, true);
                Player.GetStructureCost().SetValue(100.0);
                structure.quantity = 0;
                structure.queuedQuantity = 0;
                structure.ApplyRankCostMods();
                ResourceCostList first = structure.GetNextCost();
                int vanilla = VanillaStructureMax(structure, 1000);

                SetResources(scale, true);
                Player.GetStructureCost().SetValue(100.0);
                structure.quantity = 0;
                structure.queuedQuantity = 0;
                structure.ApplyRankCostMods();
                ResourceCostList oursCost = StructureSO_Helpers.GetBatchCost(structure, 0, 1000);
                int ours = MultiBuy_Helpers.FindMaxAffordable(1000, count =>
                    count == 0 || StructureSO_Helpers.GetBatchCost(structure, 0, count).HasEnough());

                bool capped = vanilla >= 1000;
                Check(capped ? ours >= 1000 : Math.Abs(ours - vanilla) <= 1,
                    $"accuracy structure scale={scaleName} vanilla={vanilla} ours={ours} target={structure.GetName()} base={structure.baseCost.Print()} first={first.Print()} ours1000={oursCost.Print()}");
                Debug.Log($"[MultiBuyAccuracy] structure scale={scaleName} vanilla={vanilla} ours={ours}");
            }
            finally
            {
                structure.quantity = originalQuantity;
                structure.queuedQuantity = originalQueued;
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
                int ours = UpgradeSO_Helpers.GetMaxAffordable(upgrade, 1000);

                bool capped = vanilla >= 1000;
                Check(capped ? ours >= 1000 : Math.Abs(ours - vanilla) <= 1,
                    $"accuracy upgrade scale={scaleName} vanilla={vanilla} ours={ours}");
                Debug.Log($"[MultiBuyAccuracy] upgrade scale={scaleName} vanilla={vanilla} ours={ours}");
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

        private static void VerifyResearchAccuracy(ResearchSO research, string scaleName, BigDouble scale)
        {
            int originalLevel = research.level;
            int originalQueued = research.queuedLevels;
            bool originalDeveloping = research.isDeveloping;
            try
            {
                SetResources(scale, true);
                research.level = 0;
                research.queuedLevels = 0;
                research.isDeveloping = false;
                int vanilla = VanillaResearchMax(research, 1000);

                SetResources(scale, true);
                research.level = 0;
                research.queuedLevels = 0;
                research.isDeveloping = false;
                int ours = ResearchSO_Helpers.GetMaxAffordableByCost(research, 0, 1000);
                if (ours < 0)
                {
                    ours = MultiBuy_Helpers.FindMaxAffordable(1000, count =>
                        count == 0 || ResearchSO_Helpers.GetBatchDevelopmentCost(research, 0, count).HasEnough());
                }

                bool capped = vanilla >= 1000;
                Check(capped ? ours >= 1000 : Math.Abs(ours - vanilla) <= 1,
                    $"accuracy research scale={scaleName} vanilla={vanilla} ours={ours}");
                Debug.Log($"[MultiBuyAccuracy] research scale={scaleName} vanilla={vanilla} ours={ours}");
            }
            finally
            {
                research.level = originalLevel;
                research.queuedLevels = originalQueued;
                research.isDeveloping = originalDeveloping;
            }
        }

        private static int VanillaResearchMax(ResearchSO research, int max)
        {
            ResourceCostList total = new ResourceCostList();
            int count = 0;
            for (int i = 0; i < max; i++)
            {
                int level = research.level + research.GetQueuedLevels() + i;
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
            }
            finally
            {
                SetSelection(original);
            }
        }

        private static void InflateResources()
        {
            SetResources(60);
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
                resource.lifetimeQuantity = huge;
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

        private static void TestResearch()
        {
            ResearchSO research = Resources.FindObjectsOfTypeAll<ResearchSO>()
                .FirstOrDefault(x => x != null && x.researchCost != null && x.researchCost.costs.Count > 0);
            if (research == null)
            {
                Skip("research target missing");
                return;
            }

            research.maxLevel = Math.Max(research.maxLevel, 5000);
            RunSelections("Research.QueueDevelopment", selection => research.QueueDevelopment(), () =>
            {
                research.level = 0;
                research.queuedLevels = 0;
                research.isDeveloping = false;
                research.maxLevel = 5000;
                research.leewayPoints.SetBase(100000);
                research.levelPrerequisites?.prerequisites?.Clear();
                SetResources(300, true);
            });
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
                structure.quantity = 0;
                structure.queuedQuantity = 0;
                structure.ApplyRankCostMods();
            });

            ResetActionQueue();
            structure.queuedQuantity = 0;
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
                    structure.quantity = 0;
                    structure.queuedQuantity = 0;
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
                    structure.quantity = 0;
                    structure.queuedQuantity = 0;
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
        }

        private static void Skip(string message)
        {
            skips++;
            Debug.Log("[MultiBuyTest] SKIP " + message);
        }
    }
}
