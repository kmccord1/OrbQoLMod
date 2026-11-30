using System;
using System.Runtime.CompilerServices;
using HarmonyLib;

namespace OrbQoLMod.Patches
{
    using BigDouble = BreakEternity.BigDouble;

    internal static class ExperienceContainer_Helpers
    {
        private sealed class Box
        {
            public BigDouble Value;
            public bool AllowBeyondInt;
        }

        private sealed class GainedBox
        {
            public BigDouble Value;
        }

        private static readonly ConditionalWeakTable<ExperienceContainer, Box> Levels = new();
        private static readonly ConditionalWeakTable<ExperienceContainer, GainedBox> LastGained = new();

        public static BigDouble Get(ExperienceContainer container)
        {
            if (container == null)
            {
                return BigDouble.Zero;
            }

            Box box = Levels.GetValue(container, static c => new Box { Value = c.currentLevel });
            return box.Value;
        }

        public static bool AllowsBeyondInt(ExperienceContainer container)
        {
            if (container == null)
            {
                return false;
            }

            Box box = Levels.GetValue(container, static c => new Box { Value = c.currentLevel });
            return box.AllowBeyondInt;
        }

        public static void Set(ExperienceContainer container, BigDouble value, bool allowBeyondInt)
        {
            if (container == null)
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

            Box box = Levels.GetValue(container, static _ => new Box());
            box.Value = value;
            box.AllowBeyondInt |= allowBeyondInt;
            container.currentLevel = value.ToInt();
        }

        public static void SetLevel(ExperienceContainer container, BigDouble value, bool allowBeyondInt)
        {
            Set(container, value, allowBeyondInt);
            container?.CacheRequiredXp();
        }

        public static void CopyFrom(ExperienceContainer destination, ExperienceContainer source)
        {
            if (destination == null || source == null)
            {
                return;
            }

            Box sourceBox = Levels.GetValue(source, static c => new Box { Value = c.currentLevel });
            Box destinationBox = Levels.GetValue(destination, static _ => new Box());
            destinationBox.Value = sourceBox.Value;
            destinationBox.AllowBeyondInt = sourceBox.AllowBeyondInt;
            destination.currentLevel = destinationBox.Value.ToInt();
            destination.CacheRequiredXp();
        }

        public static BigDouble ComputeRequiredXpAt(ExperienceContainer container, BigDouble level)
        {
            BigDouble raw = container.listMode
                ? container.requiredXpPerLevelList
                    .MultiplyScalarModOnly(container.perLevelScaling)
                    .MultiplyScalar(level)
                    .Adjust(container.requiredXpBase)
                : container.requiredXpPerLevel
                    .MultiplyScalar(container.perLevelScaling)
                    .MultiplyScalar(level)
                    .Adjust(container.requiredXpBase);
            return container.modifyReqFunc?.Invoke(raw) ?? raw;
        }

        public static BigDouble ComputeRequiredXp(ExperienceContainer container)
        {
            return ComputeRequiredXpAt(container, Get(container));
        }

        private static void SetLastGained(ExperienceContainer container, BigDouble value)
        {
            if (container == null)
            {
                return;
            }

            GainedBox box = LastGained.GetValue(container, static _ => new GainedBox());
            box.Value = value;
        }

        public static BigDouble TakeLastGained(ExperienceContainer container)
        {
            if (container == null)
            {
                return BigDouble.Zero;
            }

            if (LastGained.TryGetValue(container, out GainedBox box))
            {
                BigDouble value = box.Value;
                box.Value = BigDouble.Zero;
                return value;
            }

            return BigDouble.Zero;
        }

        public static BigDouble CalculateGainedLevelsBig(
            ExperienceContainer container, ValueModifierList costList)
        {
            BigDouble experience = container.experience;
            BigDouble currentLevel = Get(container);
            BigDouble currentReq = costList.MultiplyScalar(currentLevel).Adjust(container.requiredXpBase);

            if (experience < currentReq)
            {
                return BigDouble.Zero;
            }

            BigDouble gained = ResourceSO_Helpers.FindAffordableLevels(
                costList, currentReq, experience, out BigDouble exactCost);
            if (gained <= 0)
            {
                return BigDouble.Zero;
            }

            if (currentLevel + gained == currentLevel)
            {
                container.experience = BigDouble.Zero;
                container.CacheRequiredXp();
                container.CacheReadyToLevel();
                return BigDouble.Zero;
            }

            BigDouble remainder = BigDoubleMath.SubtractOrKeep(experience, exactCost);
            container.experience = remainder;
            SetLevel(container, currentLevel + gained, true);
            container.CacheReadyToLevel();
            SetLastGained(container, gained);
            return gained;
        }

