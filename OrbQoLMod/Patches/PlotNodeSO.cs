using System.Runtime.CompilerServices;
using HarmonyLib;
using Newtonsoft.Json.Linq;

namespace OrbQoLMod.Patches
{
    using BigDouble = BreakEternity.BigDouble;

    internal static class PlotNodeSO_LevelHelpers
    {
        private sealed class LevelBox
        {
            public BigDouble Value;
        }

        private static readonly ConditionalWeakTable<PlotNodeSO, LevelBox> Levels = new();

        public static BigDouble GetMasteryLevel(PlotNodeSO node)
        {
            if (node == null)
            {
                return BigDouble.Zero;
            }

            LevelBox box = Levels.GetValue(
                node, static n => new LevelBox { Value = n.masteryLevel });
            return box.Value;
        }

        public static void SetMasteryLevelRaw(PlotNodeSO node, BigDouble value)
        {
            if (node == null)
            {
                return;
            }

            if (BigDouble.IsNaN(value))
            {
                value = BigDouble.Zero;
            }

            LevelBox box = Levels.GetValue(node, static _ => new LevelBox());
            box.Value = value;
            node.masteryLevel = value.ToInt();
        }

        public static void SyncFromContainer(PlotNodeSO node)
        {
            if (node?.experienceContainer != null)
            {
                SetMasteryLevelRaw(node, ExperienceContainer_Helpers.Get(node.experienceContainer));
            }
        }
    }

    internal static class PlotNodeSO_QuantityHelpers
    {
        private const int MaxSizeMods = 4096;

        private sealed class PhaseBox
        {
            public BigDouble Value;
            public BigDouble LastExpired;
            public BigDouble Debt;
        }

        private sealed class NodeBox
        {
            public BigDouble Erratic;
            public BigDouble LastSync;
            public bool HasErratic;
            public bool HasSync;
        }

        private static readonly ConditionalWeakTable<PlotNodeSO.PlotNodePhaseInstance, PhaseBox> PhaseQuantities = new();
        private static readonly ConditionalWeakTable<PlotNodeSO, NodeBox> NodeQuantities = new();

        private static BigDouble Clamp(BigDouble value)
        {
            if (BigDouble.IsNaN(value))
            {
                return BigDouble.Zero;
            }

            return value < 0 ? BigDouble.Zero : value;
        }

        private static PhaseBox GetPhaseBox(PlotNodeSO.PlotNodePhaseInstance instance)
        {
            return PhaseQuantities.GetValue(
                instance,
                static i => new PhaseBox { Value = ClampQuantity(i.timers?.GetCount() ?? 0) });
        }

        private static BigDouble ClampQuantity(int value)
        {
            return value <= 0 ? BigDouble.Zero : value;
        }

        private static NodeBox GetNodeBox(PlotNodeSO node)
        {
            return NodeQuantities.GetValue(
                node,
                static n => new NodeBox
                {
                    Erratic = n.erraticQuantity <= 0 ? BigDouble.Zero : n.erraticQuantity,
                    HasErratic = true,
                });
        }

        public static BigDouble GetQuantity(PlotNodeSO.PlotNodePhaseInstance instance)
        {
            return instance == null ? BigDouble.Zero : GetPhaseBox(instance).Value;
        }

        internal static BigDouble GetDebt(PlotNodeSO.PlotNodePhaseInstance instance)
        {
            return instance == null ? BigDouble.Zero : GetPhaseBox(instance).Debt;
        }

        public static void SetQuantity(PlotNodeSO.PlotNodePhaseInstance instance, BigDouble quantity)
        {
            if (instance == null)
            {
                return;
            }

            BigDouble value = Clamp(quantity);
            GetPhaseBox(instance).Value = value;
            TimerList_Helpers.SetQuantityBig(instance.timers, value);
        }

        public static void SetQuantityMirrorOnly(
            PlotNodeSO.PlotNodePhaseInstance instance, BigDouble quantity)
        {
            if (instance == null)
            {
                return;
            }

            BigDouble value = Clamp(quantity);
            GetPhaseBox(instance).Value = value;
            TimerList_Helpers.ApplyQuantityMirror(instance.timers, value);
        }

        public static void AddQuantity(PlotNodeSO.PlotNodePhaseInstance instance, BigDouble amount)
        {
            if (instance == null)
            {
                return;
            }

            PhaseBox box = GetPhaseBox(instance);
            BigDouble value = Clamp(amount);
            if (box.Debt > 0 && value > 0)
            {
                BigDouble offset = BigDouble.Min(box.Debt, value);
                box.Debt = BigDoubleMath.SubtractOrKeep(box.Debt, offset);
                value = BigDoubleMath.SubtractOrKeep(value, offset);
            }
            if (value > 0)
            {
                SetQuantity(instance, box.Value + value);
            }
        }

        public static void SetQuantity(
            PlotNodeSO node, PlotNodeSO.PlotNodePhases phase, BigDouble quantity)
        {
            if (node == null)
            {
                return;
            }

            SetQuantity(node.GetPhaseInstance(phase), quantity);
            node.ApplySpaceUsageCost();
        }

        public static BigDouble TakeExpired(PlotNodeSO.PlotNodePhaseInstance instance)
        {
            if (instance == null)
            {
                return BigDouble.Zero;
            }

            PhaseBox box = GetPhaseBox(instance);
            BigDouble value = box.LastExpired;
            box.LastExpired = BigDouble.Zero;
            return value;
        }

        public static void UpdateAfterIncrement(
            PlotNodeSO.PlotNodePhaseInstance instance, int mirrorBefore)
        {
            if (instance?.timers == null)
            {
                return;
            }

            PhaseBox box = GetPhaseBox(instance);
            BigDouble quantity = box.Value;
            BigDouble expired = TimerList_Helpers.GetExpiredBig(instance.timers);
            if (!(expired > 0) && mirrorBefore > 0)
            {
                int after = instance.timers.GetCount();
                int mirrorExpired = mirrorBefore - after;
                if (mirrorExpired > 0)
                {
                    expired = mirrorExpired;
                }
            }
            box.LastExpired = expired;
            if (expired > 0)
            {
                if (expired >= quantity)
                {
                    box.Value = BigDouble.Zero;
                }
                else
                {
                    box.Value = BigDoubleMath.SubtractOrKeep(quantity, expired);
                }
            }
            TimerList_Helpers.ApplyQuantityMirror(instance.timers, box.Value);
        }

        public static BigDouble GetErratic(PlotNodeSO node)
        {
            if (node == null)
            {
                return BigDouble.Zero;
            }

            NodeBox box = GetNodeBox(node);
            if (!box.HasErratic)
            {
                box.Erratic = node.erraticQuantity <= 0 ? BigDouble.Zero : node.erraticQuantity;
                box.HasErratic = true;
            }
            return box.Erratic;
        }

