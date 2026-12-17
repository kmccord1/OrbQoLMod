using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using OrbQoLMod.Helpers;
using Stacked;

namespace OrbQoLMod.Patches
{
    using BigDouble = BreakEternity.BigDouble;

    internal static class QueueStack_Helpers
    {
        private sealed class Box
        {
            public BigDouble Value;
            public int Mirror;
        }

        private static readonly ConditionalWeakTable<object, Box> Quantities = new();
        private static readonly ConditionalWeakTable<object, Box> Totals = new();

        private static Box GetBox(
            ConditionalWeakTable<object, Box> table, object key, int mirror)
        {
            Box box = table.GetValue(key, _ => new Box
            {
                Value = mirror,
                Mirror = mirror
            });
            if (mirror != box.Mirror)
            {
                box.Value = mirror;
                box.Mirror = mirror;
            }
            return box;
        }

        public static BigDouble GetEntryQuantity(AbstractStackedEntry<IActionable> entry)
        {
            return StackSidecar_Helpers.GetEntryQuantity(entry);
        }

        public static void SetEntryQuantity(
            AbstractStackedEntry<IActionable> entry, BigDouble value)
        {
            StackSidecar_Helpers.SetEntryQuantity(entry, value);
        }

        public static void AddEntryQuantity(
            AbstractStackedEntry<IActionable> entry, BigDouble amount)
        {
            StackSidecar_Helpers.AddEntryQuantity(entry, amount);
        }

        public static void RemoveEntryQuantity(
            AbstractStackedEntry<IActionable> entry, BigDouble amount)
        {
            StackSidecar_Helpers.RemoveEntryQuantity(entry, amount);
        }

        public static BigDouble GetTotal(StackedIdRecord<IActionable> record)
        {
            return StackSidecar_Helpers.GetTotal(record);
        }

        public static void SetTotal(StackedIdRecord<IActionable> record, BigDouble value)
        {
            StackSidecar_Helpers.SetTotal(record, value);
        }

        public static BigDouble RecalculateTotal(StackedIdRecord<IActionable> record)
        {
            BigDouble total = StackSidecar_Helpers.GetTotal(record);
            StackSidecar_Helpers.SetTotal(record, total);
            return total;
        }

        public static void AddBig(
            StackedIdRecord<IActionable> record, IActionable item, BigDouble amount)
        {
            if (record == null || item == null || amount <= 0)
            {
                return;
            }

            StackedIdEntry<IActionable> entry =
                record.GetEntry(item) as StackedIdEntry<IActionable>;
            if (entry == null)
            {
                record.CreateRecord(item, 0);
                entry = record.GetEntry(item) as StackedIdEntry<IActionable>;
            }
            if (entry == null)
            {
                return;
            }

            AddEntryQuantity(entry, amount);
            SetTotal(record, GetTotal(record) + amount);
        }

        public static void RemoveBig(
            StackedIdRecord<IActionable> record, IActionable item, BigDouble amount)
        {
            if (record == null || item == null || amount <= 0)
            {
                return;
            }

            StackedIdEntry<IActionable> entry =
                record.GetEntry(item) as StackedIdEntry<IActionable>;
            if (entry == null)
            {
                return;
            }

            BigDouble available = GetEntryQuantity(entry);
            BigDouble removed = BigDouble.Min(available, amount);
            SetEntryQuantity(entry, available - removed);
            SetTotal(record, BigDouble.Max(GetTotal(record) - removed, BigDouble.Zero));
            if (GetEntryQuantity(entry) <= 0)
            {
                record.RemoveRecord(item);
            }
            record.observable++;
        }

        public static BigDouble GetEntryQuantity(
            StackedIdRecord<IActionable> record, IActionable item)
        {
            return record?.GetEntry(item) is AbstractStackedEntry<IActionable> entry
                ? GetEntryQuantity(entry)
                : BigDouble.Zero;
        }
    }

