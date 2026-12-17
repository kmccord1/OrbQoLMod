using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Stacked;

namespace OrbQoLMod.Patches
{
    using BigDouble = BreakEternity.BigDouble;

    internal static class StackableListVariable_Helpers
    {
        public static BigDouble GetStacksBig(
            StackableListVariable<IActionable> list, IActionable item)
        {
            return list == null || list.itemStack == null
                ? BigDouble.Zero
                : QueueStack_Helpers.GetEntryQuantity(list.itemStack, item);
        }

        public static BigDouble GetTotalStacksBig(StackableListVariable<IActionable> list)
        {
            return list == null || list.itemStack == null
                ? BigDouble.Zero
                : QueueStack_Helpers.GetTotal(list.itemStack);
        }

        public static void StackBig(
            StackableListVariable<IActionable> list, IActionable item, BigDouble quantity)
        {
            if (list == null || item == null || quantity <= 0)
            {
                return;
            }
            if (!list.Contains(item))
            {
                if (!list.HasEmptySpot())
                {
                    return;
                }
                list.Add(item);
            }
            QueueStack_Helpers.AddBig(list.itemStack, item, quantity);
        }

        public static void UnstackBig(
            StackableListVariable<IActionable> list, IActionable item, BigDouble quantity)
        {
            if (list == null || item == null || quantity <= 0 || !list.Contains(item))
            {
                return;
            }
            QueueStack_Helpers.RemoveBig(list.itemStack, item, quantity);
            if (!list.itemStack.Contains(item))
            {
                list.Remove(item);
            }
        }
    }
}