        public static void SetErratic(PlotNodeSO node, BigDouble value)
        {
            if (node == null)
            {
                return;
            }

            NodeBox box = GetNodeBox(node);
            box.Erratic = Clamp(value);
            box.HasErratic = true;
            node.erraticQuantity = TimerList_Helpers.SaturateQuantity(box.Erratic);
        }

        public static void AddErratic(PlotNodeSO node, BigDouble amount)
        {
            SetErratic(node, GetErratic(node) + Clamp(amount));
        }

        public static BigDouble GetLastSync(PlotNodeSO node)
        {
            if (node == null)
            {
                return BigDouble.Zero;
            }

            NodeBox box = GetNodeBox(node);
            return box.HasSync ? box.LastSync : BigDouble.Zero;
        }

        public static void SetLastSync(PlotNodeSO node, BigDouble value)
        {
            if (node == null)
            {
                return;
            }

            NodeBox box = GetNodeBox(node);
            box.LastSync = Clamp(value);
            box.HasSync = true;
        }

        public static BigDouble GetQuantity(PlotNodeSO node, PlotNodeSO.PlotNodePhases phase)
        {
            return node == null ? BigDouble.Zero : GetQuantity(node.GetPhaseInstance(phase));
        }

        public static BigDouble GetTotalQuantity(PlotNodeSO node)
        {
            BigDouble total = BigDouble.Zero;
            if (node?.phaseInfos == null)
            {
                return total;
            }

            foreach (PlotNodeSO.PlotNodePhaseInfo info in node.phaseInfos)
            {
                total += GetQuantity(node.GetPhaseInstance(info.phase));
            }
            return total;
        }

        public static BigDouble GetOtherQuantity(
            PlotNodeSO node, PlotNodeSO.PlotNodePhases phase)
        {
            BigDouble total = BigDouble.Zero;
            if (node?.phaseInfos == null)
            {
                return total;
            }

            foreach (PlotNodeSO.PlotNodePhaseInfo info in node.phaseInfos)
            {
                if (info.phase != phase)
                {
                    total += GetQuantity(node.GetPhaseInstance(info.phase));
                }
            }
            return total;
        }

        public static BigDouble GetNonErraticQuantity(PlotNodeSO node)
        {
            return BigDoubleMath.SubtractOrKeep(GetTotalQuantity(node), GetErratic(node));
        }

        public static BigDouble GetRemainingQuantity(PlotNodeSO node)
        {
            if (node == null)
            {
                return BigDouble.Zero;
            }

            BigDouble idle = GetQuantity(node, PlotNodeSO.PlotNodePhases.Idle);
            BigDouble main = BigDoubleBridge.ToNew(node.actionQuantityUsageMain.AsBigDouble());
            BigDouble any = BigDoubleBridge.ToNew(node.actionQuantityUsageAny.AsBigDouble());
            BigDouble other = GetOtherQuantity(node, PlotNodeSO.PlotNodePhases.Idle);
            BigDouble extra = any > other ? BigDoubleMath.SubtractOrKeep(any, other) : BigDouble.Zero;
            return BigDoubleMath.SubtractOrKeep(
                BigDoubleMath.SubtractOrKeep(idle, main), extra);
        }

        public static BigDouble GetRemainingTotalQuantity(PlotNodeSO node)
        {
            if (node == null)
            {
                return BigDouble.Zero;
            }

            BigDouble total = GetTotalQuantity(node);
            BigDouble main = BigDoubleBridge.ToNew(node.actionQuantityUsageMain.AsBigDouble());
            BigDouble any = BigDoubleBridge.ToNew(node.actionQuantityUsageAny.AsBigDouble());
            return BigDoubleMath.SubtractOrKeep(
                BigDoubleMath.SubtractOrKeep(total, any), main);
        }

        public static BigDouble GetResourceSyncMissing(PlotNodeSO node)
        {
            ResourceSO resource = node?.resourceQuantitySync;
            return resource == null
                ? BigDouble.Zero
                : Clamp(BigDoubleBridge.ToNew(resource.GetMissing()));
        }

        public static bool WriteSaveQuantities(PlotNodeSO node, JObject obj)
        {
            if (node == null || obj == null)
            {
                return false;
            }

            bool changed = false;
            if (obj["instances"] is JArray instances && node.phaseInstances != null)
            {
                int count = System.Math.Min(instances.Count, node.phaseInstances.Count);
                for (int i = 0; i < count; i++)
                {
                    if (instances[i] is not JObject instanceToken)
                    {
                        continue;
                    }

                    JToken timers = instanceToken["timers"];
                    if (timers == null)
                    {
                        continue;
                    }

                    BigDouble quantity = GetQuantity(node.phaseInstances[i]);
                    if (quantity > int.MaxValue)
                    {
                        timers["q"] = quantity.ToString();
                        changed = true;
                    }
                }
            }

            PlotNodeActionInstance auto = node.autoActionInstance;
            if (auto != null && !auto.IsEmpty()
                && obj["autoInstance"] is JObject autoToken)
            {
                BigDouble quantity = PlotNodeActionInstance_Helpers.GetQuantity(auto);
                if (quantity > int.MaxValue)
                {
                    autoToken["quantity"] = quantity.ToString();
                    changed = true;
                }

                BigDouble echo = PlotNodeActionInstance_Helpers.GetEchoQuantity(auto);
                if (echo > int.MaxValue)
                {
                    autoToken["echoQuan"] = echo.ToString();
                    changed = true;
                }
            }

            return changed;
        }

        public static void CreateQuantity(
            PlotNodeSO node, PlotNodeSO.PlotNodePhases phase, BigDouble amount,
            bool addSize, global::BigDouble sizeValue)
        {
            if (node == null)
            {
                return;
            }

            BigDouble value = Clamp(amount);
            if (value <= 0)
            {
                return;
            }

            node.visible = true;
            PlotNodeSO.PlotNodePhaseInstance instance = node.GetPhaseInstance(phase);
            AddQuantity(instance, value);
            if (addSize)
            {
                node.AddSizeMod(sizeValue, TimerList_Helpers.SaturateQuantity(value));
            }
            node.ApplySpaceUsageCost();
            if (phase == PlotNodeSO.PlotNodePhases.Idle)
            {
                node.effectChannel?.Update("quantity");
            }
        }

        public static void SpendQuantity(
            PlotNodeSO node, PlotNodeSO.PlotNodePhases phase, BigDouble amount, bool quiet)
        {
            if (node == null)
            {
                return;
            }

            BigDouble value = Clamp(amount);
            if (value <= 0)
            {
                return;
            }

            PlotNodeSO.PlotNodePhaseInstance instance = node.GetPhaseInstance(phase);
            PhaseBox box = GetPhaseBox(instance);
            BigDouble quantity = box.Value;
            BigDouble remaining = BigDoubleMath.SubtractOrKeep(quantity, value);
            if (remaining == quantity && value > 0)
            {
                box.Debt = box.Debt + value;
                if (box.Debt >= quantity)
                {
                    box.Debt = BigDouble.Zero;
                    remaining = BigDouble.Zero;
                }
                else
                {
                    remaining = quantity;
                }
            }
            SetQuantity(instance, remaining);
            node.ApplySpaceUsageCost();
            if (phase == PlotNodeSO.PlotNodePhases.Idle)
            {
                if (!quiet)
                {
                    node.effectChannel?.Update("quantity");
                }
                if (GetErratic(node) > remaining)
                {
                    SetErratic(node, remaining);
                }
            }
        }

