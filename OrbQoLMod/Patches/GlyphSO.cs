using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;

using HarmonyLib;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using OrbQoLMod.Helpers;
using Stacked;

namespace OrbQoLMod.Patches
{
    using BigDouble = BreakEternity.BigDouble;

    internal static class GlyphSO_LevelHelpers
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

        private static readonly ConditionalWeakTable<GlyphSO, Box> Levels = new();

        private static Box GetBox(GlyphSO glyph)
        {
            return Levels.GetValue(glyph, static g => new Box
            {
                Level = g.level,
                FreeLevels = g.freeLevels
            });
        }

        public static BigDouble GetPurchasedLevel(GlyphSO glyph)
        {
            return glyph == null ? BigDouble.Zero : GetBox(glyph).Level;
        }

        public static BigDouble GetFreeLevels(GlyphSO glyph)
        {
            return glyph == null ? BigDouble.Zero : GetBox(glyph).FreeLevels;
        }

        public static BigDouble GetTotalLevel(GlyphSO glyph)
        {
            return GetPurchasedLevel(glyph) + GetFreeLevels(glyph);
        }

        public static BigDouble GetMaxUsages(GlyphSO glyph)
        {
            return glyph == null
                ? BigDouble.Zero
                : BigDoubleBridge.ToNew(glyph.maxUsages.AsBigDouble());
        }

        public static BigDouble GetFreeUsages(GlyphSO glyph)
        {
            return glyph == null
                ? BigDouble.Zero
                : BigDoubleBridge.ToNew(glyph.freeUsages.AsBigDouble());
        }

        public static BigDouble GetFreeLoadoutUsages(GlyphSO glyph)
        {
            return glyph == null
                ? BigDouble.Zero
                : BigDoubleBridge.ToNew(glyph.freeLoadoutUsages.AsBigDouble());
        }

        public static void SetPurchasedLevelRaw(GlyphSO glyph, BigDouble value)
        {
            if (glyph == null)
            {
                return;
            }
            value = Sanitize(value);
            Box box = GetBox(glyph);
            box.Level = value;
            glyph.level = value.ToInt();
        }

        public static void SetFreeLevelsRaw(GlyphSO glyph, BigDouble value)
        {
            if (glyph == null)
            {
                return;
            }
            value = Sanitize(value);
            Box box = GetBox(glyph);
            box.FreeLevels = value;
            glyph.freeLevels = value.ToInt();
        }

        public static void AddPurchasedLevels(GlyphSO glyph, BigDouble count)
        {
            if (glyph == null || count <= 0)
            {
                return;
            }
            SetPurchasedLevelRaw(glyph, GetPurchasedLevel(glyph) + count);
            glyph.ApplyLevels();
        }

        public static void AddFreeLevels(GlyphSO glyph, BigDouble count)
        {
            if (glyph == null || count <= 0)
            {
                return;
            }
            SetFreeLevelsRaw(glyph, GetFreeLevels(glyph) + count);
            glyph.ApplyLevels();
        }

        public static ResourceCostList GetLevelCostAt(GlyphSO glyph, BigDouble nextLevel)
        {
            return LevelableCost_Helpers.AtLevel(
                glyph.levelingCost, glyph.levelingCostMod.GetModifier(), nextLevel);
        }

        public static void ApplyCost(GlyphSO glyph)
        {
            BigDouble purchased = GetPurchasedLevel(glyph);
            BigDouble free = GetFreeLevels(glyph);
            if (purchased > 0)
            {
                LevelableCost_Helpers.SumToLevel(
                        glyph.levelingCost, glyph.levelingCostMod.GetModifier(), purchased - BigDouble.One)
                    .PerformUsage(glyph.GetGuid());
            }
            LevelableCost_Helpers.Multiply(glyph.GetFreeLevelCost(), free)
                .PerformUsage(glyph.GetGuid());
        }

        public static BigDouble GetPaidMax(GlyphSO glyph)
        {
            if (glyph == null)
            {
                return BigDouble.Zero;
            }
            int start = LevelableBulk_Helpers.ToIntClamped(GetPurchasedLevel(glyph));
            return BigDoubleBridge.ToNew(glyph.levelingCost.MaximumCostTimes(
                glyph.levelingCostMod.GetModifier(), start)).floor();
        }

