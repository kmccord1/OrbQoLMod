using System;
using System.Runtime.CompilerServices;
using HarmonyLib;

namespace OrbQoLMod.Patches
{
    using BigDouble = BreakEternity.BigDouble;

    internal static class PlotNodeActionInstance_Helpers
    {
        public const int MaxDurations = 10000;
        public const int MaxCompletionsPerFrame = 1024;

        private sealed class Box
        {
            public BigDouble Quantity;
            public BigDouble Echo;
        }

        private static readonly ConditionalWeakTable<PlotNodeActionInstance, Box> Quantities = new();

        private static BigDouble Clamp(BigDouble value)
        {
            if (BigDouble.IsNaN(value))
            {
                return BigDouble.Zero;
            }

            return value < 0 ? BigDouble.Zero : value;
        }

        private static Box GetBox(PlotNodeActionInstance instance)
        {
            return Quantities.GetValue(
                instance,
                static i => new Box
                {
                    Quantity = i.quantity <= 0 ? BigDouble.Zero : i.quantity,
                    Echo = i.echoQuan <= 0 ? BigDouble.Zero : i.echoQuan,
                });
        }

        public static BigDouble GetQuantity(PlotNodeActionInstance instance)
        {
            return instance == null ? BigDouble.Zero : GetBox(instance).Quantity;
        }

        public static BigDouble GetEchoQuantity(PlotNodeActionInstance instance)
        {
            return instance == null ? BigDouble.Zero : GetBox(instance).Echo;
        }

        public static BigDouble GetActualQuantity(PlotNodeActionInstance instance)
        {
            return instance == null
                ? BigDouble.Zero
                : BigDoubleMath.SubtractOrKeep(GetQuantity(instance), GetEchoQuantity(instance));
        }

        public static bool HasEnoughForOneInstance(PlotNodeActionInstance instance)
        {
            if (instance == null)
            {
                return false;
            }

            if (instance.reference.elementCost <= 0)
            {
                return true;
            }

            BigDouble available = instance.UseAnyStateForCost()
                ? PlotNodeSO_QuantityHelpers.GetRemainingTotalQuantity(instance.plotNode)
                : PlotNodeSO_QuantityHelpers.GetRemainingQuantity(instance.plotNode);
            return available >= instance.GetElementCost();
        }

        public static BigDouble GetMaximumRemInstancesBig(
            PlotNodeActionInstance instance)
        {
            if (instance == null)
            {
                return BigDouble.Zero;
            }

            if (instance.reference.elementCost <= 0)
            {
                return instance.GetMaximumInstances();
            }

            BigDouble available = instance.UseAnyStateForCost()
                ? PlotNodeSO_QuantityHelpers.GetRemainingTotalQuantity(instance.plotNode)
                : PlotNodeSO_QuantityHelpers.GetRemainingQuantity(instance.plotNode);
            if (!(available > 0))
            {
                return BigDouble.Zero;
            }
            return (available / instance.GetElementCost()).floor();
        }

        public static void AddInstance(
            PlotNodeActionInstanceListVariable list,
            PlotNodeActionInstance reference,
            BigDouble count)
        {
            if (list == null || reference == null || !(count > 0))
            {
                return;
            }

            PlotNodeActionInstance existing = list.Find(
                candidate => candidate != null && candidate.IsSameRef(reference));
            if (existing != null && !existing.IsEmpty())
            {
                SetQuantity(existing, GetQuantity(existing) + count);
                return;
            }

            if (!list.HasEmptySpot())
            {
                return;
            }

            PlotNodeActionInstance instance = new PlotNodeActionInstance(
                reference.GetElement(), reference.GetAction());
            list.Add(instance);
            instance.Initialize();
            SetQuantity(instance, count);
        }

        public static void RemoveInstance(
            PlotNodeActionInstanceListVariable list,
            PlotNodeActionInstance reference,
            BigDouble count)
        {
            if (list == null || reference == null || !(count > 0))
            {
                return;
            }

            PlotNodeActionInstance existing = list.Find(
                candidate => candidate != null && candidate.IsSameRef(reference));
            if (existing == null || existing.IsEmpty())
            {
                return;
            }

            BigDouble next = BigDouble.Max(
                GetQuantity(existing) - count, BigDouble.Zero);
            SetQuantity(existing, next);
        }

