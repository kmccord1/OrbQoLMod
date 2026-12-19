using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Requirements;

namespace OrbQoLMod.Patches
{
    using BigDouble = BreakEternity.BigDouble;

    internal static class BaseCondition_Helpers
    {
        private sealed class Cache
        {
            public ConditionValueInstance Instance;
        }

        private static readonly ConditionalWeakTable<object, Cache> Caches = new();
        private static readonly ConcurrentDictionary<Type, Func<object, LeveledValue>> ValueAccessors = new();
        private static readonly ConcurrentDictionary<Type, Func<object, ConditionValueInstance, bool>> Validators = new();
        [ThreadStatic] private static Type _lastType;
        [ThreadStatic] private static Func<object, LeveledValue> _lastValueAccessor;
        [ThreadStatic] private static Func<object, ConditionValueInstance, bool> _lastValidator;

        private static Func<object, LeveledValue> CreateValueAccessor(Type type)
        {
            FieldInfo field = type.GetField("value", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (field == null)
            {
                return static _ => null;
            }
            ParameterExpression instance = Expression.Parameter(typeof(object), "condition");
            return Expression.Lambda<Func<object, LeveledValue>>(
                Expression.Field(Expression.Convert(instance, field.DeclaringType), field), instance).Compile();
        }

        private static Func<object, ConditionValueInstance, bool> CreateValidator(Type type)
        {
            MethodInfo method = type.GetMethod("InternalIsValid", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (method == null)
            {
                return null;
            }
            ParameterExpression instance = Expression.Parameter(typeof(object), "condition");
            ParameterExpression value = Expression.Parameter(typeof(ConditionValueInstance), "value");
            return Expression.Lambda<Func<object, ConditionValueInstance, bool>>(
                Expression.Call(Expression.Convert(instance, method.DeclaringType), method, value), instance, value).Compile();
        }

        private static void EnsureAccessors(object condition)
        {
            Type type = condition.GetType();
            if (type == _lastType)
            {
                return;
            }
            _lastValueAccessor = ValueAccessors.GetOrAdd(type, CreateValueAccessor);
            _lastValidator = Validators.GetOrAdd(type, CreateValidator);
            _lastType = type;
        }

        public static bool IsValid(object condition, ConditionInfo conditionInfo)
        {
            EnsureAccessors(condition);
            if (_lastValueAccessor == null || _lastValidator == null)
            {
                return false;
            }
            LeveledValue leveled = _lastValueAccessor(condition);
            if (leveled == null)
            {
                return false;
            }
            BigDouble current = BigDoubleBridge.ToNew(leveled.AtCondition(conditionInfo))
                + BigDoubleBridge.ToNew(conditionInfo.adjustValue);
            Cache cache = Caches.GetValue(condition, static _ => new Cache());
            ConditionValueInstance instance = cache.Instance;
            if (instance != null && instance.value == BigDoubleBridge.ToOld(current))
            {
                return _lastValidator(condition, instance);
            }
            instance = new ConditionValueInstance(leveled, conditionInfo);
            cache.Instance = instance;
            return _lastValidator(condition, instance);
        }
    }

    [HarmonyPatch]
    internal static class BaseCondition_IsValid
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            HashSet<MethodBase> targets = new HashSet<MethodBase>();
            foreach (Type type in typeof(BaseCondition).Assembly.GetTypes())
            {
                Type baseType = type.BaseType;
                if (baseType != null && baseType.IsGenericType
                    && baseType.GetGenericTypeDefinition() == typeof(BaseCondition<,>))
                {
                    MethodBase method = AccessTools.Method(baseType, "IsValid");
                    if (method != null)
                    {
                        targets.Add(method);
                    }
                }
            }
            return targets;
        }

        [HarmonyPrefix]
        private static bool Prefix(object __instance, ConditionInfo conditionInfo, ref bool __result)
        {
            if (__instance == null)
            {
                return true;
            }
            __result = BaseCondition_Helpers.IsValid(__instance, conditionInfo);
            return false;
        }
    }
}
