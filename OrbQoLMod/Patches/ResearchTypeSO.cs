using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using HarmonyLib;

namespace OrbQoLMod.Patches
{
    using BigDouble = BreakEternity.BigDouble;

    internal static class ResearchTypeSO_LevelHelpers
    {
        private sealed class Box
        {
            public BigDouble TotalLevel;
            public BigDouble PeakLevel;
            public BigDouble QueuedLevel;
            public BigDouble DevelopingLevel;
            public BigDouble QueuedValue;
            public BigDouble InvestmentLevel;
            public BigDouble PurchasedLevel;
        }

        private static readonly ConditionalWeakTable<ResearchTypeSO, Box> Levels = new();

        private static Box GetBox(ResearchTypeSO type)
        {
            return Levels.GetValue(type, static t => new Box
            {
                TotalLevel = t.cachedTotalLevel,
                PeakLevel = t.cachedPeakLevel,
                QueuedLevel = t.cachedQueuedLevel,
                DevelopingLevel = t.cachedDevelopingLevel,
                QueuedValue = t.cachedQueuedValue,
                InvestmentLevel = t.cachedInvestmentLevel,
                PurchasedLevel = t.cachedPurchasedLevel
            });
        }

        public static BigDouble GetTotalLevel(ResearchTypeSO type)
        {
            return type == null ? BigDouble.Zero : GetBox(type).TotalLevel;
        }

        public static BigDouble GetPeakLevel(ResearchTypeSO type)
        {
            return type == null ? BigDouble.Zero : GetBox(type).PeakLevel;
        }

        public static BigDouble GetTotalQueuedLevel(ResearchTypeSO type)
        {
            return type == null ? BigDouble.Zero : GetBox(type).QueuedLevel;
        }

        public static BigDouble GetTotalDevelopingLevel(ResearchTypeSO type)
        {
            return type == null ? BigDouble.Zero : GetBox(type).DevelopingLevel;
        }

        public static BigDouble GetTotalQueuedValue(ResearchTypeSO type)
        {
            return type == null ? BigDouble.Zero : GetBox(type).QueuedValue;
        }

        public static BigDouble GetCurrentInvestmentLevel(ResearchTypeSO type)
        {
            return type == null ? BigDouble.Zero : GetBox(type).InvestmentLevel;
        }

        public static BigDouble GetTotalPurchasedLevel(ResearchTypeSO type)
        {
            return type == null ? BigDouble.Zero : GetBox(type).PurchasedLevel;
        }

        public static BigDouble GetMaxInvestmentLevel(ResearchTypeSO type)
        {
            return type == null
                ? BigDouble.Zero
                : BigDoubleBridge.ToNew(type.maxInvestmentLevel.GetValue());
        }

        public static bool HasMaxInvestmentLevel(ResearchTypeSO type)
        {
            return GetMaxInvestmentLevel(type) > 0;
        }

        public static BigDouble GetRemainingFreeBonusLevels(ResearchTypeSO type)
        {
            if (type == null)
            {
                return BigDouble.Zero;
            }
            return BigDouble.Max(
                BigDoubleBridge.ToNew(type.freeBonusLevels.GetValue())
                    - BigDoubleBridge.ToNew(type.usedBonusLevels.GetValue()),
                BigDouble.Zero);
        }

        public static void SetCaches(
            ResearchTypeSO type,
            BigDouble totalLevel,
            BigDouble peakLevel,
            BigDouble queuedLevel,
            BigDouble developingLevel,
            BigDouble queuedValue,
            BigDouble investmentLevel,
            BigDouble purchasedLevel)
        {
            if (type == null)
            {
                return;
            }

            Box box = GetBox(type);
            box.TotalLevel = totalLevel;
            box.PeakLevel = peakLevel;
            box.QueuedLevel = queuedLevel;
            box.DevelopingLevel = developingLevel;
            box.QueuedValue = queuedValue;
            box.InvestmentLevel = investmentLevel;
            box.PurchasedLevel = purchasedLevel;

            type.cachedTotalLevel = totalLevel.ToInt();
            type.cachedPeakLevel = peakLevel.ToInt();
            type.cachedQueuedLevel = queuedLevel.ToInt();
            type.cachedDevelopingLevel = developingLevel.ToInt();
            type.cachedQueuedValue = queuedValue.ToInt();
            type.cachedInvestmentLevel = investmentLevel.ToInt();
            type.cachedPurchasedLevel = purchasedLevel.ToInt();
        }

        public static void Reset(ResearchTypeSO type)
        {
            SetCaches(
                type,
                BigDouble.Zero,
                BigDouble.Zero,
                BigDouble.Zero,
                BigDouble.Zero,
                BigDouble.Zero,
                BigDouble.Zero,
                BigDouble.Zero);
        }
    }