        public static void SetQuantity(PlotNodeActionInstance instance, BigDouble amount)
        {
            if (instance == null)
            {
                return;
            }

            Box box = GetBox(instance);
            BigDouble before = box.Quantity;
            BigDouble value = Clamp(amount);
            box.Quantity = value;
            int mirror = value.ToInt();
            if (mirror != instance.quantity)
            {
                instance.SubmitNewQuantity(mirror);
                return;
            }

            if (before == value)
            {
                return;
            }

            instance.SubmitQuantityUsage();
            instance.effectChannel?.Update("instance");
            if (instance.IsExpired())
            {
                instance.Disengage();
                return;
            }

            if (instance.NeedsToConfigureInstances())
            {
                instance.ConfigureInstances();
            }
            if (!instance.IsEngaged())
            {
                instance.Engage();
            }
            else
            {
                instance.Reengage();
            }
        }

        public static void SyncFromSave(
            PlotNodeActionInstance instance,
            bool hasQuantity, BigDouble quantity,
            bool hasEcho, BigDouble echo)
        {
            if (instance == null)
            {
                return;
            }

            Box box = GetBox(instance);
            if (hasQuantity)
            {
                box.Quantity = Clamp(quantity);
                instance.quantity = box.Quantity.ToInt();
            }
            if (hasEcho)
            {
                box.Echo = Clamp(echo);
                instance.echoQuan = box.Echo.ToInt();
            }
        }

        public static void SyncFromFields(PlotNodeActionInstance instance)
        {
            if (instance == null)
            {
                return;
            }

            Box box = GetBox(instance);
            box.Quantity = instance.quantity <= 0 ? BigDouble.Zero : instance.quantity;
            box.Echo = instance.echoQuan <= 0 ? BigDouble.Zero : instance.echoQuan;
        }

        public static void SetMirrorValues(
            PlotNodeActionInstance instance, BigDouble quantity, BigDouble echo)
        {
            if (instance == null)
            {
                return;
            }

            Box box = GetBox(instance);
            box.Quantity = Clamp(quantity);
            box.Echo = Clamp(echo);
            instance.quantity = box.Quantity.ToInt();
            instance.echoQuan = box.Echo.ToInt();
        }

        public static void AddAnotherInstance(PlotNodeActionInstance instance, int times)
        {
            if (instance == null || times <= 0)
            {
                return;
            }

            if (instance.IsParallelAction())
            {
                int room = System.Math.Max(0, MaxDurations - instance.durations.Count);
                int add = System.Math.Min(times, room);
                if (add <= 0)
                {
                    return;
                }

                global::BigDouble next = instance.GetNextInstanceTime();
                for (int i = 0; i < add; i++)
                {
                    instance.durations.Add(new PlotNodeActionInstance.ActionDuration(next));
                }
                return;
            }

            if (instance.durations.Count > 0)
            {
                instance.durations[0].ResetTo(instance.GetNextInstanceTime());
            }
        }

        public static BigDouble DetectEcho(PlotNodeActionInstance instance)
        {
            if (instance == null || instance.GetAction().isGrowingAction
                || GetEchoQuantity(instance) > 0)
            {
                return BigDouble.Zero;
            }

            int refund = instance.GetRefundRatingReport().GenerateNumFires();
            if (refund <= 0)
            {
                return BigDouble.Zero;
            }

            Box box = GetBox(instance);
            box.Echo += refund;
            box.Quantity += refund;
            instance.quantity = box.Quantity.ToInt();
            instance.echoQuan = box.Echo.ToInt();
            AddAnotherInstance(instance, refund);
            instance.logBook.Add(("Refunded!", GlobalVariables.GetSubColor()));
            return refund;
        }

        public static int SaturatingProduct(int left, int right)
        {
            long product = (long)left * right;
            if (product > int.MaxValue)
            {
                return int.MaxValue;
            }
            if (product < 0)
            {
                return 0;
            }
            return (int)product;
        }
    }

