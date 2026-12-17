using HarmonyLib;

namespace OrbQoLMod.Patches
{
    using BigDouble = BreakEternity.BigDouble;

    [HarmonyPatch(typeof(Inventory), nameof(Inventory.DiscardItemRef))]
    internal static class Inventory_DiscardItemRef
    {
        [HarmonyPrefix]
        private static bool Prefix(ConsumableSO consumableRef)
        {
            ConsumableSO_Helpers.RemoveWeakestBig(consumableRef, BigDouble.One);
            return false;
        }
    }
}