    internal static class GlyphStack_Helpers
    {
        public static BigDouble GetEntryQuantity(AbstractStackedEntry<GlyphSO> entry)
        {
            return StackSidecar_Helpers.GetEntryQuantity(entry);
        }

        public static void SetEntryQuantity(
            AbstractStackedEntry<GlyphSO> entry, BigDouble value)
        {
            StackSidecar_Helpers.SetEntryQuantity(entry, value);
        }

        public static void AddEntryQuantity(
            AbstractStackedEntry<GlyphSO> entry, BigDouble amount)
        {
            StackSidecar_Helpers.AddEntryQuantity(entry, amount);
        }

        public static void RemoveEntryQuantity(
            AbstractStackedEntry<GlyphSO> entry, BigDouble amount)
        {
            StackSidecar_Helpers.RemoveEntryQuantity(entry, amount);
        }

        public static BigDouble GetTotal(StackedIdRecord<GlyphSO> record)
        {
            return StackSidecar_Helpers.GetTotal(record);
        }

        public static void SetTotal(StackedIdRecord<GlyphSO> record, BigDouble value)
        {
            StackSidecar_Helpers.SetTotal(record, value);
        }

        public static BigDouble RecalculateTotal(StackedIdRecord<GlyphSO> record)
        {
            BigDouble total = StackSidecar_Helpers.GetTotal(record);
            StackSidecar_Helpers.SetTotal(record, total);
            return total;
        }

        public static int SaturatingTotal(StackedIdRecord<GlyphSO> record)
        {
            return StackSidecar_Helpers.SaturatingTotal(record);
        }

        public static void AddBig(
            StackedIdRecord<GlyphSO> record, GlyphSO item, BigDouble amount)
        {
            if (record == null || item == null || amount <= 0)
            {
                return;
            }

            StackedIdEntry<GlyphSO> entry =
                record.GetEntry(item) as StackedIdEntry<GlyphSO>;
            if (entry == null)
            {
                record.CreateRecord(item, 0);
                entry = record.GetEntry(item) as StackedIdEntry<GlyphSO>;
            }
            if (entry == null)
            {
                return;
            }

            AddEntryQuantity(entry, amount);
            RecalculateTotal(record);
            record.observable++;
        }

        public static void RemoveBig(
            StackedIdRecord<GlyphSO> record, GlyphSO item, BigDouble amount)
        {
            if (record == null || item == null || amount <= 0)
            {
                return;
            }

            StackedIdEntry<GlyphSO> entry =
                record.GetEntry(item) as StackedIdEntry<GlyphSO>;
            if (entry == null)
            {
                return;
            }

            BigDouble available = GetEntryQuantity(entry);
            SetEntryQuantity(entry, available - BigDouble.Min(available, amount));
            RecalculateTotal(record);
            if (GetEntryQuantity(entry) <= 0)
            {
                record.RemoveRecord(item);
            }
            record.observable++;
        }

        public static void CopyQuantities(
            StackedIdRecord<GlyphSO> source, StackedIdRecord<GlyphSO> target)
        {
            if (source == null || target == null)
            {
                return;
            }

            foreach (StackedIdEntry<GlyphSO> entry in source.ToList())
            {
                GlyphSO glyph = entry.GetItem();
                if (glyph == null)
                {
                    continue;
                }

                StackedIdEntry<GlyphSO> targetEntry =
                    target.GetEntry(glyph) as StackedIdEntry<GlyphSO>;
                if (targetEntry == null)
                {
                    target.CreateRecord(glyph, 0);
                    targetEntry = target.GetEntry(glyph) as StackedIdEntry<GlyphSO>;
                }
                SetEntryQuantity(targetEntry, GetEntryQuantity(entry));
            }
            RecalculateTotal(target);
        }
        public static void CopyEntryQuantities(
            IEnumerable<StackedIdEntry<GlyphSO>> source,
            AbstractStackedRecord<GlyphSO, StackedIdEntry<GlyphSO>> target)
        {
            if (source == null || target == null)
            {
                return;
            }

            foreach (StackedIdEntry<GlyphSO> entry in source)
            {
                if (entry == null)
                {
                    continue;
                }

                GlyphSO glyph = entry.GetItem();
                if (glyph == null)
                {
                    continue;
                }

                StackedIdEntry<GlyphSO> targetEntry =
                    target.GetEntry(glyph) as StackedIdEntry<GlyphSO>;
                if (targetEntry == null)
                {
                    continue;
                }
                SetEntryQuantity(targetEntry, GetEntryQuantity(entry));
            }
            StackSidecar_Helpers.SetTotal(target, StackSidecar_Helpers.GetTotal(target));
        }

