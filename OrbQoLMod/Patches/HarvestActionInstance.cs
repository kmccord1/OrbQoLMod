using System;
using System.Runtime.CompilerServices;
using HarmonyLib;

namespace OrbQoLMod.Patches
{
    using BigDouble = BreakEternity.BigDouble;

    internal static class HarvestActionInstance_Helpers
    {
        private sealed class Box
        {
            public BigDouble Value;
        }

        private static readonly ConditionalWeakTable<HarvestActionInstance, Box> Instances = new();

        public static BigDouble Get(HarvestActionInstance instance)
        {
            if (instance == null)
            {
                return BigDouble.Zero;
            }

            Box box = Instances.GetValue(
                instance, static i => new Box { Value = i.instances });
            return box.Value;
        }

        public static void Set(HarvestActionInstance instance, BigDouble value)
        {
            if (instance == null)
            {
                return;
            }

            if (BigDouble.IsNaN(value) || value < 0)
            {
                value = BigDouble.Zero;
            }

            BigDouble max = GetMaximum(instance);
            if (value > max)
            {
                value = max;
            }

            Box box = Instances.GetValue(instance, static _ => new Box());
            box.Value = value;
            instance.instances = Saturate(value);
        }

        public static BigDouble GetMaximum(HarvestActionInstance instance)
        {
            BigDouble level = HarvestElementSO_LevelHelpers.GetMasteryLevel(
                instance?.elementReference);
            return BigDouble.Max(level + BigDouble.One, BigDouble.One);
        }

        public static int Saturate(BigDouble value)
        {
            if (BigDouble.IsNaN(value) || value <= 0)
            {
                return 0;
            }
            return value > int.MaxValue ? int.MaxValue : value.ToInt();
        }

        public static void AddInstance(
            HarvestActionInstanceListVariable list,
            HarvestActionInstance reference,
            BigDouble count)
        {
            if (list == null || reference == null || !(count > 0))
            {
                return;
            }

            HarvestActionInstance existing = list.Find(
                candidate => candidate != null && candidate.IsSameRef(reference));
            if (existing != null)
            {
                BigDouble next = Get(existing) + count;
                Set(existing, next);
                if (Get(existing) > 0)
                {
                    existing.Engage();
                }
                return;
            }

            if (!list.HasEmptySpot())
            {
                return;
            }

            HarvestActionInstance instance = new HarvestActionInstance(
                reference.GetElement(), reference.GetAction());
            list.Add(instance);
            instance.Initialize();
            Set(instance, count);
            if (Get(instance) > 0)
            {
                instance.Engage();
            }
        }

        public static void RemoveInstance(
            HarvestActionInstanceListVariable list,
            HarvestActionInstance reference,
            BigDouble count)
        {
            if (list == null || reference == null || !(count > 0))
            {
                return;
            }

            HarvestActionInstance existing = list.Find(
                candidate => candidate != null && candidate.IsSameRef(reference));
            if (existing == null)
            {
                return;
            }

            BigDouble next = BigDouble.Max(Get(existing) - count, BigDouble.Zero);
            Set(existing, next);
            if (Get(existing) > 0)
            {
                existing.Engage();
                return;
            }

            existing.Disengage();
            list.Remove(existing);
        }
    }

    [HarmonyPatch(typeof(HarvestActionInstance), nameof(HarvestActionInstance.Initialize))]
    internal static class HarvestActionInstance_Initialize
    {
        [HarmonyPostfix]
        private static void Postfix(HarvestActionInstance __instance)
        {
            HarvestActionInstance_Helpers.Set(
                __instance, HarvestActionInstance_Helpers.Get(__instance));
        }
    }

    [HarmonyPatch(typeof(HarvestActionInstance), nameof(HarvestActionInstance.ChangeInstance))]
    internal static class HarvestActionInstance_ChangeInstance
    {
        [HarmonyPrefix]
        private static bool Prefix(HarvestActionInstance __instance, int change)
        {
            BigDouble current = HarvestActionInstance_Helpers.Get(__instance);
            BigDouble next = BigDouble.Max(current + change, BigDouble.Zero);
            next = BigDouble.Min(
                next, HarvestActionInstance_Helpers.GetMaximum(__instance));
            HarvestActionInstance_Helpers.Set(__instance, next);

            if (next > 0)
            {
                __instance.Engage();
            }
            else
            {
                __instance.Disengage();
            }
            return false;
        }
    }

    [HarmonyPatch(
        typeof(HarvestActionInstance),
        nameof(HarvestActionInstance.GetMaximumInstances))]
    internal static class HarvestActionInstance_GetMaximumInstances
    {
        [HarmonyPrefix]
        private static bool Prefix(HarvestActionInstance __instance, ref int __result)
        {
            __result = HarvestActionInstance_Helpers.Saturate(
                HarvestActionInstance_Helpers.GetMaximum(__instance));
            return false;
        }
    }
}
