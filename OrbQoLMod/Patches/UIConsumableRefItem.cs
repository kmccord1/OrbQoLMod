using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

namespace OrbQoLMod.Patches
{
    using BigDouble = BreakEternity.BigDouble;

    // Original RenderContent writes the integer mirror (and sometimes a colored gained-since
    // suffix) before the old postfix replaced it with the sidecar BigDouble string. TMP
    // rebuilds for every changed assignment. Render the final string once and cache it.
    [HarmonyPatch(typeof(UIConsumableRefItem), nameof(UIConsumableRefItem.RenderContent))]
    internal static class UIConsumableRefItem_RenderContent
    {
        private sealed class TextCache
        {
            public bool HasQuantity;
            public BigDouble Quantity;
            public string QuantityText;
            public bool HasQueued;
            public BigDouble Queued;
            public string QueuedText;
            public bool HasCooldown;
            public global::BigDouble Cooldown;
            public string CooldownText;
        }

        private static readonly ConditionalWeakTable<UIConsumableRefItem, TextCache> TextCaches =
            new ConditionalWeakTable<UIConsumableRefItem, TextCache>();

        [HarmonyPrefix]
        private static bool Prefix(UIConsumableRefItem __instance)
        {
            ConsumableSO item = __instance.item;
            if (item == null)
            {
                return true;
            }

            TextCache cache = TextCaches.GetValue(__instance, static _ => new TextCache());
            __instance.refreshTooltip.Increment(Time.deltaTime);
            bool flag = true;
            if (__instance.observeUsageRules)
            {
                flag = !item.IsOnCooldown() && item.GetQuantity() > 0 && item.HasEnoughCost() && item.HasEnoughUsage();
            }
            else if (__instance.observeMovingRules)
            {
                flag = !item.IsOnCooldown() && !item.IsUsing() && !item.IsPreparing();
            }
            else if (__instance.observeDiscardRules)
            {
                flag = item.GetQuantity() > 0;
            }
            if ((bool)__instance.button)
            {
                __instance.button.interactable = flag;
            }
            if ((bool)__instance.iconElement)
            {
                __instance.iconElement.gameObject.SetActive(true);
                __instance.iconElement.sprite = item.GetIcon();
                __instance.iconElement.color = flag ? Color.white : new Color(1f, 1f, 1f, 0.5f);
            }
            if ((bool)__instance.additionalDisplayIcon && (bool)__instance.additionalDisplayIconContainer)
            {
                if ((bool)item.additionalDisplayObject)
                {
                    __instance.additionalDisplayIconContainer.gameObject.SetActive(true);
                    __instance.additionalDisplayIcon.sprite = item.additionalDisplayObject.GetIcon();
                    __instance.additionalDisplayIcon.color = flag
                        ? item.additionalDisplayObject.GetColor()
                        : Utils.SetAlpha(item.additionalDisplayObject.GetColor(), 0.5f);
                }
                else
                {
                    __instance.additionalDisplayIconContainer.gameObject.SetActive(false);
                }
            }
            if ((bool)__instance.quantityElement)
            {
                BigDouble quantity = ConsumableSO_Helpers.GetQuantity(item);
                if (!cache.HasQuantity || cache.Quantity != quantity)
                {
                    cache.HasQuantity = true;
                    cache.Quantity = quantity;
                    cache.QuantityText = Utils.BeautifyNumber(BigDoubleBridge.ToOld(quantity));
                }
                if (!ReferenceEquals(__instance.quantityElement.text, cache.QuantityText))
                {
                    __instance.quantityElement.text = cache.QuantityText;
                }
                if (!(quantity > 0))
                {
                    __instance.quantityElement.color = GlobalVariables.GetNegativeColor();
                }
                else
                {
                    BigDouble maximum = ConsumableSO_Helpers.GetMaximumCarryLoadBig(item);
                    __instance.quantityElement.color = maximum > 0 && quantity >= maximum
                        ? GlobalVariables.GetWarningColor()
                        : Color.white;
                }
            }
            if ((bool)__instance.backgroundElement && (bool)__instance.selectedList)
            {
                __instance.backgroundElement.sprite = __instance.selectedList.Contains(item)
                    ? __instance.selectedSprite
                    : __instance.baseBackgroundSprite;
            }
            if ((bool)__instance.nameElement)
            {
                __instance.nameElement.text = item.GetName();
            }
            if ((bool)__instance.typeElement)
            {
                __instance.typeElement.text = item.GetDisplayType();
            }
            if ((bool)__instance.cooldownImageElement)
            {
                if (item.IsQueued())
                {
                    __instance.cooldownImageElement.gameObject.SetActive(true);
                    __instance.cooldownImageElement.fillAmount = item.GetPrepTimeRatio();
                }
                else if (item.IsOnCooldown() && !__instance.ignoreCooldown)
                {
                    __instance.cooldownImageElement.gameObject.SetActive(true);
                    __instance.cooldownImageElement.fillAmount = (item.GetCurrentCooldown() / item.GetCurrentCooldownTime()).ToFloat();
                }
                else
                {
                    __instance.cooldownImageElement.gameObject.SetActive(false);
                }
            }
            if ((bool)__instance.cooldownTextElement)
            {
                BigDouble queued = ConsumableSO_Helpers.GetQueued(item);
                bool isQueued = item.IsQueued();
                if (queued > 0)
                {
                    if (!cache.HasQueued || cache.Queued != queued)
                    {
                        cache.HasQueued = true;
                        cache.Queued = queued;
                        cache.QueuedText = Utils.BeautifyNumber(BigDoubleBridge.ToOld(queued));
                    }
                    if (!ReferenceEquals(__instance.cooldownTextElement.text, cache.QueuedText))
                    {
                        __instance.cooldownTextElement.text = cache.QueuedText;
                    }
                }
                else if (isQueued)
                {
                    __instance.cooldownTextElement.text = Utils.BeautifyNumber(item.GetQueued());
                }
                else
                {
                    global::BigDouble cooldown = item.GetCurrentCooldown();
                    if (!cache.HasCooldown || cache.Cooldown != cooldown)
                    {
                        cache.HasCooldown = true;
                        cache.Cooldown = cooldown;
                        cache.CooldownText = Utils.BeautifyTime(cooldown);
                    }
                    if (!ReferenceEquals(__instance.cooldownTextElement.text, cache.CooldownText))
                    {
                        __instance.cooldownTextElement.text = cache.CooldownText;
                    }
                }
                __instance.cooldownTextElement.color = isQueued ? __instance.queuedTextColor : __instance.cooldownTextColor;
            }
            UIImageEffects imageHighlight = __instance.GetImageHighlight();
            if ((bool)imageHighlight)
            {
                if (__instance.effectObserver.IsUpdated("prep"))
                {
                    imageHighlight.FlashOnce();
                }
                if (__instance.effectObserver.IsUpdated("use"))
                {
                    imageHighlight.FlashOnce();
                }
                if (__instance.effectObserver.IsUpdated("offCd"))
                {
                    imageHighlight.FlashOnce().Shimmer();
                }
                if (__instance.effectObserver.IsUpdated("gain"))
                {
                    imageHighlight.FlashOnce().SetColor(GlobalVariables.GetPositiveColor());
                }
                if (item.IsUsing())
                {
                    imageHighlight.Glow();
                }
                else
                {
                    imageHighlight.RemoveGlow();
                }
                if (item.IsPreparing())
                {
                    imageHighlight.Outline();
                }
                else
                {
                    imageHighlight.RemoveOutline();
                }
            }
            if (__instance.logBookObserver.IsUpdated())
            {
                item.GetLogBook().ReadTo(__instance.iconElement.rectTransform, Vector2.up * 50f);
            }
            return false;
        }
    }

    [HarmonyPatch(typeof(UIConsumableRefItem), "GetQuantityColor")]
    internal static class UIConsumableRefItem_GetQuantityColor
    {
        [HarmonyPrefix]
        private static bool Prefix(UIConsumableRefItem __instance, ref Color __result)
        {
            if (__instance?.item == null)
            {
                return true;
            }

            BigDouble quantity = ConsumableSO_Helpers.GetQuantity(__instance.item);
            if (!(quantity > 0))
            {
                __result = GlobalVariables.GetNegativeColor();
                return false;
            }

            BigDouble maximum = ConsumableSO_Helpers.GetMaximumCarryLoadBig(__instance.item);
            __result = maximum > 0 && quantity >= maximum
                ? GlobalVariables.GetWarningColor()
                : Color.white;
            return false;
        }
    }
}
