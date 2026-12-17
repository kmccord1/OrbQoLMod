using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;

namespace OrbQoLMod.Patches
{
    using BigDouble = BreakEternity.BigDouble;

    internal static class TreasurePoolSO_Helpers
    {
        private static Dictionary<TreasurePoolSO, PoolContext> activeCache;
        private static int activeDepth;

        public static void BeginSampleScope()
        {
            if (activeDepth++ == 0)
            {
                activeCache = new Dictionary<TreasurePoolSO, PoolContext>();
            }
        }

        public static void EndSampleScope()
        {
            if (activeDepth > 0 && --activeDepth == 0)
            {
                activeCache = null;
            }
        }

        public static Dictionary<TreasurePoolSO, PoolContext> GetSampleCache()
        {
            return activeCache ?? new Dictionary<TreasurePoolSO, PoolContext>();
        }

        public sealed class EntryCandidate
        {
            public TreasurePoolSO.TreasurePoolEntry Entry;
            public double Weight;
            public List<ConsumableSO> Available;
            public PoolContext SubPool;
        }

        public sealed class PoolContext
        {
            public TreasurePoolSO Pool;
            public bool ForceLevel;
            public int ForcedLevel;
            public List<EntryCandidate> Entries = new();
            public double TotalWeight;
        }

        private static PoolContext GetContext(
            Dictionary<TreasurePoolSO, PoolContext> cache,
            TreasurePoolSO pool)
        {
            if (pool == null)
            {
                return null;
            }
            if (cache.TryGetValue(pool, out PoolContext existing))
            {
                return existing;
            }

            PoolContext context = new() { Pool = pool };
            cache[pool] = context;
            if (pool.forceLevel)
            {
                if (!pool.calculatedTreasureLevel)
                {
                    pool.CalculateTreasureLevel();
                }
                context.ForceLevel = true;
                context.ForcedLevel = pool.treasureLevel + 1;
            }

            if (pool.poolEntries == null)
            {
                return context;
            }

            foreach (TreasurePoolSO.TreasurePoolEntry entry in pool.poolEntries)
            {
                if (entry == null
                    || entry.prerequisites != null && !entry.prerequisites.Check()
                    || !(entry.entryWeight > 0))
                {
                    continue;
                }

                EntryCandidate candidate = new()
                {
                    Entry = entry,
                    Weight = entry.entryWeight
                };
                if (entry.IsConsumableEntry())
                {
                    List<ConsumableSO> available = new();
                    if (entry.consumables != null)
                    {
                        foreach (ConsumableSO item in entry.consumables)
                        {
                            if (item != null
                                && item.IsTreasureAvailable()
                                && item.CanBeInTreasurePool(pool))
                            {
                                available.Add(item);
                            }
                        }
                    }
                    if (available.Count == 0)
                    {
                        continue;
                    }
                    candidate.Available = available;
                }
                else if (entry.IsTreasurePoolEntry())
                {
                    PoolContext sub = GetContext(cache, entry.subTreasurePool);
                    if (sub == null || sub.Entries.Count == 0)
                    {
                        continue;
                    }
                    candidate.SubPool = sub;
                }
                else
                {
                    continue;
                }

                context.Entries.Add(candidate);
                context.TotalWeight += candidate.Weight;
            }

            return context;
        }

