using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using Newtonsoft.Json.Linq;
using OrbQoLMod.CostModels;
using OrbQoLMod.Patches;
using UnityEngine;

namespace OrbQoLMod.Tests
{
    using BigDouble = BreakEternity.BigDouble;

    internal static class CostModelTests
    {
        private sealed class Case
        {
            public string Key;
            public string Context;
            public ScalingModel Model;
            public Func<BigDouble, BigDouble> VanillaCost;
            public BigDouble StartLevel;
            public BigDouble MaxCount;
            public bool IsResource;
            public ExperienceContainer Container;
            public BigDouble LargeDelta;
        }

        public static void Run()
        {
            Stopwatch totalWatch = Stopwatch.StartNew();
            StringBuilder output = new();
            List<Case> cases = new();
            try
            {
                CollectResourceCases(cases);
                CollectContainerCases(cases);
                AddSyntheticCases(cases, output);
                TestUnknownFallback(output);
            }
            catch (Exception ex)
            {
                output.AppendLine("collect failed: " + ex);
            }

            Dictionary<string, Case> unique = new();
            foreach (Case testCase in cases)
            {
                if (testCase.Model == null || !testCase.Model.IsKnown)
                {
                    continue;
                }
                if (!unique.ContainsKey(testCase.Key))
                {
                    unique[testCase.Key] = testCase;
                }
            }

            output.AppendLine($"cases={cases.Count} unique={unique.Count}");
            foreach (Case testCase in unique.Values)
            {
                RunCase(testCase, output);
            }

            RunIntegrationTests(unique.Values, output);
            RunUncapTests(unique.Values, output);
            RunOwnerUncapTests(output);
            RunReportedPathTests(output);
            RunSpellLevelAllTest(output);
            RunTinyScalingTest(output);
            RunLayerTests(unique.Values, output);
            RunMaxGainTests(unique.Values, output);
            RunClickSequenceTest(output);
            RunTinyClickTest(output);
            RunConceptTests(output);
            totalWatch.Stop();
            output.AppendLine($"totalMs={totalWatch.Elapsed.TotalMilliseconds:F1}");
            UnityEngine.Debug.Log("[CostModelTests]\n" + output);
        }

        private static void CollectResourceCases(List<Case> cases)
        {
            foreach (ResourceSO resource in Resources.FindObjectsOfTypeAll<ResourceSO>().Distinct())
            {
                if (resource == null)
                {
                    continue;
                }

                ValueModifierList list = resource.maxQuantityLevelMods?.GetValue();
                bool hasMods = list?.modifiers != null && list.modifiers.Count > 0;
                if (!hasMods && resource.resourceType != ResourceSO.ResourceType.Experience)
                {
                    continue;
                }

                string context = $"ResourceSO {resource.resourceType} '{resource.GetName()}'";
                ScalingModel model = ScalingModel.TryCreateForResource(
                    resource, resource.maxQuantity.GetValue(), context);
                if (model == null)
                {
                    continue;
                }

                BigDouble baseValue = hasMods
                    ? ScalingModel.GetResourceBaseWithoutLevelMods(resource, list)
                    : resource.maxQuantity.GetValue();
                ValueModifierList costList = hasMods ? list : null;
                BigDouble start = ResourceSO_Helpers.GetAppliedLevels(resource);

                cases.Add(new Case
                {
                    Key = "R:" + model.Name,
                    Context = context,
                    Model = model,
                    VanillaCost = level => hasMods
                        ? BigDoubleBridge.ToNew(costList.MultiplyScalar(level).Adjust(baseValue))
                        : resource.maxQuantity.GetValue(),
                    StartLevel = start,
                    MaxCount = 100_000,
                    IsResource = true
                });
            }
        }

        private static void CollectContainerCases(List<Case> cases)
        {
            foreach (AdvancementSO advancement in Resources.FindObjectsOfTypeAll<AdvancementSO>().Distinct())
            {
                AddContainerCase(cases, advancement.xpContainer, $"AdvancementSO '{advancement.GetName()}'", int.MaxValue);
            }

            foreach (SpellTypeSO spellType in Resources.FindObjectsOfTypeAll<SpellTypeSO>().Distinct())
            {
                AddContainerCase(cases, spellType.typeXpContainer, $"SpellTypeSO '{spellType.GetName()}'", int.MaxValue);
            }

            foreach (AlchemyRecipeSO recipe in Resources.FindObjectsOfTypeAll<AlchemyRecipeSO>().Distinct())
            {
                AddContainerCase(cases, recipe.experienceContainer, $"AlchemyRecipeSO '{recipe.GetName()}'", int.MaxValue);
            }

            foreach (EquipmentSO equipment in Resources.FindObjectsOfTypeAll<EquipmentSO>().Distinct())
            {
                AddContainerCase(cases, equipment.experienceContainer, $"EquipmentSO '{equipment.GetName()}'", int.MaxValue);
            }

            foreach (HarvestElementSO harvest in Resources.FindObjectsOfTypeAll<HarvestElementSO>().Distinct())
            {
                AddContainerCase(cases, harvest.experienceContainer, $"HarvestElementSO '{harvest.GetName()}'", int.MaxValue);
            }

            foreach (PlotNodeSO plot in Resources.FindObjectsOfTypeAll<PlotNodeSO>().Distinct())
            {
                AddContainerCase(cases, plot.experienceContainer, $"PlotNodeSO '{plot.GetName()}'", int.MaxValue);
            }

            foreach (SpellRecipeSO spell in Resources.FindObjectsOfTypeAll<SpellRecipeSO>().Distinct())
            {
                AddContainerCase(cases, spell.masteryXpContainer, $"SpellRecipeSO '{spell.GetName()}'", int.MaxValue);
            }

            foreach (TimeRuneSO rune in Resources.FindObjectsOfTypeAll<TimeRuneSO>().Distinct())
            {
                AddContainerCase(cases, rune.xpContainer, $"TimeRuneSO '{rune.GetName()}'", int.MaxValue);
            }
        }