    [HarmonyPatch(typeof(ResearchTypeSO), nameof(ResearchTypeSO.RecalculateLevels))]
    internal static class ResearchTypeSO_RecalculateLevels
    {
        [HarmonyPrefix]
        private static bool Prefix(ResearchTypeSO __instance, List<ResearchSO> ___registeredResearches)
        {
            BigDouble total = BigDouble.Zero;
            BigDouble peak = BigDouble.Zero;
            if (___registeredResearches != null && ___registeredResearches.Count > 0)
            {
                foreach (ResearchSO research in ___registeredResearches)
                {
                    if (research == null)
                    {
                        continue;
                    }
                    BigDouble level = ResearchSO_LevelHelpers.GetLevel(research);
                    total = ResearchSO_LevelHelpers.Add(total, level);
                    peak = BigDouble.Max(peak, level);
                }
            }

            BigDouble queued = BigDouble.Zero;
            BigDouble developing = BigDouble.Zero;
            BigDouble queuedValue = BigDouble.Zero;
            BigDouble investment = BigDouble.Zero;
            BigDouble purchased = BigDouble.Zero;
            if (__instance.linkedResearches != null)
            {
                foreach (ResearchSO research in __instance.linkedResearches.ToList())
                {
                    if (research == null)
                    {
                        continue;
                    }
                    queued = ResearchSO_LevelHelpers.Add(queued, ResearchSO_LevelHelpers.GetQueuedPurchasedLevel(research));
                    developing = ResearchSO_LevelHelpers.Add(developing, ResearchSO_LevelHelpers.GetDevelopingLevels(research));
                    queuedValue = ResearchSO_LevelHelpers.Add(queuedValue, ResearchSO_LevelHelpers.GetQueuedPurchasedValue(research));
                    investment = ResearchSO_LevelHelpers.Add(investment, ResearchSO_LevelHelpers.GetCurrentInvestmentLevel(research));
                    purchased = ResearchSO_LevelHelpers.Add(purchased, ResearchSO_LevelHelpers.GetPurchasedLevels(research));
                }
            }

            ResearchTypeSO_LevelHelpers.SetCaches(
                __instance, total, peak, queued, developing, queuedValue, investment, purchased);
            return false;
        }
    }

    [HarmonyPatch(typeof(ResearchTypeSO), nameof(ResearchTypeSO.HasMaxInvestmentLevel))]
    internal static class ResearchTypeSO_HasMaxInvestmentLevel
    {
        [HarmonyPrefix]
        private static bool Prefix(ResearchTypeSO __instance, ref bool __result)
        {
            __result = ResearchTypeSO_LevelHelpers.HasMaxInvestmentLevel(__instance);
            return false;
        }
    }

    [HarmonyPatch(typeof(ResearchTypeSO), nameof(ResearchTypeSO.IsBelowMaxInvestmentLevel))]
    internal static class ResearchTypeSO_IsBelowMaxInvestmentLevel
    {
        [HarmonyPrefix]
        private static bool Prefix(ResearchTypeSO __instance, ref bool __result)
        {
            __result = !ResearchTypeSO_LevelHelpers.HasMaxInvestmentLevel(__instance)
                || ResearchTypeSO_LevelHelpers.GetCurrentInvestmentLevel(__instance)
                    < ResearchTypeSO_LevelHelpers.GetMaxInvestmentLevel(__instance);
            return false;
        }
    }

    [HarmonyPatch(typeof(ResearchTypeSO), nameof(ResearchTypeSO.IsBelowMaxInvestmentLevelWithExtra))]
    internal static class ResearchTypeSO_IsBelowMaxInvestmentLevelWithExtra
    {
        [HarmonyPrefix]
        private static bool Prefix(ResearchTypeSO __instance, int extraLv, ref bool __result)
        {
            __result = !ResearchTypeSO_LevelHelpers.HasMaxInvestmentLevel(__instance)
                || ResearchTypeSO_LevelHelpers.GetCurrentInvestmentLevel(__instance) + extraLv
                    < ResearchTypeSO_LevelHelpers.GetMaxInvestmentLevel(__instance);
            return false;
        }
    }

    [HarmonyPatch(typeof(ResearchTypeSO), nameof(ResearchTypeSO.HasFreeBonusLevelsLeft))]
    internal static class ResearchTypeSO_HasFreeBonusLevelsLeft
    {
        [HarmonyPrefix]
        private static bool Prefix(ResearchTypeSO __instance, ref bool __result)
        {
            __result = ResearchTypeSO_LevelHelpers.GetRemainingFreeBonusLevels(__instance) > 0;
            return false;
        }
    }