        public static void SpendLowestValueQuantity(PlotNodeSO node, int amount, bool quiet)
        {
            SpendLowestValueQuantity(node, (BigDouble)amount, quiet);
        }

        public static void SpendLowestValueQuantity(
            PlotNodeSO node, BigDouble amount, bool quiet)
        {
            if (node == null || !(amount > 0))
            {
                return;
            }

            BigDouble remaining = amount;
            foreach (PlotNodeSO.PlotNodePhases phase in PlotNodeSO._weakestPhases)
            {
                if (!node.HasPhaseInstance(phase))
                {
                    continue;
                }

                BigDouble quantity = GetQuantity(node, phase);
                if (quantity > 0)
                {
                    BigDouble spend = BigDouble.Min(remaining, quantity);
                    remaining = BigDoubleMath.SubtractOrKeep(remaining, spend);
                    SpendQuantity(node, phase, spend, quiet);
                }
                if (remaining <= 0)
                {
                    break;
                }
            }
        }

        public static void Sanitize(PlotNodeSO node)
        {
            if (node == null)
            {
                return;
            }

            BigDouble total = BigDouble.Zero;
            if (node.phaseInstances != null)
            {
                foreach (PlotNodeSO.PlotNodePhaseInstance instance in node.phaseInstances)
                {
                    if (instance?.timers == null)
                    {
                        continue;
                    }

                    TimerList.TimerType type = TimerList.TimerType.Idle;
                    PlotNodeSO.PlotNodePhaseInfo info =
                        node.phaseInfos?.Find(p => p.phase == instance.phase);
                    if (info != null)
                    {
                        type = info.GetTimerType();
                    }

                    TimerList_Helpers.Sanitize(instance.timers, type);
                    BigDouble quantity = GetQuantity(instance);
                    TimerList_Helpers.ApplyQuantityMirror(instance.timers, quantity);
                    total += quantity;
                }
            }

            if (node.noSizeDisplay)
            {
                node.sizeMods?.Clear();
                node.sizeLevel = 0;
                return;
            }

            int limit = System.Math.Min(
                MaxSizeMods, TimerList_Helpers.SaturateQuantity(total));
            if (node.sizeMods != null && node.sizeMods.Count > limit)
            {
                node.sizeMods.RemoveRange(limit, node.sizeMods.Count - limit);
            }
        }
    }

    [HarmonyPatch(typeof(PlotNodeSO), nameof(PlotNodeSO.GetTotalQuantity))]
    internal static class PlotNodeSO_GetTotalQuantity
    {
        [HarmonyPrefix]
        private static bool Prefix(PlotNodeSO __instance, ref int __result)
        {
            __result = PlotNodeSO_QuantityHelpers.GetTotalQuantity(__instance).ToInt();
            return false;
        }
    }

    [HarmonyPatch(typeof(PlotNodeSO), nameof(PlotNodeSO.GetQuantity))]
    internal static class PlotNodeSO_GetQuantity
    {
        [HarmonyPrefix]
        private static bool Prefix(
            PlotNodeSO __instance, PlotNodeSO.PlotNodePhases phase, ref int __result)
        {
            __result = PlotNodeSO_QuantityHelpers.GetQuantity(__instance, phase).ToInt();
            return false;
        }
    }

    [HarmonyPatch(typeof(PlotNodeSO), nameof(PlotNodeSO.GetOtherQuantity))]
    internal static class PlotNodeSO_GetOtherQuantity
    {
        [HarmonyPrefix]
        private static bool Prefix(
            PlotNodeSO __instance, PlotNodeSO.PlotNodePhases phase, ref int __result)
        {
            __result = PlotNodeSO_QuantityHelpers.GetOtherQuantity(__instance, phase).ToInt();
            return false;
        }
    }

    [HarmonyPatch(typeof(PlotNodeSO), nameof(PlotNodeSO.GetNonErraticQuantity))]
    internal static class PlotNodeSO_GetNonErraticQuantity
    {
        [HarmonyPrefix]
        private static bool Prefix(PlotNodeSO __instance, ref int __result)
        {
            __result = PlotNodeSO_QuantityHelpers.GetNonErraticQuantity(__instance).ToInt();
            return false;
        }
    }

    [HarmonyPatch(typeof(PlotNodeSO), nameof(PlotNodeSO.GetRemainingQuantity))]
    internal static class PlotNodeSO_GetRemainingQuantity
    {
        [HarmonyPrefix]
        private static bool Prefix(PlotNodeSO __instance, ref int __result)
        {
            __result = PlotNodeSO_QuantityHelpers.GetRemainingQuantity(__instance).ToInt();
            return false;
        }
    }

    [HarmonyPatch(typeof(PlotNodeSO), nameof(PlotNodeSO.GetRemainingTotalQuantity))]
    internal static class PlotNodeSO_GetRemainingTotalQuantity
    {
        [HarmonyPrefix]
        private static bool Prefix(PlotNodeSO __instance, ref int __result)
        {
            __result = PlotNodeSO_QuantityHelpers.GetRemainingTotalQuantity(__instance).ToInt();
            return false;
        }
    }

    [HarmonyPatch(typeof(PlotNodeSO.PlotNodePhaseInstance), nameof(PlotNodeSO.PlotNodePhaseInstance.GetQuantity))]
    internal static class PlotNodePhaseInstance_GetQuantity
    {
        [HarmonyPrefix]
        private static bool Prefix(PlotNodeSO.PlotNodePhaseInstance __instance, ref int __result)
        {
            __result = PlotNodeSO_QuantityHelpers.GetQuantity(__instance).ToInt();
            return false;
        }
    }

    [HarmonyPatch(typeof(PlotNodeSO.PlotNodePhaseInstance), nameof(PlotNodeSO.PlotNodePhaseInstance.SetQuantity))]
    internal static class PlotNodePhaseInstance_SetQuantity
    {
        [HarmonyPrefix]
        private static bool Prefix(PlotNodeSO.PlotNodePhaseInstance __instance, int quantity)
        {
            BigDouble next = quantity <= 0 ? BigDouble.Zero : quantity;
            int current = __instance.timers?.GetCount() ?? 0;
            if (next > current)
            {
                __instance.effectChannel?.Update("create");
            }
            else if (next < current)
            {
                __instance.effectChannel?.Update("expire");
            }

            PlotNodeSO_QuantityHelpers.SetQuantity(__instance, next);
            return false;
        }
    }

