using System;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

namespace OrbQoLMod.Patches
{
    using BigDouble = BreakEternity.BigDouble;

    [HarmonyPatch(typeof(UIPassiveAbilityItem), nameof(UIPassiveAbilityItem.RenderContent))]
    internal static class UIPassiveAbilityItem_RenderContent
    {
        private sealed class TextCache
        {
            public PassiveAbility Item;
            public bool HasToken;
            public int TokenValue;
            public string TokenText;
            public bool HasTime;
            public bool TimeExact;
            public int TimeMode;
            public long TimeBucket;
            public double TimeMag;
            public double TimeLayer;
            public double TimeSign;
            public string TimeText;
        }

        private static readonly ConditionalWeakTable<UIPassiveAbilityItem, TextCache> Caches = new();

        private static TextCache GetCache(UIPassiveAbilityItem instance, PassiveAbility item)
        {
            TextCache cache = Caches.GetValue(instance, static _ => new TextCache());
            if (!ReferenceEquals(cache.Item, item))
            {
                cache.Item = item;
                cache.HasToken = false;
                cache.TokenText = null;
                cache.HasTime = false;
                cache.TimeText = null;
            }
            return cache;
        }

        private static string GetTokenText(TextCache cache, int wholeTokens)
        {
            if (!cache.HasToken || cache.TokenValue != wholeTokens || cache.TokenText == null)
            {
                cache.TokenText = Utils.BeautifyNumber(wholeTokens);
                cache.TokenValue = wholeTokens;
                cache.HasToken = true;
            }
            return cache.TokenText;
        }

        private static string GetTimeText(TextCache cache, global::BigDouble oldValue)
        {
            BigDouble value = BigDoubleBridge.ToNew(oldValue);
            double sign = value.sign;
            bool negative = sign < 0;
            BigDouble absolute = negative ? BigDouble.Abs(value) : value;
            if (absolute < 8553600.0)
            {
                double seconds = absolute.toDouble();
                int mode;
                long bucket;
                if (seconds < 1.0)
                {
                    mode = 0;
                    bucket = (long)Math.Round(seconds * 10.0, MidpointRounding.AwayFromZero);
                }
                else if (seconds < 99.0)
                {
                    mode = 1;
                    bucket = (long)Math.Round(seconds, MidpointRounding.AwayFromZero);
                }
                else if (seconds < 5940.0)
                {
                    mode = 2;
                    bucket = (long)Math.Round(seconds / 60.0, MidpointRounding.AwayFromZero);
                }
                else if (seconds < 356400.0)
                {
                    mode = 3;
                    bucket = (long)Math.Round(seconds / 3600.0, MidpointRounding.AwayFromZero);
                }
                else
                {
                    mode = 4;
                    bucket = (long)Math.Round(seconds / 86400.0, MidpointRounding.AwayFromZero);
                }
                long key = negative ? -bucket - 1 : bucket;
                if (cache.HasTime && !cache.TimeExact && cache.TimeMode == mode && cache.TimeBucket == key)
                {
                    return cache.TimeText;
                }

                string text = Utils.BeautifyTime(oldValue);
                cache.HasTime = true;
                cache.TimeExact = false;
                cache.TimeMode = mode;
                cache.TimeBucket = key;
                cache.TimeText = text;
                return text;
            }

            double mag = absolute.mag;
            double layer = absolute.layer;
            if (cache.HasTime && cache.TimeExact
                && cache.TimeMag == mag && cache.TimeLayer == layer && cache.TimeSign == sign)
            {
                return cache.TimeText;
            }

            string exactText = Utils.BeautifyTime(oldValue);
            cache.HasTime = true;
            cache.TimeExact = true;
            cache.TimeMag = mag;
            cache.TimeLayer = layer;
            cache.TimeSign = sign;
            cache.TimeText = exactText;
            return exactText;
        }

        [HarmonyPrefix]
        private static bool Prefix(UIPassiveAbilityItem __instance)
        {
            PassiveAbility item = __instance.item;
            TextCache cache = GetCache(__instance, item);
            ScalingInfo scalingInfo = null;
            int wholeTokens = 0;
            bool hasWholeTokens = false;

            bool flag = item.IsActive();
            __instance.backgroundElement.sprite = flag ? __instance.activeBackgroundSprite : __instance.baseBackgroundSprite;
            __instance.iconElement.sprite = item.GetIcon();
            if (item.IsOnCooldown())
            {
                __instance.cooldownElement.gameObject.SetActive(true);
                __instance.cooldownText.gameObject.SetActive(true);
                scalingInfo = PassiveAbility_Helpers.GetScratchScalingInfo(item);
                global::BigDouble cooldown = item.reference.cooldown.GetValue(scalingInfo)
                    * item.reference.scalingMods.GetCooldown().AsPercent();
                __instance.cooldownElement.fillAmount = (item.GetCurrentCooldown() / cooldown).ToFloat();
                string cooldownText = GetTimeText(cache, item.GetCurrentCooldown());
                if (!ReferenceEquals(__instance.cooldownText.text, cooldownText))
                {
                    __instance.cooldownText.text = cooldownText;
                }
            }
            else if (item.HasTokenDuration())
            {
                scalingInfo = PassiveAbility_Helpers.GetScratchScalingInfo(item);
                wholeTokens = PassiveAbility_Helpers.GetWholeTokens(item, scalingInfo);
                hasWholeTokens = true;
                if (wholeTokens > 0)
                {
                    __instance.cooldownElement.gameObject.SetActive(true);
                    __instance.cooldownText.gameObject.SetActive(true);
                    global::BigDouble current = item.GetCurrentTokenDuration();
                    global::BigDouble duration = item.reference.tokenDuration.GetValue(scalingInfo);
                    __instance.cooldownElement.fillAmount = (current / duration).ToFloat();
                    string tokenText = GetTimeText(cache, current);
                    if (!ReferenceEquals(__instance.cooldownText.text, tokenText))
                    {
                        __instance.cooldownText.text = tokenText;
                    }
                }
                else
                {
                    __instance.cooldownElement.gameObject.SetActive(false);
                    __instance.cooldownText.gameObject.SetActive(false);
                }
            }
            else
            {
                __instance.cooldownElement.gameObject.SetActive(false);
                __instance.cooldownText.gameObject.SetActive(false);
            }

            if (item.tokens > 1)
            {
                if (!hasWholeTokens)
                {
                    if (scalingInfo == null)
                    {
                        scalingInfo = PassiveAbility_Helpers.GetScratchScalingInfo(item);
                    }
                    wholeTokens = PassiveAbility_Helpers.GetWholeTokens(item, scalingInfo);
                }
                __instance.stacksContainer.gameObject.SetActive(true);
                string stackText = GetTokenText(cache, wholeTokens);
                if (!ReferenceEquals(__instance.stackText.text, stackText))
                {
                    __instance.stackText.text = stackText;
                }
            }
            else
            {
                __instance.stacksContainer.gameObject.SetActive(false);
            }

            if ((bool)__instance.mutedElement)
            {
                __instance.mutedElement.gameObject.SetActive(item.IsMuted());
            }
            if ((bool)__instance.imageEffects && flag != __instance.wasActive)
            {
                if (flag)
                {
                    __instance.imageEffects.SetColor(Color.blue).FlashOnce();
                }
                if (!flag)
                {
                    __instance.imageEffects.SetColor(Color.white).FlashOnce();
                }
            }
            __instance.wasActive = flag;
            if (__instance.logObserver.IsUpdated())
            {
                item.GetLogBook().ReadTo(__instance.iconElement.rectTransform, Vector2.up * 50f);
            }
            return false;
        }
    }
}
