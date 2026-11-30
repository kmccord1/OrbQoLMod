using System;
using HarmonyLib;

namespace OrbQoLMod.Patches
{
    // make mastery XP nearly O(1)
    [HarmonyPatch(typeof(ExperienceContainer), "GetGainedLevelsList", [])]
    public static class ExperienceContainer_GetGainedLevelsList
    {
        [HarmonyPrefix]
        public static bool Prefix(ExperienceContainer __instance, ref int __result)
        {
            BigDouble experience = __instance.experience;
            int currentLevel = __instance.currentLevel;
            BigDouble requiredXpBase = __instance.requiredXpBase;
            ValueModifierList requiredXpPerLevelList = __instance.requiredXpPerLevelList;
            BigDouble perLevelScaling = __instance.perLevelScaling;
            Func<BigDouble, BigDouble> modifyReqFunc = __instance.modifyReqFunc;

            if (currentLevel >= int.MaxValue)
            {
                __result = 0;
                return false;
            }

            ValueModifierList scaledList = requiredXpPerLevelList.MultiplyScalarModOnly(perLevelScaling);

            BigDouble XpAt(int level)
            {
                BigDouble raw = scaledList.MultiplyScalar(level).Adjust(requiredXpBase);
                return modifyReqFunc != null ? modifyReqFunc(raw) : raw;
            }

            BigDouble startReq = XpAt(currentLevel);
            if (experience < startReq)
            {
                __result = 0;
                return false;
            }

            int maxPossibleLevels = int.MaxValue - currentLevel;
            if (maxPossibleLevels <= 0)
            {
                __result = 0;
                return false;
            }

            BigDouble CumulativeXp(int offset, int count)
            {
                int start = currentLevel + offset;
                int end = start + count;
                return scaledList.SumMultiplyScalar(requiredXpBase, end, start);
            }

            BigDouble CalculateCumulativeCostCustom(int start, int levels)
            {
                if (levels <= 0)
                {
                    return BigDouble.Zero;
                }

                if (levels <= 32)
                {
                    BigDouble total = BigDouble.Zero;
                    for (int i = 0; i < levels; i++)
                    {
                        total += XpAt(start + i);
                    }
                    return total;
                }

                BigDouble reqStart = XpAt(start);
                BigDouble reqEnd = XpAt(start + levels - 1);

                double logStart = BigDouble.Log10(reqStart);
                double logEnd = BigDouble.Log10(reqEnd);
                double logDiff = logEnd - logStart;

                if (logDiff >= 100.0)
                {
                    return reqEnd;
                }

                BigDouble reqMid = XpAt(start + (levels / 2));

                BigDouble approxSum = (BigDouble)levels / 6.0 * (reqStart + (4.0 * reqMid) + reqEnd);

                return BigDouble.Max(reqEnd, approxSum);
            }

            int fastCount = 0;
            while (fastCount < 4)
            {
                BigDouble cost = XpAt(currentLevel);
                if (experience < cost) break;
                experience -= cost;
                currentLevel++;
                fastCount++;
            }

            if (fastCount < 4)
            {
                __instance.experience = experience;
                __instance.currentLevel = currentLevel;
                __instance.CacheRequiredXp();
                __instance.CacheReadyToLevel();
                __result = fastCount;
                return false;
            }

            int lo = 0;
            BigDouble spentAtLo = BigDouble.Zero;

            if (modifyReqFunc == null)
            {
                int step = 8;
                while (step > 0)
                {
                    BigDouble rangeXp = CumulativeXp(lo, step);
                    if (experience >= spentAtLo + rangeXp)
                    {
                        spentAtLo += rangeXp;
                        lo += step;
                        if (step <= 1073741823) step *= 2;
                    }
                    else
                    {
                        step /= 2;
                    }
                }
            }
            else
            {
                int low = 1;
                int high = maxPossibleLevels;
                int bestGained = 0;

                while (low <= high)
                {
                    int mid = low + (high - low) / 2;
                    BigDouble costForMid = CalculateCumulativeCostCustom(currentLevel, mid);

                    if (costForMid <= experience)
                    {
                        bestGained = mid;
                        low = mid + 1;
                    }
                    else
                    {
                        high = mid - 1;
                    }
                }

                spentAtLo = CalculateCumulativeCostCustom(currentLevel, bestGained);
                while (bestGained > 1 && spentAtLo > experience)
                {
                    bestGained--;
                    spentAtLo = CalculateCumulativeCostCustom(currentLevel, bestGained);
                }
                lo = bestGained;
            }

            experience -= spentAtLo;
            __instance.experience = experience;
            __instance.currentLevel = currentLevel + lo;
            __instance.CacheRequiredXp();
            __instance.CacheReadyToLevel();

            BigDouble currentReq = XpAt(__instance.currentLevel);
            if (__instance.currentLevel < int.MaxValue && experience >= currentReq)
            {
                experience -= currentReq;
                __instance.experience = experience;
                __instance.currentLevel++;
                __instance.CacheRequiredXp();
                __instance.CacheReadyToLevel();
                __result = fastCount + lo + 1;
                return false;
            }

            __result = fastCount + lo;
            return false;
        }
    }
}