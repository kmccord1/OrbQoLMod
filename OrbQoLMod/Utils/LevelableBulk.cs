using System;
using OrbQoLMod.Patches;

namespace OrbQoLMod.Helpers
{
    using BigDouble = BreakEternity.BigDouble;

    internal static class LevelableBulk_Helpers
    {
        public static bool UsesBulk
        {
            get
            {
                int selection = MultiBuy_Helpers.Selection;
                return selection != 1 && MultiBuy_Helpers.MaxOption != 1;
            }
        }

        public static BigDouble Resolve(BigDouble max)
        {
            return MultiBuy_Helpers.Resolve(max);
        }

        public static BigDouble CapToInt(BigDouble value)
        {
            return BigDouble.Min(value, int.MaxValue);
        }

        public static int ToIntClamped(BigDouble value)
        {
            return value >= int.MaxValue ? int.MaxValue : value.ToInt();
        }

        public static BigDouble GetPaidMax(ILevelable item)
        {
            BigDouble raw = item switch
            {
                GlyphSO glyph => GlyphSO_LevelHelpers.GetPaidMax(glyph),
                EquipmentTypeSO equipmentType => EquipmentTypeSO_LevelHelpers.GetPaidMax(equipmentType),
                ResourceTypeSO resourceType => ResourceTypeSO_LevelHelpers.GetPaidMax(resourceType),
                TimeRuneSO timeRune => TimeRuneSO_LevelHelpers.GetPaidMax(timeRune),
                _ => BigDouble.One
            };
            return LevelableCost_Helpers.ClampToAffordable(
                raw, count => GetBatchCost(item, count));
        }

        public static BigDouble GetFreeMax(ILevelable item)
        {
            switch (item)
            {
                case GlyphSO glyph:
                    return GlyphSO_LevelHelpers.GetFreeMax(glyph);
                case EquipmentTypeSO equipmentType:
                    return EquipmentTypeSO_LevelHelpers.GetFreeMax(equipmentType);
                case ResourceTypeSO resourceType:
                    return ResourceTypeSO_LevelHelpers.GetFreeMax(resourceType);
                default:
                    return BigDouble.Zero;
            }
        }

        public static void PurchasePaid(ILevelable item, BigDouble count)
        {
            if (item == null || count <= 0)
            {
                return;
            }

            switch (item)
            {
                case GlyphSO glyph:
                    GlyphSO_LevelHelpers.AddPurchasedLevels(glyph, count);
                    break;
                case EquipmentTypeSO equipmentType:
                    EquipmentTypeSO_LevelHelpers.AddPurchasedLevels(equipmentType, count);
                    break;
                case ResourceTypeSO resourceType:
                    ResourceTypeSO_LevelHelpers.AddPurchasedLevels(resourceType, count);
                    break;
                case TimeRuneSO timeRune:
                    TimeRuneSO_LevelHelpers.AddRuneLevels(timeRune, count);
                    break;
            }
        }

        public static void PurchaseFree(ILevelable item, BigDouble count)
        {
            if (item == null || count <= 0)
            {
                return;
            }

            switch (item)
            {
                case GlyphSO glyph:
                    GlyphSO_LevelHelpers.AddFreeLevels(glyph, count);
                    break;
                case EquipmentTypeSO equipmentType:
                    EquipmentTypeSO_LevelHelpers.AddFreeLevels(equipmentType, count);
                    break;
                case ResourceTypeSO resourceType:
                    ResourceTypeSO_LevelHelpers.AddFreeLevels(resourceType, count);
                    break;
            }
        }

        public static string FormatLevel(BigDouble level)
        {
            return Utils.BeautifyNumber(BigDoubleBridge.ToOld(level));
        }

        public static string WithCount(string name, BigDouble count)
        {
            if (!UsesBulk || count <= 1)
            {
                return name;
            }
            return name + " (x" + FormatLevel(count) + ")";
        }

        public static BigDouble GetMaxAdditionalLevels(ILevelable item)
        {
            return CapToInt(GetPaidMax(item));
        }

        private sealed class CountCache
        {
            public int Selection;
            public float NextUpdate;
            public BigDouble Level;
            public BigDouble Paid;
            public BigDouble Free;
            public BigDouble Count;
            public ResourceCostList PaidCost;
            public bool WasBulk;
        }

        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<object, CountCache> Cache = new();

