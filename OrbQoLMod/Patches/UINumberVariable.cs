using System.Runtime.CompilerServices;
using HarmonyLib;

namespace OrbQoLMod.Patches
{
    using BigDouble = BreakEternity.BigDouble;

    [HarmonyPatch(typeof(UINumberVariable), nameof(UINumberVariable.RenderContent))]
    internal static class UINumberVariable_RenderContent
    {
        private sealed class TextCache
        {
            public bool HasValue;
            public BigDouble Value;
            public bool IsTime;
            public bool IsTimeAccurate;
            public bool IsPercent;
            public string Name;
            public string NameText;
            public string ValueText;
        }

        private static readonly ConditionalWeakTable<UINumberVariable, TextCache> Caches = new();

        [HarmonyPrefix]
        private static bool Prefix(UINumberVariable __instance)
        {
            UINumberVariable item = __instance;
            if (item.iconElement && item.iconVisible)
            {
                if (item.item.GetIcon())
                {
                    item.iconElement.gameObject.SetActive(value: true);
                    item.iconElement.sprite = item.item.GetIcon();
                    item.iconElement.color = item.item.GetColor();
                }
                else
                {
                    item.iconElement.gameObject.SetActive(value: false);
                }
            }

            TextCache cache = Caches.GetOrCreateValue(item);
            if (item.textElement)
            {
                string name = item.item.GetName();
                if (!ReferenceEquals(name, cache.Name))
                {
                    cache.Name = name;
                    cache.NameText = name + ":";
                }
                if (!ReferenceEquals(item.textElement.text, cache.NameText))
                {
                    item.textElement.text = cache.NameText;
                }
                item.textElement.color = item.item.GetColor();
            }

            if (item.valueElement)
            {
                BigDouble value = BigDoubleBridge.ToNew(item.item.value.GetValue());
                bool isTime = item.item.isTimeVariable;
                bool isTimeAccurate = item.item.isTimeAccurateVariable;
                bool isPercent = item.item.isPercentVariable;
                if (!cache.HasValue
                    || !cache.Value.Equals(value)
                    || cache.IsTime != isTime
                    || cache.IsTimeAccurate != isTimeAccurate
                    || cache.IsPercent != isPercent)
                {
                    global::BigDouble legacy = BigDoubleBridge.ToOld(value);
                    string text;
                    if (isTime)
                    {
                        text = isTimeAccurate
                            ? Utils.BeautifyTimeUltraPrecise(legacy)
                            : Utils.BeautifyTimeAccurate(legacy);
                    }
                    else if (isPercent)
                    {
                        text = Utils.BeautifyPercent(legacy);
                    }
                    else
                    {
                        text = Utils.BeautifyNumber(legacy);
                    }
                    cache.HasValue = true;
                    cache.Value = value;
                    cache.IsTime = isTime;
                    cache.IsTimeAccurate = isTimeAccurate;
                    cache.IsPercent = isPercent;
                    cache.ValueText = text;
                }
                if (!ReferenceEquals(item.valueElement.text, cache.ValueText))
                {
                    item.valueElement.text = cache.ValueText;
                }
            }
            return false;
        }
    }
}
