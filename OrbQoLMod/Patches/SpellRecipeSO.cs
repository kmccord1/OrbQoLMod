using System.Collections.Generic;
using System.Runtime.CompilerServices;
using HarmonyLib;
using OrbQoLMod.Helpers;
using Stacked;
using Newtonsoft.Json.Linq;

namespace OrbQoLMod.Patches
{
    using BigDouble = BreakEternity.BigDouble;

    internal static class SpellRecipeSO_LevelHelpers
    {
        private sealed class LevelBox
        {
            public BigDouble Value;
        }

        private static readonly ConditionalWeakTable<SpellRecipeSO, LevelBox> Levels = new();

        public static BigDouble GetMasteryLevel(SpellRecipeSO recipe)
        {
            if (recipe == null)
            {
                return BigDouble.Zero;
            }

            LevelBox box = Levels.GetValue(
                recipe, static r => new LevelBox { Value = r.masteryLevel });
            return box.Value;
        }

        public static void SetMasteryLevelRaw(SpellRecipeSO recipe, BigDouble value)
        {
            if (recipe == null)
            {
                return;
            }

            if (BigDouble.IsNaN(value))
            {
                value = BigDouble.Zero;
            }

            LevelBox box = Levels.GetValue(recipe, static _ => new LevelBox());
            box.Value = value;
            recipe.masteryLevel = value.ToInt();
        }

        public static void SyncFromContainer(SpellRecipeSO recipe)
        {
            if (recipe?.masteryXpContainer != null)
            {
                SetMasteryLevelRaw(recipe, ExperienceContainer_Helpers.Get(recipe.masteryXpContainer));
            }
        }
    }

    [HarmonyPatch(typeof(SpellRecipeSO), nameof(SpellRecipeSO.Initialize))]
    internal static class SpellRecipeSO_Initialize
    {
        [HarmonyPostfix]
        private static void Postfix(SpellRecipeSO __instance)
        {
            if (__instance.masteryXpContainer != null)
            {
                ExperienceContainer_Helpers.SetLevel(
                    __instance.masteryXpContainer, SpellRecipeSO_LevelHelpers.GetMasteryLevel(__instance), true);
            }

            SpellRecipeSO_LevelHelpers.SyncFromContainer(__instance);
        }
    }

    [HarmonyPatch(typeof(SpellRecipeSO), nameof(SpellRecipeSO.ApplyMasteryLevelEffects))]
    internal static class SpellRecipeSO_ApplyMasteryLevelEffects
    {
        [HarmonyPrefix]
        private static bool Prefix(SpellRecipeSO __instance)
        {
            BigDouble mastery = __instance.masteryXpContainer != null
                ? ExperienceContainer_Helpers.Get(__instance.masteryXpContainer)
                : SpellRecipeSO_LevelHelpers.GetMasteryLevel(__instance);

            if (mastery <= 0)
            {
                return false;
            }

            global::BigDouble masteryOld = BigDoubleBridge.ToOld(mastery);
            foreach (SpellTypeSO spellType in __instance.spellTypes)
            {
                if (!spellType.powerPerSpellLevel.IsEmpty())
                {
                    __instance.spellPowerMod.Add(spellType.powerPerSpellLevel.MultiplyScalar(masteryOld).SetReference(GlobalVariables.GetSpellLevelAttr()));
                }
                if (!spellType.costPerSpellLevel.IsEmpty())
                {
                    __instance.spellCostMod.Add(spellType.costPerSpellLevel.MultiplyScalar(masteryOld).SetReference(GlobalVariables.GetSpellLevelAttr()));
                }
                if (!spellType.cdSpeedPerSpellLevel.IsEmpty())
                {
                    __instance.spellCdSpeedMod.Add(spellType.cdSpeedPerSpellLevel.MultiplyScalar(masteryOld).SetReference(GlobalVariables.GetSpellLevelAttr()));
                }
                if (!spellType.durationPerSpellLevel.IsEmpty())
                {
                    __instance.spellDurationMod.Add(spellType.durationPerSpellLevel.MultiplyScalar(masteryOld).SetReference(GlobalVariables.GetSpellLevelAttr()));
                }
                if (!spellType.specialPerSpellLevel.IsEmpty())
                {
                    __instance.spellSpecialMod.Add(spellType.specialPerSpellLevel.MultiplyScalar(masteryOld).SetReference(GlobalVariables.GetSpellLevelAttr()));
                }
            }

            __instance.spellXpMod.Add(GlobalValues.instance.masteryExpBonusPerMasteryLevelMod.MultiplyScalar(masteryOld).SetReference(GlobalVariables.GetSpellLevelAttr()));
            return false;
        }
    }