        public static int CalculateGainedLevels(
            ExperienceContainer container, ValueModifierList costList, bool allowBeyondInt)
        {
            if (allowBeyondInt && container.modifyReqFunc == null)
            {
                return CalculateGainedLevelsBig(container, costList).ToInt();
            }

            BigDouble experience = container.experience;
            BigDouble currentLevel = Get(container);
            BigDouble startLevel = currentLevel;

            int Finish(int result)
            {
                if (currentLevel == startLevel)
                {
                    container.experience = BigDouble.Zero;
                    container.CacheRequiredXp();
                    container.CacheReadyToLevel();
                    return 0;
                }

                container.experience = experience;
                SetLevel(container, currentLevel, allowBeyondInt);
                container.CacheReadyToLevel();
                return result;
            }

            int maxGained;
            if (allowBeyondInt)
            {
                maxGained = int.MaxValue;
            }
            else
            {
                BigDouble room = int.MaxValue - currentLevel;
                maxGained = room > 0 ? room.ToInt() : 0;
            }

            if (maxGained <= 0)
            {
                container.experience = BigDouble.Zero;
                container.CacheReadyToLevel();
                return 0;
            }

            BigDouble XpAt(BigDouble level)
            {
                BigDouble raw = costList.MultiplyScalar(level).Adjust(container.requiredXpBase);
                return container.modifyReqFunc?.Invoke(raw) ?? raw;
            }

            BigDouble CalculateCumulativeCostCustom(BigDouble start, int levels)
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
                BigDouble logStart = reqStart.log10();
                BigDouble logEnd = reqEnd.log10();
                BigDouble logDiff = logEnd - logStart;

                if (logDiff >= 100.0)
                {
                    return reqEnd;
                }

                BigDouble reqMid = XpAt(start + (levels / 2));
                BigDouble approxSum = ((BigDouble)levels / 6.0) * (reqStart + (4.0 * reqMid) + reqEnd);
                return BigDouble.Max(reqEnd, approxSum);
            }

            int fastCount = 0;
            while (fastCount < 4 && fastCount < maxGained)
            {
                BigDouble cost = XpAt(currentLevel);
                if (experience < cost)
                {
                    break;
                }
                experience = BigDoubleMath.SubtractOrKeep(experience, cost);
                currentLevel += BigDouble.One;
                fastCount++;
            }

            if (fastCount < 4)
            {
                return Finish(fastCount);
            }

            int remaining = maxGained - fastCount;
            if (remaining <= 0)
            {
                return Finish(fastCount);
            }

            BigDouble CumulativeXp(int offset, int count)
            {
                if (count <= 0)
                {
                    return BigDouble.Zero;
                }

                BigDouble start = currentLevel + offset;
                BigDouble last = XpAt(start + count - 1);

                if (count == 1 || (container.modifyReqFunc == null && ResourceSO_Helpers.GrowthDominatesTail(costList)))
                {
                    return last;
                }

                BigDouble first = XpAt(start);
                if (BigDoubleMath.IsNegligible(first, last))
                {
                    return last;
                }

                if (container.modifyReqFunc == null)
                {
                    return ResourceSO_Helpers.SumCostRange(costList, container.requiredXpBase, start, count);
                }

                return CalculateCumulativeCostCustom(start, count);
            }

            int lo = 0;
            BigDouble spentAtLo = BigDouble.Zero;

