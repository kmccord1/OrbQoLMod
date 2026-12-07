using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

namespace OrbQoLMod.Patches
{
    [HarmonyPatch(typeof(UICraftingRecipe), "RenderResourceCost")]
    internal static class UICraftingRecipe_RenderResourceCost
    {
        private sealed class CostCache
        {
            public float NextUpdate;
        }

        private static readonly ConditionalWeakTable<UICraftingRecipe, CostCache> Caches = new();

        [HarmonyPrefix]
        private static bool Prefix(UICraftingRecipe __instance)
        {
            if (!__instance.item.useQuantityAsLevel)
            {
                return true;
            }

            int intQuantity = __instance.GetIntQuantity();
            bool quantityChanged = intQuantity != __instance.renderedQuantity;
            CostCache cache = Caches.GetValue(
                __instance, static _ => new CostCache());
            float now = Time.realtimeSinceStartup;
            if (!quantityChanged && now < cache.NextUpdate)
            {
                return false;
            }
            if (!quantityChanged && !__instance.costObserver.IsUpdated())
            {
                return false;
            }
            cache.NextUpdate = now + 0.2f;

            __instance.renderedQuantity = intQuantity;
            __instance.purchaseQuantity = BigDouble.Max(
                1,
                CraftingRecipeSO_Helpers.GetPurchaseQuantityCached(
                    __instance.item, intQuantity));
            __instance.currentCost = __instance.item.GetTotalCost(
                intQuantity, __instance.purchaseQuantity);
            __instance.costElement.Setup(__instance.currentCost);
            return false;
        }
    }
}
