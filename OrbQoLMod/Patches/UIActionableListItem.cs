using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

namespace OrbQoLMod.Patches
{
    using BigDouble = BreakEternity.BigDouble;

    [HarmonyPatch(typeof(UIActionableListItem), nameof(UIActionableListItem.RenderContent))]
    internal static class UIActionableListItem_RenderContent
    {
        private sealed class CapacityCache
        {
            public bool HasValue;
            public BigDouble Total;
            public BigDouble Max;
            public Color WarningColor;
            public string Text;
        }

        private static readonly ConditionalWeakTable<UIActionableListItem, CapacityCache> Caches =
            new ConditionalWeakTable<UIActionableListItem, CapacityCache>();

        [HarmonyPrefix]
        private static bool Prefix(UIActionableListItem __instance)
        {
            if (__instance == null || __instance.capacityText == null)
            {
                return true;
            }

            BigDouble total = ActionableListVariable_Helpers.GetTotal(__instance.item);
            BigDouble max = ActionableListVariable_Helpers.GetMaxQueued(__instance.item);
            CapacityCache cache = Caches.GetOrCreateValue(__instance);
            bool isBelowMax = total < max;
            Color warningColor = isBelowMax ? default : GlobalVariables.GetWarningColor();
            if (cache.HasValue && cache.Total.Equals(total) && cache.Max.Equals(max) &&
                (isBelowMax || cache.WarningColor == warningColor))
            {
                if (!ReferenceEquals(__instance.capacityText.text, cache.Text))
                {
                    __instance.capacityText.text = cache.Text;
                }
                return false;
            }

            string totalText = Utils.BeautifyNumber(BigDoubleBridge.ToOld(total));
            if (!isBelowMax)
            {
                totalText = Utils.Colorize(totalText, warningColor);
            }
            string fraction = Utils.FractionStr(
                totalText, Utils.BeautifyNumber(BigDoubleBridge.ToOld(max)));
            cache.Total = total;
            cache.Max = max;
            cache.WarningColor = warningColor;
            cache.Text = fraction;
            cache.HasValue = true;
            if (!ReferenceEquals(__instance.capacityText.text, fraction))
            {
                __instance.capacityText.text = fraction;
            }
            return false;
        }
    }
}
