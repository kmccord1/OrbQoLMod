using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;

namespace OrbQoLMod.Patches
{
    internal static class AbstractListVariable_Helpers
    {
        private static readonly ConcurrentDictionary<Type, Func<object, List<IIncrement>>> Accessors =
            new ConcurrentDictionary<Type, Func<object, List<IIncrement>>>();

        [ThreadStatic] private static Type _lastType;
        [ThreadStatic] private static Func<object, List<IIncrement>> _lastAccessor;

        private static class IncrementCache<T> where T : class
        {
            public static readonly ConditionalWeakTable<AbstractListVariable<T>, List<IIncrement>> Lists =
                new ConditionalWeakTable<AbstractListVariable<T>, List<IIncrement>>();
            public static readonly ConditionalWeakTable<AbstractListVariable<T>, List<ISlowIncrement>> SlowLists =
                new ConditionalWeakTable<AbstractListVariable<T>, List<ISlowIncrement>>();
        }

        private static List<IIncrement> GetIncrementItemsGeneric<T>(AbstractListVariable<T> list) where T : class
        {
            List<T> source = list.value;
            if (source == null)
            {
                return new List<IIncrement>();
            }
            List<IIncrement> result = IncrementCache<T>.Lists.GetOrCreateValue(list);
            int count = source.Count;
            if (result.Count == count)
            {
                bool unchanged = true;
                for (int i = 0; i < count; i++)
                {
                    if (!ReferenceEquals(result[i], source[i]))
                    {
                        unchanged = false;
                        break;
                    }
                }
                if (unchanged)
                {
                    return result;
                }
            }
            result.Clear();
            if (result.Capacity < count)
            {
                result.Capacity = count;
            }
            for (int i = 0; i < count; i++)
            {
                result.Add((IIncrement)(object)source[i]);
            }
            return result;
        }

        private static Func<object, List<IIncrement>> CreateAccessor(Type type)
        {
            Type current = type;
            while (current != null && (!current.IsGenericType
                || current.GetGenericTypeDefinition() != typeof(AbstractListVariable<>)))
            {
                current = current.BaseType;
            }
            if (current == null)
            {
                return static _ => null;
            }
            MethodInfo helper = typeof(AbstractListVariable_Helpers)
                .GetMethod(nameof(GetIncrementItemsGeneric), BindingFlags.Static | BindingFlags.NonPublic)
                .MakeGenericMethod(current.GetGenericArguments()[0]);
            ParameterExpression instance = Expression.Parameter(typeof(object), "list");
            return Expression.Lambda<Func<object, List<IIncrement>>>(
                Expression.Call(helper, Expression.Convert(instance, current)), instance).Compile();
        }

        public static List<IIncrement> GetIncrementItems(object list)
        {
            Type type = list.GetType();
            Func<object, List<IIncrement>> accessor = _lastAccessor;
            if (type != _lastType)
            {
                accessor = Accessors.GetOrAdd(type, CreateAccessor);
                _lastType = type;
                _lastAccessor = accessor;
            }
            return accessor(list);
        }

        private static List<ISlowIncrement> GetSlowIncrementItemsGeneric<T>(AbstractListVariable<T> list) where T : class
        {
            List<T> source = list.value;
            List<ISlowIncrement> result = IncrementCache<T>.SlowLists.GetOrCreateValue(list);
            if (source == null)
            {
                result.Clear();
                return result;
            }
            int count = source.Count;
            if (result.Count == count)
            {
                bool unchanged = true;
                for (int i = 0; i < count; i++)
                {
                    if (!ReferenceEquals(result[i], source[i]))
                    {
                        unchanged = false;
                        break;
                    }
                }
                if (unchanged)
                {
                    return result;
                }
            }
            result.Clear();
            if (result.Capacity < count)
            {
                result.Capacity = count;
            }
            for (int i = 0; i < count; i++)
            {
                result.Add((ISlowIncrement)(object)source[i]);
            }
            return result;
        }

        private static Func<object, List<ISlowIncrement>> CreateSlowAccessor(Type type)
        {
            Type current = type;
            while (current != null && (!current.IsGenericType
                || current.GetGenericTypeDefinition() != typeof(AbstractListVariable<>)))
            {
                current = current.BaseType;
            }
            if (current == null)
            {
                return static _ => null;
            }
            MethodInfo helper = typeof(AbstractListVariable_Helpers)
                .GetMethod(nameof(GetSlowIncrementItemsGeneric), BindingFlags.Static | BindingFlags.NonPublic)
                .MakeGenericMethod(current.GetGenericArguments()[0]);
            ParameterExpression instance = Expression.Parameter(typeof(object), "list");
            return Expression.Lambda<Func<object, List<ISlowIncrement>>>(
                Expression.Call(helper, Expression.Convert(instance, current)), instance).Compile();
        }

        private static readonly ConcurrentDictionary<Type, Func<object, List<ISlowIncrement>>> SlowAccessors =
            new ConcurrentDictionary<Type, Func<object, List<ISlowIncrement>>>();
        [ThreadStatic] private static Type _lastSlowType;
        [ThreadStatic] private static Func<object, List<ISlowIncrement>> _lastSlowAccessor;

