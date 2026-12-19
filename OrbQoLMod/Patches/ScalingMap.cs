using System.Collections.Generic;
using HarmonyLib;

namespace OrbQoLMod.Patches
{
    // ScalingInfo.SetValue is the hot scaling path. The original scans valueList with
    // List.Find(lambda), allocating a closure and predicate on every call. ScalingInfo is a
    // fully specialized value-type ScalingMap instantiation, so a concrete non-generic prefix
    // avoids both the closure allocation and Mono's generic-sharing issues with nested entries.
    [HarmonyPatch(typeof(ScalingMap<global::BigDouble, ScalingInfo>), "SetValue")]
    internal static class ScalingInfo_SetValue
    {
        [HarmonyPrefix]
        private static bool Prefix(ScalingMap<global::BigDouble, ScalingInfo> __instance,
            ScalingType type, global::BigDouble val, ref ScalingInfo __result)
        {
            Dictionary<ScalingType, global::BigDouble> values = __instance.values;
            if (values == null)
            {
                values = new Dictionary<ScalingType, global::BigDouble>();
                __instance.values = values;
            }
            values[type] = val;

            List<ScalingMap<global::BigDouble, ScalingInfo>.ScalingEntry> list = __instance.valueList;
            for (int i = 0; i < list.Count; i++)
            {
                ScalingMap<global::BigDouble, ScalingInfo>.ScalingEntry entry = list[i];
                if (entry.t == type)
                {
                    entry.v = val;
                    __result = __instance as ScalingInfo;
                    return false;
                }
            }
            list.Add(new ScalingMap<global::BigDouble, ScalingInfo>.ScalingEntry(type, val));
            __result = __instance as ScalingInfo;
            return false;
        }
    }
}