    [HarmonyPatch(typeof(PlotNodeSO.PlotNodePhaseInstance), nameof(PlotNodeSO.PlotNodePhaseInstance.AddQuantity))]
    internal static class PlotNodePhaseInstance_AddQuantity
    {
        [HarmonyPrefix]
        private static bool Prefix(PlotNodeSO.PlotNodePhaseInstance __instance, int change)
        {
            PlotNodeSO_QuantityHelpers.AddQuantity(__instance, change);
            __instance.effectChannel?.Update("create");
            return false;
        }
    }

    [HarmonyPatch(typeof(PlotNodeSO.PlotNodePhaseInstance), nameof(PlotNodeSO.PlotNodePhaseInstance.Increment))]
    internal static class PlotNodePhaseInstance_Increment
    {
        [HarmonyPrefix]
        private static void Prefix(PlotNodeSO.PlotNodePhaseInstance __instance, out int __state)
        {
            __state = __instance.timers?.GetCount() ?? 0;
            TimerList_Helpers.SetQuantityHint(
                __instance.timers, PlotNodeSO_QuantityHelpers.GetQuantity(__instance));
        }

        [HarmonyPostfix]
        private static void Postfix(PlotNodeSO.PlotNodePhaseInstance __instance, int __state)
        {
            PlotNodeSO_QuantityHelpers.UpdateAfterIncrement(__instance, __state);
        }
    }

    [HarmonyPatch(typeof(PlotNodeSO), nameof(PlotNodeSO.Initialize))]
    internal static class PlotNodeSO_Initialize
    {
        [HarmonyPostfix]
        private static void Postfix(PlotNodeSO __instance)
        {
            if (__instance.experienceContainer != null)
            {
                ExperienceContainer_Helpers.SetLevel(
                    __instance.experienceContainer, PlotNodeSO_LevelHelpers.GetMasteryLevel(__instance), true);
            }

            PlotNodeSO_LevelHelpers.SyncFromContainer(__instance);
            PlotNodeSO_QuantityHelpers.Sanitize(__instance);
            if (__instance.autoActionInstance != null)
            {
                PlotNodeActionInstance_Helpers.SetQuantity(
                    __instance.autoActionInstance, BigDouble.Zero);
            }
        }
    }

    [HarmonyPatch(typeof(PlotNodeSO), "LevelMastery")]
    internal static class PlotNodeSO_LevelMastery
    {
        [HarmonyPrefix]
        private static bool Prefix(PlotNodeSO __instance, int times)
        {
            BigDouble level = __instance.experienceContainer != null
                ? ExperienceContainer_Helpers.Get(__instance.experienceContainer)
                : PlotNodeSO_LevelHelpers.GetMasteryLevel(__instance) + times;

            PlotNodeSO_LevelHelpers.SetMasteryLevelRaw(__instance, level);
            GlobalVariables.GetLevelSfx().Play();
            EventLogManager.CreateMousePopup(new TooltipNode(
                LocalizationManager.GetString("HarvestElement", 0, Utils.BeautifyNumber(times), __instance.GetName())));
            EventLogManager.CreateLog("Mastered x" + Utils.BeautifyNumber(times), __instance)
                .SetExtra("Lv " + Utils.BeautifyNumber(level - times) + " -> " + Utils.BeautifyNumber(level));
            __instance.ApplyLevelMastery();
            return false;
        }
    }

    [HarmonyPatch(typeof(PlotNodeSO), "ApplyLevelMastery")]
    internal static class PlotNodeSO_ApplyLevelMastery
    {
        [HarmonyPrefix]
        private static bool Prefix(PlotNodeSO __instance)
        {
            BigDouble level = __instance.experienceContainer != null
                ? ExperienceContainer_Helpers.Get(__instance.experienceContainer)
                : PlotNodeSO_LevelHelpers.GetMasteryLevel(__instance);

            Player.GetTotalAgromancyMastery().Add(
                ValueModifier.Raw(__instance.GetGuid(), BigDoubleBridge.ToOld(level)));
            return false;
        }
    }

    [HarmonyPatch(typeof(PlotNodeSO), nameof(PlotNodeSO.CollectSaveData))]
    internal static class PlotNodeSO_CollectSaveData
    {
        [HarmonyPostfix]
        private static void Postfix(PlotNodeSO __instance, JsonSaveData __result)
        {
            PlotNodeSO_QuantityHelpers.Sanitize(__instance);
            ExperienceContainer_Helpers.WriteSaveLevel(
                __result, "masteryLevel",
                PlotNodeSO_LevelHelpers.GetMasteryLevel(__instance));
            bool changed = PlotNodeSO_QuantityHelpers.WriteSaveQuantities(
                __instance, __result?.obj);
            if (__instance.noSizeDisplay && __result?.obj != null)
            {
                __result.obj["sizes"] = new JArray();
                __result.obj["sizeLevel"] = "0";
                changed = true;
            }
            if (changed && __result?.obj != null)
            {
                __result.data = __result.obj.ToString(Newtonsoft.Json.Formatting.None);
            }
        }
    }

    [HarmonyPatch(typeof(PlotNodeSO), "InitializeSizeMods")]
    internal static class PlotNodeSO_InitializeSizeMods
    {
        [HarmonyPrefix]
        private static bool Prefix(PlotNodeSO __instance)
        {
            if (!__instance.noSizeDisplay)
            {
                return true;
            }

            __instance.sizeMods?.Clear();
            return false;
        }
    }

    [HarmonyPatch(typeof(PlotNodeSO), "ApplySizeLevel")]
    internal static class PlotNodeSO_ApplySizeLevel
    {
        [HarmonyPrefix]
        private static bool Prefix(PlotNodeSO __instance)
        {
            if (!__instance.noSizeDisplay)
            {
                return true;
            }

            __instance.sizeLevel = 0;
            __instance.sizeMod.Remove(GlobalValues.instance.druidrySizeLevelMod);
            return false;
        }
    }

    [HarmonyPatch(typeof(PlotNodeSO), "GainSizeLevels")]
    internal static class PlotNodeSO_GainSizeLevels
    {
        [HarmonyPrefix]
        private static bool Prefix(PlotNodeSO __instance)
        {
            if (!__instance.noSizeDisplay)
            {
                return true;
            }

            __instance.sizeLevel = 0;
            __instance.sizeMods?.Clear();
            __instance.sizeMod.Remove(GlobalValues.instance.druidrySizeLevelMod);
            return false;
        }
    }

    [HarmonyPatch(typeof(PlotNodeSO), nameof(PlotNodeSO.LoadSaveData), new[] { typeof(JObject) })]
    internal static class PlotNodeSO_LoadSaveData
    {
        public sealed class Pending
        {
            public BigDouble Level;
            public bool HasValue;
            public readonly System.Collections.Generic.Dictionary<
                PlotNodeSO.PlotNodePhases, BigDouble> Quantities = new();
            public BigDouble AutoQuantity;
            public BigDouble AutoEcho;
            public bool HasAutoQuantity;
            public bool HasAutoEcho;
        }