        public static List<ISlowIncrement> GetSlowIncrementItems(object list)
        {
            Type type = list.GetType();
            Func<object, List<ISlowIncrement>> accessor = _lastSlowAccessor;
            if (type != _lastSlowType)
            {
                accessor = SlowAccessors.GetOrAdd(type, CreateSlowAccessor);
                _lastSlowType = type;
                _lastSlowAccessor = accessor;
            }
            return accessor(list);
        }

        private static bool IsAnyAvailableGeneric<T>(AbstractListVariable<T> list) where T : class
        {
            List<T> values = list.value;
            if (values == null)
            {
                return false;
            }
            for (int i = 0; i < values.Count; i++)
            {
                if (values[i] is IAvailability availability && availability.IsAvailable())
                {
                    return true;
                }
            }
            return false;
        }

        private static bool IsAnyVisibleGeneric<T>(AbstractListVariable<T> list) where T : class
        {
            List<T> values = list.value;
            if (values == null)
            {
                return false;
            }
            for (int i = 0; i < values.Count; i++)
            {
                if (values[i] is IVisibility visibility && visibility.IsVisible())
                {
                    return true;
                }
            }
            return false;
        }

        private static Func<object, bool> CreatePredicateAccessor(Type type, string helperName)
        {
            Type current = type;
            while (current != null && (!current.IsGenericType
                || current.GetGenericTypeDefinition() != typeof(AbstractListVariable<>)))
            {
                current = current.BaseType;
            }
            if (current == null)
            {
                return static _ => false;
            }
            MethodInfo helper = typeof(AbstractListVariable_Helpers)
                .GetMethod(helperName, BindingFlags.Static | BindingFlags.NonPublic)
                .MakeGenericMethod(current.GetGenericArguments()[0]);
            ParameterExpression instance = Expression.Parameter(typeof(object), "list");
            return Expression.Lambda<Func<object, bool>>(
                Expression.Call(helper, Expression.Convert(instance, current)), instance).Compile();
        }

        private static readonly ConcurrentDictionary<Type, Func<object, bool>> AvailableAccessors =
            new ConcurrentDictionary<Type, Func<object, bool>>();
        private static readonly ConcurrentDictionary<Type, Func<object, bool>> VisibleAccessors =
            new ConcurrentDictionary<Type, Func<object, bool>>();
        [ThreadStatic] private static Type _lastPredicateType;
        [ThreadStatic] private static Func<object, bool> _lastAvailableAccessor;
        [ThreadStatic] private static Func<object, bool> _lastVisibleAccessor;

        public static bool IsAnyAvailable(object list)
        {
            Type type = list.GetType();
            Func<object, bool> accessor = _lastAvailableAccessor;
            if (type != _lastPredicateType)
            {
                accessor = AvailableAccessors.GetOrAdd(type, t => CreatePredicateAccessor(t, nameof(IsAnyAvailableGeneric)));
                _lastPredicateType = type;
                _lastAvailableAccessor = accessor;
                _lastVisibleAccessor = VisibleAccessors.GetOrAdd(type, t => CreatePredicateAccessor(t, nameof(IsAnyVisibleGeneric)));
            }
            return accessor(list);
        }

        public static bool IsAnyVisible(object list)
        {
            Type type = list.GetType();
            if (type != _lastPredicateType)
            {
                IsAnyAvailable(list);
            }
            return _lastVisibleAccessor(list);
        }
    }

    [HarmonyPatch]
    internal static class AbstractListVariable_GetLifecycleIncrementItems
    {
        private static MethodBase TargetMethod()
        {
            return AccessTools.Method(
                typeof(AbstractListVariable<EquipmentSO>), "GetLifecycleIncrementItems");
        }

        [HarmonyPrefix]
        private static bool Prefix(object __instance, ref List<IIncrement> __result)
        {
            if (__instance == null)
            {
                return true;
            }
            __result = AbstractListVariable_Helpers.GetIncrementItems(__instance);
            return false;
        }
    }

    [HarmonyPatch]
    internal static class AbstractListVariable_GetLifecycleSlowIncrementItems
    {
        private static MethodBase TargetMethod()
        {
            return AccessTools.Method(
                typeof(AbstractListVariable<EquipmentSO>), "GetLifecycleSlowIncrementItems");
        }

        [HarmonyPrefix]
        private static bool Prefix(object __instance, ref List<ISlowIncrement> __result)
        {
            if (__instance == null)
            {
                return true;
            }
            __result = AbstractListVariable_Helpers.GetSlowIncrementItems(__instance);
            return false;
        }
    }

    [HarmonyPatch]
    internal static class AbstractListVariable_IsAnyAvailable
    {
        private static MethodBase TargetMethod()
        {
            return AccessTools.Method(typeof(AbstractListVariable<EquipmentSO>), "IsAnyAvailable");
        }

        [HarmonyPrefix]
        private static bool Prefix(object __instance, ref bool __result)
        {
            if (__instance == null)
            {
                return true;
            }
            __result = AbstractListVariable_Helpers.IsAnyAvailable(__instance);
            return false;
        }
    }

    [HarmonyPatch]
    internal static class AbstractListVariable_IsAnyVisible
    {
        private static MethodBase TargetMethod()
        {
            return AccessTools.Method(typeof(AbstractListVariable<EquipmentSO>), "IsAnyVisible");
        }

        [HarmonyPrefix]
        private static bool Prefix(object __instance, ref bool __result)
        {
            if (__instance == null)
            {
                return true;
            }
            __result = AbstractListVariable_Helpers.IsAnyVisible(__instance);
            return false;
        }
    }
}