            if (container.modifyReqFunc == null)
            {
                int step = 8;
                while (step > 0)
                {
                    int count = Math.Min(step, remaining - lo);
                    if (count <= 0)
                    {
                        break;
                    }

                    BigDouble rangeXp = CumulativeXp(lo, count);
                    if (experience >= spentAtLo + rangeXp)
                    {
                        spentAtLo += rangeXp;
                        lo += count;
                        if (step <= 1073741823)
                        {
                            step *= 2;
                        }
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
                int high = remaining;
                int bestGained = 0;

                while (low <= high)
                {
                    int mid = low + ((high - low) / 2);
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
                int adjustGuard = 0;
                while (bestGained > 1 && spentAtLo > experience && adjustGuard++ < 64)
                {
                    bestGained--;
                    spentAtLo = CalculateCumulativeCostCustom(currentLevel, bestGained);
                }
                lo = bestGained;
            }

            experience = BigDoubleMath.SubtractOrKeep(experience, spentAtLo);
            currentLevel += lo;

            if (lo < remaining)
            {
                BigDouble currentReq = XpAt(currentLevel);
                if (experience >= currentReq)
                {
                    experience = BigDoubleMath.SubtractOrKeep(experience, currentReq);
                    currentLevel += BigDouble.One;
                    return Finish(fastCount + lo + 1);
                }
            }

            return Finish(fastCount + lo);
        }
    }

    [HarmonyPatch(typeof(ExperienceContainer), nameof(ExperienceContainer.SetLevel))]
    public static class ExperienceContainer_SetLevel
    {
        [HarmonyPrefix]
        public static bool Prefix(ExperienceContainer __instance, int level)
        {
            ExperienceContainer_Helpers.SetLevel(__instance, level, false);
            return false;
        }
    }

    [HarmonyPatch(typeof(ExperienceContainer), nameof(ExperienceContainer.GainOneLevel))]
    public static class ExperienceContainer_GainOneLevel
    {
        [HarmonyPrefix]
        public static bool Prefix(ExperienceContainer __instance, ref int __result)
        {
            BigDouble required = ExperienceContainer_Helpers.ComputeRequiredXp(__instance);
            if ((BigDouble)__instance.experience >= required)
            {
                __instance.experience = BigDoubleMath.SubtractOrKeep(__instance.experience, required);
                ExperienceContainer_Helpers.SetLevel(
                    __instance, ExperienceContainer_Helpers.Get(__instance) + BigDouble.One, false);
                __result = 1;
            }
            else
            {
                __result = 0;
            }

            return false;
        }
    }

    [HarmonyPatch(typeof(ExperienceContainer), "ComputeRequiredXp")]
    public static class ExperienceContainer_ComputeRequiredXp
    {
        [HarmonyPrefix]
        public static bool Prefix(ExperienceContainer __instance, ref global::BigDouble __result)
        {
            __result = ExperienceContainer_Helpers.ComputeRequiredXp(__instance);
            return false;
        }
    }

    [HarmonyPatch(typeof(ExperienceContainer), nameof(ExperienceContainer.GetGainedLevelsList))]
    public static class ExperienceContainer_GetGainedLevelsList
    {
        [HarmonyPrefix]
        public static bool Prefix(ExperienceContainer __instance, ref int __result)
        {
            ValueModifierList costList = __instance.requiredXpPerLevelList
                .MultiplyScalarModOnly(__instance.perLevelScaling);
            __result = ExperienceContainer_Helpers.CalculateGainedLevels(
                __instance, costList, ExperienceContainer_Helpers.AllowsBeyondInt(__instance));
            return false;
        }
    }

    [HarmonyPatch(typeof(ExperienceContainer), "GetGainedLevelsSingle")]
    public static class ExperienceContainer_GetGainedLevelsSingle
    {
        [HarmonyPrefix]
        public static bool Prefix(ExperienceContainer __instance, ref int __result)
        {
            ValueModifierList costList = new ValueModifierList(__instance.requiredXpPerLevel);
            __result = ExperienceContainer_Helpers.CalculateGainedLevels(
                __instance, costList, ExperienceContainer_Helpers.AllowsBeyondInt(__instance));
            return false;
        }
    }

    [HarmonyPatch(typeof(ExperienceContainer), MethodType.Constructor, new[] { typeof(ExperienceContainer) })]
    public static class ExperienceContainer_CopyConstructor
    {
        [HarmonyPostfix]
        public static void Postfix(ExperienceContainer __instance, ExperienceContainer __0)
        {
            ExperienceContainer_Helpers.CopyFrom(__instance, __0);
        }
    }
}
