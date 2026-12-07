using System.Runtime.CompilerServices;
using HarmonyLib;
using OrbQoLMod.Helpers;
using UnityEngine;

namespace OrbQoLMod.Patches
{
    using BigDouble = BreakEternity.BigDouble;

    [HarmonyPatch(typeof(UIUpgradeButton), nameof(UIUpgradeButton.RenderContent))]
    internal static class UIUpgradeButton_RenderContent
    {
        private sealed class BulkCache
        {
            public int Selection;
            public float NextUpdate;
            public BigDouble Level;
            public BigDouble Count;
        }

        private static readonly ConditionalWeakTable<UpgradeSO, BulkCache> BulkCaches = new();
        [HarmonyPostfix]
        private static void Postfix(UIUpgradeButton __instance)
        {
            if (__instance == null
                || __instance.item == null
                || __instance.levelText == null
                || __instance.levelPlate == null)
            {
                return;
            }

            BigDouble level = UpgradeSO_LevelHelpers.GetLevel(__instance.item);
            BigDouble queued = UpgradeSO_LevelHelpers.GetQueuedLevels(__instance.item);
            if (queued > 0)
            {
                __instance.levelPlate.gameObject.SetActive(true);
                __instance.levelText.text = "+" + LevelableBulk_Helpers.FormatLevel(queued);
                __instance.levelText.color = GlobalVariables.GetWarningColor();
            }
            else if (level <= 0)
            {
                __instance.levelPlate.gameObject.SetActive(false);
            }
            else
            {
                __instance.levelPlate.gameObject.SetActive(true);
                __instance.levelText.text = LevelableBulk_Helpers.FormatLevel(level + BigDouble.One);
                __instance.levelText.color = GlobalVariables.GetSubColor();
            }

            if (__instance.namePlate != null
                && LevelableBulk_Helpers.UsesBulk
                && __instance.item != null)
            {
                BigDouble startLevel = UpgradeSO_LevelHelpers.GetTotalLevel(__instance.item);
                BulkCache cache = BulkCaches.GetValue(
                    __instance.item, static _ => new BulkCache());
                int selection = MultiBuy_Helpers.Selection;
                float now = Time.realtimeSinceStartup;
                if (cache.Selection != selection
                    || cache.Level != startLevel
                    || now >= cache.NextUpdate)
                {
                    BigDouble room = ActionableListVariable_Helpers.GetRemainingRoom(
                        ActionManager.instance?.actionableItems);
                    BigDouble cap = room;
                    if (__instance.item.HasFiniteLevels())
                    {
                        cap = BigDouble.Min(
                            cap,
                            BigDouble.Max(
                                __instance.item.maxLevel - startLevel, BigDouble.Zero));
                    }
                    BigDouble max = UpgradeSO_Helpers.GetMaxAffordable(
                        __instance.item, startLevel, cap);
                    max = UpgradeSO_Helpers.GetMaxWithinLevelRequirements(
                        __instance.item, startLevel, max);
                    cache.Count = MultiBuy_Helpers.Resolve(
                        BigDouble.Min(max, cap));
                    cache.Selection = selection;
                    cache.Level = startLevel;
                    cache.NextUpdate = now + 0.25f;
                }
                __instance.namePlate.text = LevelableBulk_Helpers.WithCount(
                    __instance.item.displayName, cache.Count);
            }
            else if (__instance.namePlate != null && __instance.item != null)
            {
                __instance.namePlate.text = __instance.item.displayName;
            }
        }
    }
}

