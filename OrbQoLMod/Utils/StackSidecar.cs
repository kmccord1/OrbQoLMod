using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace OrbQoLMod.Helpers
{
    using BigDouble = BreakEternity.BigDouble;

    internal static class StackSidecar_Helpers
    {
        private sealed class Box
        {
            public BigDouble Value;
            public int Mirror;
        }

        private static readonly ConditionalWeakTable<object, Box> Quantities = new();
        private static readonly ConditionalWeakTable<object, Box> Totals = new();
        private static readonly ConcurrentDictionary<Type, FieldInfo> QuantityFields = new();
        private static readonly ConcurrentDictionary<Type, MethodInfo> GetItemMethods = new();
        private static readonly ConcurrentDictionary<Type, MethodInfo> GetEntryMethods = new();
        private static readonly ConcurrentDictionary<Type, FieldInfo> TotalFields = new();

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
                // Do not collapse an overflowed BigDouble to the clamped int
                // mirror when some vanilla path writes int.MaxValue.
                if (!(box.Value > int.MaxValue && mirror == int.MaxValue))
                {
                    box.Value = mirror;
                }
                box.Mirror = mirror;
            }
            return box;
        }

        private static FieldInfo GetQuantityField(Type type)
        {
            return QuantityFields.GetOrAdd(type, static t =>
            {
                for (Type current = t; current != null; current = current.BaseType)
                {
                    FieldInfo field = current.GetField(
                        "q", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                    if (field != null)
                    {
                        return field;
                    }
                }
                return null;
            });
        }

        private static MethodInfo GetGetItemsMethod(Type type)
        {
            return GetItemMethods.GetOrAdd(
                type, static t => t.GetMethod("GetItems", BindingFlags.Instance | BindingFlags.Public));
        }

        public static BigDouble GetEntryQuantity(object entry)
        {
            if (entry == null)
            {
                return BigDouble.Zero;
            }

            FieldInfo field = GetQuantityField(entry.GetType());
            int mirror = field != null ? (int)field.GetValue(entry) : 0;
            return GetBox(Quantities, entry, mirror).Value;
        }

        public static void SetEntryQuantity(object entry, BigDouble value)
        {
            if (entry == null)
            {
                return;
            }

            if (BigDouble.IsNaN(value))
            {
                value = BigDouble.Zero;
            }
            value = BigDouble.Max(value, BigDouble.Zero).floor();

            FieldInfo field = GetQuantityField(entry.GetType());
            int mirror = field != null ? (int)field.GetValue(entry) : 0;
            Box box = GetBox(Quantities, entry, mirror);
            box.Value = value;
            if (field != null)
            {
                field.SetValue(entry, value.ToInt());
                box.Mirror = value.ToInt();
            }
        }

        public static BigDouble AddEntryQuantity(object entry, BigDouble amount)
        {
            BigDouble value = GetEntryQuantity(entry) + amount;
            SetEntryQuantity(entry, value);
            return value;
        }

        public static BigDouble RemoveEntryQuantity(object entry, BigDouble amount)
        {
            BigDouble value = BigDouble.Max(
                GetEntryQuantity(entry) - BigDouble.Max(amount, BigDouble.Zero),
                BigDouble.Zero);
            SetEntryQuantity(entry, value);
            return value;
        }

        public static BigDouble GetItemQuantity(object record, object item)
        {
            if (record == null || item == null)
            {
                return BigDouble.Zero;
            }

            MethodInfo getEntry = GetEntryMethods.GetOrAdd(
                record.GetType(),
                static (type, arg) => type.GetMethod(
                    "GetEntry",
                    BindingFlags.Instance | BindingFlags.Public,
                    null,
                    new[] { arg },
                    null),
                item.GetType());
            object entry = getEntry?.Invoke(record, new[] { item });
            return GetEntryQuantity(entry);
        }
        public static BigDouble GetTotal(object record)
        {
            if (record == null)
            {
                return BigDouble.Zero;
            }

            BigDouble total = BigDouble.Zero;
            MethodInfo getItems = GetGetItemsMethod(record.GetType());
            if (getItems?.Invoke(record, null) is IEnumerable items)
            {
                Type itemType = null;
                foreach (object item in items)
                {
                    if (item == null)
                    {
                        continue;
                    }

                    itemType ??= item.GetType();
                    MethodInfo getEntry = GetEntryMethods.GetOrAdd(
                        record.GetType(),
                        static (type, arg) => type.GetMethod(
                            "GetEntry",
                            BindingFlags.Instance | BindingFlags.Public,
                            null,
                            new[] { arg },
                            null),
                        itemType);
                    object entry = getEntry?.Invoke(record, new[] { item });
                    total += GetEntryQuantity(entry);
                }
            }

            return total;
        }

        public static void SetTotal(object record, BigDouble value)
        {
            if (record == null)
            {
                return;
            }

            if (BigDouble.IsNaN(value))
            {
                value = BigDouble.Zero;
            }
            value = BigDouble.Max(value, BigDouble.Zero).floor();
            Box box = Totals.GetValue(record, static _ => new Box());
            box.Value = value;
            box.Mirror = value.ToInt();

            FieldInfo field = TotalFields.GetOrAdd(record.GetType(), static type =>
            {
                for (Type current = type; current != null; current = current.BaseType)
                {
                    FieldInfo candidate = current.GetField(
                        "totalStacks", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                    if (candidate != null)
                    {
                        return candidate;
                    }
                }
                return null;
            });
            field?.SetValue(record, box.Mirror);
        }

        public static int SaturatingTotal(object record)
        {
            return GetTotal(record).ToInt();
        }

        public static bool IsEmpty(object record)
        {
            return !(GetTotal(record) > 0);
        }
    }
}
