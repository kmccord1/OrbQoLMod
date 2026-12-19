using HarmonyLib;

namespace OrbQoLMod.Patches
{
    internal static class ScalingValueModifierRecords_Helpers
    {
        public static void ApplyToInto(ScalingValueModifierRecords records, ScalingInfo target)
        {
            if (records == null || target == null)
            {
                return;
            }
            var entries = records.valueList;
            if (entries == null || entries.Count == 0)
            {
                return;
            }
            if (target.valueList != null
                && target.valueList.Capacity < target.valueList.Count + entries.Count)
            {
                target.valueList.Capacity = target.valueList.Count + entries.Count;
            }
            if (target.values != null)
            {
                target.values.EnsureCapacity(target.values.Count + entries.Count);
            }
            for (int i = 0; i < entries.Count; i++)
            {
                var entry = entries[i];
                target = target.Multiply(entry.t, entry.v.AsPercent());
            }
        }
    }

    [HarmonyPatch(typeof(ScalingValueModifierRecords), nameof(ScalingValueModifierRecords.ApplyTo))]
    internal static class ScalingValueModifierRecords_ApplyTo
    {
        [HarmonyPrefix]
        private static bool Prefix(
            ScalingValueModifierRecords __instance,
            ScalingInfo scalingInfo,
            ref ScalingInfo __result)
        {
            var entries = __instance.valueList;
            ScalingInfo result = scalingInfo;
            if (result != null && entries.Count > 0)
            {
                if (result.valueList != null && result.valueList.Capacity < result.valueList.Count + entries.Count)
                {
                    result.valueList.Capacity = result.valueList.Count + entries.Count;
                }
                if (result.values != null)
                {
                    result.values.EnsureCapacity(result.values.Count + entries.Count);
                }
            }
            for (int i = 0; i < entries.Count; i++)
            {
                var entry = entries[i];
                result = result.Multiply(entry.t, entry.v.AsPercent());
            }
            __result = result;
            return false;
        }
    }
}