    [HarmonyPatch(typeof(ResearchTypeSO), nameof(ResearchTypeSO.GetMaxInvestmentLevel))]
    internal static class ResearchTypeSO_GetMaxInvestmentLevel
    {
        [HarmonyPrefix]
        private static bool Prefix(ResearchTypeSO __instance, ref int __result)
        {
            __result = ResearchTypeSO_LevelHelpers.GetMaxInvestmentLevel(__instance).ToInt();
            return false;
        }
    }

    [HarmonyPatch(typeof(ResearchTypeSO), nameof(ResearchTypeSO.GetCurrentInvestmentLevel))]
    internal static class ResearchTypeSO_GetCurrentInvestmentLevel
    {
        [HarmonyPrefix]
        private static bool Prefix(ResearchTypeSO __instance, ref int __result)
        {
            __result = ResearchTypeSO_LevelHelpers.GetCurrentInvestmentLevel(__instance).ToInt();
            return false;
        }
    }

    [HarmonyPatch(typeof(ResearchTypeSO), nameof(ResearchTypeSO.GetTotalLevel))]
    internal static class ResearchTypeSO_GetTotalLevel
    {
        [HarmonyPrefix]
        private static bool Prefix(ResearchTypeSO __instance, ref int __result)
        {
            __result = ResearchTypeSO_LevelHelpers.GetTotalLevel(__instance).ToInt();
            return false;
        }
    }

    [HarmonyPatch(typeof(ResearchTypeSO), nameof(ResearchTypeSO.GetPeakLevel))]
    internal static class ResearchTypeSO_GetPeakLevel
    {
        [HarmonyPrefix]
        private static bool Prefix(ResearchTypeSO __instance, ref int __result)
        {
            __result = ResearchTypeSO_LevelHelpers.GetPeakLevel(__instance).ToInt();
            return false;
        }
    }

    [HarmonyPatch(typeof(ResearchTypeSO), nameof(ResearchTypeSO.GetTotalQueuedLevel))]
    internal static class ResearchTypeSO_GetTotalQueuedLevel
    {
        [HarmonyPrefix]
        private static bool Prefix(ResearchTypeSO __instance, ref int __result)
        {
            __result = ResearchTypeSO_LevelHelpers.GetTotalQueuedLevel(__instance).ToInt();
            return false;
        }
    }

    [HarmonyPatch(typeof(ResearchTypeSO), nameof(ResearchTypeSO.GetTotalDevelopingLevel))]
    internal static class ResearchTypeSO_GetTotalDevelopingLevel
    {
        [HarmonyPrefix]
        private static bool Prefix(ResearchTypeSO __instance, ref int __result)
        {
            __result = ResearchTypeSO_LevelHelpers.GetTotalDevelopingLevel(__instance).ToInt();
            return false;
        }
    }

    [HarmonyPatch(typeof(ResearchTypeSO), nameof(ResearchTypeSO.GetTotalQueuedValue))]
    internal static class ResearchTypeSO_GetTotalQueuedValue
    {
        [HarmonyPrefix]
        private static bool Prefix(ResearchTypeSO __instance, ref int __result)
        {
            __result = ResearchTypeSO_LevelHelpers.GetTotalQueuedValue(__instance).ToInt();
            return false;
        }
    }

    [HarmonyPatch(typeof(ResearchTypeSO), nameof(ResearchTypeSO.GetTotalPurchasedLevel))]
    internal static class ResearchTypeSO_GetTotalPurchasedLevel
    {
        [HarmonyPrefix]
        private static bool Prefix(ResearchTypeSO __instance, ref int __result)
        {
            __result = ResearchTypeSO_LevelHelpers.GetTotalPurchasedLevel(__instance).ToInt();
            return false;
        }
    }

    [HarmonyPatch(typeof(ResearchTypeSO), nameof(ResearchTypeSO.GetRemainingFreeBonusLevels))]
    internal static class ResearchTypeSO_GetRemainingFreeBonusLevels
    {
        [HarmonyPrefix]
        private static bool Prefix(ResearchTypeSO __instance, ref int __result)
        {
            __result = ResearchTypeSO_LevelHelpers.GetRemainingFreeBonusLevels(__instance).ToInt();
            return false;
        }
    }

    [HarmonyPatch(typeof(ResearchTypeSO), nameof(ResearchTypeSO.ResetData))]
    internal static class ResearchTypeSO_ResetData
    {
        [HarmonyPostfix]
        private static void Postfix(ResearchTypeSO __instance)
        {
            ResearchTypeSO_LevelHelpers.Reset(__instance);
        }
    }
}