        public static BigDouble GetStacks(
            StackableListVariable<GlyphSO> list, GlyphSO item)
        {
            return list?.itemStack?.GetEntry(item) is AbstractStackedEntry<GlyphSO> entry
                ? GetEntryQuantity(entry)
                : BigDouble.Zero;
        }

        public static void StackBig(
            StackableListVariable<GlyphSO> list, GlyphSO item, BigDouble amount)
        {
            if (list == null || item == null || amount <= 0)
            {
                return;
            }

            if (!list.Contains(item))
            {
                if (!list.HasEmptySpot())
                {
                    return;
                }
                list.Add(item);
            }
            AddBig(list.itemStack, item, amount);
        }

        public static void UnstackBig(
            StackableListVariable<GlyphSO> list, GlyphSO item, BigDouble amount)
        {
            if (list == null || item == null || amount <= 0 || !list.Contains(item))
            {
                return;
            }

            RemoveBig(list.itemStack, item, amount);
            if (!list.itemStack.Contains(item))
            {
                list.Remove(item);
            }
        }
    }
    [HarmonyPatch]
    internal static class StackRecord_CalcTotalStacks
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            foreach (Type type in StackRecordTypes.Values)
            {
                MethodInfo method = AccessTools.Method(type, "CalcTotalStacks");
                if (method != null)
                {
                    yield return method;
                }
            }
        }

        [HarmonyPrefix]
        private static bool Prefix(object __instance, ref int __result)
        {
            if (__instance == null)
            {
                return true;
            }
            __result = StackSidecar_Helpers.SaturatingTotal(__instance);
            return false;
        }
    }

    [HarmonyPatch]
    internal static class StackRecord_GetTotalStacks
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            foreach (Type type in StackRecordTypes.Values)
            {
                MethodInfo method = AccessTools.Method(type, "GetTotalStacks");
                if (method != null)
                {
                    yield return method;
                }
            }
        }

        [HarmonyPrefix]
        private static bool Prefix(object __instance, ref int __result)
        {
            if (__instance == null)
            {
                return true;
            }
            __result = StackSidecar_Helpers.SaturatingTotal(__instance);
            return false;
        }
    }

    [HarmonyPatch]
    internal static class StackRecord_IsEmpty
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            foreach (Type type in StackRecordTypes.Values)
            {
                MethodInfo method = AccessTools.Method(type, "IsEmpty");
                if (method != null)
                {
                    yield return method;
                }
            }
        }

        [HarmonyPrefix]
        private static bool Prefix(object __instance, ref bool __result)
        {
            if (__instance == null)
            {
                return true;
            }
            __result = StackSidecar_Helpers.IsEmpty(__instance);
            return false;
        }
    }

    [HarmonyPatch]
    internal static class StackRecord_GetQuantity
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            foreach (Type type in StackRecordTypes.Values)
            {
                MethodInfo method = AccessTools.Method(type, "GetQuantity");
                if (method != null)
                {
                    yield return method;
                }
            }
        }

        [HarmonyPrefix]
        private static bool Prefix(object __instance, object __0, ref int __result)
        {
            if (__instance == null)
            {
                return true;
            }
            __result = StackSidecar_Helpers.GetItemQuantity(__instance, __0).ToInt();
            return false;
        }
    }

    [HarmonyPatch]
    internal static class StackRecord_GetQuantityTest
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            foreach (Type type in StackRecordTypes.Values)
            {
                MethodInfo method = AccessTools.Method(type, "GetQuantityTest");
                if (method != null)
                {
                    yield return method;
                }
            }
        }

        [HarmonyPrefix]
        private static bool Prefix(object __instance, object __0, ref int __result)
        {
            if (__instance == null)
            {
                return true;
            }
            __result = StackSidecar_Helpers.GetItemQuantity(__instance, __0).ToInt();
            return false;
        }
    }

    [HarmonyPatch]
    internal static class StackRecord_GetOtherStacks
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            foreach (Type type in StackRecordTypes.Values)
            {
                MethodInfo method = AccessTools.Method(type, "GetOtherStacks");
                if (method != null)
                {
                    yield return method;
                }
            }
        }

        [HarmonyPrefix]
        private static bool Prefix(object __instance, object __0, ref int __result)
        {
            if (__instance == null)
            {
                return true;
            }
            __result = BigDouble.Max(
                StackSidecar_Helpers.GetTotal(__instance)
                - StackSidecar_Helpers.GetItemQuantity(__instance, __0),
                BigDouble.Zero).ToInt();
            return false;
        }
    }
    [HarmonyPatch(typeof(AbstractStackedRecord<GlyphSO, StackedIdEntry<GlyphSO>>), "ImportItems")]
    internal static class StackRecord_ImportItems
    {
        [HarmonyPostfix]
        private static void Postfix(object __instance, object __0)
        {
            if (__instance is StackedIdRecord<GlyphSO> record
                && __0 is List<StackedIdEntry<GlyphSO>> entries)
            {
                GlyphStack_Helpers.CopyEntryQuantities(entries, record);
            }
        }
    }

    [HarmonyPatch(typeof(AbstractStackedRecord<GlyphSO, StackedIdEntry<GlyphSO>>), "Add")]
    internal static class StackRecord_Add
    {
        [HarmonyPrefix]
        private static bool Prefix(object __instance, object __0, int __1)
        {
            if (!(__instance is StackedIdRecord<GlyphSO> record)
                || !(__0 is GlyphSO glyph) || __1 <= 0)
            {
                return true;
            }

            GlyphStack_Helpers.AddBig(record, glyph, new BigDouble(__1));
            return false;
        }
    }

    [HarmonyPatch(typeof(AbstractStackedRecord<GlyphSO, StackedIdEntry<GlyphSO>>), "Remove")]
    internal static class StackRecord_Remove
    {
        [HarmonyPrefix]
        private static bool Prefix(object __instance, object __0, int __1)
        {
            if (!(__instance is StackedIdRecord<GlyphSO> record)
                || !(__0 is GlyphSO glyph) || __1 <= 0)
            {
                return true;
            }

            GlyphStack_Helpers.RemoveBig(record, glyph, new BigDouble(__1));
            return false;
        }
    }

    internal static class StackRecordTypes
    {
        public static readonly Type[] Values = Build();

        private static Type[] Build()
        {
            Type[] itemTypes =
            {
                typeof(EquipmentSO),
                typeof(GlyphSO),
                typeof(IActionable),
                typeof(AlchemyRecipeSO),
                typeof(CraftingRecipeSO),
                typeof(HarvestElementSO),
                typeof(HarvestTypeSO),
                typeof(ConsumableSO),
                typeof(TimeRuneSO),
                typeof(ResearchSO),
                typeof(UpgradeSO),
                typeof(StructureSO),
                typeof(SpellRecipeSO),
                typeof(SpellTypeSO),
                typeof(PlotNodeSO),
                typeof(CharacterSO),
                typeof(IdScriptableObject)
            };

            List<Type> types = new();
            foreach (Type itemType in itemTypes)
            {
                try
                {
                    Type entryType = typeof(StackedIdEntry<>).MakeGenericType(itemType);
                    types.Add(typeof(AbstractStackedRecord<,>).MakeGenericType(itemType, entryType));
                }
                catch
                {
                }
            }
            return types.ToArray();
        }
    }
}