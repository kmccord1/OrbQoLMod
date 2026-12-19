using System.Collections.Generic;
using HarmonyLib;

namespace OrbQoLMod.Patches
{
    internal static class ScalingInfo_Helpers
    {
        public static void CopyInto(
            ScalingInfo target,
            ScalingInfo source,
            ScalingValueModifierRecords records = null)
        {
            if (target == null)
            {
                return;
            }

            List<ScalingMap<global::BigDouble, ScalingInfo>.ScalingEntry> sourceList =
                source == null ? null : source.valueList;
            List<ScalingMap<global::BigDouble, ScalingInfo>.ScalingEntry> targetList = target.valueList;
            if (targetList == null)
            {
                targetList = new List<ScalingMap<global::BigDouble, ScalingInfo>.ScalingEntry>();
                target.valueList = targetList;
            }
            int sourceCount = sourceList == null ? 0 : sourceList.Count;
            int modifierCount = records == null || records.valueList == null ? 0 : records.valueList.Count;
            if (targetList.Capacity < sourceCount + modifierCount)
            {
                targetList.Capacity = sourceCount + modifierCount;
            }
            int common = sourceCount < targetList.Count ? sourceCount : targetList.Count;
            for (int i = 0; i < common; i++)
            {
                var sourceEntry = sourceList[i];
                var targetEntry = targetList[i];
                targetEntry.t = sourceEntry.t;
                targetEntry.v = sourceEntry.v;
            }
            for (int i = common; i < sourceCount; i++)
            {
                var sourceEntry = sourceList[i];
                targetList.Add(new ScalingMap<global::BigDouble, ScalingInfo>.ScalingEntry(
                    sourceEntry.t, sourceEntry.v));
            }
            if (records == null)
            {
                if (targetList.Count > sourceCount)
                {
                    targetList.RemoveRange(sourceCount, targetList.Count - sourceCount);
                }
            }
            else
            {
                var modifierEntries = records.valueList;
                for (int i = targetList.Count - 1; i >= sourceCount; i--)
                {
                    ScalingType type = targetList[i].t;
                    bool keep = true;
                    for (int j = 0; j < sourceCount; j++)
                    {
                        if (targetList[j].t == type)
                        {
                            keep = false;
                            break;
                        }
                    }
                    if (keep)
                    {
                        keep = false;
                        for (int j = 0; modifierEntries != null && j < modifierEntries.Count; j++)
                        {
                            if (modifierEntries[j].t == type)
                            {
                                keep = true;
                                break;
                            }
                        }
                    }
                    if (keep)
                    {
                        for (int j = i + 1; j < targetList.Count; j++)
                        {
                            if (targetList[j].t == type)
                            {
                                keep = false;
                                break;
                            }
                        }
                    }
                    if (!keep)
                    {
                        targetList.RemoveAt(i);
                    }
                }
            }

            Dictionary<ScalingType, global::BigDouble> targetValues = target.values;
            if (targetValues == null)
            {
                targetValues = new Dictionary<ScalingType, global::BigDouble>();
                target.values = targetValues;
            }
            else
            {
                targetValues.Clear();
            }
            targetValues.EnsureCapacity(sourceCount);
            for (int i = 0; i < sourceCount; i++)
            {
                var entry = targetList[i];
                targetValues[entry.t] = entry.v;
            }
        }
    }

    [HarmonyPatch(typeof(ScalingInfo), MethodType.Constructor, new[] { typeof(ScalingInfo) })]
    internal static class ScalingInfo_CopyConstructor
    {
        [HarmonyPrefix]
        private static bool Prefix(ScalingInfo __instance, ScalingInfo clone)
        {
            if (clone == null)
            {
                return true;
            }

            List<ScalingMap<global::BigDouble, ScalingInfo>.ScalingEntry> sourceList = clone.valueList;
            if (sourceList == null)
            {
                __instance.valueList = new List<ScalingMap<global::BigDouble, ScalingInfo>.ScalingEntry>();
            }
            else
            {
                var copyList = new List<ScalingMap<global::BigDouble, ScalingInfo>.ScalingEntry>(sourceList.Count);
                for (int i = 0; i < sourceList.Count; i++)
                {
                    var entry = sourceList[i];
                    copyList.Add(new ScalingMap<global::BigDouble, ScalingInfo>.ScalingEntry(entry.t, entry.v));
                }
                __instance.valueList = copyList;
            }

            Dictionary<ScalingType, global::BigDouble> sourceValues = clone.values;
            if (sourceValues == null)
            {
                __instance.values = new Dictionary<ScalingType, global::BigDouble>();
            }
            else
            {
                var copyValues = new Dictionary<ScalingType, global::BigDouble>(sourceValues.Count);
                foreach (KeyValuePair<ScalingType, global::BigDouble> pair in sourceValues)
                {
                    copyValues.Add(pair.Key, pair.Value);
                }
                __instance.values = copyValues;
            }
            return false;
        }
    }
}