    [HarmonyPatch(typeof(SpellRecipeSO), nameof(SpellRecipeSO.PurchaseLevel))]
    internal static class SpellRecipeSO_PurchaseLevel
    {
        [HarmonyPrefix]
        private static bool Prefix(SpellRecipeSO __instance)
        {
            ExperienceContainer container = __instance.masteryXpContainer;
            if (container == null || !container.IsReadyToLevel())
            {
                return false;
            }

            __instance.maxSpellLevelObservable.UpdateObservable();
            BigDouble oldLevel = ExperienceContainer_Helpers.Get(container);
            container.GainOneLevel();
            BigDouble newLevel = ExperienceContainer_Helpers.Get(container);
            SpellRecipeSO_LevelHelpers.SetMasteryLevelRaw(__instance, newLevel);
            __instance.masteryExperience = container.GetExperience();

            List<TooltipNode> nodes = new();
            __instance.spellTypes.ForEach((SpellTypeSO type) =>
            {
                type.GainTypeXp(__instance.GetLevelSpellTypeXp(), nodes);
            });
            if (nodes.Count > 0)
            {
                GlobalVariables.GetSpellTypeLevelSfx().Play();
            }

            __instance.ApplyMasteryLevelEffects();
            nodes.Insert(0, __instance.CreateTooltipNode(" mastery confirmed!"));
            EventLogManager.CreateMousePopup(nodes);
            EventLogManager.CreateLog("Leveled", __instance)
                .SetExtra("Lv " + Utils.BeautifyNumber(oldLevel) + " -> " + Utils.BeautifyNumber(newLevel));
            return false;
        }
    }

    [HarmonyPatch(typeof(SpellRecipeSO), nameof(SpellRecipeSO.GetReqMasteryExperience))]
    internal static class SpellRecipeSO_GetReqMasteryExperience
    {
        [HarmonyPrefix]
        private static bool Prefix(SpellRecipeSO __instance, ref global::BigDouble __result)
        {
            BigDouble level = SpellRecipeSO_LevelHelpers.GetMasteryLevel(__instance)
                + __instance.GetBaseLevel();
            __result = GlobalValues.instance.masteryReqModPerLevel
                .MultiplyScalar(BigDoubleBridge.ToOld(level))
                .Adjust(GlobalValues.instance.masteryReqBase);
            return false;
        }
    }

    [HarmonyPatch(typeof(SpellRecipeSO), nameof(SpellRecipeSO.CollectSaveData))]
    internal static class SpellRecipeSO_CollectSaveData
    {
        [HarmonyPostfix]
        private static void Postfix(SpellRecipeSO __instance, JsonSaveData __result)
        {
            ExperienceContainer_Helpers.WriteSaveLevel(
                __result, "masteryLevel",
                SpellRecipeSO_LevelHelpers.GetMasteryLevel(__instance));
        }
    }

    [HarmonyPatch(typeof(SpellRecipeSO), nameof(SpellRecipeSO.LoadSaveData), new[] { typeof(JObject) })]
    internal static class SpellRecipeSO_LoadSaveData
    {
        public sealed class Pending
        {
            public BigDouble Level;
            public bool HasValue;
        }

        [HarmonyPrefix]
        private static void Prefix(JObject data, out Pending __state)
        {
            __state = null;
            if (ExperienceContainer_Helpers.TryReadSaveLevel(
                    data, "masteryLevel", out BigDouble level))
            {
                __state = new Pending { Level = level, HasValue = true };
            }
        }