    [HarmonyPatch(typeof(PlotNodeActionInstance), nameof(PlotNodeActionInstance.SetQuantity))]
    internal static class PlotNodeActionInstance_SetQuantity
    {
        [HarmonyPrefix]
        private static bool Prefix(PlotNodeActionInstance __instance, int amount)
        {
            if (__instance.plotNode != null
                && (__instance.isAutoAction
                    || __instance.plotNode.autoActionInstance == __instance))
            {
                PlotNodeActionInstance_Helpers.SetQuantity(
                    __instance,
                    PlotNodeSO_QuantityHelpers.GetQuantity(
                        __instance.plotNode, PlotNodeSO.PlotNodePhases.Idle));
                return false;
            }

            return true;
        }
    }

    [HarmonyPatch(typeof(PlotNodeActionInstance), "SubmitNewQuantity")]
    internal static class PlotNodeActionInstance_SubmitNewQuantity
    {
        [HarmonyPostfix]
        private static void Postfix(PlotNodeActionInstance __instance)
        {
            if (!__instance.isAutoAction)
            {
                PlotNodeActionInstance_Helpers.SyncFromFields(__instance);
            }
        }
    }

    [HarmonyPatch(typeof(PlotNodeActionInstance), nameof(PlotNodeActionInstance.ConfigureInstances))]
    internal static class PlotNodeActionInstance_ConfigureInstances
    {
        [HarmonyPrefix]
        private static bool Prefix(PlotNodeActionInstance __instance)
        {
            BigDouble quantity = PlotNodeActionInstance_Helpers.GetQuantity(__instance);
            int target = TimerList_Helpers.SaturateQuantity(quantity);
            System.Collections.Generic.List<PlotNodeActionInstance.ActionDuration> durations =
                __instance.durations;

            if (__instance.IsParallelAction())
            {
                int cap = System.Math.Min(target, PlotNodeActionInstance_Helpers.MaxDurations);
                if (durations.Count < cap)
                {
                    global::BigDouble next = __instance.GetNextInstanceTime();
                    for (int i = durations.Count; i < cap; i++)
                    {
                        durations.Add(new PlotNodeActionInstance.ActionDuration(next));
                    }
                }
                else if (durations.Count > cap)
                {
                    durations.RemoveRange(cap, durations.Count - cap);
                }
                return false;
            }

            if (durations.Count == 0)
            {
                durations.Add(new PlotNodeActionInstance.ActionDuration(
                    __instance.GetNextInstanceTime()));
            }
            else if (durations[0].IsExpired())
            {
                durations[0].ResetTo(__instance.GetNextInstanceTime());
            }
            if (durations.Count > 1)
            {
                durations.RemoveRange(1, durations.Count - 1);
            }
            return false;
        }
    }

    [HarmonyPatch(typeof(PlotNodeActionInstance), "AddAnotherInstance")]
    internal static class PlotNodeActionInstance_AddAnotherInstance
    {
        [HarmonyPrefix]
        private static bool Prefix(PlotNodeActionInstance __instance, int times)
        {
            PlotNodeActionInstance_Helpers.AddAnotherInstance(__instance, times);
            return false;
        }
    }

    [HarmonyPatch(typeof(PlotNodeActionInstance), "DetectEcho")]
    internal static class PlotNodeActionInstance_DetectEcho
    {
        [HarmonyPrefix]
        private static bool Prefix(PlotNodeActionInstance __instance)
        {
            PlotNodeActionInstance_Helpers.DetectEcho(__instance);
            return false;
        }
    }

