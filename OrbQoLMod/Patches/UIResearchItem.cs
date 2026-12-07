using System.Runtime.CompilerServices;
using HarmonyLib;
using OrbQoLMod.Helpers;
using UnityEngine;

namespace OrbQoLMod.Patches
{
    using BigDouble = BreakEternity.BigDouble;

    [HarmonyPatch(typeof(UIResearchItem), nameof(UIResearchItem.RenderContent))]
    internal static class UIResearchItem_RenderContent
    {
        private sealed class BulkCache
        {
            public int Selection;
            public float NextUpdate;
            public BigDouble Level;
            public BigDouble Queued;
            public BigDouble Bonus;
            public BigDouble Queue;
            public ResourceCostList Cost;
            public bool WasBulk;
        }

        private static readonly ConditionalWeakTable<ResearchSO, BulkCache> BulkCaches = new();
        [HarmonyPostfix]
        private static void Postfix(UIResearchItem __instance)
        {
            if (__instance == null || __instance.item == null)
            {
                return;
            }

            if (__instance.levelTextElement != null)
            {
                BigDouble queued = ResearchSO_LevelHelpers.GetQueuedLevels(__instance.item);
                if (SettingsManager.IsResearchQueueMode() && queued > 0)
                {
                    __instance.levelTextElement.text =
                        LevelableBulk_Helpers.FormatLevel(
                            ResearchSO_LevelHelpers.GetQueuedTotalLevel(__instance.item))
                        + "<space=0.1em>"
                        + Utils.Colorize(
                            "(+" + LevelableBulk_Helpers.FormatLevel(queued) + ")",
                            GlobalVariables.GetPositiveColor());
                }
                else
                {
                    string max = __instance.item.hiddenLevel
                        ? "?"
                        : __instance.item.HasMaxLevel()
                            ? LevelableBulk_Helpers.FormatLevel(
                                ResearchSO_LevelHelpers.HasArtificialMaxLevel(__instance.item)
                                    ? BigDouble.Min(
                                        __instance.item.GetMaxLevel(),
                                        ResearchSO_LevelHelpers.GetArtificialMaxLevel(__instance.item))
                                    : __instance.item.GetMaxLevel())
                            : ResearchSO_LevelHelpers.HasArtificialMaxLevel(__instance.item)
                                ? LevelableBulk_Helpers.FormatLevel(
                                    ResearchSO_LevelHelpers.GetArtificialMaxLevel(__instance.item))
                                : "-";
                    __instance.levelTextElement.text = Utils.FractionStr(
                        LevelableBulk_Helpers.FormatLevel(
                            ResearchSO_LevelHelpers.GetLevel(__instance.item)), max);
                }
            }

            if (__instance.bonusLevelButtonText != null)
            {
                BigDouble free = ResearchSO_Helpers.GetFreeBonusLevelsLeft(__instance.item);
                BigDouble bulk = LevelableBulk_Helpers.UsesBulk
                    ? GetCached(__instance.item).Bonus
                    : BigDouble.One;
                string text = $"({LevelableBulk_Helpers.FormatLevel(free)}) "
                    + __instance.bonusLevelAttr.GetName();
                __instance.bonusLevelButtonText.text =
                    LevelableBulk_Helpers.WithCount(text, bulk);
            }

            if (__instance.developButton != null
                && SettingsManager.IsResearchQueueMode())
            {
                bool bulkOn = LevelableBulk_Helpers.UsesBulk;
                BigDouble bulk = bulkOn
                    ? GetCached(__instance.item).Queue
                    : BigDouble.One;
                if (bulkOn)
                {
                    GetCached(__instance.item).WasBulk = true;
                    __instance.developButton.SetCost(
                        GetCached(__instance.item).Queue > 0
                            ? GetCached(__instance.item).Cost
                            : __instance.item.GetDevelopmentCost());
                }
                else if (GetCached(__instance.item).WasBulk)
                {
                    GetCached(__instance.item).WasBulk = false;
                    __instance.developButton.SetCost(__instance.item.GetDevelopmentCost());
                }
                string name = LocalizationManager.GetString("ResearchDevelop", "QueueDevelop");
                __instance.developButton.SetName(
                    LevelableBulk_Helpers.WithCount(name, bulk));
            }
        }

        private static BulkCache GetCached(ResearchSO research)
        {
            BulkCache cache = BulkCaches.GetValue(research, static _ => new BulkCache());
            BigDouble level = ResearchSO_LevelHelpers.GetLevel(research);
            BigDouble queued = ResearchSO_LevelHelpers.GetQueuedLevels(research);
            int selection = MultiBuy_Helpers.Selection;
            float now = Time.realtimeSinceStartup;
            if (cache.Selection != selection
                || cache.Level != level
                || cache.Queued != queued
                || now >= cache.NextUpdate)
            {
                cache.Bonus = ResearchSO_Helpers.GetPlannedBonusCount(research);
                cache.Queue = ResearchSO_Helpers.GetPlannedQueueCount(research);
                cache.Cost = ResearchSO_Helpers.GetBatchNetCost(
                    research,
                    ResearchSO_LevelHelpers.GetQueuedPurchasedLevel(research),
                    cache.Queue);
                cache.Selection = selection;
                cache.Level = level;
                cache.Queued = queued;
                cache.NextUpdate = now + 0.25f;
            }
            return cache;
        }
    }
}