        [HarmonyPrefix]
        private static void Prefix(JObject data, out Pending __state)
        {
            Pending pending = null;
            if (ExperienceContainer_Helpers.TryReadSaveLevel(
                    data, "masteryLevel", out BigDouble level))
            {
                pending = new Pending { Level = level, HasValue = true };
            }

            if (data?["instances"] is JArray instances)
            {
                foreach (JToken token in instances)
                {
                    if (token is not JObject instanceToken)
                    {
                        continue;
                    }

                    JToken quantityToken = instanceToken["timers"]?["q"];
                    if (!TryTakeStringQuantity(
                            quantityToken, out BigDouble quantity, out int mirror))
                    {
                        continue;
                    }

                    pending ??= new Pending();
                    pending.Quantities[
                        (PlotNodeSO.PlotNodePhases)instanceToken.Value<int>("phase")] =
                        quantity;
                    instanceToken["timers"]["q"] = mirror;
                }
            }

            JToken auto = data?["autoInstance"];
            if (auto is JObject autoObject)
            {
                if (TryTakeStringQuantity(
                        autoObject["quantity"], out BigDouble autoQuantity, out int autoMirror))
                {
                    pending ??= new Pending();
                    pending.AutoQuantity = autoQuantity;
                    pending.HasAutoQuantity = true;
                    autoObject["quantity"] = autoMirror;
                }
                if (TryTakeStringQuantity(
                        autoObject["echoQuan"], out BigDouble autoEcho, out int echoMirror))
                {
                    pending ??= new Pending();
                    pending.AutoEcho = autoEcho;
                    pending.HasAutoEcho = true;
                    autoObject["echoQuan"] = echoMirror;
                }
            }

            __state = pending;
        }

        private static bool TryTakeStringQuantity(
            JToken token, out BigDouble quantity, out int mirror)
        {
            quantity = BigDouble.Zero;
            mirror = 0;
            if (token == null || token.Type != JTokenType.String)
            {
                return false;
            }

            try
            {
                quantity = BigDouble.Parse(token.ToString());
            }
            catch
            {
                return false;
            }

            if (BigDouble.IsNaN(quantity))
            {
                quantity = BigDouble.Zero;
            }
            if (quantity < 0)
            {
                quantity = BigDouble.Zero;
            }

            mirror = quantity.ToInt();
            return true;
        }

        [HarmonyPostfix]
        private static void Postfix(PlotNodeSO __instance, Pending __state)
        {
            if (__state == null)
            {
                return;
            }

            if (__state.HasValue)
            {
                PlotNodeSO_LevelHelpers.SetMasteryLevelRaw(__instance, __state.Level);
                if (__instance.experienceContainer != null)
                {
                    ExperienceContainer_Helpers.SetLevel(
                        __instance.experienceContainer, __state.Level, true);
                }
            }

            if (__state.Quantities.Count > 0 && __instance.phaseInstances != null)
            {
                foreach (PlotNodeSO.PlotNodePhaseInstance instance in __instance.phaseInstances)
                {
                    if (instance != null
                        && __state.Quantities.TryGetValue(instance.phase, out BigDouble quantity))
                    {
                        PlotNodeSO_QuantityHelpers.SetQuantityMirrorOnly(instance, quantity);
                    }
                }
            }

            PlotNodeActionInstance auto = __instance.autoActionInstance;
            if (auto != null
                && (__state.HasAutoQuantity || __state.HasAutoEcho))
            {
                PlotNodeActionInstance_Helpers.SyncFromSave(
                    auto,
                    __state.HasAutoQuantity, __state.AutoQuantity,
                    __state.HasAutoEcho, __state.AutoEcho);
            }
            if (auto != null)
            {
                PlotNodeActionInstance_Helpers.SetQuantity(auto, BigDouble.Zero);
            }
        }
    }

    [HarmonyPatch(typeof(PlotNodeSO.PlotNodeSaveData), nameof(PlotNodeSO.PlotNodeSaveData.ApplyTo))]
    internal static class PlotNodeSaveData_ApplyTo
    {
        [HarmonyPostfix]
        private static void Postfix(PlotNodeSO.PlotNodeSaveData __instance, PlotNodeSO plotNode)
        {
            PlotNodeSO_LevelHelpers.SetMasteryLevelRaw(plotNode, __instance.masteryLevel);
            if (plotNode != null && plotNode.noSizeDisplay)
            {
                plotNode.sizeMods?.Clear();
                plotNode.sizeLevel = 0;
                plotNode.sizeMod.Remove(GlobalValues.instance.druidrySizeLevelMod);
            }

            PlotNodeSO_QuantityHelpers.Sanitize(plotNode);
        }
    }

    [HarmonyPatch(typeof(PlotNodeSO), nameof(PlotNodeSO.ResetData))]
    internal static class PlotNodeSO_ResetData
    {
        [HarmonyPostfix]
        private static void Postfix(PlotNodeSO __instance)
        {
            PlotNodeSO_LevelHelpers.SetMasteryLevelRaw(__instance, BigDouble.Zero);
        }
    }
    [HarmonyPatch(typeof(PlotNodeSO), nameof(PlotNodeSO.GetSizeAggregate))]
    internal static class PlotNodeSO_GetSizeAggregate
    {
        [HarmonyPrefix]
        private static bool Prefix(PlotNodeSO __instance, ref global::BigDouble __result)
        {
            if (__instance.noSizeDisplay)
            {
                __result = __instance.sizeMod;
                return false;
            }

            BigDouble quantity = PlotNodeSO_QuantityHelpers.GetQuantity(
                __instance, PlotNodeSO.PlotNodePhases.Idle);
            if (!(quantity > 0))
            {
                __result = __instance.sizeMod;
                return false;
            }

            System.Collections.Generic.List<global::BigDouble> sizeMods = __instance.sizeMods;
            int considered = sizeMods == null
                ? 0
                : System.Math.Min(sizeMods.Count, TimerList_Helpers.SaturateQuantity(quantity));
            BigDouble product = BigDouble.One;
            for (int i = 0; i < considered; i++)
            {
                product *= BigDoubleBridge.ToNew(sizeMods[i]);
            }
            if (quantity > considered)
            {
                product *= BigDouble.Pow(100, quantity - considered);
            }

            BigDouble aggregate = BigDouble.Pow(product, BigDouble.One / quantity)
                * BigDoubleBridge.ToNew(__instance.sizeMod.AsPercent());
            __result = BigDoubleBridge.ToOld(aggregate);
            return false;
        }
    }

    [HarmonyPatch(typeof(PlotNodeSO), "IncrementNaturalGrowth")]
    internal static class PlotNodeSO_IncrementNaturalGrowth
    {
        private const int BulkEventThreshold = 64;