        private static void AddSyntheticCases(List<Case> cases, StringBuilder output)
        {
            ScalingModel constant = ScalingModel.CreateConstant(100, "Constant");
            cases.Add(new Case
            {
                Key = "R:Constant",
                Context = "Synthetic ResourceSO constant",
                Model = constant,
                VanillaCost = _ => 100,
                StartLevel = 0,
                MaxCount = 100_000,
                IsResource = true
            });

            ValueModifierList castingList = new(
                new[] { ValueModifier.Stacking(15.62), ValueModifier.Reduction(0.4) },
                null);
            ScalingModel castingModel = ScalingModel.TryCreateForTests(
                castingList, 1500, BigDouble.Zero, "Synthetic Casting");
            if (castingModel == null)
            {
                output.AppendLine("[FAIL] synthetic Casting did not classify");
            }
            else
            {
                cases.Add(new Case
                {
                    Key = "R:SyntheticCasting",
                    Context = "Synthetic ResourceSO Casting",
                    Model = castingModel,
                    VanillaCost = level => BigDoubleBridge.ToNew(castingList.MultiplyScalar(level).Adjust(1500)),
                    StartLevel = 0,
                    MaxCount = 100_000,
                    IsResource = true
                });
            }

            ValueModifierList rawList = new(ValueModifier.Raw(10));
            ScalingModel rawModel = ScalingModel.TryCreateForTests(
                rawList, 40, BigDouble.Zero, "Synthetic Raw(10)");
            if (rawModel == null)
            {
                output.AppendLine("[FAIL] synthetic Raw(10) did not classify");
            }
            else
            {
                cases.Add(new Case
                {
                    Key = "R:SyntheticRaw10",
                    Context = "Synthetic ResourceSO Raw(10)",
                    Model = rawModel,
                    VanillaCost = level => BigDoubleBridge.ToNew(rawList.MultiplyScalar(level).Adjust(40)),
                    StartLevel = 0,
                    MaxCount = 100_000,
                    IsResource = true
                });
            }
        }

        private static void TestUnknownFallback(StringBuilder output)
        {
            ValueModifierList unknownList = new(ValueModifier.Raw(10), ValueModifier.Stacking(1));
            ScalingModel unknown = ScalingModel.TryCreateForTests(
                unknownList, 40, BigDouble.Zero, "Synthetic unknown Raw+Stacking", logUnknown: false);
            output.AppendLine(unknown == null
                ? "[PASS] unknown stack rejected (gains=0 path)"
                : $"[FAIL] unknown stack classified as {unknown.Name}");
        }

        private static void AddContainerCase(
            List<Case> cases, ExperienceContainer container, string context, int maxCount)
        {
            if (container == null)
            {
                return;
            }

            ScalingModel model = ScalingModel.TryCreateForContainer(container, context);
            if (model == null)
            {
                return;
            }

            BigDouble start = ExperienceContainer_Helpers.Get(container);
            cases.Add(new Case
            {
                Key = "E:" + model.Name,
                Context = context,
                Model = model,
                VanillaCost = level => VanillaContainerCost(container, level),
                StartLevel = start,
                MaxCount = maxCount,
                IsResource = false,
                Container = container
            });
        }

        private static BigDouble VanillaContainerCost(ExperienceContainer container, BigDouble level)
        {
            BigDouble raw = container.listMode
                ? container.requiredXpPerLevelList
                    .MultiplyScalarModOnly(container.perLevelScaling)
                    .MultiplyScalar(level)
                    .Adjust(container.requiredXpBase)
                : container.requiredXpPerLevel
                    .MultiplyScalar(container.perLevelScaling)
                    .MultiplyScalar(level)
                    .Adjust(container.requiredXpBase);
            return container.modifyReqFunc == null
                ? raw
                : BigDoubleBridge.ToNew(container.modifyReqFunc(BigDoubleBridge.ToOld(raw)));
        }

        private static void RunCase(Case testCase, StringBuilder output)
        {
            string prefix = $"{testCase.Context} model={testCase.Model.Name}";
            List<string> failures = new();
            Stopwatch caseWatch = Stopwatch.StartNew();

            CheckCosts(testCase, failures);
            CheckAffordable(testCase, failures);
            CheckBigEnd(testCase, failures);
            SpeedResult speed = MeasureSpeed(testCase);
            caseWatch.Stop();

            output.AppendLine(
                $"[{(failures.Count == 0 ? "PASS" : "FAIL")}] {prefix} " +
                $"modelMs={speed.ModelMs:F3} vanillaMs={speed.VanillaMs:F3} " +
                $"ratio={speed.Ratio:F1} vanillaGains={speed.VanillaGains} " +
                $"speedDelta={speed.CountDelta} largeDelta={testCase.LargeDelta} " +
                $"caseMs={caseWatch.Elapsed.TotalMilliseconds:F1}");
            foreach (string failure in failures.Take(8))
            {
                output.AppendLine("  " + failure);
            }
        }

        private static void RunIntegrationTests(IEnumerable<Case> cases, StringBuilder output)
        {
            foreach (Case testCase in cases)
            {
                if (testCase.Container == null)
                {
                    continue;
                }

                List<string> failures = new();
                int gains = 100;
                foreach (BigDouble start in new BigDouble[] { 0, 1_000 })
                {
                    BigDouble xp = BigDouble.Zero;
                    bool overflow = false;
                    for (int i = 0; i < gains; i++)
                    {
                        BigDouble cost = Safe(testCase.VanillaCost, start + i);
                        if (BigDouble.IsInfinity(cost))
                        {
                            overflow = true;
                            break;
                        }
                        xp += cost;
                    }

                    if (overflow || BigDouble.IsInfinity(xp))
                    {
                        continue;
                    }

                    try
                    {
                        ExperienceContainer clone = new(testCase.Container);
                        ExperienceContainer_Helpers.SetLevel(clone, start, true);
                        clone.experience = xp;
                        clone.CacheRequiredXp();
                        int actual = ExperienceContainer_Helpers.CalculateGainedLevels(clone, true);
                        if (actual != gains)
                        {
                            failures.Add(
                                $"helper start={start} expected={gains} actual={actual} xp={xp}");
                        }
                    }
                    catch (Exception ex)
                    {
                        failures.Add($"helper start={start} threw {ex.GetType().Name}: {ex.Message}");
                    }
                }

                output.AppendLine(
                    $"[{(failures.Count == 0 ? "PASS" : "FAIL")}] integration {testCase.Context} " +
                    $"model={testCase.Model.Name}");
                foreach (string failure in failures.Take(8))
                {
                    output.AppendLine("  " + failure);
                }
            }
        }

        private static void RunUncapTests(IEnumerable<Case> cases, StringBuilder output)
        {
            const long target = 3_000_000_000L;
            foreach (Case testCase in cases)
            {
                if (testCase.Container == null)
                {
                    continue;
                }

                try
                {
                    BigDouble xp = testCase.Model.CumulativeCost(BigDouble.Zero, target);
                    if (BigDouble.IsNaN(xp) || BigDouble.IsInfinity(xp) || xp <= 0)
                    {
                        output.AppendLine($"[SKIP] uncap {testCase.Context} cost={xp}");
                        continue;
                    }

                    ExperienceContainer clone = new(testCase.Container);
                    ExperienceContainer_Helpers.SetLevel(clone, BigDouble.Zero, true);
                    clone.experience = xp;
                    clone.CacheRequiredXp();
                    BigDouble gained = ExperienceContainer_Helpers.GainBigLevels(clone);
                    BigDouble stored = ExperienceContainer_Helpers.Get(clone);
                    bool ok = gained >= target
                        && stored >= target
                        && clone.currentLevel == int.MaxValue;
                    output.AppendLine(
                        $"[{(ok ? "PASS" : "FAIL")}] uncap {testCase.Context} " +
                        $"target={target} gained={gained} stored={stored} " +
                        $"intMirror={clone.currentLevel} xpLeft={clone.experience}");
                }
                catch (Exception ex)
                {
                    output.AppendLine(
                        $"[FAIL] uncap {testCase.Context} threw {ex.GetType().Name}: {ex.Message}");
                }
            }
        }

