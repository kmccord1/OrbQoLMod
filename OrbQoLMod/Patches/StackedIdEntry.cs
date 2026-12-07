using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using HarmonyLib;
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
            if (entry == null)
            {
                return BigDouble.Zero;
            }

            Box box = GetBox(Quantities, entry, entry.q);
            return box.Value;
        }

        public static void SetEntryQuantity(
            AbstractStackedEntry<IActionable> entry, BigDouble value)
        {
            if (entry == null)
            {
                return;
            }

            value = BigDouble.Max(value, BigDouble.Zero).floor();
            Box box = GetBox(Quantities, entry, entry.q);
            box.Value = value;
            entry.q = value.ToInt();
            box.Mirror = entry.q;
        }

        public static void AddEntryQuantity(
            AbstractStackedEntry<IActionable> entry, BigDouble amount)
        {
            SetEntryQuantity(entry, GetEntryQuantity(entry) + amount);
        }

        public static void RemoveEntryQuantity(
            AbstractStackedEntry<IActionable> entry, BigDouble amount)
        {
            SetEntryQuantity(entry, GetEntryQuantity(entry) - amount);
        }

        public static BigDouble GetTotal(StackedIdRecord<IActionable> record)
        {
            if (record == null)
            {
                return BigDouble.Zero;
            }

            Box box = GetBox(Totals, record, record.totalStacks);
            return box.Value;
        }

        public static void SetTotal(StackedIdRecord<IActionable> record, BigDouble value)
        {
            if (record == null)
            {
                return;
            }

            value = BigDouble.Max(value, BigDouble.Zero).floor();
            Box box = GetBox(Totals, record, record.totalStacks);
            box.Value = value;
            record.totalStacks = value.ToInt();
            box.Mirror = record.totalStacks;
        }

        public static BigDouble RecalculateTotal(StackedIdRecord<IActionable> record)
        {
            if (record == null)
            {
                return BigDouble.Zero;
            }

            BigDouble total = BigDouble.Zero;
            foreach (StackedIdEntry<IActionable> entry in record.ToList())
            {
                total += GetEntryQuantity(entry);
            }
            SetTotal(record, total);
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
        }

        public static BigDouble GetEntryQuantity(
            StackedIdRecord<IActionable> record, IActionable item)
        {
            return record?.GetEntry(item) is AbstractStackedEntry<IActionable> entry
                ? GetEntryQuantity(entry)
                : BigDouble.Zero;
        }
    }

}