    [HarmonyPatch(typeof(PlotNodeActionInstance), "DecrementTime")]
    internal static class PlotNodeActionInstance_DecrementTime
    {
        [HarmonyPrefix]
        private static bool Prefix(PlotNodeActionInstance __instance, float deltaTime)
        {
            BigDouble speed = (BigDouble)deltaTime * BigDoubleBridge.ToNew(
                __instance.GetIncrementSpeedPercent());
            int completed = 0;
            int spent = 0;
            BigDouble quantity = PlotNodeActionInstance_Helpers.GetQuantity(__instance);
            BigDouble echo = PlotNodeActionInstance_Helpers.GetEchoQuantity(__instance);
            System.Collections.Generic.List<PlotNodeActionInstance.ActionDuration> durations =
                __instance.durations;

            if (__instance.IsParallelAction())
            {
                for (int i = durations.Count - 1; i >= 0; i--)
                {
                    durations[i].IncrementTime(BigDoubleBridge.ToOld(speed));
                    if (!durations[i].IsExpired())
                    {
                        continue;
                    }

                    quantity = BigDoubleMath.SubtractOrKeep(quantity, 1);
                    completed++;
                    if (echo > 0)
                    {
                        echo = BigDoubleMath.SubtractOrKeep(echo, 1);
                    }
                    else
                    {
                        spent++;
                        BigDouble refund =
                            PlotNodeActionInstance_Helpers.DetectEcho(__instance);
                        echo += refund;
                        quantity += refund;
                    }
                    durations.RemoveAt(i);
                    if (completed >= PlotNodeActionInstance_Helpers.MaxCompletionsPerFrame)
                    {
                        break;
                    }
                }
            }
            else
            {
                __instance.IncrementGrowth(BigDoubleBridge.ToOld(speed));
                int guard = 0;
                while (speed > 0 && quantity > 0
                    && guard++ < PlotNodeActionInstance_Helpers.MaxCompletionsPerFrame)
                {
                    if (durations.Count == 0)
                    {
                        break;
                    }

                    speed = BigDoubleBridge.ToNew(
                        durations[0].IncrementTime(BigDoubleBridge.ToOld(speed)));
                    if (!durations[0].IsExpired())
                    {
                        continue;
                    }

                    quantity = BigDoubleMath.SubtractOrKeep(quantity, 1);
                    completed++;
                    if (echo > 0)
                    {
                        echo = BigDoubleMath.SubtractOrKeep(echo, 1);
                    }
                    else
                    {
                        spent++;
                        BigDouble refund =
                            PlotNodeActionInstance_Helpers.DetectEcho(__instance);
                        echo += refund;
                        quantity += refund;
                    }
                    if (echo <= 0)
                    {
                        __instance.RotatePlotSizes();
                    }
                    if (quantity > 0)
                    {
                        durations[0].ResetTo(__instance.GetNextInstanceTime());
                    }
                }

                if (quantity > 0 && speed > 0 && durations.Count > 0
                    && !durations[0].IsExpired())
                {
                    BigDouble maxTime =
                        BigDoubleBridge.ToNew(durations[0].GetMaxTimeLeft());
                    if (maxTime > speed
                        && BigDoubleMath.CanRepresentDifference(maxTime, speed))
                    {
                        durations[0].ResetTo(BigDoubleBridge.ToOld(maxTime - speed));
                    }
                }
            }

            PlotNodeActionInstance_Helpers.SetMirrorValues(__instance, quantity, echo);
            if (__instance.IsParallelAction() && quantity > 0
                && durations.Count < System.Math.Min(
                    TimerList_Helpers.SaturateQuantity(quantity),
                    PlotNodeActionInstance_Helpers.MaxDurations))
            {
                __instance.ConfigureInstances();
            }

            __instance.completedThisFrame = completed;
            if (completed > 0)
            {
                __instance.Complete(completed);
                __instance.SubmitQuantityUsage();
            }
            __instance.SpendElement(spent);
            if (__instance.IsExpired())
            {
                __instance.Disengage();
            }
            return false;
        }
    }

    [HarmonyPatch(typeof(PlotNodeActionInstance), nameof(PlotNodeActionInstance.Cancel))]
    internal static class PlotNodeActionInstance_Cancel
    {
        [HarmonyPostfix]
        private static void Postfix(PlotNodeActionInstance __instance)
        {
            PlotNodeActionInstance_Helpers.SyncFromFields(__instance);
        }
    }

    [HarmonyPatch(typeof(PlotNodeActionInstance), nameof(PlotNodeActionInstance.GetActualQuantity))]
    internal static class PlotNodeActionInstance_GetActualQuantity
    {
        [HarmonyPrefix]
        private static bool Prefix(PlotNodeActionInstance __instance, ref int __result)
        {
            __result = PlotNodeActionInstance_Helpers.GetActualQuantity(__instance).ToInt();
            return false;
        }
    }

