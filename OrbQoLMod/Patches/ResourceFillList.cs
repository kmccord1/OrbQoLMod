using HarmonyLib;

namespace OrbQoLMod.Patches
{
    using BigDouble = BreakEternity.BigDouble;

    [HarmonyPatch(typeof(ResourceFillList.ResourceFillEntry), nameof(ResourceFillList.ResourceFillEntry.IncrementDrain))]
    internal static class ResourceFillEntry_IncrementDrain
    {
        [HarmonyPrefix]
        private static void Prefix(ResourceFillList.ResourceFillEntry __instance, out BigDouble __state)
        {
            __state = __instance.GetQuantity();
        }

        [HarmonyPostfix]
        private static void Postfix(ResourceFillList.ResourceFillEntry __instance, BigDouble __state, float deltaTime)
        {
            if (!__instance.isDraining || __instance.IsFilled())
            {
                return;
            }

            BigDouble capacity = __instance.GetCapacity();
            BigDouble quantity = __instance.GetQuantity();
            if (capacity <= 0 || quantity < 0)
            {
                return;
            }

            ResourceDrain drain = __instance.resourceDrain;
            BigDouble step = drain == null
                ? BigDouble.Zero
                : BigDoubleBridge.ToNew(__instance.drainAmount) * BigDoubleBridge.ToNew(drain.GetRatio()) * deltaTime;

            bool lostPrecision = step > 0 && quantity + step == quantity;
            bool underflow = step <= 0 && __instance.resource != null && __instance.resource.HasAmount(__instance.GetRemaining());
            bool noProgress = BigDoubleBridge.ToNew(__instance.GetQuantity()) == __state
                && drain != null
                && BigDoubleBridge.ToNew(drain.GetRatio()) > 0
                && __instance.resource != null
                && __instance.resource.HasAmount(__instance.GetRemaining());

            if (lostPrecision || underflow || noProgress)
            {
                __instance.rawQuantity = capacity;
                __instance.PauseDrain(paused: true);
            }
        }
    }
}