        private static CountCache GetCache(object item)
        {
            return Cache.GetValue(item, static _ => new CountCache());
        }

        public static BigDouble GetPaidMaxCached(ILevelable item)
        {
            if (item == null)
            {
                return BigDouble.Zero;
            }
            CountCache cache = GetCache(item);
            BigDouble level = GetCurrentLevel(item);
            float now = UnityEngine.Time.realtimeSinceStartup;
            int selection = MultiBuy_Helpers.Selection;
            if (cache.Selection != selection || cache.Level != level || now >= cache.NextUpdate)
            {
                cache.Selection = selection;
                cache.Level = level;
                cache.Paid = GetPaidMax(item);
                cache.Free = GetFreeMax(item);
                cache.Count = Resolve(cache.Paid);
                cache.PaidCost = GetBatchCost(item, cache.Count);
                cache.NextUpdate = now + 0.25f;
            }
            return cache.Paid;
        }

        public static BigDouble GetFreeMaxCached(ILevelable item)
        {
            if (item == null)
            {
                return BigDouble.Zero;
            }
            CountCache cache = GetCache(item);
            BigDouble level = GetCurrentLevel(item);
            float now = UnityEngine.Time.realtimeSinceStartup;
            int selection = MultiBuy_Helpers.Selection;
            if (cache.Selection != selection || cache.Level != level || now >= cache.NextUpdate)
            {
                cache.Selection = selection;
                cache.Level = level;
                cache.Paid = GetPaidMax(item);
                cache.Free = GetFreeMax(item);
                cache.Count = Resolve(cache.Paid);
                cache.PaidCost = GetBatchCost(item, cache.Count);
                cache.NextUpdate = now + 0.25f;
            }
            return cache.Free;
        }

        public static ResourceCostList GetBatchCost(ILevelable item, BigDouble count)
        {
            return item switch
            {
                GlyphSO glyph => GlyphSO_LevelHelpers.GetBatchCostAt(
                    glyph, GlyphSO_LevelHelpers.GetPurchasedLevel(glyph), count),
                EquipmentTypeSO equipmentType => EquipmentTypeSO_LevelHelpers.GetBatchCostAt(
                    equipmentType, EquipmentTypeSO_LevelHelpers.GetPurchasedLevel(equipmentType), count),
                ResourceTypeSO resourceType => ResourceTypeSO_LevelHelpers.GetBatchCostAt(
                    resourceType, ResourceTypeSO_LevelHelpers.GetPurchasedLevel(resourceType), count),
                TimeRuneSO timeRune => TimeRuneSO_LevelHelpers.GetBatchUsageCost(timeRune, count),
                _ => new ResourceCostList()
            };
        }

        public static ResourceCostList GetDisplayCost(ILevelable item, bool bulkOn, out bool shouldSet)
        {
            shouldSet = false;
            if (item == null)
            {
                return null;
            }
            CountCache cache = GetCache(item);
            if (bulkOn)
            {
                GetPaidCostCached(item);
                cache.WasBulk = true;
                shouldSet = true;
                return cache.Count > 0 ? cache.PaidCost : item.GetLevelCost();
            }
            if (cache.WasBulk)
            {
                cache.WasBulk = false;
                shouldSet = true;
                return item.GetLevelCost();
            }
            return null;
        }

        public static ResourceCostList GetPaidCostCached(ILevelable item)
        {
            if (item == null)
            {
                return null;
            }
            GetPaidMaxCached(item);
            return GetCache(item).PaidCost;
        }        private static BigDouble GetCurrentLevel(ILevelable item)
        {
            return item switch
            {
                GlyphSO glyph => GlyphSO_LevelHelpers.GetTotalLevel(glyph),
                EquipmentTypeSO equipmentType => EquipmentTypeSO_LevelHelpers.GetTotalLevel(equipmentType),
                ResourceTypeSO resourceType => ResourceTypeSO_LevelHelpers.GetTotalLevel(resourceType),
                TimeRuneSO timeRune => TimeRuneSO_LevelHelpers.GetRuneLevel(timeRune),
                _ => BigDouble.Zero
            };
        }
    }
}