    [HarmonyPatch(typeof(PlotNodeActionInstance), nameof(PlotNodeActionInstance.SubmitQuantityUsage))]
    internal static class PlotNodeActionInstance_SubmitQuantityUsage
    {
        [HarmonyPrefix]
        private static bool Prefix(PlotNodeActionInstance __instance)
        {
            if (__instance.isAutoAction
                || (__instance.plotNode != null
                    && __instance.plotNode.autoActionInstance == __instance))
            {
                return false;
            }

            BigDouble quantity = PlotNodeActionInstance_Helpers.GetQuantity(__instance);
            if (quantity > 0)
            {
                BigDouble amount = PlotNodeActionInstance_Helpers.GetActualQuantity(__instance)
                    * __instance.reference.elementCost;
                __instance.plotNode.AddActionUsage(
                    ValueModifier.Raw(__instance.GetGuid(), BigDoubleBridge.ToOld(amount)),
                    __instance.UseAnyStateForCost());
            }
            else
            {
                __instance.plotNode.RemoveActionUsage(
                    ValueModifier.Raw(__instance.GetGuid(), 1),
                    __instance.UseAnyStateForCost());
            }
            return false;
        }
    }

    [HarmonyPatch(typeof(PlotNodeActionInstance), nameof(PlotNodeActionInstance.GetMaximumRemInstances))]
    internal static class PlotNodeActionInstance_GetMaximumRemInstances
    {
        [HarmonyPrefix]
        private static bool Prefix(PlotNodeActionInstance __instance, ref int __result)
        {
            if (__instance.reference.elementCost <= 0)
            {
                __result = __instance.GetMaximumInstances();
                return false;
            }

            BigDouble available = __instance.UseAnyStateForCost()
                ? PlotNodeSO_QuantityHelpers.GetRemainingTotalQuantity(__instance.plotNode)
                : PlotNodeSO_QuantityHelpers.GetRemainingQuantity(__instance.plotNode);
            BigDouble instances = (available / __instance.GetElementCost()).floor();
            __result = instances.ToInt();
            if (__result < 0)
            {
                __result = 0;
            }
            return false;
        }
    }

    [HarmonyPatch(typeof(PlotNodeActionInstance), nameof(PlotNodeActionInstance.GetPersistentScalingInfo), new Type[0])]
    internal static class PlotNodeActionInstance_GetPersistentScalingInfo
    {
        [HarmonyPrefix]
        private static bool Prefix(PlotNodeActionInstance __instance, ref ScalingInfo __result)
        {
            BigDouble ratio = __instance.IsParallelAction()
                ? PlotNodeActionInstance_Helpers.GetQuantity(__instance)
                : BigDouble.One;
            __result = __instance.GetScalingInfo()
                .GetFullSpeedScaling()
                .SetRatio(BigDoubleBridge.ToOld(ratio));
            return false;
        }
    }

    [HarmonyPatch(typeof(PlotNodeActionInstance), "SpendElement")]
    internal static class PlotNodeActionInstance_SpendElement
    {
        [HarmonyPrefix]
        private static bool Prefix(PlotNodeActionInstance __instance, int times)
        {
            BigDouble cost = (BigDouble)times * __instance.GetElementCost();
            if (!(cost > 0))
            {
                return false;
            }

            if (__instance.UseAnyStateForCost())
            {
                PlotNodeSO_QuantityHelpers.SpendLowestValueQuantity(
                    __instance.plotNode, cost, true);
            }
            else
            {
                PlotNodeSO_QuantityHelpers.SpendQuantity(
                    __instance.plotNode, PlotNodeSO.PlotNodePhases.Idle, cost, true);
            }
            if (__instance.GetActionRef().elementCostType
                == PlotNodeActionSO.CostType.ExitPhase)
            {
                PlotNodeSO_QuantityHelpers.CreateQuantity(
                    __instance.plotNode,
                    __instance.GetActionRef().elementCostExitPhase,
                    cost,
                    false,
                    BigDoubleBridge.ToOld(BigDouble.Zero));
            }
            return false;
        }
    }

    [HarmonyPatch(typeof(PlotNodeActionInstance), "RotatePlotSizes")]
    internal static class PlotNodeActionInstance_RotatePlotSizes
    {
        [HarmonyPrefix]
        private static bool Prefix(PlotNodeActionInstance __instance, int times)
        {
            int cost = PlotNodeActionInstance_Helpers.SaturatingProduct(
                times, __instance.GetElementCost());
            if (cost <= 0)
            {
                return false;
            }

            __instance.plotNode.RotateSizeMods(
                cost,
                __instance.GetActionRef().elementCostType
                    == PlotNodeActionSO.CostType.Destroy);
            return false;
        }
    }
}