        [HarmonyPrefix]
        private static bool Prefix(PlotNodeSO __instance, float deltaTime)
        {
            if (!__instance.IsVisible() || !__instance.hasErraticGrowth)
            {
                return false;
            }
            if (__instance.nextErraticTime <= 0)
            {
                __instance.SetupNextErraticTime(init: true);
            }
            if (!__instance.spaceUsageCost.HasEnough())
            {
                return false;
            }

            BigDouble speed = BigDoubleBridge.ToNew(__instance.naturalGrowth.AsPercent());
            BigDouble next = BigDoubleBridge.ToNew(__instance.nextErraticTime);
            BigDouble current = BigDoubleBridge.ToNew(__instance.currentTime)
                + BigDoubleBridge.ToNew(deltaTime) * speed;
            if (!(next > 0) || !(current >= next))
            {
                __instance.currentTime = BigDoubleBridge.ToOld(current);
                return false;
            }

            BigDouble events = (current / next).floor();
            if (!(events > 0))
            {
                __instance.currentTime = BigDoubleBridge.ToOld(current);
                return false;
            }
            if (events <= BulkEventThreshold)
            {
                int guard = 0;
                while (current >= next && guard++ < BulkEventThreshold)
                {
                    current -= next;
                    BigDouble roll = UnityEngine.Random.Range(
                        __instance.erraticGrowthRange.start, __instance.erraticGrowthRange.end);
                    int gain = (roll * BigDoubleBridge.ToNew(
                        __instance.naturalGrowthPower.AsPercent())).round().ToInt();
                    PlotNodeSO_QuantityHelpers.AddErratic(__instance, gain);
                    PlotNodeSO_QuantityHelpers.CreateQuantity(
                        __instance, PlotNodeSO.PlotNodePhases.Idle, gain, false, default);
                    __instance.logBook.Add(TooltipNode.ListNode(
                        $"x{gain} Natural", TooltipNode.CreateReference(__instance), "grown"));
                    __instance.SetupNextErraticTime();
                    next = BigDoubleBridge.ToNew(__instance.nextErraticTime);
                    if (!(next > 0))
                    {
                        break;
                    }
                }

                if (current >= next && next > 0)
                {
                    BigDouble remainderEvents = (current / next).floor();
                    if (remainderEvents > 0)
                    {
                        current -= remainderEvents * next;
                        ApplyBulkGain(__instance, remainderEvents);
                        __instance.SetupNextErraticTime();
                    }
                }
            }
            else
            {
                BigDouble remainder = current - events * next;
                current = BigDouble.Max(remainder, BigDouble.Zero);
                ApplyBulkGain(__instance, events);
                __instance.SetupNextErraticTime();
            }
            __instance.currentTime = BigDoubleBridge.ToOld(BigDouble.Max(current, BigDouble.Zero));
            __instance.effectChannel.Update("natural");
            return false;
        }

        private static void ApplyBulkGain(PlotNodeSO node, BigDouble events)
        {
            double averageRoll =
                (node.erraticGrowthRange.start + node.erraticGrowthRange.end) * 0.5;
            BigDouble average = averageRoll * BigDoubleBridge.ToNew(
                node.naturalGrowthPower.AsPercent());
            BigDouble total = (events * average).floor();
            if (!(total > 0))
            {
                return;
            }

            PlotNodeSO_QuantityHelpers.AddErratic(node, total);
            PlotNodeSO_QuantityHelpers.CreateQuantity(
                node, PlotNodeSO.PlotNodePhases.Idle, total, false, default);
            node.logBook.Add(TooltipNode.ListNode(
                $"x{Utils.BeautifyNumber(BigDoubleBridge.ToOld(total))} Natural",
                TooltipNode.CreateReference(node), "grown"));
        }
    }

    [HarmonyPatch(typeof(PlotNodeSO), nameof(PlotNodeSO.UpdateSizeMods), new[] { typeof(global::BigDouble), typeof(int) })]
    internal static class PlotNodeSO_UpdateSizeModsAmount
    {
        private const int BulkThreshold = 256;

        [HarmonyPrefix]
        private static bool Prefix(PlotNodeSO __instance, global::BigDouble sizeValue, int amount)
        {
            if (__instance.noSizeDisplay)
            {
                __instance.sizeMods?.Clear();
                return false;
            }
            if (amount <= BulkThreshold)
            {
                return true;
            }

            System.Collections.Generic.List<global::BigDouble> sizeMods = __instance.sizeMods;
            if (sizeMods == null || sizeMods.Count == 0)
            {
                return false;
            }

            for (int i = 0; i < sizeMods.Count; i++)
            {
                sizeMods[i] = sizeValue;
            }
            return false;
        }
    }

    [HarmonyPatch(typeof(PlotNodeSO), nameof(PlotNodeSO.UpdateSizeMods), new[] { typeof(global::BigDouble) })]
    internal static class PlotNodeSO_UpdateSizeModsSingle
    {
        [HarmonyPrefix]
        private static bool Prefix(PlotNodeSO __instance)
        {
            if (!__instance.noSizeDisplay)
            {
                return true;
            }

            __instance.sizeMods?.Clear();
            return false;
        }
    }

    [HarmonyPatch(typeof(PlotNodeSO), nameof(PlotNodeSO.AddSizeMod))]
    internal static class PlotNodeSO_AddSizeMod
    {
        private const int BulkThreshold = 256;
        private const int MaxBulkEntries = 4096;

        [HarmonyPrefix]
        private static bool Prefix(PlotNodeSO __instance, global::BigDouble mod, int amount)
        {
            if (__instance.noSizeDisplay)
            {
                __instance.sizeMods?.Clear();
                return false;
            }
            if (amount <= BulkThreshold)
            {
                return true;
            }

            System.Collections.Generic.List<global::BigDouble> sizeMods = __instance.sizeMods;
            if (sizeMods == null)
            {
                return false;
            }

            int count = System.Math.Min(amount, System.Math.Max(MaxBulkEntries - sizeMods.Count, 0));
            for (int i = 0; i < count; i++)
            {
                sizeMods.Add(mod);
            }
            return false;
        }
    }

    [HarmonyPatch(typeof(PlotNodeSO), nameof(PlotNodeSO.RotateSizeMods))]
    internal static class PlotNodeSO_RotateSizeMods
    {
        private const int BulkThreshold = 256;

        [HarmonyPrefix]
        private static bool Prefix(PlotNodeSO __instance, int times, bool destroy)
        {
            if (__instance.noSizeDisplay)
            {
                __instance.sizeMods?.Clear();
                return false;
            }
            if (times <= BulkThreshold)
            {
                return true;
            }

            System.Collections.Generic.List<global::BigDouble> sizeMods = __instance.sizeMods;
            if (sizeMods == null || sizeMods.Count == 0)
            {
                return false;
            }

            if (destroy)
            {
                sizeMods.RemoveRange(0, System.Math.Min(times, sizeMods.Count));
                return false;
            }

            int rotations = times % sizeMods.Count;
            if (rotations == 0)
            {
                return false;
            }

            System.Collections.Generic.List<global::BigDouble> rotated = System.Linq.Enumerable.ToList(
                System.Linq.Enumerable.Concat(
                    System.Linq.Enumerable.Skip(sizeMods, sizeMods.Count - rotations),
                    System.Linq.Enumerable.Take(sizeMods, sizeMods.Count - rotations)));
            sizeMods.Clear();
            sizeMods.AddRange(rotated);
            return false;
        }
    }

