using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Linq.Expressions;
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
        private static readonly ConcurrentDictionary<Type, Func<object, IEnumerable>> GetItemsAccessors = new();
        private static readonly ConcurrentDictionary<(Type, Type), Func<object, object, object>> GetEntryAccessors = new();
        private static readonly ConcurrentDictionary<Type, Func<object, BigDouble>> GetTotalAccessors = new();
        private static readonly ConcurrentDictionary<Type, FieldInfo> TotalFields = new();

        [ThreadStatic] private static Type _lastQuantityType;
        [ThreadStatic] private static FieldInfo _lastQuantityField;
        [ThreadStatic] private static Type _lastTotalType;
        [ThreadStatic] private static Func<object, BigDouble> _lastTotalAccessor;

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
            if (type == _lastQuantityType)
            {
                return _lastQuantityField;
            }
            FieldInfo resolved = QuantityFields.GetOrAdd(type, static t =>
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
            _lastQuantityType = type;
            _lastQuantityField = resolved;
            return resolved;
        }

        private static MethodInfo GetGetItemsMethod(Type type)
        {
            return GetItemMethods.GetOrAdd(
                type, static t => t.GetMethod("GetItems", BindingFlags.Instance | BindingFlags.Public));
        }

        private static Func<object, IEnumerable> GetItemsAccessor(Type type)
        {
            return GetItemsAccessors.GetOrAdd(type, static t =>
            {
                MethodInfo method = GetGetItemsMethod(t);
                if (method == null || !typeof(IEnumerable).IsAssignableFrom(method.ReturnType))
                {
                    return static _ => null;
                }
                ParameterExpression record = Expression.Parameter(typeof(object), "record");
                MethodCallExpression call = Expression.Call(
                    Expression.Convert(record, method.DeclaringType), method);
                return Expression.Lambda<Func<object, IEnumerable>>(
                    Expression.Convert(call, typeof(IEnumerable)), record).Compile();
            });
        }

        private static Func<object, BigDouble> GetTotalAccessor(Type type)
        {
            return GetTotalAccessors.GetOrAdd(type, static t =>
            {
                try
                {
                    FieldInfo field = null;
                    for (Type current = t; current != null; current = current.BaseType)
                    {
                        field = current.GetField(
                            "dictionary", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                        if (field != null)
                        {
                            break;
                        }
                    }

                    if (field == null)
                    {
                        return static record => GetTotalSlow(record);
                    }

                    Type dictionaryType = field.FieldType;
                    MethodInfo getEnumerator = dictionaryType.GetMethod("GetEnumerator", Type.EmptyTypes);
                    Type enumeratorType = getEnumerator?.ReturnType;
                    PropertyInfo currentProperty = enumeratorType?.GetProperty("Current");
                    PropertyInfo valueProperty = currentProperty?.PropertyType.GetProperty("Value");
                    MethodInfo moveNext = enumeratorType?.GetMethod("MoveNext", Type.EmptyTypes);
                    MethodInfo dispose = enumeratorType?.GetMethod("Dispose", Type.EmptyTypes);
                    MethodInfo add = typeof(BigDouble).GetMethod(
                        "op_Addition",
                        BindingFlags.Public | BindingFlags.Static,
                        null,
                        new[] { typeof(BigDouble), typeof(BigDouble) },
                        null);
                    if (getEnumerator == null || currentProperty == null || valueProperty == null
                        || moveNext == null || add == null)
                    {
                        return static record => GetTotalSlow(record);
                    }

                    ParameterExpression record = Expression.Parameter(typeof(object), "record");
                    ParameterExpression total = Expression.Variable(typeof(BigDouble), "total");
                    ParameterExpression dictionary = Expression.Variable(dictionaryType, "dictionary");
                    ParameterExpression enumerator = Expression.Variable(enumeratorType, "enumerator");
                    ParameterExpression entry = Expression.Variable(currentProperty.PropertyType, "entry");
                    LabelTarget breakLabel = Expression.Label(typeof(void));
                    MethodInfo getQuantity = typeof(StackSidecar_Helpers).GetMethod(
                        nameof(GetEntryQuantity), BindingFlags.Static | BindingFlags.Public);
                    Expression loop = Expression.Loop(
                        Expression.IfThenElse(
                            Expression.Call(enumerator, moveNext),
                            Expression.Block(
                                Expression.Assign(entry, Expression.Property(enumerator, currentProperty)),
                                Expression.Assign(
                                    total,
                                    Expression.Call(
                                        add,
                                        total,
                                        Expression.Call(
                                            getQuantity,
                                            Expression.Convert(
                                                Expression.Property(entry, valueProperty),
                                                typeof(object)))))),
                            Expression.Break(breakLabel)),
                        breakLabel);
                    Expression body = Expression.Block(
                        new[] { total, dictionary, enumerator, entry },
                        Expression.Assign(total, Expression.Constant(BigDouble.Zero, typeof(BigDouble))),
                        Expression.Assign(
                            dictionary,
                            Expression.Field(Expression.Convert(record, field.DeclaringType), field)),
                        Expression.IfThen(
                            Expression.NotEqual(dictionary, Expression.Constant(null, dictionaryType)),
                            Expression.Block(
                                Expression.Assign(enumerator, Expression.Call(dictionary, getEnumerator)),
                                (dispose == null
                                    ? loop
                                    : Expression.TryFinally(loop, Expression.Call(enumerator, dispose))))),
                        total);
                    return Expression.Lambda<Func<object, BigDouble>>(body, record).Compile();
                }
                catch
                {
                    return static record => GetTotalSlow(record);
                }
            });
        }

        private static Func<object, object, object> GetEntryAccessor(Type recordType, Type itemType)
        {
            return GetEntryAccessors.GetOrAdd((recordType, itemType), static key =>
            {
                MethodInfo method = GetEntryMethods.GetOrAdd(
                    key.Item1,
                    static (type, arg) => type.GetMethod(
                        "GetEntry",
                        BindingFlags.Instance | BindingFlags.Public,
                        null,
                        new[] { arg },
                        null),
                    key.Item2);
                if (method == null)
                {
                    return static (_, _) => null;
                }
                ParameterExpression record = Expression.Parameter(typeof(object), "record");
                ParameterExpression item = Expression.Parameter(typeof(object), "item");
                MethodCallExpression call = Expression.Call(
                    Expression.Convert(record, method.DeclaringType),
                    method,
                    Expression.Convert(item, method.GetParameters()[0].ParameterType));
                return Expression.Lambda<Func<object, object, object>>(
                    Expression.Convert(call, typeof(object)), record, item).Compile();
            });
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

            object entry = GetEntryAccessor(record.GetType(), item.GetType())(record, item);
            return GetEntryQuantity(entry);
        }
        private static BigDouble GetTotalSlow(object record)
        {
            if (record == null)
            {
                return BigDouble.Zero;
            }

            BigDouble total = BigDouble.Zero;
            if (GetItemsAccessor(record.GetType())(record) is IEnumerable items)
            {
                Type itemType = null;
                Func<object, object, object> getEntry = null;
                foreach (object item in items)
                {
                    if (item == null)
                    {
                        continue;
                    }

                    itemType ??= item.GetType();
                    getEntry ??= GetEntryAccessor(record.GetType(), itemType);
                    object entry = getEntry(record, item);
                    total += GetEntryQuantity(entry);
                }
            }

            return total;
        }

        public static BigDouble GetTotal(object record)
        {
            if (record == null)
            {
                return BigDouble.Zero;
            }
            Type type = record.GetType();
            Func<object, BigDouble> accessor = _lastTotalAccessor;
            if (type != _lastTotalType)
            {
                accessor = GetTotalAccessor(type);
                _lastTotalType = type;
                _lastTotalAccessor = accessor;
            }
            return accessor(record);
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
