using System;
using System.Collections.Concurrent;
using System.Linq.Expressions;
using System.Reflection;
using HarmonyLib;

namespace OrbQoLMod.Patches
{
    internal static class AbstractRefInstance_Helpers
    {
        private static readonly ConcurrentDictionary<Type, Func<object, object>> Resolvers =
            new ConcurrentDictionary<Type, Func<object, object>>();

        [ThreadStatic]
        private static Type _lastType;

        [ThreadStatic]
        private static Func<object, object> _lastResolver;

        public static object GetReference(object instance)
        {
            if (instance == null)
            {
                return null;
            }

            Type type = instance.GetType();
            Func<object, object> resolver = _lastResolver;
            if (type != _lastType)
            {
                if (!Resolvers.TryGetValue(type, out resolver))
                {
                    resolver = Resolvers.GetOrAdd(type, static t => CreateResolver(t));
                }
                _lastType = type;
                _lastResolver = resolver;
            }
            return resolver(instance);
        }

        private static Func<object, object> CreateResolver(Type instanceType)
        {
            Type genericBase = null;
            for (Type type = instanceType; type != null; type = type.BaseType)
            {
                if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(AbstractRefInstance<>))
                {
                    genericBase = type;
                    break;
                }
            }

            if (genericBase == null)
            {
                return static _ => null;
            }

            Type itemType = genericBase.GetGenericArguments()[0];
            MethodInfo genericMethod = typeof(AbstractRefInstance_Helpers)
                .GetMethod(nameof(GetReferenceGeneric), BindingFlags.NonPublic | BindingFlags.Static)
                .MakeGenericMethod(itemType);
            ParameterExpression parameter = Expression.Parameter(typeof(object), "instance");
            MethodCallExpression call = Expression.Call(
                genericMethod, Expression.Convert(parameter, genericBase));
            Expression converted = Expression.Convert(call, typeof(object));
            return Expression.Lambda<Func<object, object>>(converted, parameter).Compile();
        }

        private static T GetReferenceGeneric<T>(AbstractRefInstance<T> instance) where T : TooltipableObject
        {
            IdObjectRef<T> reference = instance.refObj;
            T resolved = reference._reference;
            if (resolved != null)
            {
                return resolved;
            }

            Guid guid = reference.GetGuid();
            if (guid == Guid.Empty && string.IsNullOrEmpty(reference.idStr))
            {
                return null;
            }

            resolved = IdScriptableObject.GetInstance<T>(guid);
            if (resolved == null)
            {
                return null;
            }

            reference._guid = guid;
            reference._reference = resolved;
            instance.refObj = reference;
            return resolved;
        }
    }

    [HarmonyPatch]
    internal static class AbstractRefInstance_get_reference
    {
        private static MethodBase TargetMethod()
        {
            return AccessTools.Method(typeof(AbstractRefInstance<HarvestActionSO>), "get_reference");
        }

        [HarmonyPrefix]
        private static bool Prefix(object __instance, ref object __result)
        {
            object resolved = AbstractRefInstance_Helpers.GetReference(__instance);
            if (resolved == null)
            {
                return true;
            }

            __result = resolved;
            return false;
        }
    }
}
