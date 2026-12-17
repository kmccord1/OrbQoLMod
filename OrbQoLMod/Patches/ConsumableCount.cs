using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using HarmonyLib;

namespace OrbQoLMod.Patches
{
    using BigDouble = BreakEternity.BigDouble;

    internal static class ConsumableCount_Helpers
    {
        private sealed class Box
        {
            public BigDouble Quantity;
            public BigDouble Free;
            public int QuantityMirror;
            public int FreeMirror;
            public bool Initialized;
        }

        private static readonly ConditionalWeakTable<ConsumableCount, Box> Counts = new();

        private static Box GetBox(ConsumableCount count)
        {
            Box box = Counts.GetValue(count, static c => new Box
            {
                Quantity = c.qa,
                Free = c.fr,
                QuantityMirror = c.qa,
                FreeMirror = c.fr,
                Initialized = true
            });

            if (!box.Initialized)
            {
                box.Quantity = count.qa;
                box.Free = count.fr;
                box.QuantityMirror = count.qa;
                box.FreeMirror = count.fr;
                box.Initialized = true;
            }
            else
            {
                if (count.qa != box.QuantityMirror)
                {
                    box.Quantity = count.qa;
                    box.QuantityMirror = count.qa;
                }
                if (count.fr != box.FreeMirror)
                {
                    box.Free = count.fr;
                    box.FreeMirror = count.fr;
                }
            }
            return box;
        }

        public static BigDouble GetQuantity(ConsumableCount count)
        {
            return count == null ? BigDouble.Zero : GetBox(count).Quantity;
        }

        public static void SetQuantityRaw(ConsumableCount count, BigDouble value)
        {
            if (count == null)
            {
                return;
            }

            if (BigDouble.IsNaN(value))
            {
                value = BigDouble.Zero;
            }
            value = BigDouble.Max(value, BigDouble.Zero).floor();
            Box box = GetBox(count);
            box.Quantity = value;
            count.qa = value.ToInt();
            box.QuantityMirror = count.qa;
        }

        public static void AddQuantity(ConsumableCount count, BigDouble amount)
        {
            SetQuantityRaw(count, GetQuantity(count) + amount);
        }

        public static BigDouble GetFree(ConsumableCount count)
        {
            return count == null ? BigDouble.Zero : GetBox(count).Free;
        }

        public static void SetFreeRaw(ConsumableCount count, BigDouble value)
        {
            if (count == null)
            {
                return;
            }

            value = BigDouble.Max(value, BigDouble.Zero).floor();
            Box box = GetBox(count);
            box.Free = value;
            count.fr = value.ToInt();
            box.FreeMirror = count.fr;
        }

        public static void Decrement(ConsumableCount count)
        {
            SetQuantityRaw(count, GetQuantity(count) - BigDouble.One);
            SetFreeRaw(count, GetFree(count) - BigDouble.One);
        }
    }

    [HarmonyPatch(typeof(ConsumableCount), nameof(ConsumableCount.GetQuantity))]
    internal static class ConsumableCount_GetQuantity
    {
        [HarmonyPrefix]
        private static bool Prefix(ConsumableCount __instance, ref int __result)
        {
            __result = ConsumableCount_Helpers.GetQuantity(__instance).ToInt();
            return false;
        }
    }

    [HarmonyPatch(typeof(ConsumableCount), nameof(ConsumableCount.SetQuantity))]
    internal static class ConsumableCount_SetQuantity
    {
        [HarmonyPrefix]
        private static bool Prefix(ConsumableCount __instance, int quantity)
        {
            ConsumableCount_Helpers.SetQuantityRaw(__instance, quantity);
            return false;
        }
    }

    [HarmonyPatch(typeof(ConsumableCount), nameof(ConsumableCount.AddQuantity))]
    internal static class ConsumableCount_AddQuantity
    {
        [HarmonyPrefix]
        private static bool Prefix(ConsumableCount __instance, int quantity)
        {
            ConsumableCount_Helpers.AddQuantity(__instance, quantity);
            return false;
        }
    }

    [HarmonyPatch(typeof(ConsumableCount), nameof(ConsumableCount.DecrementQuantity))]
    internal static class ConsumableCount_DecrementQuantity
    {
        [HarmonyPrefix]
        private static bool Prefix(ConsumableCount __instance)
        {
            ConsumableCount_Helpers.Decrement(__instance);
            return false;
        }
    }

    [HarmonyPatch(typeof(ConsumableCount), nameof(ConsumableCount.AddFreeAmount))]
    internal static class ConsumableCount_AddFreeAmount
    {
        [HarmonyPrefix]
        private static bool Prefix(ConsumableCount __instance, int quantity, ref ConsumableCount __result)
        {
            ConsumableCount_Helpers.SetFreeRaw(
                __instance,
                ConsumableCount_Helpers.GetFree(__instance) + quantity);
            __result = __instance;
            return false;
        }
    }

    [HarmonyPatch(typeof(ConsumableCount), nameof(ConsumableCount.SetFreeAmount))]
    internal static class ConsumableCount_SetFreeAmount
    {
        [HarmonyPrefix]
        private static bool Prefix(ConsumableCount __instance, int quantity, ref ConsumableCount __result)
        {
            ConsumableCount_Helpers.SetFreeRaw(__instance, quantity);
            __result = __instance;
            return false;
        }
    }

    [HarmonyPatch(typeof(ConsumableCount), nameof(ConsumableCount.HasFree))]
    internal static class ConsumableCount_HasFree
    {
        [HarmonyPrefix]
        private static bool Prefix(ConsumableCount __instance, ref bool __result)
        {
            __result = ConsumableCount_Helpers.GetFree(__instance) > 0;
            return false;
        }
    }
}