    [HarmonyPatch(typeof(PlotNodeSO), nameof(PlotNodeSO.SetQuantity))]
    internal static class PlotNodeSO_SetQuantity
    {
        [HarmonyPrefix]
        private static bool Prefix(
            PlotNodeSO __instance, PlotNodeSO.PlotNodePhases phase, int amount)
        {
            PlotNodeSO_QuantityHelpers.SetQuantity(__instance, phase, amount);
            return false;
        }
    }

    [HarmonyPatch(typeof(PlotNodeSO), nameof(PlotNodeSO.CreateQuantity), new[] { typeof(PlotNodeSO.PlotNodePhases), typeof(int) })]
    internal static class PlotNodeSO_CreateQuantityPlain
    {
        [HarmonyPrefix]
        private static bool Prefix(
            PlotNodeSO __instance, PlotNodeSO.PlotNodePhases phase, int amount)
        {
            PlotNodeSO_QuantityHelpers.CreateQuantity(
                __instance, phase, amount, false, default);
            return false;
        }
    }

    [HarmonyPatch(typeof(PlotNodeSO), nameof(PlotNodeSO.CreateQuantity), new[] { typeof(PlotNodeSO.PlotNodePhases), typeof(int), typeof(global::BigDouble) })]
    internal static class PlotNodeSO_CreateQuantitySized
    {
        [HarmonyPrefix]
        private static bool Prefix(
            PlotNodeSO __instance, PlotNodeSO.PlotNodePhases phase, int amount,
            global::BigDouble newSize)
        {
            BigDouble size = BigDoubleBridge.ToNew(newSize);
            PlotNodeSO_QuantityHelpers.CreateQuantity(
                __instance, phase, amount, size != 100, newSize);
            return false;
        }
    }

    [HarmonyPatch(typeof(PlotNodeSO), nameof(PlotNodeSO.SpendQuantity))]
    internal static class PlotNodeSO_SpendQuantity
    {
        [HarmonyPrefix]
        private static bool Prefix(
            PlotNodeSO __instance, PlotNodeSO.PlotNodePhases phase, int amount, bool quiet)
        {
            PlotNodeSO_QuantityHelpers.SpendQuantity(__instance, phase, amount, quiet);
            return false;
        }
    }

    [HarmonyPatch(typeof(PlotNodeSO), nameof(PlotNodeSO.SpendLowestValueQuantity))]
    internal static class PlotNodeSO_SpendLowestValueQuantity
    {
        [HarmonyPrefix]
        private static bool Prefix(PlotNodeSO __instance, int amount, bool quiet)
        {
            PlotNodeSO_QuantityHelpers.SpendLowestValueQuantity(__instance, amount, quiet);
            return false;
        }
    }

    [HarmonyPatch(typeof(PlotNodeSO), nameof(PlotNodeSO.Start))]
    internal static class PlotNodeSO_Start
    {
        [HarmonyPrefix]
        private static bool Prefix(PlotNodeSO __instance)
        {
            __instance.InitializeSizeMods();
            BigDouble sync = PlotNodeSO_QuantityHelpers.GetResourceSyncMissing(__instance);
            PlotNodeSO_QuantityHelpers.SetLastSync(__instance, sync);
            __instance.lastQuantity = sync.ToInt();
            if (!__instance.resourceQuantitySync)
            {
                return false;
            }

            PlotNodeSO.PlotNodePhases entryPhase = __instance.syncEntryPhase;
            BigDouble other = PlotNodeSO_QuantityHelpers.GetOtherQuantity(
                __instance, entryPhase);
            if (sync >= other)
            {
                PlotNodeSO_QuantityHelpers.SetQuantity(
                    __instance, entryPhase, BigDoubleMath.SubtractOrKeep(sync, other));
                return false;
            }

            PlotNodeSO_QuantityHelpers.SetQuantity(__instance, entryPhase, BigDouble.Zero);
            BigDouble missing = BigDoubleMath.SubtractOrKeep(other, sync);
            BigDouble idle = PlotNodeSO_QuantityHelpers.GetQuantity(
                __instance, PlotNodeSO.PlotNodePhases.Idle);
            PlotNodeSO_QuantityHelpers.SetQuantity(
                __instance, PlotNodeSO.PlotNodePhases.Idle,
                BigDoubleMath.SubtractOrKeep(idle, missing));
            return false;
        }
    }

    [HarmonyPatch(typeof(PlotNodeSO), nameof(PlotNodeSO.Increment))]
    internal static class PlotNodeSO_Increment
    {
        [HarmonyPrefix]
        private static bool Prefix(PlotNodeSO __instance, float deltaTime)
        {
            if (!__instance.visible && __instance.useVisibilityPrereq
                && __instance.visibilityPrereq.Check())
            {
                __instance.visible = true;
            }

            if (__instance.resourceQuantitySync)
            {
                BigDouble sync = PlotNodeSO_QuantityHelpers.GetResourceSyncMissing(__instance);
                if (PlotNodeSO_QuantityHelpers.GetLastSync(__instance) != sync)
                {
                    PlotNodeSO_QuantityHelpers.SetLastSync(__instance, sync);
                    __instance.lastQuantity = sync.ToInt();
                    BigDouble other = PlotNodeSO_QuantityHelpers.GetOtherQuantity(
                        __instance, __instance.syncEntryPhase);
                    BigDouble quantity = sync > other
                        ? BigDoubleMath.SubtractOrKeep(sync, other)
                        : BigDouble.Zero;
                    PlotNodeSO_QuantityHelpers.SetQuantity(
                        __instance, __instance.syncEntryPhase, quantity);
                }
            }

            if (__instance.HasAutoAction() && __instance.autoActionInstance != null)
            {
                __instance.autoActionInstance.Increment(deltaTime);
            }
            __instance.IncrementPhases(deltaTime);
            __instance.IncrementNaturalGrowth(deltaTime);
            __instance.IncrementXp(deltaTime);
            if (__instance.passiveObserver.IsUpdated())
            {
                __instance.CheckPassiveEffects();
            }
            return false;
        }
    }

    [HarmonyPatch(typeof(PlotNodeSO), "IncrementPhases")]
    internal static class PlotNodeSO_IncrementPhases
    {
        [HarmonyPrefix]
        private static bool Prefix(PlotNodeSO __instance, float deltaTime)
        {
            var phaseInfos = __instance.phaseInfos;
            if (phaseInfos == null)
            {
                return false;
            }

            for (int i = 0; i < phaseInfos.Count; i++)
            {
                __instance.IncrementPhase(phaseInfos[i], deltaTime);
            }

            return false;
        }
    }