        private static void RunOwnerUncapTests(StringBuilder output)
        {
            const long target = 3_000_000_000L;

            SpellTypeSO spellType = First<SpellTypeSO>();
            if (spellType != null)
            {
                TestOwnerRoundTrip(
                    "SpellTypeSO", spellType,
                    SpellTypeSO_LevelHelpers.GetTypeLevel,
                    (s, v) =>
                    {
                        SpellTypeSO_LevelHelpers.SetTypeLevelRaw(s, v);
                        if (s.typeXpContainer != null)
                        {
                            ExperienceContainer_Helpers.SetLevel(s.typeXpContainer, v, true);
                        }
                    },
                    s => s.CollectSaveData(),
                    (s, data) => s.LoadSaveData(data),
                    target, output);
            }

            AlchemyRecipeSO alchemy = First<AlchemyRecipeSO>();
            if (alchemy != null)
            {
                TestOwnerRoundTrip(
                    "AlchemyRecipeSO", alchemy,
                    AlchemyRecipeSO_LevelHelpers.GetMasteryLevel,
                    AlchemyRecipeSO_LevelHelpers.SetMasteryLevelRaw,
                    r => r.CollectSaveData(),
                    (r, data) => r.LoadSaveData(data),
                    target, output);
            }

            SpellRecipeSO spell = First<SpellRecipeSO>();
            if (spell != null)
            {
                TestOwnerRoundTrip(
                    "SpellRecipeSO", spell,
                    SpellRecipeSO_LevelHelpers.GetMasteryLevel,
                    SpellRecipeSO_LevelHelpers.SetMasteryLevelRaw,
                    r => r.CollectSaveData(),
                    (r, data) => r.LoadSaveData(data),
                    target, output);
            }

            HarvestElementSO harvest = First<HarvestElementSO>();
            if (harvest != null)
            {
                TestOwnerRoundTrip(
                    "HarvestElementSO", harvest,
                    HarvestElementSO_LevelHelpers.GetMasteryLevel,
                    HarvestElementSO_LevelHelpers.SetMasteryLevelRaw,
                    h => h.CollectSaveData(),
                    (h, data) => h.LoadSaveData(data),
                    target, output);
            }

            PlotNodeSO plot = First<PlotNodeSO>();
            if (plot != null)
            {
                TestOwnerRoundTrip(
                    "PlotNodeSO", plot,
                    PlotNodeSO_LevelHelpers.GetMasteryLevel,
                    PlotNodeSO_LevelHelpers.SetMasteryLevelRaw,
                    p => p.CollectSaveData(),
                    (p, data) => p.LoadSaveData(data),
                    target, output);
            }

            TimeRuneSO rune = First<TimeRuneSO>();
            if (rune != null)
            {
                TestOwnerRoundTrip(
                    "TimeRuneSO", rune,
                    TimeRuneSO_LevelHelpers.GetMasteryLevel,
                    TimeRuneSO_LevelHelpers.SetMasteryLevelRaw,
                    r => r.CollectSaveData(),
                    (r, data) => r.LoadSaveData(data),
                    target, output);
            }

            EquipmentSO equipment = First<EquipmentSO>();
            if (equipment != null)
            {
                TestOwnerRoundTrip(
                    "EquipmentSO", equipment,
                    EquipmentSO_Helpers.GetMasteryLevel,
                    EquipmentSO_Helpers.SetMasteryLevelRaw,
                    e => e.CollectSaveData(),
                    (e, data) => e.LoadSaveData(data),
                    target, output);
            }
        }

        private static T First<T>() where T : UnityEngine.Object
        {
            return Resources.FindObjectsOfTypeAll<T>().Distinct().FirstOrDefault();
        }

        private static void TestOwnerRoundTrip<TOwner>(
            string label,
            TOwner owner,
            Func<TOwner, BigDouble> getLevel,
            Action<TOwner, BigDouble> setLevel,
            Func<TOwner, JsonSaveData> collect,
            Action<TOwner, JObject> load,
            long target,
            StringBuilder output) where TOwner : UnityEngine.Object
        {
            BigDouble oldLevel = getLevel(owner);
            try
            {
                setLevel(owner, target);
                BigDouble setValue = getLevel(owner);
                JsonSaveData save = collect(owner);
                setLevel(owner, BigDouble.Zero);
                load(owner, save.obj);
                BigDouble loaded = getLevel(owner);
                bool ok = setValue >= target && loaded >= target;
                output.AppendLine(
                    $"[{(ok ? "PASS" : "FAIL")}] uncap-owner {label} " +
                    $"set={setValue} loaded={loaded}");
            }
            catch (Exception ex)
            {
                output.AppendLine(
                    $"[FAIL] uncap-owner {label} threw {ex.GetType().Name}: {ex.Message}");
            }
            finally
            {
                setLevel(owner, oldLevel);
            }
        }

