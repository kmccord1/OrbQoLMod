using System;
using System.Collections.Generic;
using HarmonyLib;
using Newtonsoft.Json.Linq;

namespace OrbQoLMod.Patches
{
    using BigDouble = BreakEternity.BigDouble;

    internal static class QueueBatchTestHooks
    {
        public static bool UseVanilla;
    }

    internal static class ActionableListVariable_Helpers
    {
        public static BigDouble GetMaxQueued(ActionableListVariable list)
        {
            if (list == null || list.maxQueuedItems == null)
            {
                return int.MaxValue;
            }
            return BigDoubleBridge.ToNew(list.maxQueuedItems.value);
        }

        public static BigDouble GetTotal(ActionableListVariable list)
        {
            return list == null
                ? BigDouble.Zero
                : StackableListVariable_Helpers.GetTotalStacksBig(list);
        }

        public static BigDouble GetRemainingRoom(ActionableListVariable list)
        {
            return BigDouble.Max(GetMaxQueued(list) - GetTotal(list), BigDouble.Zero);
        }

        public static void LoadActionable(
            ActionableListVariable list, IActionable actionable, BigDouble times)
        {
            if (list == null || actionable == null || times <= 0)
            {
                return;
            }

            StackableListVariable_Helpers.StackBig(list, actionable, times);
            list.queueListVariable?.SetValue(list);
        }

        public static void UnloadActionable(
            ActionableListVariable list, IActionable actionable, BigDouble times)
        {
            if (list == null || actionable == null || times <= 0)
            {
                return;
            }

            StackableListVariable_Helpers.UnstackBig(list, actionable, times);
            list.queueListVariable?.SetValue(list);
        }

        public static BigDouble GetMaxCompletions(
            IActionable actionable, BigDouble stacks)
        {
            if (stacks <= 0)
            {
                return BigDouble.Zero;
            }

            if (actionable is StructureSO structure)
            {
                BigDouble bulk = Math.Max(1, Player.GetBulkDevelopment().AsInt());
                BigDouble queued = StructureSO_LevelHelpers.GetQueuedQuantity(structure);
                BigDouble needed = (queued / bulk).ceil();
                return BigDouble.Min(needed, stacks);
            }

            if (actionable is UpgradeSO upgrade)
            {
                return BigDouble.Min(
                    UpgradeSO_LevelHelpers.GetQueuedLevels(upgrade), stacks);
            }

            return stacks;
        }
    }

    [HarmonyPatch(typeof(ActionableListVariable), "Process")]
    internal static class ActionManager_Process
    {
        private const int MaxCompletionsPerSlot = 10000;