        [HarmonyPostfix]
        private static void Postfix(SpellRecipeSO __instance, Pending __state)
        {
            if (__state == null || !__state.HasValue)
            {
                return;
            }

            SpellRecipeSO_LevelHelpers.SetMasteryLevelRaw(__instance, __state.Level);
            if (__instance.masteryXpContainer != null)
            {
                ExperienceContainer_Helpers.SetLevel(__instance.masteryXpContainer, __state.Level, true);
            }
        }
    }

    [HarmonyPatch(typeof(SpellRecipeSO.SpellRecipeSaveData), nameof(SpellRecipeSO.SpellRecipeSaveData.ApplyTo))]
    internal static class SpellRecipeSaveData_ApplyTo
    {
        [HarmonyPostfix]
        private static void Postfix(SpellRecipeSO.SpellRecipeSaveData __instance, SpellRecipeSO recipe)
        {
            SpellRecipeSO_LevelHelpers.SetMasteryLevelRaw(recipe, __instance.masteryLevel);
        }
    }

    [HarmonyPatch(typeof(SpellRecipeSO), nameof(SpellRecipeSO.ResetData))]
    internal static class SpellRecipeSO_ResetData
    {
        [HarmonyPostfix]
        private static void Postfix(SpellRecipeSO __instance)
        {
            SpellRecipeSO_LevelHelpers.SetMasteryLevelRaw(__instance, BigDouble.Zero);
        }
    }

    [HarmonyPatch(typeof(SpellRecipeSO), nameof(SpellRecipeSO.GetRealTooltipNodes))]
    internal static class SpellRecipeSO_GetRealTooltipNodes
    {
        [HarmonyPostfix]
        private static void Postfix(
            SpellRecipeSO __instance, Spell spell, ref List<TooltipNode> __result)
        {
            if (__result == null || spell == null)
            {
                return;
            }

            BigDouble recharge = BigDoubleBridge.ToNew(spell.GetRecharge());
            if (!(recharge > 0) || !(recharge < 0.01))
            {
                return;
            }

            string oldText = Duration.StylizeAccurateText(
                spell.GetRechargeProcessor().GetCoreType(),
                BigDoubleBridge.ToOld(recharge));
            string newText = Utils.BeautifyNumber(
                BigDoubleBridge.ToOld(BigDouble.One / recharge)) + "/s";
            foreach (TooltipNode node in __result)
            {
                if (ReplaceNodeText(node, oldText, newText))
                {
                    break;
                }
            }
        }

        private static bool ReplaceNodeText(TooltipNode node, string oldText, string newText)
        {
            if (node == null || string.IsNullOrEmpty(oldText))
            {
                return false;
            }
            if (!string.IsNullOrEmpty(node.text) && node.text.Contains(oldText))
            {
                node.text = node.text.Replace(oldText, newText);
                return true;
            }
            if (node.children != null)
            {
                foreach (TooltipNode child in node.children)
                {
                    if (ReplaceNodeText(child, oldText, newText))
                    {
                        return true;
                    }
                }
            }
            return false;
        }
    }
    [HarmonyPatch(typeof(SpellRecipeSO), nameof(SpellRecipeSO.GetSpellLevelString))]
    internal static class SpellRecipeSO_GetSpellLevelString
    {
        [HarmonyPostfix]
        private static void Postfix(ref string __result)
        {
            BigDouble level = Spell_Helpers.GetOutputLevelBig();
            if (level > int.MaxValue)
            {
                __result = Utils.BeautifyNumber(BigDoubleBridge.ToOld(level));
            }
        }
    }

    [HarmonyPatch(typeof(SpellRecipeSO), nameof(SpellRecipeSO.CreateWith))]
    internal static class SpellRecipeSO_CreateWith
    {
        [HarmonyPrefix]
        private static bool Prefix(
            SpellRecipeSO __instance,
            StackedIdRecord<GlyphSO> glyphs,
            int level,
            ref Spell __result)
        {
            Spell spell = __instance.Create(level);
            spell.augmentGlyphRefs = new StackedIdRecord<GlyphSO>(glyphs);
            GlyphStack_Helpers.CopyQuantities(glyphs, spell.augmentGlyphRefs);
            spell.Initialize();
            spell.SetMaxSpellCharges();
            __result = spell;
            return false;
        }
    }
}