        public static ResourceCostList GetBatchCostAt(GlyphSO glyph, BigDouble startOwned, BigDouble count)
        {
            return LevelableCost_Helpers.BatchCost(
                glyph.levelingCost, glyph.levelingCostMod.GetModifier(), startOwned, count);
        }

        public static BigDouble GetFreeMax(GlyphSO glyph)
        {
            if (glyph == null)
            {
                return BigDouble.Zero;
            }
            return LevelableCost_Helpers.GetFreeMax(glyph.GetFreeLevelCost());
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
            bool found = false;
            try
            {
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
            }
            catch
            {
                return false;
            }
            return found;
        }
    }

    [HarmonyPatch(typeof(GlyphSO), nameof(GlyphSO.PurchaseLevel))]
    internal static class GlyphSO_PurchaseLevel
    {
        [HarmonyPrefix]
        private static bool Prefix(GlyphSO __instance)
        {
            GlyphSO_LevelHelpers.AddPurchasedLevels(__instance, BigDouble.One);
            return false;
        }
    }

    [HarmonyPatch(typeof(GlyphSO), nameof(GlyphSO.PurchaseFreeLevel))]
    internal static class GlyphSO_PurchaseFreeLevel
    {
        [HarmonyPrefix]
        private static bool Prefix(GlyphSO __instance)
        {
            GlyphSO_LevelHelpers.AddFreeLevels(__instance, BigDouble.One);
            return false;
        }
    }

    [HarmonyPatch(typeof(GlyphSO), nameof(GlyphSO.GetLevel))]
    internal static class GlyphSO_GetLevel
    {
        [HarmonyPrefix]
        private static bool Prefix(GlyphSO __instance, ref int __result)
        {
            __result = GlyphSO_LevelHelpers.GetTotalLevel(__instance).ToInt();
            return false;
        }
    }

    [HarmonyPatch(typeof(GlyphSO), nameof(GlyphSO.GetFreeLevels))]
    internal static class GlyphSO_GetFreeLevels
    {
        [HarmonyPrefix]
        private static bool Prefix(GlyphSO __instance, ref int __result)
        {
            __result = GlyphSO_LevelHelpers.GetFreeLevels(__instance).ToInt();
            return false;
        }
    }

    [HarmonyPatch(typeof(GlyphSO), nameof(GlyphSO.GetLevelCost))]
    internal static class GlyphSO_GetLevelCost
    {
        [HarmonyPrefix]
        private static bool Prefix(GlyphSO __instance, ref ResourceCostList __result)
        {
            __result = GlyphSO_LevelHelpers.GetLevelCostAt(
                __instance, GlyphSO_LevelHelpers.GetPurchasedLevel(__instance) + BigDouble.One);
            return false;
        }
    }

    [HarmonyPatch(typeof(GlyphSO), nameof(GlyphSO.ApplyLevels))]
    internal static class GlyphSO_ApplyLevels
    {
        [HarmonyPrefix]
        private static bool Prefix(GlyphSO __instance)
        {
            BigDouble total = GlyphSO_LevelHelpers.GetTotalLevel(__instance);
            if (total < 1)
            {
                return false;
            }

            BigDouble freeUsageCount = (total / 6).floor();
            if (freeUsageCount > 0)
            {
                __instance.freeUsages.Add(ValueModifier.Raw(
                    __instance.GetGuid(), BigDoubleBridge.ToOld(freeUsageCount))
                    .SetReference(__instance));
            }
            __instance.maxUsages.Add(ValueModifier.Raw(
                __instance.GetGuid(), BigDoubleBridge.ToOld(total))
                .SetReference(__instance));
            PersistentEffectBlock.ApplyEffects(
                __instance.levelingEffects,
                __instance.CreateExecInfo(__instance.GetTotalScalingInfo()));
            GlyphSO_LevelHelpers.ApplyCost(__instance);
            return false;
        }

        [HarmonyPostfix]
        private static void Postfix()
        {
            GlyphSO_Refresh.Version++;
        }
    }

    internal static class GlyphSO_Refresh
    {
        public static int Version;
    }

    [HarmonyPatch(typeof(GlyphSO), nameof(GlyphSO.GetScalingInfo))]
    internal static class GlyphSO_GetScalingInfo
    {
        [HarmonyPrefix]
        private static bool Prefix(GlyphSO __instance, ref ScalingInfo __result)
        {
            __result = ScalingInfo.Basic(
                BigDoubleBridge.ToOld(GlyphSO_LevelHelpers.GetTotalLevel(__instance)),
                100);
            return false;
        }
    }

    [HarmonyPatch(typeof(GlyphSO), nameof(GlyphSO.GetTotalScalingInfo))]
    internal static class GlyphSO_GetTotalScalingInfo
    {
        [HarmonyPrefix]
        private static bool Prefix(GlyphSO __instance, ref ScalingInfo __result)
        {
            BigDouble total = GlyphSO_LevelHelpers.GetTotalLevel(__instance);
            __result = new ScalingInfo
            {
                Level = BigDoubleBridge.ToOld(total),
                TotalEffectLevel = BigDoubleBridge.ToOld(total)
            };
            return false;
        }
    }

    [HarmonyPatch(typeof(GlyphSO), nameof(GlyphSO.CollectSaveData))]
    internal static class GlyphSO_CollectSaveData
    {
        [HarmonyPostfix]
        private static void Postfix(GlyphSO __instance, JsonSaveData __result)
        {
            if (__result?.obj == null)
            {
                return;
            }
            BigDouble level = GlyphSO_LevelHelpers.GetPurchasedLevel(__instance);
            BigDouble free = GlyphSO_LevelHelpers.GetFreeLevels(__instance);
            __result.obj["lv"] = level.ToString();
            __result.obj["freeLv"] = free.ToString();
            __result.data = __result.obj.ToString(Formatting.None);
        }
    }

    [HarmonyPatch(typeof(GlyphSO), nameof(GlyphSO.LoadSaveData), new[] { typeof(JObject) })]
    internal static class GlyphSO_LoadSaveData
    {
        [HarmonyPrefix]
        private static void Prefix(JObject data, out GlyphSO_LevelHelpers.Pending __state)
        {
            __state = null;
            if (!GlyphSO_LevelHelpers.TryReadSaveLevels(data, out BigDouble level, out BigDouble free))
            {
                return;
            }
            data["lv"] = level.ToInt();
            data["freeLv"] = free.ToInt();
            __state = new GlyphSO_LevelHelpers.Pending { Level = level, Free = free };
        }

        [HarmonyPostfix]
        private static void Postfix(GlyphSO __instance, GlyphSO_LevelHelpers.Pending __state)
        {
            if (__state == null)
            {
                return;
            }
            GlyphSO_LevelHelpers.SetPurchasedLevelRaw(__instance, __state.Level);
            GlyphSO_LevelHelpers.SetFreeLevelsRaw(__instance, __state.Free);
        }
    }

    [HarmonyPatch(typeof(GlyphSO.GlyphSaveData), nameof(GlyphSO.GlyphSaveData.ApplyTo))]
    internal static class GlyphSaveData_ApplyTo
    {
        [HarmonyPostfix]
        private static void Postfix(GlyphSO.GlyphSaveData __instance, GlyphSO glyph)
        {
            GlyphSO_LevelHelpers.SetPurchasedLevelRaw(glyph, __instance.lv);
            GlyphSO_LevelHelpers.SetFreeLevelsRaw(glyph, __instance.freeLv);
        }
    }

    [HarmonyPatch(typeof(GlyphSO), nameof(GlyphSO.ResetData))]
    internal static class GlyphSO_ResetData
    {
        [HarmonyPostfix]
        private static void Postfix(GlyphSO __instance)
        {
            GlyphSO_LevelHelpers.SetPurchasedLevelRaw(__instance, BigDouble.Zero);
            GlyphSO_LevelHelpers.SetFreeLevelsRaw(__instance, BigDouble.Zero);
        }
    }

    [HarmonyPatch(typeof(GlyphSO), nameof(GlyphSO.GetNextScalingInfo))]
    internal static class GlyphSO_GetNextScalingInfo
    {
        [HarmonyPrefix]
        private static bool Prefix(GlyphSO __instance, ref ScalingInfo __result)
        {
            __result = new ScalingInfo
            {
                Level = BigDouble.One,
                TotalEffectLevel = BigDoubleBridge.ToOld(
                    GlyphSO_LevelHelpers.GetTotalLevel(__instance))
            };
            return false;
        }
    }

    [HarmonyPatch(typeof(GlyphSO), nameof(GlyphSO.GetLevelTooltip))]
    internal static class GlyphSO_GetLevelTooltip
    {
        [HarmonyPrefix]
        private static bool Prefix(GlyphSO __instance, ref ITooltipable __result)
        {
            BigDouble total = GlyphSO_LevelHelpers.GetTotalLevel(__instance);
            string description = LocalizationManager.GetString(
                "GlyphText", 1, __instance.GetName());
            BasicCostTooltip tooltip = new BasicCostTooltip(
                __instance.GetIcon(),
                LocalizationManager.GetString("GlyphText", 0, __instance.GetName()),
                description,
                __instance.GetLevelCost());

            List<TooltipNode> nodes = new()
            {
                GlobalVariables.GetSlotAttr().CreateTooltipNode(
                    "+1 " + Utils.Colorize(
                        __instance.GetName(), GlobalVariables.GetEmphasisColor()), "")
            };

            BigDouble next = total + BigDouble.One;
            BigDouble mod = next - (next / 6).floor() * 6;
            if (mod == 0)
            {
                nodes.Add(GlobalVariables.GetFreeSlotAttr().CreateTooltipNode(
                    "+1 " + Utils.Colorize(
                        __instance.GetName(), GlobalVariables.GetEmphasisColor()), ""));
            }

            nodes.AddRange(EffectBlock.GetAllTooltipNodes(
                __instance.levelingEffects,
                __instance.CreateExecInfo(__instance.GetNextScalingInfo()).SetEffectInstance()));
            tooltip.SetTooltipNodes(nodes);
            __result = tooltip;
            return false;
        }
    }

    [HarmonyPatch(typeof(GlyphSO), nameof(GlyphSO.GetCreationCostOfRecord))]
    internal static class GlyphSO_GetCreationCostOfRecord
    {
        [HarmonyPrefix]
        private static bool Prefix(
            ResourceCostList givenCostList,
            StackedIdRecord<GlyphSO> glyphs,
            ref ResourceCostList __result)
        {
            ResourceCostList result = givenCostList;
            foreach (StackedIdEntry<GlyphSO> entry in glyphs.ToList())
            {
                GlyphSO glyph = entry.GetItem();
                if (glyph == null)
                {
                    continue;
                }

                result = result.Apply(glyph.creationCostMod.MultiplyScalar(
                    BigDoubleBridge.ToOld(
                        GlyphStack_Helpers.GetEntryQuantity(entry))));
            }

            __result = result;
            return false;
        }
    }

    [HarmonyPatch(typeof(GlyphSO), nameof(GlyphSO.GetUsageCostOfRecord))]
    internal static class GlyphSO_GetUsageCostOfRecord
    {
        [HarmonyPrefix]
        private static bool Prefix(
            ResourceCostList givenCostList,
            StackedIdRecord<GlyphSO> glyphs,
            ref ResourceCostList __result)
        {
            ResourceCostList result = givenCostList;
            foreach (StackedIdEntry<GlyphSO> entry in glyphs.ToList())
            {
                GlyphSO glyph = entry.GetItem();
                if (glyph == null)
                {
                    continue;
                }

                BigDouble quantity = GlyphStack_Helpers.GetEntryQuantity(entry);
                BigDouble freeUsages = GlyphSO_LevelHelpers.GetFreeUsages(glyph);
                BigDouble multiplier = glyph.GetUsageCost().GetBaseRarityCost() > 0
                    ? BigDouble.Max(quantity - freeUsages, BigDouble.Zero)
                    : BigDouble.Min(quantity, freeUsages) + quantity;
                if (multiplier > 0)
                {
                    result = result.Add(glyph.GetUsageCost().Multiply(
                        BigDoubleBridge.ToOld(multiplier)));
                }
            }

            __result = result.Max(0);
            return false;
        }
    }

    [HarmonyPatch(typeof(GlyphSO), nameof(GlyphSO.GetLevelDetailNodes))]
    internal static class GlyphSO_GetLevelDetailNodes
    {
        [HarmonyPrefix]
        private static bool Prefix(GlyphSO __instance, ref List<TooltipNode> __result)
        {
            List<TooltipNode> nodes = new List<TooltipNode>();
            string name = Utils.Colorize(
                __instance.GetName(), GlobalVariables.GetEmphasisColor());
            nodes.Add(GlobalVariables.GetSlotAttr().CreateTooltipNode(
                $"[{Utils.BeautifyNumber(__instance.maxUsages.AsBigDouble())}] {name}", ""));
            nodes.Add(GlobalVariables.GetFreeSlotAttr().CreateTooltipNode(
                $"[{Utils.BeautifyNumber(__instance.freeUsages.AsBigDouble())}] {name}", ""));
            nodes.AddRange(EffectBlock.GetAllTooltipNodes(
                __instance.levelingEffects,
                __instance.CreateExecInfo(__instance.GetTotalScalingInfo())));
            __result = nodes;
            return false;
        }
    }

    
    [HarmonyPatch(typeof(GlyphSO), nameof(GlyphSO.GetMasterReqOfRecord))]
    internal static class GlyphSO_GetMasterReqOfRecord
    {
        [HarmonyPrefix]
        private static bool Prefix(
            StackedIdRecord<GlyphSO> glyphs, ref int __result)
        {
            BigDouble total = BigDouble.Zero;
            foreach (StackedIdEntry<GlyphSO> entry in glyphs.ToList())
            {
                GlyphSO glyph = entry.GetItem();
                if (glyph == null)
                {
                    continue;
                }
                total = total + (BigDouble)glyph.masteryReqCount
                    * (BigDouble)StackSidecar_Helpers.GetEntryQuantity(entry);
            }

            if (!(total > 0))
            {
                __result = 0;
                return false;
            }

            __result = ValueModifier.Raw(1)
                .SumSequenceAdjust(1, total.ToInt())
                .ToInt() - 2;
            return false;
        }
    }

    internal static class GlyphSO_QuantityHelpers
    {
        private static readonly Dictionary<GlyphSO, BigDouble> TooltipQuantities = new();

        public static void SetTooltipQuantity(GlyphSO glyph, BigDouble quantity)
        {
            if (glyph != null)
            {
                TooltipQuantities[glyph] = BigDouble.Max(quantity, BigDouble.One);
            }
        }

        public static BigDouble GetTooltipQuantity(GlyphSO glyph, int fallback)
        {
            if (glyph != null
                && TooltipQuantities.TryGetValue(glyph, out BigDouble quantity)
                && (fallback == int.MaxValue || quantity.ToInt() == fallback))
            {
                return quantity;
            }
            return new BigDouble(fallback);
        }

        public static BigDouble GetSpellTypeBonus(
            GlyphSO glyph, List<SpellTypeSO> spellTypes, BigDouble quantity)
        {
            if (glyph.spellTypeBonuses.Count == 0 || quantity == 0)
            {
                return quantity;
            }

            BigDouble value = quantity;
            foreach (GlyphSO.SpellTypeBonus bonus in glyph.spellTypeBonuses)
            {
                if (spellTypes.Contains(bonus.spellType))
                {
                    value = BigDoubleBridge.ToNew(
                        bonus.modifier.Adjust(BigDoubleBridge.ToOld(value)));
                }
            }
            return value;
        }

        public static ScalingInfo OnCastScaling(BigDouble quantity)
        {
            return ScalingInfo.Basic(BigDoubleBridge.ToOld(quantity), 100);
        }

        public static EffectExecutionInfo CreateOnCastExecInfo(
            GlyphSO glyph, BigDouble quantity)
        {
            return EffectExecutionInfo.CreateInstant(OnCastScaling(quantity))
                .SetOwner(glyph);
        }

        public static BigDouble GetGeneratedTokens(
            GlyphSO glyph, BigDouble quantity, double factor)
        {
            return GlobalValues.instance.glyphPassiveScaling.Adjust(
                OnCastScaling(quantity), factor);
        }

        public static void TriggerOnCastEffect(GlyphSO glyph, BigDouble quantity)
        {
            BigDouble tokens = GetGeneratedTokens(glyph, quantity, 1.0);
            foreach (PassiveAbilitySO generatedGlobal in glyph.generatedGlobals)
            {
                if (generatedGlobal.global)
                {
                    generatedGlobal.GetGlobalInstance().GainTokens(tokens);
                }
            }
            InstantEffectBlock.Execute(
                glyph.onCastEffects, CreateOnCastExecInfo(glyph, quantity));
        }

        public static StatusEffect ApplyDuringCastEffect(
            GlyphSO glyph, BigDouble quantity, bool channeled)
        {
            EffectExecutionInfo execInfo = CreateOnCastExecInfo(glyph, quantity);
            StatusEffect statusEffect = PersistentEffectBlock
                .ApplyEffects(glyph.duringCastEffects, execInfo)
                .CreateStatusEffect(execInfo, 1);

            BigDouble value = channeled
                ? GetGeneratedTokens(glyph, quantity, 0.5)
                : GetGeneratedTokens(glyph, quantity, 0.3);
            StatusEffect generated = new(1);
            foreach (PassiveAbilitySO generatedGlobal in glyph.generatedGlobals)
            {
                if (generatedGlobal.global)
                {
                    ValueModifier modifier = ValueModifier.Raw(
                        value);
                    generatedGlobal.tokenRate.Stack(modifier);
                    generated.AddEffect(generatedGlobal.tokenRate, modifier);
                }
            }

            return statusEffect.Merge(generated).SetHidden(hiddenN: true);
        }

        public static List<TooltipNode> GetQuantityTooltipNodes(
            GlyphSO glyph, BigDouble quantity)
        {
            List<TooltipNode> list = new();
            if (glyph.discRarityLevel > 0)
            {
                list.Add(TooltipNode.BoxedNode(
                    GlobalVariables.GetAttribute("EnhancementGlyph")
                        .CreateMultNode(glyph.discRarityLevel)
                        .SetTooltipable(glyph.GetEnhancementTooltip())));
            }
            if (glyph.IsSpellAugment())
            {
                if (glyph.requiresDuration)
                {
                    list.Add(("Req Duration Spell", GlobalVariables.GetSubColor()));
                }
                if (glyph.requiresToggleable)
                {
                    list.Add(("Req Toggled/Channelled Spell", GlobalVariables.GetSubColor()));
                }
            }

            List<TooltipNode> prefix = new();
            if (glyph.elementalType != null)
            {
                prefix.Add(("Adds", GlobalVariables.GetSubColor()));
                prefix.Add(glyph.elementalType.CreateTooltipNode()
                    .SetTextColor(GlobalVariables.GetElementalColor()));
            }
            if (!glyph.spellBaseCost.IsEmpty())
            {
                if (prefix.Count > 0)
                {
                    prefix.Add(("/", GlobalVariables.GetSubColor()));
                }
                prefix.AddRange(glyph.spellBaseCost.CreateTooltipNodes("+")
                    .Prepend(GlobalVariables.GetCostAttr().CreateNode(
                        LocalizationManager.GetString("Glyph", 3))));
            }
            if (!glyph.spellCostConversionTable.IsEmpty())
            {
                if (prefix.Count > 0)
                {
                    prefix.Add(("/", GlobalVariables.GetSubColor()));
                }
                prefix.AddRange(glyph.spellCostConversionTable.CreateDisplayNodes()
                    .Prepend((LocalizationManager.GetString("Glyph", 2),
                        GlobalVariables.GetSubColor())));
            }
            if (prefix.Count > 0)
            {
                list.Add(TooltipNode.ListNode(prefix));
            }

            BigDouble oldQuantity = BigDoubleBridge.ToOld(quantity);
            void AddModifier(ValueModifier modifier, Func<ValueModifier, TooltipNode> create)
            {
                if (!modifier.IsEmpty())
                {
                    list.Add(create(modifier.MultiplyScalar(oldQuantity)));
                }
            }

            AddModifier(glyph.spellPower, value =>
                GlobalVariables.GetPowerAttr().CreateNamedNode(
                    value));
            AddModifier(glyph.spellSpecialEffect, value =>
                GlobalVariables.GetSpecialEffectAttr().CreateNamedNode(
                    value));
            AddModifier(glyph.spellDuration, value =>
                GlobalVariables.GetDurationAttr().CreateNamedNode(
                    value));
            AddModifier(glyph.spellCost, value =>
                GlobalVariables.GetCostAttr().CreateNamedNode(
                    value));
            AddModifier(glyph.spellDrainCost, value =>
                GlobalVariables.GetDrainCostAttr().CreateNamedNode(
                    value));
            AddModifier(glyph.spellCooldown, value =>
                GlobalVariables.GetCooldownAttr().CreateNamedNode(
                    value));
            if (!glyph.spellBaseCooldown.IsEmpty() && glyph.spellBaseCooldown.adjust < 0.0)
            {
                list.Add(TooltipNode.ListNode(
                    GlobalVariables.GetCooldownAttr().CreateNamedNode(
                        glyph.spellBaseCooldown.MultiplyScalar(oldQuantity)),
                    "(Max -75%)"));
            }
            if (!glyph.spellBaseCooldown.IsEmpty() && glyph.spellBaseCooldown.adjust > 0.0)
            {
                list.Add(GlobalVariables.GetCooldownAttr().CreateNamedNode(
                    glyph.spellBaseCooldown.MultiplyScalar(oldQuantity)));
            }
            AddModifier(glyph.spellCastSpeed, value =>
                GlobalVariables.GetCastingSpeedAttr().CreateNamedNode(
                    value));
            AddModifier(glyph.spellExperienceRate, value =>
                GlobalVariables.GetExperienceRateAttr().CreateNamedNode(
                    value));
            AddModifier(glyph.spellCriticalRating, value =>
                Player.GetSpellCriticalCastRating().CreateTooltipPrefix(
                    value));
            AddModifier(glyph.spellCriticalEffect, value =>
                Player.GetSpellCriticalCastEffect().CreateTooltipPrefix(
                    value));
            AddModifier(glyph.spellDoubleCastRating, value =>
                Player.GetSpellDoubleCastRating().CreateTooltipPrefix(
                    value));
            AddModifier(glyph.spellDoubleCastEffect, value =>
                Player.GetSpellDoubleCastEffect().CreateTooltipPrefix(
                    value));
            AddModifier(glyph.spellSpellCharges, value =>
                GlobalVariables.GetSpellStocksAttr().CreateNamedNode(
                    value));

            if (glyph.spellTypeBonuses.Count > 0)
            {
                list.AddRange(glyph.spellTypeBonuses.Select(
                    bonus => bonus.GetTooltipNode()));
            }
            if (glyph.spellRechargeProcessors.Count > 0)
            {
                foreach (Duration.ProcessorEntry processor in glyph.spellRechargeProcessors)
                {
                    list.Add(TooltipNode.ListNode("Adds",
                        Duration.GetRechargeAttribute(processor.type)
                            .CreateColonNode(Utils.BeautifyTimeAccurate(
                                processor.multiplier * quantity.toDouble()))));
                }
            }
            if (glyph.generatedGlobals.Count > 0)
            {
                string text = Utils.BeautifyNumber(BigDoubleBridge.ToOld(
                    GetGeneratedTokens(glyph, quantity, 1.0)));
                foreach (PassiveAbilitySO generatedGlobal in glyph.generatedGlobals)
                {
                    list.Add(TooltipNode.ListNode("Generate " + text,
                            generatedGlobal.CreateTooltipNode())
                        .SetTooltipable(generatedGlobal)
                        .AddSubTooltipable(GetGenerationTooltip(glyph, generatedGlobal, quantity)));
                }
            }
            if (glyph.spellEffects.Count > 0
                || glyph.onCastEffects.Count > 0
                || glyph.duringCastEffects.Count > 0)
            {
                list.Add(("----", GlobalVariables.GetSubColor()));
            }
            if (glyph.spellEffects.Count > 0)
            {
                list.Add(new TooltipNode(LocalizationManager.GetString("Glyph", 1)));
                list.AddRange(EffectBlock.GetAllTooltipNodes(
                    glyph.spellEffects, CreateOnCastExecInfo(glyph, quantity)));
            }
            if (glyph.onCastEffects.Count > 0)
            {
                list.Add(("After spell cast:", GlobalVariables.GetEmphasisColor()));
                list.Add(TooltipNode.BoxedNode(EffectBlock.GetAllTooltipNodes(
                    glyph.onCastEffects, CreateOnCastExecInfo(glyph, quantity))));
            }
            if (glyph.duringCastEffects.Count > 0)
            {
                list.Add(("During spell toggle:", GlobalVariables.GetEmphasisColor()));
                list.Add(TooltipNode.BoxedNode(EffectBlock.GetAllTooltipNodes(
                    glyph.duringCastEffects, CreateOnCastExecInfo(glyph, quantity))));
            }
            return list;
        }

        private static ITooltipable GetGenerationTooltip(
            GlyphSO glyph, PassiveAbilitySO passive, BigDouble quantity)
        {
            return new OverwriteTooltip(
                GlobalVariables.GetAttribute("GlyphTokenGeneration"))
                .SetTooltipNodes(() => new List<TooltipNode>
                {
                    ("After spell cast:", GlobalVariables.GetEmphasisColor()),
                    TooltipNode.ListNode("Gain " + Utils.BeautifyNumber(
                            BigDoubleBridge.ToOld(GetGeneratedTokens(glyph, quantity, 1.0))),
                        passive.CreateTooltipNode()),
                    ("During spell toggle:", GlobalVariables.GetEmphasisColor()),
                    TooltipNode.ListNode("+" + Utils.BeautifyNumber(
                            BigDoubleBridge.ToOld(GetGeneratedTokens(glyph, quantity, 0.3))),
                        passive.CreateTooltipNode(), "/ second"),
                    ("During spell channel:", GlobalVariables.GetEmphasisColor()),
                    TooltipNode.ListNode("+" + Utils.BeautifyNumber(
                            BigDoubleBridge.ToOld(GetGeneratedTokens(glyph, quantity, 0.5))),
                        passive.CreateTooltipNode(), "/ second")
                });
        }
    }

    [HarmonyPatch(typeof(GlyphSO), nameof(GlyphSO.GetModifiers))]
    internal static class GlyphSO_GetModifiers
    {
        [HarmonyPrefix]
        private static bool Prefix(
            StackedIdRecord<GlyphSO> glyphs,
            List<SpellTypeSO> spellTypes,
            Func<GlyphSO, ValueModifier> getter,
            ref List<ValueModifier> __result)
        {
            List<ValueModifier> modifiers = new();
            foreach (StackedIdEntry<GlyphSO> entry in glyphs.ToList())
            {
                GlyphSO glyph = entry.GetItem();
                if (glyph == null)
                {
                    continue;
                }
                ValueModifier modifier = getter(glyph)
                    .MultiplyScalar(BigDoubleBridge.ToOld(
                        GlyphSO_QuantityHelpers.GetSpellTypeBonus(
                            glyph, spellTypes,
                            StackSidecar_Helpers.GetEntryQuantity(entry))))
                    .SetGuid(glyph.GetGuid());
                if (!modifier.IsEmpty())
                {
                    modifiers.Add(modifier);
                }
            }
            __result = modifiers;
            return false;
        }
    }

    [HarmonyPatch(typeof(GlyphSO), nameof(GlyphSO.GetProcessorAugments))]
    internal static class GlyphSO_GetProcessorAugments
    {
        [HarmonyPrefix]
        private static bool Prefix(
            StackedIdRecord<GlyphSO> glyphs,
            ref List<Duration.MicroProcessor> __result)
        {
            List<Duration.MicroProcessor> processors = new();
            foreach (StackedIdEntry<GlyphSO> entry in glyphs.ToList())
            {
                GlyphSO glyph = entry.GetItem();
                if (glyph?.spellRechargeProcessors == null)
                {
                    continue;
                }
                BigDouble quantity = StackSidecar_Helpers.GetEntryQuantity(entry);
                foreach (Duration.ProcessorEntry processor in glyph.spellRechargeProcessors)
                {
                    processors.Add(processor.Multiply(BigDoubleBridge.ToOld(quantity)));
                }
            }
            __result = processors;
            return false;
        }
    }

    [HarmonyPatch(typeof(GlyphSO), nameof(GlyphSO.CreateRecordTooltipNode))]
    internal static class GlyphSO_CreateRecordTooltipNode
    {
        [HarmonyPrefix]
        private static bool Prefix(
            StackedIdRecord<GlyphSO> glyphs, ref TooltipNode __result)
        {
            List<TooltipNode> nodes = new();
            foreach (StackedIdEntry<GlyphSO> entry in glyphs.ToList())
            {
                if (entry.GetItem() == null)
                {
                    continue;
                }
                BigDouble quantity = StackSidecar_Helpers.GetEntryQuantity(entry);
                string suffix = quantity > 1
                    ? " " + Utils.BeautifyNumber(BigDoubleBridge.ToOld(quantity))
                    : string.Empty;
                nodes.Add(entry.GetItem().CreateTooltipNode(suffix));
            }
            __result = new TooltipNode(nodes);
            return false;
        }
    }

    [HarmonyPatch(typeof(GlyphSO), nameof(GlyphSO.GetQuantityTooltipNodes))]
    internal static class GlyphSO_GetQuantityTooltipNodes
    {
        [HarmonyPrefix]
        private static bool Prefix(
            GlyphSO __instance, int quantity, ref List<TooltipNode> __result)
        {
            BigDouble bigQuantity = GlyphSO_QuantityHelpers.GetTooltipQuantity(
                __instance, quantity);
            __result = GlyphSO_QuantityHelpers.GetQuantityTooltipNodes(
                __instance, bigQuantity);
            return false;
        }
    }
}