        [HarmonyPrefix]
        private static bool Prefix(ActionableListVariable __instance, float processTime)
        {
            if (QueueBatchTestHooks.UseVanilla)
            {
                return true;
            }

            ActionableListVariable list = __instance;
            if (list == null || processTime <= 0f)
            {
                return false;
            }

            int count = list.Count;
            if (count <= 0)
            {
                return false;
            }

            int parallel = count;
            if (list.queueListVariable != null)
            {
                parallel = Math.Max(
                    1, Math.Min(list.queueListVariable.GetMax(), count));
            }
            parallel = Math.Min(parallel, count);

            IActionable[] slots = new IActionable[parallel];
            for (int slot = 0; slot < parallel; slot++)
            {
                slots[slot] = list[slot];
            }

            bool changed = false;
            for (int slot = 0; slot < slots.Length; slot++)
            {
                IActionable actionable = slots[slot];
                if (actionable == null)
                {
                    continue;
                }

                BigDouble budget = BigDoubleBridge.ToNew(processTime);
                int guard = 0;
                while (budget > 0 && guard++ < MaxCompletionsPerSlot)
                {
                    BigDouble stacks = StackableListVariable_Helpers.GetStacksBig(
                        list, actionable);
                    if (stacks <= 0)
                    {
                        break;
                    }

                    BigDouble speed = BigDoubleBridge.ToNew(actionable.GetBuildSpeed().AsPercent());
                    if (!(speed > 0))
                    {
                        break;
                    }

                    BigDouble actionTime = BigDoubleBridge.ToNew(actionable.actionTime);
                    BigDouble perCompletion = actionTime / speed;
                    BigDouble maxCompletions = ActionableListVariable_Helpers.GetMaxCompletions(
                        actionable, stacks);
                    if (maxCompletions <= 0)
                    {
                        break;
                    }

                    BigDouble completions;
                    if (!(perCompletion > 0))
                    {
                        completions = maxCompletions;
                    }
                    else
                    {
                        BigDouble fit = (budget / perCompletion - 1e-9).floor();
                        if (fit < 1)
                        {
                            actionable.actionTime = BigDoubleBridge.ToOld(
                                actionTime - speed * budget);
                            budget = BigDouble.Zero;
                            break;
                        }

                        completions = BigDouble.Min(fit, maxCompletions);
                    }

                    if (completions <= 0)
                    {
                        break;
                    }

                    BigDouble consumed;
                    BigDouble actionsUsed;
                    if (actionable is StructureSO structure)
                    {
                        consumed = StructureSO_Helpers.CompleteBatchBig(
                            structure, completions, false);
                        BigDouble bulk = Math.Max(1, Player.GetBulkDevelopment().AsInt());
                        actionsUsed = (consumed / bulk).ceil();
                    }
                    else if (actionable is UpgradeSO upgrade)
                    {
                        consumed = UpgradeSO_QueueHelpers.CompleteBatchBig(
                            upgrade, completions);
                        actionsUsed = consumed;
                    }
                    else
                    {
                        actionable.CompleteAction();
                        consumed = BigDouble.One;
                        actionsUsed = BigDouble.One;
                    }

                    if (consumed <= 0)
                    {
                        break;
                    }

                    StackableListVariable_Helpers.UnstackBig(list, actionable, consumed);
                    changed = true;

                    BigDouble usedTime = perCompletion * actionsUsed;
                    budget = BigDouble.Max(budget - usedTime, BigDouble.Zero);
                }
            }

            if (changed && list.queueListVariable != null)
            {
                list.queueListVariable.SetValue(list);
            }

            return false;
        }
    }


    [HarmonyPatch(typeof(ActionableListVariable), nameof(ActionableListVariable.LoadActionable))]
    internal static class ActionableListVariable_LoadActionable
    {
        [HarmonyPrefix]
        private static bool Prefix(
            ActionableListVariable __instance, IActionable actionable, int times)
        {
            ActionableListVariable_Helpers.LoadActionable(__instance, actionable, times);
            return false;
        }
    }

    [HarmonyPatch(typeof(ActionableListVariable), nameof(ActionableListVariable.UnloadActionable))]
    internal static class ActionableListVariable_UnloadActionable
    {
        [HarmonyPrefix]
        private static bool Prefix(
            ActionableListVariable __instance, IActionable actionable, int times)
        {
            ActionableListVariable_Helpers.UnloadActionable(__instance, actionable, times);
            return false;
        }
    }

    [HarmonyPatch(typeof(ActionableListVariable), nameof(ActionableListVariable.HasRoom))]
    internal static class ActionableListVariable_HasRoom
    {
        [HarmonyPrefix]
        private static bool Prefix(ActionableListVariable __instance, ref bool __result)
        {
            __result = ActionableListVariable_Helpers.GetTotal(__instance)
                < ActionableListVariable_Helpers.GetMaxQueued(__instance);
            return false;
        }
    }

    [HarmonyPatch(typeof(ActionableListVariable), nameof(ActionableListVariable.GetRemainingRoom))]
    internal static class ActionableListVariable_GetRemainingRoom
    {
        [HarmonyPrefix]
        private static bool Prefix(ActionableListVariable __instance, ref int __result)
        {
            __result = ActionableListVariable_Helpers.GetRemainingRoom(__instance).ToInt();
            return false;
        }
    }
}