        private static void RunReportedPathTests(StringBuilder output)
        {
            const long target = 3_000_000_000L;

            SpellTypeSO spellType = First<SpellTypeSO>();
            if (spellType?.typeXpContainer != null)
            {
                ExperienceContainer container = spellType.typeXpContainer;
                BigDouble oldSide = SpellTypeSO_LevelHelpers.GetTypeLevel(spellType);
                int oldMirror = spellType.typeLevel;
                BigDouble oldLevel = ExperienceContainer_Helpers.Get(container);
                BigDouble oldXp = container.experience;
                BigDouble oldTypeXp = spellType.typeXp;
                try
                {
                    ScalingModel model = ScalingModel.TryCreateForContainer(container, "SpellType reported-path test");
                    BigDouble xp = model.CumulativeCost(BigDouble.Zero, target);
                    ExperienceContainer_Helpers.SetLevel(container, BigDouble.Zero, true);
                    container.experience = xp;
                    container.CacheRequiredXp();
                    SpellTypeSO_LevelHelpers.SetTypeLevelRaw(spellType, BigDouble.Zero);
                    spellType.typeXp = xp;
                    spellType.CheckLevel(null);
                    BigDouble side = SpellTypeSO_LevelHelpers.GetTypeLevel(spellType);
                    BigDouble stored = ExperienceContainer_Helpers.Get(container);
                    bool ok = side >= target && stored >= target && spellType.typeLevel == int.MaxValue;
                    output.AppendLine(
                        $"[{(ok ? "PASS" : "FAIL")}] reported SpellType level gain " +
                        $"gainedSidecar={side} container={stored} intMirror={spellType.typeLevel} xpLeft={container.experience}");
                }
                catch (Exception ex)
                {
                    output.AppendLine($"[FAIL] reported SpellType threw {ex.GetType().Name}: {ex.Message}");
                }
                finally
                {
                    SpellTypeSO_LevelHelpers.SetTypeLevelRaw(spellType, oldSide);
                    spellType.typeLevel = oldMirror;
                    ExperienceContainer_Helpers.SetLevel(container, oldLevel, true);
                    container.experience = oldXp;
                    spellType.typeXp = oldTypeXp;
                    spellType.ApplyEffects();
                }
            }

            AlchemyRecipeSO alchemy = First<AlchemyRecipeSO>();
            if (alchemy?.experienceContainer != null)
            {
                ExperienceContainer container = alchemy.experienceContainer;
                BigDouble oldSide = AlchemyRecipeSO_LevelHelpers.GetMasteryLevel(alchemy);
                int oldMirror = alchemy.masteryLevel;
                BigDouble oldLevel = ExperienceContainer_Helpers.Get(container);
                BigDouble oldXp = container.experience;
                BigDouble oldMasteryXp = alchemy.masteryXp;
                try
                {
                    ScalingModel model = ScalingModel.TryCreateForContainer(container, "Alchemy reported-path test");
                    BigDouble xp = model.CumulativeCost(BigDouble.Zero, target);
                    ExperienceContainer_Helpers.SetLevel(container, BigDouble.Zero, true);
                    container.experience = BigDouble.Zero;
                    container.CacheRequiredXp();
                    AlchemyRecipeSO_LevelHelpers.SetMasteryLevelRaw(alchemy, BigDouble.Zero);
                    alchemy.masteryXp = BigDouble.Zero;
                    alchemy.GainMasteryXp(BigDoubleBridge.ToOld(xp));
                    BigDouble side = AlchemyRecipeSO_LevelHelpers.GetMasteryLevel(alchemy);
                    BigDouble stored = ExperienceContainer_Helpers.Get(container);
                    bool ok = side >= target && stored >= target && alchemy.masteryLevel == int.MaxValue;
                    output.AppendLine(
                        $"[{(ok ? "PASS" : "FAIL")}] reported Alchemy level gain " +
                        $"gainedSidecar={side} container={stored} intMirror={alchemy.masteryLevel} xpLeft={container.experience}");
                }
                catch (Exception ex)
                {
                    output.AppendLine($"[FAIL] reported Alchemy threw {ex.GetType().Name}: {ex.Message}");
                }
                finally
                {
                    AlchemyRecipeSO_LevelHelpers.SetMasteryLevelRaw(alchemy, oldSide);
                    alchemy.masteryLevel = oldMirror;
                    ExperienceContainer_Helpers.SetLevel(container, oldLevel, true);
                    container.experience = oldXp;
                    alchemy.masteryXp = oldMasteryXp;
                    alchemy.ApplyMastery();
                }
            }
        }

        private static void RunSpellLevelAllTest(StringBuilder output)
        {
            SpellManager manager = SpellManager.instance;
            if (manager == null)
            {
                output.AppendLine("[SKIP] spell level-all test: SpellManager.instance null");
                return;
            }

            SpellTypeSO[] types = Resources.FindObjectsOfTypeAll<SpellTypeSO>()
                .Distinct()
                .Take(4)
                .ToArray();
            SpellRecipeSO[] recipes = manager.availableSpellRecipes
                .Where(r => r != null && r.IsDiscovered() && r.IsReadyToLevelMastery())
                .Take(4)
                .ToArray();

            foreach (SpellTypeSO type in types)
            {
                if (type.typeXpContainer == null)
                {
                    continue;
                }
                output.AppendLine(
                    $"  before spellType={type.GetName()} sidecar={SpellTypeSO_LevelHelpers.GetTypeLevel(type)} " +
                    $"mirror={type.typeLevel} xp={type.typeXpContainer.experience} " +
                    $"scaling={type.typeXpContainer.perLevelScaling} " +
                    $"cachedReq={type.typeXpContainer.cachedRequiredXp} ready={type.typeXpContainer.IsReadyToLevel()}");
            }

            foreach (SpellRecipeSO recipe in recipes)
            {
                output.AppendLine(
                    $"  before recipe={recipe.GetName()} mastery={SpellRecipeSO_LevelHelpers.GetMasteryLevel(recipe)} " +
                    $"xp={recipe.masteryXpContainer?.experience} req={recipe.GetReqMasteryExperience()} " +
                    $"ready={recipe.IsReadyToLevelMastery()}");
            }

            try
            {
                manager.TryLevelAllSpells();
                output.AppendLine("[PASS] spell level-all path completed without exception");
            }
            catch (Exception ex)
            {
                output.AppendLine($"[FAIL] spell level-all path threw {ex.GetType().Name}: {ex.Message}");
            }

            foreach (SpellTypeSO type in types)
            {
                if (type.typeXpContainer == null)
                {
                    continue;
                }
                output.AppendLine(
                    $"  after spellType={type.GetName()} sidecar={SpellTypeSO_LevelHelpers.GetTypeLevel(type)} " +
                    $"mirror={type.typeLevel} xp={type.typeXpContainer.experience} " +
                    $"scaling={type.typeXpContainer.perLevelScaling} " +
                    $"cachedReq={type.typeXpContainer.cachedRequiredXp} ready={type.typeXpContainer.IsReadyToLevel()}");
            }

            foreach (SpellRecipeSO recipe in recipes)
            {
                output.AppendLine(
                    $"  after recipe={recipe.GetName()} mastery={SpellRecipeSO_LevelHelpers.GetMasteryLevel(recipe)} " +
                    $"xp={recipe.masteryXpContainer?.experience} req={recipe.GetReqMasteryExperience()} " +
                    $"ready={recipe.IsReadyToLevelMastery()}");
            }
        }

