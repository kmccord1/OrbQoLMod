using HarmonyLib;
using Stacked;

using OrbQoLMod.Helpers;

namespace OrbQoLMod.Patches
{
    using BigDouble = BreakEternity.BigDouble;

    internal static class HarvestElementListVariable_Helpers
    {
        public static BigDouble GetStacks(
            HarvestElementListVariable list, HarvestElementSO element)
        {
            if (list?.itemStack == null || element == null)
            {
                return BigDouble.Zero;
            }

            return StackSidecar_Helpers.GetItemQuantity(list.itemStack, element);
        }

        public static void RefreshInstances(
            HarvestElementListVariable list, HarvestElementSO element)
        {
            if (list == null || element == null)
            {
                return;
            }

            BigDouble stacks = GetStacks(list, element);
            if (stacks > 0)
            {
                element.AddInstances(list.GetGuid(), stacks);
            }
            else
            {
                element.RemoveInstances(list.GetGuid());
            }
        }

        public static bool AddInstance(
            HarvestElementListVariable list, HarvestElementSO element, BigDouble quantity)
        {
            if (list == null || element == null)
            {
                return false;
            }
            if (list.itemStack == null)
            {
                return false;
            }

            if (quantity > 0)
            {
                if (!list.Contains(element))
                {
                    if (!list.HasEmptySpot())
                    {
                        RefreshInstances(list, element);
                        return true;
                    }
                    list.Add(element);
                }

                StackedIdEntry<HarvestElementSO> entry =
                    list.itemStack.GetEntry(element) as StackedIdEntry<HarvestElementSO>;
                if (entry == null)
                {
                    list.itemStack.Add(element, 0);
                    entry = list.itemStack.GetEntry(element) as StackedIdEntry<HarvestElementSO>;
                }
                if (entry == null)
                {
                    return false;
                }

                StackSidecar_Helpers.AddEntryQuantity(entry, quantity);
                StackSidecar_Helpers.SetTotal(
                    list.itemStack, StackSidecar_Helpers.GetTotal(list.itemStack));
            }

            RefreshInstances(list, element);
            return true;
        }

        public static bool RemoveInstance(
            HarvestElementListVariable list, HarvestElementSO element, BigDouble quantity)
        {
            if (list == null || element == null)
            {
                return false;
            }
            if (list.itemStack == null)
            {
                return false;
            }

            StackedIdEntry<HarvestElementSO> entry =
                list.itemStack.GetEntry(element) as StackedIdEntry<HarvestElementSO>;
            if (entry != null && quantity > 0)
            {
                BigDouble remaining = BigDouble.Max(
                    StackSidecar_Helpers.GetEntryQuantity(entry) - quantity,
                    BigDouble.Zero);
                if (remaining > 0)
                {
                    StackSidecar_Helpers.SetEntryQuantity(entry, remaining);
                }
                else
                {
                    StackSidecar_Helpers.SetEntryQuantity(entry, BigDouble.Zero);
                    list.itemStack.Remove(element, int.MaxValue);
                    list.Remove(element);
                }
                StackSidecar_Helpers.SetTotal(
                    list.itemStack, StackSidecar_Helpers.GetTotal(list.itemStack));
            }

            RefreshInstances(list, element);
            return true;
        }
    }

    [HarmonyPatch(typeof(HarvestElementListVariable), nameof(HarvestElementListVariable.AddInstance))]
    internal static class HarvestElementListVariable_AddInstance
    {
        [HarmonyPrefix]
        private static bool Prefix(
            HarvestElementListVariable __instance,
            HarvestElementSO harvestElement,
            global::BigDouble quantity)
        {
            return !HarvestElementListVariable_Helpers.AddInstance(
                __instance, harvestElement, BigDoubleBridge.ToNew(quantity));
        }
    }

    [HarmonyPatch(typeof(HarvestElementListVariable), nameof(HarvestElementListVariable.RemoveInstance))]
    internal static class HarvestElementListVariable_RemoveInstance
    {
        [HarmonyPrefix]
        private static bool Prefix(
            HarvestElementListVariable __instance,
            HarvestElementSO harvestElement,
            global::BigDouble quantity)
        {
            return !HarvestElementListVariable_Helpers.RemoveInstance(
                __instance, harvestElement, BigDoubleBridge.ToNew(quantity));
        }
    }

    [HarmonyPatch(typeof(HarvestElementListVariable), nameof(HarvestElementListVariable.EngageAllInstances))]
    internal static class HarvestElementListVariable_EngageAllInstances
    {
        [HarmonyPrefix]
        private static bool Prefix(HarvestElementListVariable __instance)
        {
            foreach (HarvestElementSO element in __instance.ToList())
            {
                HarvestElementListVariable_Helpers.RefreshInstances(__instance, element);
            }
            return false;
        }
    }
}
