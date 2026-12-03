using System;
using System.Diagnostics;
using HarmonyLib;

namespace OrbQoLMod.Patches
{
    internal static class ResearchSO_Helpers
    {
        private const int MaxBulkResearchLevels = 100000;

        public static int GetAffordabilityUpperBound(ResearchSO research, int startLevel, int cap)
        {
            if (cap <= 0)
            {
                return 0;
            }

            int hardCap = Math.Min(cap, MaxBulkResearchLevels);
            if (research.researchCost == null || research.researchCost.costs.Count == 0)
            {
                return hardCap;
            }

            int bound = hardCap;
            bool foundCost = false;
            ResourceCostList firstCost = research.researchCost.SetToLevel(
                research.researchCostPerLevel, startLevel + 1);
            foreach (ResourceTuple cost in firstCost.costs)
            {
                if (cost.resource == null || cost.GetValue() <= 0)
                {
                    continue;
                }

                foundCost = true;
                try
                {
                    BigDouble affordable = cost.resource.GetMaxSpends(
                        cost.GetValue(), research.researchCostPerLevel, 0);
                    bound = Math.Min(bound, affordable.ToInt());
                }
                catch
                {
                    return hardCap;
                }
            }

            return foundCost ? Math.Max(0, bound) : hardCap;
        }

        public static ResourceCostList GetBatchDevelopmentCost(ResearchSO research, int startLevel, int count)
        {
            if (count <= 0)
            {
                return new ResourceCostList();
            }

            ResourceCostList total = research.researchCost.SetToLevelSum(
                research.researchCostPerLevel, startLevel + count, startLevel);

            if (research.researchCostWedges != null && research.researchCostWedges.Count > 0)
            {
                ResourceCostList wedgeTotal = ResourceCostWedge.CombineTotal(
                    research.researchCostWedges, startLevel + count);
                ResourceCostList wedgeStart = ResourceCostWedge.CombineTotal(
                    research.researchCostWedges, startLevel);
                total = total.Add(wedgeTotal.Subtract(wedgeStart));
            }

            return total;
        }

        public static int GetMaxAffordableByCost(ResearchSO research, int startLevel, int cap)
        {
            if (cap <= 0)
            {
                return 0;
            }

            if (research.researchCost == null || research.researchCost.costs.Count == 0)
            {
                return cap;
            }

            if (research.researchCostWedges != null && research.researchCostWedges.Count > 0)
            {
                return -1;
            }

            BigDouble max = BigDouble.MaxValue;
            ResourceCostList firstCost = research.researchCost.SetToLevel(
                research.researchCostPerLevel, startLevel + 1);
            foreach (ResourceTuple cost in firstCost.costs)
            {
                if (cost.resource == null || cost.GetValue() <= 0)
                {
                    continue;
                }

                BigDouble affordable;
                try
                {
                    affordable = cost.resource.GetMaxSpends(
                        cost.GetValue(), research.researchCostPerLevel, 0);
                }
                catch
                {
                    return -1;
                }

                max = BigDouble.Min(max, affordable);
            }

            if (BigDouble.IsInfinity(max) || BigDouble.IsNaN(max))
            {
                return cap;
            }

            return Math.Min(max.ToInt(), cap);
        }

        public static int GetMaxWithinDevelopRange(ResearchSO research, int startLevel, int cap)
        {
            if (cap <= 0)
            {
                return 0;
            }

            int low = 0;
            int high = cap;
            while (low < high)
            {
                int mid = low + (high - low + 1) / 2;
                if (research.IsWithinDevelopRangeAt(startLevel + mid - 1))
                {
                    low = mid;
                }
                else
                {
                    high = mid - 1;
                }
            }
            return low;
        }
    }

    [HarmonyPatch(typeof(ResearchSO), nameof(ResearchSO.QueueDevelopment))]
    internal static class ResearchSO_QueueDevelopment
    {
        [HarmonyPrefix]
        private static bool Prefix(ResearchSO __instance)
        {
            long start = Stopwatch.GetTimestamp();
            int selection = MultiBuy_Helpers.Selection;
            int startLevel = __instance.level + __instance.GetQueuedLevels();
            int cap = int.MaxValue - startLevel;
            if (cap <= 0)
            {
                MultiBuy_Helpers.Record("Research.QueueDevelopment", selection, 0, start);
                return false;
            }

            if (__instance.HasMaxLevel())
            {
                cap = Math.Min(cap, Math.Max(0, __instance.maxLevel - __instance.GetQueuedLevels() - __instance.level));
            }

            cap = ResearchSO_Helpers.GetAffordabilityUpperBound(__instance, startLevel, cap);
            if (cap <= 0)
            {
                MultiBuy_Helpers.Record("Research.QueueDevelopment", selection, 0, start);
                return false;
            }

            int rangeCap = ResearchSO_Helpers.GetMaxWithinDevelopRange(__instance, startLevel, cap);
            cap = Math.Min(cap, rangeCap);

            int maxAffordable = cap <= 0 ? 0 : ResearchSO_Helpers.GetMaxAffordableByCost(__instance, startLevel, cap);
            if (maxAffordable < 0)
            {
                maxAffordable = MultiBuy_Helpers.FindMaxAffordable(cap, count =>
                    count == 0 || ResearchSO_Helpers.GetBatchDevelopmentCost(__instance, startLevel, count).HasEnough());
            }

            int countToQueue = Math.Min(MultiBuy_Helpers.Resolve(maxAffordable), cap);
            if (countToQueue > 0)
            {
                __instance.queuedLevels += countToQueue;
                __instance.ApplyResearchCost();
                if (!__instance.isDeveloping)
                {
                    __instance.Develop();
                }
            }

            MultiBuy_Helpers.Record("Research.QueueDevelopment", selection, countToQueue, start);
            return false;
        }
    }

    // make research queue complete all at once
    [HarmonyPatch(typeof(ResearchSO), "SetLevel", [typeof(int)])]
    public static class ResearchSO_SetLevel
    {
        [HarmonyPrefix]
        public static bool Prefix(ResearchSO __instance, ref int levelN)
        {
            // yep... it really is this simple! :)
            levelN = __instance.level + __instance.queuedLevels + 1;
            __instance.queuedLevels = 0;
            return true;
        }
    }
}