        private static void RunTinyScalingTest(StringBuilder output)
        {
            SpellTypeSO spellType = First<SpellTypeSO>();
            if (spellType?.typeXpContainer == null)
            {
                output.AppendLine("[SKIP] tiny scaling test: no SpellTypeSO");
                return;
            }

            ExperienceContainer container = spellType.typeXpContainer;
            BigDouble oldScaling = container.perLevelScaling;
            BigDouble oldXp = container.experience;
            BigDouble oldLevel = ExperienceContainer_Helpers.Get(container);
            BigDouble oldSide = SpellTypeSO_LevelHelpers.GetTypeLevel(spellType);
            int oldMirror = spellType.typeLevel;
            BigDouble oldTypeXp = spellType.typeXp;
            try
            {
                BigDouble tiny = BigDouble.Pow(10, -1_120_000);
                BigDouble hugeXp = BigDouble.Pow(10, 28_100_000);
                output.AppendLine($"  hugeXp={hugeXp} layer={hugeXp.layer} log10={hugeXp.log10()}");
                container.SetPerLevelScaling(tiny);
                ExperienceContainer_Helpers.SetLevel(container, 2_147_483_647, true);
                container.experience = hugeXp;
                container.CacheRequiredXp();
                SpellTypeSO_LevelHelpers.SetTypeLevelRaw(spellType, 2_147_483_647);
                spellType.typeXp = hugeXp;

                output.AppendLine(
                    $"  tiny scaling={container.perLevelScaling} req={container.cachedRequiredXp} " +
                    $"xp={container.experience} ready={container.IsReadyToLevel()}");
                ScalingModel tinyModel = ScalingModel.TryCreateForContainer(container, "tiny scaling test");
                if (tinyModel != null)
                {
                    ScalingModel.BucketResult directResult = tinyModel.FindAffordable(
                        2_147_483_647, hugeXp, hugeXp);
                    output.AppendLine(
                        $"  tiny model={tinyModel.Name} costAtStart={tinyModel.CostAt(2_147_483_647)} " +
                        $"directCount={directResult.Count} directCost={directResult.Cost} " +
                        $"cum16={tinyModel.CumulativeCost(2_147_483_647, 16)} " +
                        $"cum1e6={tinyModel.CumulativeCost(2_147_483_647, 1_000_000)}");
                }
                Stopwatch watch = Stopwatch.StartNew();
                spellType.CheckLevel(null);
                watch.Stop();
                BigDouble stored = SpellTypeSO_LevelHelpers.GetTypeLevel(spellType);
                BigDouble gained = stored - 2_147_483_647;
                spellType.CheckLevel(null);
                BigDouble secondStored = SpellTypeSO_LevelHelpers.GetTypeLevel(spellType);
                bool ok = gained > 0 && stored > 2_147_483_647 && !BigDouble.IsNaN(stored)
                    && secondStored > stored;
                output.AppendLine(
                    $"[{(ok ? "PASS" : "FAIL")}] tiny scaling gain gained={gained} stored={stored} " +
                    $"secondStored={secondStored} xpLeft={container.experience} " +
                    $"reqAfter={container.cachedRequiredXp} ms={watch.Elapsed.TotalMilliseconds:F3}");
            }
            catch (Exception ex)
            {
                output.AppendLine($"[FAIL] tiny scaling threw {ex.GetType().Name}: {ex.Message}");
            }
            finally
            {
                container.SetPerLevelScaling(oldScaling);
                ExperienceContainer_Helpers.SetLevel(container, oldLevel, true);
                container.experience = oldXp;
                container.CacheRequiredXp();
                SpellTypeSO_LevelHelpers.SetTypeLevelRaw(spellType, oldSide);
                spellType.typeLevel = oldMirror;
                spellType.typeXp = oldTypeXp;
            }
        }

        private static void RunLayerTests(IEnumerable<Case> cases, StringBuilder output)
        {
            BigDouble[] values =
            {
                BigDouble.Parse("eeee100"),
                BigDouble.Parse("(e^100)10"),
                BigDouble.Parse("(e^1e300)10")
            };

            foreach (Case testCase in cases)
            {
                foreach (BigDouble value in values)
                {
                    try
                    {
                        Stopwatch layerWatch = Stopwatch.StartNew();
                        BigDouble cost = testCase.Model.CostAt(value);
                        ScalingModel.BucketResult fromZero = testCase.Model.FindAffordable(
                            BigDouble.Zero, value, value);
                        ScalingModel.BucketResult fromLayer4 = testCase.Model.FindAffordable(
                            values[0], values[1], values[1]);
                        BigDouble selfDiff = BigDouble.Zero;
                        BigDouble logCum = testCase.Model.Log10CumulativeForTests(
                            BigDouble.Zero, value);
                        if (!BigDouble.IsNaN(logCum) && !BigDouble.IsInfinity(logCum))
                        {
                            BigDouble available = logCum.pow10();
                            if (!BigDouble.IsInfinity(available))
                            {
                                ScalingModel.BucketResult self = testCase.Model.FindAffordable(
                                    BigDouble.Zero, available, available);
                                if (self.Count > 0)
                                {
                                    selfDiff = BigDouble.Abs(
                                        self.Count.log10() - value.log10());
                                }
                            }
                        }

                        bool ok = !BigDouble.IsNaN(cost)
                            && !BigDouble.IsNaN(fromZero.Count)
                            && fromZero.Count >= 1
                            && !BigDouble.IsNaN(fromLayer4.Count)
                            && fromLayer4.Count >= 1
                            && selfDiff <= 0.01;
                        output.AppendLine(
                            $"[{(ok ? "PASS" : "FAIL")}] layer {testCase.Context} " +
                            $"model={testCase.Model.Name} value={value} cost={cost} " +
                            $"fromZero={fromZero.Count} fromLayer4={fromLayer4.Count} " +
                            $"selfDiff={selfDiff} ms={layerWatch.Elapsed.TotalMilliseconds:F3}");
                    }
                    catch (Exception ex)
                    {
                        output.AppendLine(
                            $"[FAIL] layer {testCase.Context} model={testCase.Model.Name} " +
                            $"value={value} threw {ex.GetType().Name}: {ex.Message}");
                    }
                }
            }
        }

        private static void RunMaxGainTests(IEnumerable<Case> cases, StringBuilder output)
        {
            foreach (Case testCase in cases)
            {
                bool wanted = testCase.Context.Contains("Alchemy Xp", StringComparison.Ordinal)
                    || testCase.Context.Contains("Ability Boost", StringComparison.Ordinal);
                if (!wanted)
                {
                    continue;
                }

                const int gains = 100_000;
                BigDouble xp = BigDouble.Zero;
                
                for (int i = 0; i < gains; i++)
                {
                    xp += Safe(testCase.VanillaCost, testCase.StartLevel + i);
                }


                Stopwatch modelWatch = Stopwatch.StartNew();
                ScalingModel.BucketResult result = testCase.Model.FindAffordable(
                    testCase.StartLevel, xp, testCase.MaxCount);
                modelWatch.Stop();

                Stopwatch vanillaWatch = Stopwatch.StartNew();
                BigDouble total = BigDouble.Zero;
                int vanillaGains = 0;
                for (int i = 0; i < gains; i++)
                {
                    BigDouble cost = Safe(testCase.VanillaCost, testCase.StartLevel + i);
                    if (total + cost > xp)
                    {
                        break;
                    }
                    total += cost;
                    vanillaGains++;
                }
                vanillaWatch.Stop();

                BigDouble delta = result.Count - vanillaGains;
                output.AppendLine(
                    $"[{(BigDouble.Abs(delta) <= 16 ? "PASS" : "FAIL")}] maxgain {testCase.Context} " +
                    $"model={testCase.Model.Name} n={gains} got={result.Count} vanilla={vanillaGains} " +
                    $"delta={delta} modelMs={modelWatch.Elapsed.TotalMilliseconds:F3} " +
                    $"vanillaMs={vanillaWatch.Elapsed.TotalMilliseconds:F3}");
            }
        }