    [HarmonyPatch(typeof(PlotNodeSO), nameof(PlotNodeSO.GetPhaseInstance), new[] { typeof(PlotNodeSO.PlotNodePhases) })]
    internal static class PlotNodeSO_GetPhaseInstance
    {
        [HarmonyPrefix]
        private static bool Prefix(
            PlotNodeSO __instance, PlotNodeSO.PlotNodePhases phase, ref PlotNodeSO.PlotNodePhaseInstance __result)
        {
            var dict = __instance.phaseInstDict;
            if (dict == null)
            {
                dict = new System.Collections.Generic.Dictionary<PlotNodeSO.PlotNodePhases, PlotNodeSO.PlotNodePhaseInstance>();
                __instance.phaseInstDict = dict;
            }

            PlotNodeSO.PlotNodePhaseInstance instance;
            if (dict.TryGetValue(phase, out instance))
            {
                __result = instance;
                return false;
            }

            var instances = __instance.phaseInstances;
            for (int i = 0; i < instances.Count; i++)
            {
                if (instances[i].phase == phase)
                {
                    instance = instances[i];
                    dict.Add(phase, instance);
                    __result = instance;
                    return false;
                }
            }

            if (UnityEngine.Application.isEditor)
            {
                bool hasPhase = false;
                var phaseInfos = __instance.phaseInfos;
                for (int i = 0; i < phaseInfos.Count; i++)
                {
                    if (phaseInfos[i].phase == phase)
                    {
                        hasPhase = true;
                        break;
                    }
                }

                if (!hasPhase)
                {
                    UnityEngine.Debug.LogWarning("No phase info exists for phase \"" + phase + "\" in plotNode \"" + __instance.GetName() + "\".");
                    __result = null;
                    return false;
                }
            }

            instance = new PlotNodeSO.PlotNodePhaseInstance(phase);
            __instance.InitializePhaseInstance(instance);
            instances.Add(instance);
            dict.Add(phase, instance);
            __result = instance;
            return false;
        }
    }

    [HarmonyPatch(typeof(PlotNodeSO), "IncrementPhase")]
    internal static class PlotNodeSO_IncrementPhase
    {
        [HarmonyPrefix]
        private static bool Prefix(
            PlotNodeSO __instance, PlotNodeSO.PlotNodePhaseInfo phaseInfo, float deltaTime)
        {
            PlotNodeSO.PlotNodePhaseInstance instance =
                __instance.GetPhaseInstance(phaseInfo.phase);
            instance.SetSpeed(__instance.GetPhaseSpeedPercent(phaseInfo.phase))
                .Increment(deltaTime);
            BigDouble expired = PlotNodeSO_QuantityHelpers.TakeExpired(instance);
            if (!(expired > 0))
            {
                return false;
            }

            if (phaseInfo.phase == PlotNodeSO.PlotNodePhases.Resting
                && __instance.recoverySizeMod > 100)
            {
                __instance.UpdateSizeMods(
                    __instance.recoverySizeMod, TimerList_Helpers.SaturateQuantity(expired));
            }
            PlotNodeSO_QuantityHelpers.CreateQuantity(
                __instance, phaseInfo.GetExitPhase(), expired, false, default);
            __instance.effectChannel?.Update("phaseExit");
            return false;
        }
    }

    [HarmonyPatch(typeof(PlotNodeSO), nameof(PlotNodeSO.GetPassiveExecInfo))]
    internal static class PlotNodeSO_GetPassiveExecInfo
    {
        [HarmonyPrefix]
        private static bool Prefix(PlotNodeSO __instance, ref EffectExecutionInfo __result)
        {
            BigDouble remaining = PlotNodeSO_QuantityHelpers.GetRemainingQuantity(__instance);
            __result = EffectExecutionInfo
                .CreatePersistent(__instance.passiveInstanceScaling.ApplyToScalingInfo(
                    BigDoubleBridge.ToOld(remaining),
                    __instance.GetInstanceRarity(),
                    __instance.GetPassiveScaling()))
                .GetSpeedPowerInfo()
                .SetOwner(__instance);
            return false;
        }
    }

    [HarmonyPatch(typeof(PlotNodeSO), nameof(PlotNodeSO.GetTotalUsageCost))]
    internal static class PlotNodeSO_GetTotalUsageCost
    {
        [HarmonyPrefix]
        private static bool Prefix(PlotNodeSO __instance, ref ResourceCostList __result)
        {
            __result = __instance.spaceUsageCost.Multiply(BigDoubleBridge.ToOld(
                PlotNodeSO_QuantityHelpers.GetNonErraticQuantity(__instance)));
            return false;
        }
    }

    [HarmonyPatch(typeof(PlotNodeSO), nameof(PlotNodeSO.GetBaseTooltipNodes))]
    internal static class PlotNodeSO_GetBaseTooltipNodes
    {
        [HarmonyPostfix]
        private static void Postfix(PlotNodeSO __instance, ref System.Collections.Generic.List<TooltipNode> __result)
        {
            BigDouble erratic = PlotNodeSO_QuantityHelpers.GetErratic(__instance);
            if (!(erratic > int.MaxValue) || __result == null || __result.Count == 0)
            {
                return;
            }

            __result[0] = GlobalVariables.GetAttribute("HarvestErraticQuantity")
                .CreatePrefixNode(
                    "x" + Utils.BeautifyNumber(BigDoubleBridge.ToOld(erratic)));
        }
    }

    [HarmonyPatch(
        typeof(PlotNodeSO.InstantPlotNodeScript),
        nameof(PlotNodeSO.InstantPlotNodeScript.ExecutePlant))]
    internal static class InstantPlotNodeScript_ExecutePlant
    {
        [HarmonyPrefix]
        private static bool Prefix(
            PlotNodeSO.InstantPlotNodeScript __instance,
            EffectExecutionInfo execInfo)
        {
            BigDouble amount = BigDoubleBridge.ToNew(
                execInfo.Adjust(__instance.effectValue));
            BigDouble maxStacks = BigDoubleBridge.ToNew(
                execInfo.GetScalingInfo().GetMaxStacksMod());
            PlotNodeSO_QuantityHelpers.CreateQuantity(
                __instance.resourceNode,
                __instance.phase,
                amount,
                maxStacks != 100,
                BigDoubleBridge.ToOld(maxStacks));
            return false;
        }
    }

    [HarmonyPatch(
        typeof(PlotNodeSO.InstantPlotNodeScript),
        nameof(PlotNodeSO.InstantPlotNodeScript.ExecuteSizeLevel))]
    internal static class InstantPlotNodeScript_ExecuteSizeLevel
    {
        [HarmonyPrefix]
        private static bool Prefix(
            PlotNodeSO.InstantPlotNodeScript __instance,
            EffectExecutionInfo execInfo)
        {
            BigDouble amount = BigDoubleBridge.ToNew(
                execInfo.Adjust(__instance.effectValue));
            __instance.resourceNode.GainSizeLevels(BigDoubleBridge.ToOld(amount));
            return false;
        }
    }
}