        public static TreasurePoolSO.TreasurePoolResult PickOne(
            TreasurePoolSO pool,
            ScalingInfo scaling,
            Dictionary<TreasurePoolSO, PoolContext> cache,
            Dictionary<TreasurePoolSO, int> foundCounts)
        {
            if (pool == null || scaling == null)
            {
                return default;
            }

            PoolContext context = GetContext(cache, pool);
            if (context == null || context.Entries.Count == 0)
            {
                return default;
            }

            if (context.ForceLevel)
            {
                scaling = scaling.Clone().SetLevel(context.ForcedLevel);
            }

            OrbRandom random = pool.GetRandom();
            double roll = random.GenerateRandomDecimal() * context.TotalWeight;
            EntryCandidate chosen = context.Entries[context.Entries.Count - 1];
            for (int i = 0; i < context.Entries.Count; i++)
            {
                EntryCandidate candidate = context.Entries[i];
                if (roll < candidate.Weight)
                {
                    chosen = candidate;
                    break;
                }
                roll -= candidate.Weight;
            }

            if (foundCounts != null)
            {
                foundCounts.TryGetValue(pool, out int found);
                foundCounts[pool] = found + 1;
            }
            else
            {
                pool.IncreaseTreasuresFound(1);
            }
            if (chosen.Available != null)
            {
                ConsumableSO consumable =
                    chosen.Available[random.Range(0, chosen.Available.Count)];
                return new TreasurePoolSO.TreasurePoolResult
                {
                    consumable = consumable,
                    scaling = scaling
                };
            }

            return PickOne(chosen.SubPool.Pool, scaling, cache, foundCounts);
        }
    }

    [HarmonyPatch(typeof(TreasurePoolSO), nameof(TreasurePoolSO.EarnPartialTreasure))]
    internal static class TreasurePoolSO_EarnPartialTreasure
    {
        private const int MaxSamples = 16;

        private static readonly FieldInfo PartialDebouncerField =
            AccessTools.Field(typeof(TreasurePoolSO), "PartialDebouncer");

        [HarmonyPrefix]
        private static bool Prefix(
            TreasurePoolSO __instance,
            ScalingInfo scaling,
            global::BigDouble quantity,
            ref List<TreasurePoolSO.TreasurePoolResult> __result)
        {
            BigDouble total = BigDoubleBridge.ToNew(__instance.partialTreasureReward)
                + BigDoubleBridge.ToNew(quantity);
            if (total < MaxSamples)
            {
                return true;
            }

            DebounceFrame debouncer = PartialDebouncerField?.GetValue(null) as DebounceFrame;
            if (debouncer != null && !debouncer.IsAvailable())
            {
                __result = new List<TreasurePoolSO.TreasurePoolResult>();
                return false;
            }

            debouncer?.Trigger();
            BigDouble whole = total.floor();
            BigDouble fractional = total - whole;
            if (!(fractional >= BigDouble.Zero))
            {
                fractional = BigDouble.Zero;
            }
            __instance.partialTreasureReward = BigDoubleBridge.ToOld(fractional);

            BigDouble portion = BigDouble.Floor(whole / MaxSamples);
            if (!(portion > BigDouble.Zero))
            {
                portion = BigDouble.One;
            }

            BigDouble remainderBig = whole - portion * MaxSamples;
            if (remainderBig >= MaxSamples)
            {
                BigDouble extraPortions = BigDouble.Floor(remainderBig / MaxSamples);
                portion += extraPortions;
                remainderBig -= extraPortions * MaxSamples;
            }
            int remainder = remainderBig > BigDouble.Zero
                ? remainderBig.ToInt()
                : 0;
            if (remainder < 0)
            {
                remainder = 0;
            }
            else if (remainder >= MaxSamples)
            {
                remainder = MaxSamples - 1;
            }

            int resultCount = MaxSamples + remainder;
            Dictionary<TreasurePoolSO, TreasurePoolSO_Helpers.PoolContext> cache =
                TreasurePoolSO_Helpers.GetSampleCache();
            Dictionary<TreasurePoolSO, int> foundCounts = new();
            List<TreasurePoolSO.TreasurePoolResult> results = new(resultCount);
            for (int i = 0; i < resultCount; i++)
            {
                TreasurePoolSO.TreasurePoolResult result =
                    TreasurePoolSO_Helpers.PickOne(__instance, scaling, cache, foundCounts);
                if (result.consumable != null)
                {
                    ConsumableSO_Helpers.GainBig(
                        result.consumable,
                        result.scaling,
                        i < MaxSamples ? portion : BigDouble.One,
                        isFree: false,
                        checkDebounce: false);
                }
                results.Add(result);
            }
            foreach (KeyValuePair<TreasurePoolSO, int> found in foundCounts)
            {
                found.Key.IncreaseTreasuresFound(found.Value);
            }

            __result = results;
            return false;
        }
    }
}