        private static void RunConceptTests(StringBuilder output)
        {
            AlchemyRecipeSO recipe = Resources.FindObjectsOfTypeAll<AlchemyRecipeSO>()
                .FirstOrDefault(r => r != null
                    && AlchemyRecipeSO_LevelHelpers.GetMasteryLevel(r) > int.MaxValue);
            if (recipe == null)
            {
                output.AppendLine("[SKIP] concept usage: no high-mastery recipe");
            }
            else
            {
                int slots = recipe.GetMaxUsageSlots();
                bool canUse = recipe.CanUseAtLevel(3);
                bool ok = slots >= 0 && canUse;
                output.AppendLine(
                    $"[{(ok ? "PASS" : "FAIL")}] concept usage recipe={recipe.GetName()} " +
                    $"mastery={AlchemyRecipeSO_LevelHelpers.GetMasteryLevel(recipe)} " +
                    $"slots={slots} canUse={canUse}");
            }

            AlchemyTypeSO type = Resources.FindObjectsOfTypeAll<AlchemyTypeSO>()
                .FirstOrDefault(t => t != null
                    && AlchemyTypeSO_LevelHelpers.GetLevelBig(t) > int.MaxValue);
            if (type == null)
            {
                output.AppendLine("[SKIP] concept type: no high-level type");
            }
            else
            {
                BigDouble level = AlchemyTypeSO_LevelHelpers.GetLevelBig(type);
                ScalingInfo scaling = type.GetScalingInfo();
                bool ok = level > int.MaxValue;
                output.AppendLine(
                    $"[{(ok ? "PASS" : "FAIL")}] concept type={type.GetName()} " +
                    $"bigLevel={level} intLevel={type.GetLevel()} " +
                    $"scalingRatio={scaling.GetRatio()}");
            }

            SpellTypeSO spellType = Resources.FindObjectsOfTypeAll<SpellTypeSO>()
                .FirstOrDefault(s => s != null
                    && SpellTypeSO_LevelHelpers.GetTypeLevel(s) > int.MaxValue);
            if (spellType == null)
            {
                output.AppendLine("[SKIP] spell type tooltip: no high-level type");
            }
            else
            {
                System.Collections.Generic.List<TooltipNode> nodes = spellType.GetAltTooltipNodes();
                output.AppendLine(
                    $"[PASS] spell type alt tooltip={spellType.GetName()} " +
                    $"level={SpellTypeSO_LevelHelpers.GetTypeLevel(spellType)} nodes={nodes.Count}");
            }
        }

        private static void RunTinyClickTest(StringBuilder output)
        {
            SpellTypeSO type = First<SpellTypeSO>();
            if (type?.typeXpContainer == null)
            {
                output.AppendLine("[SKIP] tiny click: no SpellTypeSO");
                return;
            }

            ExperienceContainer container = type.typeXpContainer;
            BigDouble oldScaling = container.perLevelScaling;
            BigDouble oldXp = container.experience;
            BigDouble oldLevel = ExperienceContainer_Helpers.Get(container);
            BigDouble oldSide = SpellTypeSO_LevelHelpers.GetTypeLevel(type);
            int oldMirror = type.typeLevel;
            BigDouble oldTypeXp = type.typeXp;
            try
            {
                BigDouble grant = BigDouble.Parse("9.24e21");
                container.SetPerLevelScaling(BigDouble.Pow(10, -100));
                ExperienceContainer_Helpers.SetLevel(container, 2_147_483_647, true);
                container.experience = BigDouble.Zero;
                container.CacheRequiredXp();
                SpellTypeSO_LevelHelpers.SetTypeLevelRaw(type, 2_147_483_647);
                type.typeXp = BigDouble.Zero;

                output.AppendLine(
                    $"tiny click start req={container.cachedRequiredXp} grant={grant} " +
                    $"expected={grant / BigDoubleBridge.ToNew(container.cachedRequiredXp)}");
                foreach (BigDouble diagnosticStart in new BigDouble[]
                {
                    2_147_483_647, BigDouble.Pow(10, 19), BigDouble.Pow(10, 20), BigDouble.Pow(10, 21)
                })
                {
                    ExperienceContainer_Helpers.SetLevel(container, diagnosticStart, true);
                    container.experience = grant;
                    container.CacheRequiredXp();
                    ScalingModel diagnosticModel = ScalingModel.TryCreateForContainer(
                        container, "tiny click diagnostic");
                    if (diagnosticModel != null)
                    {
                        BigDouble expected = grant / BigDoubleBridge.ToNew(container.cachedRequiredXp);
                        BigDouble diagnosticEstimate = diagnosticModel.EstimateForTests(
                            diagnosticStart, grant, grant);
                        BigDouble diagnosticFirst = diagnosticModel.CostAt(diagnosticStart);
                        BigDouble diagnosticMarginal = grant / diagnosticFirst;
                        BigDouble diagnosticAdjusted = diagnosticMarginal < diagnosticEstimate
                            || diagnosticEstimate <= diagnosticStart
                            ? diagnosticMarginal
                            : diagnosticEstimate;
                        BigDouble diagnosticCostAtEstimate =
                            diagnosticModel.CumulativeCost(diagnosticStart, diagnosticAdjusted);
                        BigDouble diagnosticCostAtDouble =
                            diagnosticModel.CumulativeCost(diagnosticStart, diagnosticAdjusted * 2);
                        ScalingModel.BucketResult diagnosticResult = diagnosticModel.FindAffordable(
                            diagnosticStart, grant, grant);
                        output.AppendLine(
                            $" tinyEstimate start={diagnosticStart} estimate={diagnosticEstimate} " +
                            $"first={diagnosticFirst} marginal={diagnosticMarginal} " +
                            $"adjusted={diagnosticAdjusted} costEst={diagnosticCostAtEstimate} " +
                            $"cost2Est={diagnosticCostAtDouble}");
                        output.AppendLine(
                            $" tinyDiag start={diagnosticStart} first={diagnosticModel.CostAt(diagnosticStart)} " +
                            $"cumExp={diagnosticModel.CumulativeCost(diagnosticStart, expected)} " +
                            $"cum2Exp={diagnosticModel.CumulativeCost(diagnosticStart, expected * 2)} " +
                            $"found={diagnosticResult.Count} cost={diagnosticResult.Cost}");
                    }
                }
                ExperienceContainer_Helpers.SetLevel(container, 2_147_483_647, true);
                container.experience = BigDouble.Zero;
                container.CacheRequiredXp();
                for (int click = 1; click <= 6; click++)
                {
                    container.GainExperience(grant);
                    BigDouble before = SpellTypeSO_LevelHelpers.GetTypeLevel(type);
                    type.CheckLevel(null);
                    BigDouble after = SpellTypeSO_LevelHelpers.GetTypeLevel(type);
                    output.AppendLine(
                        $" tinyClick={click} before={before} after={after} delta={after - before} " +
                        $"xpLeft={container.experience} req={container.cachedRequiredXp} " +
                        $"scaling={container.perLevelScaling}");
                }
            }
            catch (Exception ex)
            {
                output.AppendLine($"[FAIL] tiny click threw {ex.GetType().Name}: {ex.Message}");
            }
            finally
            {
                container.SetPerLevelScaling(oldScaling);
                ExperienceContainer_Helpers.SetLevel(container, oldLevel, true);
                container.experience = oldXp;
                container.CacheRequiredXp();
                SpellTypeSO_LevelHelpers.SetTypeLevelRaw(type, oldSide);
                type.typeLevel = oldMirror;
                type.typeXp = oldTypeXp;
            }
        }

