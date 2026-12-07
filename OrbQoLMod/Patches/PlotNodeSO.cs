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
            else if (BigDouble.IsInfinity(value))
            {
                value = value > 0 ? BigDouble.MaxValue : BigDouble.MinValue;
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
            ExperienceContainer_Helpers.WriteSaveLevel(
                __result, "masteryLevel",
                PlotNodeSO_LevelHelpers.GetMasteryLevel(__instance));
            if (__instance.noSizeDisplay && __result?.obj != null)
            {
                __result.obj["sizes"] = new JArray();
                __result.obj["sizeLevel"] = "0";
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
        }

        [HarmonyPrefix]
        private static void Prefix(JObject data, out Pending __state)
        {
            __state = null;
            if (ExperienceContainer_Helpers.TryReadSaveLevel(
                    data, "masteryLevel", out BigDouble level))
            {
                __state = new Pending { Level = level, HasValue = true };
            }
        }

        [HarmonyPostfix]
        private static void Postfix(PlotNodeSO __instance, Pending __state)
        {
            if (__state == null || !__state.HasValue)
            {
                return;
            }

            PlotNodeSO_LevelHelpers.SetMasteryLevelRaw(__instance, __state.Level);
            if (__instance.experienceContainer != null)
            {
                ExperienceContainer_Helpers.SetLevel(__instance.experienceContainer, __state.Level, true);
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

            int quantity = __instance.GetQuantity();
            if (quantity == 0)
            {
                __result = __instance.sizeMod;
                return false;
            }

            System.Collections.Generic.List<global::BigDouble> sizeMods = __instance.sizeMods;
            int considered = sizeMods == null ? 0 : System.Math.Min(sizeMods.Count, quantity);
            BigDouble product = BigDouble.One;
            for (int i = 0; i < considered; i++)
            {
                product *= BigDoubleBridge.ToNew(sizeMods[i]);
            }
            if (quantity > considered)
            {
                product *= BigDouble.Pow(100, quantity - considered);
            }

            BigDouble aggregate = BigDouble.Pow(product, 1.0 / quantity)
                * BigDoubleBridge.ToNew(__instance.sizeMod.AsPercent());
            __result = BigDoubleBridge.ToOld(aggregate);
            return false;
        }
    }

    [HarmonyPatch(typeof(PlotNodeSO), "IncrementNaturalGrowth")]
    internal static class PlotNodeSO_IncrementNaturalGrowth
    {
        private const double BulkEventThreshold = 64.0;

        [HarmonyPrefix]
        private static bool Prefix(PlotNodeSO __instance, float deltaTime)
        {
            if (!__instance.IsVisible() || !__instance.hasErraticGrowth)
            {
                return true;
            }
            if (__instance.nextErraticTime <= 0)
            {
                __instance.SetupNextErraticTime(init: true);
            }
            if (!__instance.spaceUsageCost.HasEnough())
            {
                return true;
            }

            BigDouble speed = BigDoubleBridge.ToNew(__instance.naturalGrowth.AsPercent());
            BigDouble next = BigDoubleBridge.ToNew(__instance.nextErraticTime);
            BigDouble current = BigDoubleBridge.ToNew(__instance.currentTime)
                + BigDoubleBridge.ToNew(deltaTime) * speed;
            if (!(next > 0) || !(current >= next))
            {
                return true;
            }

            BigDouble events = (current / next).floor();
            if (events <= BulkEventThreshold)
            {
                return true;
            }

            BigDouble remainder = current - events * next;
            __instance.currentTime = BigDoubleBridge.ToOld(BigDouble.Max(remainder, BigDouble.Zero));

            double averageRoll = (__instance.erraticGrowthRange.start + __instance.erraticGrowthRange.end) * 0.5;
            BigDouble average = averageRoll * BigDoubleBridge.ToNew(__instance.naturalGrowthPower.AsPercent());
            BigDouble total = events * average;
            int gain = total.ToInt();
            if (gain > 0)
            {
                __instance.erraticQuantity = System.Math.Min(
                    int.MaxValue, __instance.erraticQuantity + gain);
                __instance.CreateQuantity(PlotNodeSO.PlotNodePhases.Idle, gain);
                __instance.logBook.Add(TooltipNode.ListNode(
                    $"x{gain} Natural", TooltipNode.CreateReference(__instance), "grown"));
                __instance.effectChannel.Update("natural");
            }
            __instance.SetupNextErraticTime();
            return false;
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
}
