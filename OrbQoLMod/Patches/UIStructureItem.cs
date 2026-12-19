using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

namespace OrbQoLMod.Patches
{
    using BigDouble = BreakEternity.BigDouble;

    // The original method formats the integer mirror every frame, then the old postfix
    // replaced it with the sidecar BigDouble string. TMP sees a different string on each
    // assignment and queues a full text mesh rebuild. Render the final string directly and
    // reuse it while the displayed value is unchanged.
    [HarmonyPatch(typeof(UIStructureItem), nameof(UIStructureItem.RenderContent))]
    internal static class UIStructureItem_RenderContent
    {
        private sealed class QuantityTextCache
        {
            public bool HasValue;
            public bool UseQueued;
            public bool Disabled;
            public BigDouble Value;
            public string Text;
            public bool HasCostVisibility;
            public bool CostVisible;
            public bool HasRequirementVisibility;
            public bool RequirementVisible;
            public bool HasRequirementText;
            public bool HasCompletionVisibility;
            public bool CompletionVisible;
        }

        private static readonly ConditionalWeakTable<UIStructureItem, QuantityTextCache> QuantityTextCaches =
            new ConditionalWeakTable<UIStructureItem, QuantityTextCache>();

        [HarmonyPrefix]
        private static bool Prefix(UIStructureItem __instance)
        {
            StructureSO item = __instance.item;
            if (item == null)
            {
                return true;
            }

            bool flag = item.HasMetLevelRequirements();
            bool flag2 = item.IsQueued();
            bool disabled = item.IsDisabled();
            QuantityTextCache cache = QuantityTextCaches.GetValue(__instance, static _ => new QuantityTextCache());
            __instance.wasQueued = flag2;
            if ((bool)__instance.quantityElement)
            {
                BigDouble queued = StructureSO_LevelHelpers.GetQueuedQuantity(item);
                bool useQueued = queued > 0;
                BigDouble value = useQueued ? queued : StructureSO_LevelHelpers.GetQuantity(item);
                if (!cache.HasValue || cache.UseQueued != useQueued || cache.Disabled != disabled || cache.Value != value)
                {
                    cache.HasValue = true;
                    cache.UseQueued = useQueued;
                    cache.Disabled = disabled;
                    cache.Value = value;
                    cache.Text = useQueued
                        ? "+" + Utils.BeautifyNumber(queued)
                        : (disabled ? "--" : Utils.BeautifyNumber(value));
                }
                if (!ReferenceEquals(__instance.quantityElement.text, cache.Text))
                {
                    __instance.quantityElement.text = cache.Text;
                }
                __instance.quantityFlash.SetColor(flag2
                    ? GlobalVariables.GetWarningColor()
                    : (disabled ? GlobalVariables.GetNegativeColor() : Color.white));
                __instance.quantityFlash.CheckAndRender(item.GetTotalLevel());
                if ((bool)__instance.quantityEffects)
                {
                    __instance.quantityEffects.SetGlow(flag2);
                }
            }
            if ((bool)__instance.costElement)
            {
                if (__instance.observingCost.IsUpdated())
                {
                    __instance.currentCost = item.GetNextCost();
                }
                if (flag)
                {
                    if (!cache.HasCostVisibility)
                    {
                        cache.CostVisible = __instance.costElement.gameObject.activeSelf;
                        cache.HasCostVisibility = true;
                    }
                    if (!cache.HasRequirementVisibility)
                    {
                        cache.RequirementVisible = __instance.requirementTextElement.gameObject.activeSelf;
                        cache.HasRequirementVisibility = true;
                    }
                    if (!cache.CostVisible)
                    {
                        cache.CostVisible = true;
                        __instance.costElement.gameObject.SetActive(true);
                    }
                    if (cache.RequirementVisible)
                    {
                        cache.RequirementVisible = false;
                        __instance.requirementTextElement.gameObject.SetActive(false);
                    }
                    __instance.costElement.Setup(__instance.currentCost);
                    __instance.costElement.SetCostState(item.GetResourceCostState());
                }
                else
                {
                    if (!cache.HasCostVisibility)
                    {
                        cache.CostVisible = __instance.costElement.gameObject.activeSelf;
                        cache.HasCostVisibility = true;
                    }
                    if (!cache.HasRequirementVisibility)
                    {
                        cache.RequirementVisible = __instance.requirementTextElement.gameObject.activeSelf;
                        cache.HasRequirementVisibility = true;
                    }
                    if (cache.CostVisible)
                    {
                        cache.CostVisible = false;
                        __instance.costElement.gameObject.SetActive(false);
                    }
                    if (!cache.RequirementVisible)
                    {
                        cache.RequirementVisible = true;
                        __instance.requirementTextElement.gameObject.SetActive(true);
                    }
                    if (!cache.HasRequirementText)
                    {
                        cache.HasRequirementText = true;
                        __instance.requirementTextElement.text = "Has Requirements";
                    }
                }
            }
            bool flag3 = __instance.autoPurchaseList
                ? __instance.autoPurchaseList.HasEmptySpot()
                : (flag && __instance.currentCost.HasEnough() && ActionManager.CanLoadAction(item));
            __instance.button.interactable = flag3;
            if ((bool)__instance.nameElement)
            {
                __instance.nameElement.color = (!flag3)
                    ? GlobalVariables.GetSubColor()
                    : (disabled ? GlobalVariables.GetNegativeColor() : Color.white);
            }
            if ((bool)__instance.drainElement && __instance.observingDrain.IsUpdated())
            {
                __instance.drainElement.Setup(item.GetCurrentDrain());
            }
            if (__instance.effectChannel.IsUpdated("purchase"))
            {
                __instance.GetImageHighlight()?.FlashOnce();
            }
            if (__instance.effectChannel.IsUpdated("complete"))
            {
                __instance.GetImageHighlight()?.FlashOnce();
            }
            if (!SettingsManager.IsLightSensitiveMode() && item.GetEffectContainer().IsHighlighted())
            {
                __instance.GetImageHighlight()?.HighlightEffectTarget();
            }
            else
            {
                __instance.GetImageHighlight()?.FadeOutHighlight();
            }
            if ((bool)__instance.completionMask)
            {
                if (!cache.HasCompletionVisibility)
                {
                    cache.CompletionVisible = __instance.completionMask.gameObject.activeSelf;
                    cache.HasCompletionVisibility = true;
                }
                if (cache.CompletionVisible != flag2)
                {
                    cache.CompletionVisible = flag2;
                    __instance.completionMask.gameObject.SetActive(flag2);
                }
                __instance.completionMask.fillAmount = item.GetQueueTimeRatio();
            }
            if ((bool)__instance.completionImage)
            {
                __instance.completionImage.color = flag3 ? Color.white : new Color(1f, 1f, 1f, 0.5f);
            }
            if ((bool)__instance.enchantmentList && __instance.observingEnchantments.IsUpdated())
            {
                __instance.enchantmentList.Setup(__instance.GetEnchantments());
            }
            if ((bool)__instance.flagIcon)
            {
                __instance.flagIcon.SetShown(item.IsFlagged());
            }
            return false;
        }
    }
}