        private static void RunClickSequenceTest(StringBuilder output)
        {
            SpellRecipeSO recipe = Resources.FindObjectsOfTypeAll<SpellRecipeSO>()
                .FirstOrDefault(r => r != null && r.GetName() == "Shape Nature");
            if (recipe == null)
            {
                recipe = Resources.FindObjectsOfTypeAll<SpellRecipeSO>()
                    .FirstOrDefault(r => r != null && r.spellTypes != null && r.spellTypes.Count == 3);
            }
            if (recipe?.masteryXpContainer == null)
            {
                output.AppendLine("[SKIP] click sequence: no three-type recipe");
                return;
            }

            SpellTypeSO[] types = recipe.spellTypes.ToArray();
            output.AppendLine($"click sequence recipe={recipe.GetName()} mastery={SpellRecipeSO_LevelHelpers.GetMasteryLevel(recipe)}");
            for (int click = 1; click <= 6; click++)
            {
                try
                {
                    recipe.PurchaseLevel();
                }
                catch (Exception ex)
                {
                    output.AppendLine($"[FAIL] click {click} threw {ex.GetType().Name}: {ex.Message}");
                    return;
                }

                output.AppendLine($" click={click} recipeMastery={SpellRecipeSO_LevelHelpers.GetMasteryLevel(recipe)}");
                foreach (SpellTypeSO type in types)
                {
                    ExperienceContainer container = type.typeXpContainer;
                    if (container == null)
                    {
                        continue;
                    }
                    output.AppendLine(
                        $"  type={type.GetName()} level={SpellTypeSO_LevelHelpers.GetTypeLevel(type)} " +
                        $"xp={container.experience} req={container.cachedRequiredXp} " +
                        $"scaling={container.perLevelScaling} grant={type.ModTypeXp(recipe.GetLevelSpellTypeXp())} " +
                        $"ready={container.IsReadyToLevel()}");
                }
            }
        }

        private static void CheckCosts(Case testCase, List<string> failures)
        {
            BigDouble[] levels =
            {
                0, 1, 2, 3, 5, 10, 25, 100, 1000, 10_000, 100_000,
                BigDouble.Pow(10, 6), BigDouble.Pow(10, 9), BigDouble.Pow(10, 15),
                BigDouble.Pow(10, 30), BigDouble.Pow(10, 50), BigDouble.Pow(10, 100),
                BigDouble.Pow(10, BigDouble.Pow(10, 20)),
                BigDouble.Pow(10, BigDouble.Pow(10, 50))
            };

            foreach (BigDouble level in levels)
            {
                BigDouble expected = Safe(testCase.VanillaCost, level);
                BigDouble actual = testCase.Model.CostAt(level);
                if (!ApproximatelyEqual(expected, actual))
                {
                    failures.Add($"cost L={level} expected={expected} actual={actual}");
                }
            }
        }

        private static void CheckAffordable(Case testCase, List<string> failures)
        {
            BigDouble[] starts =
            {
                0, 1, 5, 25, 100,
                BigDouble.Pow(10, 6), BigDouble.Pow(10, 9), BigDouble.Pow(10, 15),
                BigDouble.Pow(10, 21), BigDouble.Pow(10, 22)
            };
            int[] smallCounts = { 1, 2, 5, 10, 20 };
            foreach (BigDouble start in starts)
            {
                foreach (int count in smallCounts)
                {
                    BigDouble total = BigDouble.Zero;
                    for (int i = 0; i < count; i++)
                    {
                        BigDouble cost = Safe(testCase.VanillaCost, start + i);
                        if (BigDouble.IsInfinity(cost))
                        {
                            total = BigDouble.MaxValue;
                            break;
                        }
                        total += cost;
                    }
                    if (BigDouble.IsInfinity(total) || BigDouble.IsNaN(total)
                        || total > BigDouble.Pow(10, 1000))
                    {
                        continue;
                    }

                    ScalingModel.BucketResult result = testCase.Model.FindAffordable(
                        start, total, testCase.MaxCount);
                    if (result.Count != count)
                    {
                        failures.Add(
                            $"affordable start={start} n={count} got={result.Count} cost={result.Cost} total={total}");
                    }

                    BigDouble modelCost = testCase.Model.CumulativeCost(start, count);
                    if (!ApproximatelyEqual(total, modelCost, 1e-6))
                    {
                        failures.Add(
                            $"cumulative start={start} n={count} expected={total} actual={modelCost}");
                    }
                }
            }

            if (testCase.StartLevel + BigDouble.One == testCase.StartLevel)
            {
                // At layer 2+ individual level steps are not representable; the
                // production callers reject those gains via level + gained == level.
                testCase.LargeDelta = BigDouble.Zero;
                return;
            }

            int largeCount = testCase.IsResource ? 10_000 : 1_000;
            BigDouble largeTotal = BigDouble.Zero;
            for (int i = 0; i < largeCount; i++)
            {
                largeTotal += Safe(testCase.VanillaCost, testCase.StartLevel + i);
            }

            ScalingModel.BucketResult largeResult = testCase.Model.FindAffordable(
                testCase.StartLevel, largeTotal, testCase.MaxCount);
            testCase.LargeDelta = largeResult.Count - largeCount;
            if (BigDouble.Abs(testCase.LargeDelta) > 16)
            {
                failures.Add(
                    $"large affordable start={testCase.StartLevel} n={largeCount} " +
                    $"got={largeResult.Count} delta={testCase.LargeDelta}");
            }

            foreach (BigDouble tailStart in new BigDouble[] { BigDouble.Zero, 5 })
            {
                const int tailCount = 1_000;
                BigDouble tailTotal = BigDouble.Zero;
                for (int i = 0; i < tailCount; i++)
                {
                    tailTotal += Safe(testCase.VanillaCost, tailStart + i);
                }

                BigDouble tailModel = testCase.Model.CumulativeCost(tailStart, tailCount);
                double tolerance = testCase.Model.Name.Contains("reduction", StringComparison.OrdinalIgnoreCase)
                    || testCase.Model.Name.Contains("quadratic", StringComparison.OrdinalIgnoreCase)
                    ? 1e-3
                    : 1e-6;
                if (!ApproximatelyEqual(tailTotal, tailModel, tolerance))
                {
                    failures.Add(
                        $"tail cumulative start={tailStart} n={tailCount} " +
                        $"expected={tailTotal} actual={tailModel}");
                }
            }

            foreach (BigDouble highStart in new BigDouble[] { 1_000, 10_000 })
            {
                foreach (int count in new[] { 1, 2, 5, 25, 100 })
                {
                    BigDouble highTotal = BigDouble.Zero;
                    bool overflow = false;
                    for (int i = 0; i < count; i++)
                    {
                        BigDouble cost = Safe(testCase.VanillaCost, highStart + i);
                        if (BigDouble.IsInfinity(cost))
                        {
                            overflow = true;
                            break;
                        }
                        highTotal += cost;
                    }

                    if (overflow || BigDouble.IsInfinity(highTotal))
                    {
                        continue;
                    }

                    ScalingModel.BucketResult highResult = testCase.Model.FindAffordable(
                        highStart, highTotal, testCase.MaxCount);
                    if (highResult.Count != count)
                    {
                        failures.Add(
                            $"high affordable start={highStart} n={count} got={highResult.Count} total={highTotal}");
                    }
                }
            }
        }

        private static void CheckBigEnd(Case testCase, List<string> failures)
        {
            BigDouble start = testCase.IsResource ? BigDouble.Zero : BigDouble.Zero;
            BigDouble[] counts =
            {
                BigDouble.Pow(10, 6), BigDouble.Pow(10, 12), BigDouble.Pow(10, 30),
                BigDouble.Pow(10, 60), BigDouble.Pow(10, 100)
            };

            foreach (BigDouble count in counts)
            {
                BigDouble max = count * 2;
                BigDouble cost = testCase.Model.CumulativeCost(start, count);
                if (BigDouble.IsNaN(cost) || cost < 0)
                {
                    failures.Add($"big cumulative n={count} invalid cost={cost}");
                    continue;
                }

                if (BigDouble.IsInfinity(cost))
                {
                    continue;
                }

                ScalingModel.BucketResult result = testCase.Model.FindAffordable(start, cost, max);
                if (result.Count < count * 0.999999)
                {
                    failures.Add($"big self n={count} got={result.Count} cost={cost}");
                }

                BigDouble last = testCase.Model.CostAt(start + count - 1);
                if (!BigDouble.IsInfinity(last) && cost < last)
                {
                    failures.Add($"big tail n={count} sum={cost} last={last}");
                }
            }
        }

        private sealed class SpeedResult
        {
            public double ModelMs;
            public double VanillaMs;
            public double Ratio;
            public int VanillaGains;
            public BigDouble CountDelta;
        }

        private static SpeedResult MeasureSpeed(Case testCase)
        {
            if (testCase.StartLevel + BigDouble.One == testCase.StartLevel)
            {
                return new SpeedResult { ModelMs = 0, VanillaMs = 0, Ratio = 0, VanillaGains = 0 };
            }

            int vanillaGains = testCase.IsResource ? 20_000 : 5_000;
            BigDouble xp = BigDouble.Zero;
            for (int i = 0; i < vanillaGains; i++)
            {
                xp += Safe(testCase.VanillaCost, testCase.StartLevel + i);
            }

            for (int i = 0; i < 4; i++)
            {
                testCase.Model.FindAffordable(testCase.StartLevel, xp, testCase.MaxCount);
            }

            const int modelIterations = 10;
            ScalingModel.BucketResult modelResult = default;
            Stopwatch modelWatch = Stopwatch.StartNew();
            for (int i = 0; i < modelIterations; i++)
            {
                modelResult = testCase.Model.FindAffordable(
                    testCase.StartLevel, xp, testCase.MaxCount);
            }
            modelWatch.Stop();

            Stopwatch vanillaWatch = Stopwatch.StartNew();
            BigDouble total = BigDouble.Zero;
            int gained = 0;
            for (int i = 0; i < vanillaGains; i++)
            {
                BigDouble cost = Safe(testCase.VanillaCost, testCase.StartLevel + i);
                if (total + cost > xp)
                {
                    break;
                }
                total += cost;
                gained++;
            }
            vanillaWatch.Stop();

            double modelMs = modelWatch.Elapsed.TotalMilliseconds / modelIterations;
            double vanillaMs = vanillaWatch.Elapsed.TotalMilliseconds;
            return new SpeedResult
            {
                ModelMs = modelMs,
                VanillaMs = vanillaMs,
                Ratio = modelMs > 0 ? vanillaMs / modelMs : 0,
                VanillaGains = gained,
                CountDelta = modelResult.Count - gained
            };
        }

        private static BigDouble Safe(Func<BigDouble, BigDouble> func, BigDouble level)
        {
            try
            {
                BigDouble value = func(level);
                if (BigDouble.IsNaN(value))
                {
                    return BigDouble.MaxValue;
                }
                return value;
            }
            catch
            {
                return BigDouble.MaxValue;
            }
        }

        private static bool ApproximatelyEqual(BigDouble left, BigDouble right, double tolerance = 1e-9)
        {
            if (left == right)
            {
                return true;
            }
            if (BigDouble.IsNaN(left) || BigDouble.IsNaN(right))
            {
                return false;
            }
            if (BigDouble.IsInfinity(left) || BigDouble.IsInfinity(right))
            {
                return BigDouble.IsInfinity(left) && BigDouble.IsInfinity(right)
                    && ((left > 0) == (right > 0));
            }

            BigDouble scale = BigDouble.Max(BigDouble.Abs(left), BigDouble.Abs(right));
            if (scale == 0)
            {
                return true;
            }

            if (BigDouble.Abs(left - right) <= scale * tolerance)
            {
                return true;
            }

            if (left > 0 && right > 0)
            {
                return BigDouble.Abs(left.log10() - right.log10()) <= tolerance;
            }

            return false;
        }
    }
}

