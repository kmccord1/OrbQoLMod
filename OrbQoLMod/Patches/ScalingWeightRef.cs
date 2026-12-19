using System;
using System.Collections.Generic;
using HarmonyLib;

namespace OrbQoLMod.Patches
{
    using BigDouble = BreakEternity.BigDouble;

    internal static class ScalingWeightRef_Helpers
    {
        [ThreadStatic]
        private static List<ValueModifier> _convertedBuffer;

        [ThreadStatic]
        private static bool _convertedBufferInUse;

        private static List<ValueModifier> BeginBuffer()
        {
            if (_convertedBufferInUse)
            {
                return new List<ValueModifier>();
            }
            _convertedBufferInUse = true;
            List<ValueModifier> buffer = _convertedBuffer;
            if (buffer == null)
            {
                buffer = new List<ValueModifier>();
                _convertedBuffer = buffer;
            }
            else
            {
                buffer.Clear();
            }
            return buffer;
        }

        private static void EndBuffer(List<ValueModifier> buffer)
        {
            buffer.Clear();
            if (ReferenceEquals(buffer, _convertedBuffer))
            {
                _convertedBufferInUse = false;
            }
        }

        private static BigDouble PowConversion(ScalingInfo scalingInfo, ScalingType key)
        {
            BigDouble adjusted = BigDoubleBridge.ToNew(scalingInfo.GetAdjustedValue(key));
            if (key == ScalingType.SpecialEffect || adjusted < BigDouble.Zero)
            {
                return adjusted;
            }
            return BigDouble.Pow(adjusted,
                BigDoubleBridge.ToNew(scalingInfo.GetScalingConversionExponent()));
        }

        private static void AddOrRemove(List<ValueModifier> buffer, ValueModifier modifier)
        {
            Guid guid = modifier.GetGuid();
            int existing = -1;
            for (int i = 0; i < buffer.Count; i++)
            {
                if (buffer[i].GetGuid() == guid)
                {
                    existing = i;
                    break;
                }
            }

            if (modifier.IsEmpty())
            {
                if (existing >= 0)
                {
                    buffer.RemoveAt(existing);
                }
            }
            else if (existing >= 0)
            {
                buffer[existing] = modifier;
            }
            else
            {
                buffer.Add(modifier);
            }
        }

        // Equivalent to CreateRecord(scalingInfo).Adjust(value), but avoids building a
        // ModifierRecord and its four dictionaries plus the LINQ conversion pipeline.
        // Exponents are rare here and keep the original path for exact semantics.
        public static BigDouble Adjust(ScalingWeightRef weightRef, ScalingInfo scalingInfo, BigDouble value)
        {
            ScalingWeightSO weight = weightRef.scalingWeight;
            if (!weight)
            {
                return value;
            }

            ScalingConversion conversion = weight.scalingEntries;
            Dictionary<ScalingType, ValueModifierList> values = conversion.values;
            if (values == null || values.Count == 0)
            {
                return value;
            }

            foreach (KeyValuePair<ScalingType, ValueModifierList> pair in values)
            {
                ValueModifierList list = pair.Value;
                if (list != null && list.exponents != null && list.exponents.Count != 0)
                {
                    return BigDoubleBridge.ToNew(weightRef.CreateRecord(scalingInfo)
                        .Adjust(BigDoubleBridge.ToOld(value)));
                }
            }

            List<ValueModifier> buffer = BeginBuffer();
            try
            {
                foreach (KeyValuePair<ScalingType, ValueModifierList> pair in values)
                {
                    ValueModifierList list = pair.Value;
                    if (list == null || list.modifiers == null)
                    {
                        continue;
                    }

                    global::BigDouble scalar = BigDoubleBridge.ToOld(PowConversion(scalingInfo, pair.Key));
                    for (int i = 0; i < list.modifiers.Count; i++)
                    {
                        AddOrRemove(buffer, list.modifiers[i].MultiplyScalar(scalar));
                    }
                }

                if (buffer.Count == 0)
                {
                    return value;
                }
                return ValueModifier_Helpers.AdjustWith(value, buffer);
            }
            finally
            {
                EndBuffer(buffer);
            }
        }
    }

    [HarmonyPatch(typeof(ScalingWeightRef), nameof(ScalingWeightRef.Adjust),
        new[] { typeof(ScalingInfo), typeof(global::BigDouble) })]
    internal static class ScalingWeightRef_Adjust_BigDouble
    {
        [HarmonyPrefix]
        private static bool Prefix(
            ScalingWeightRef __instance,
            ScalingInfo scalingInfo,
            global::BigDouble value,
            ref global::BigDouble __result)
        {
            __result = BigDoubleBridge.ToOld(ScalingWeightRef_Helpers.Adjust(
                __instance, scalingInfo, BigDoubleBridge.ToNew(value)));
            return false;
        }
    }

    [HarmonyPatch(typeof(ScalingWeightRef.Value), nameof(ScalingWeightRef.Value.GetValue))]
    internal static class ScalingWeightRef_Value_GetValue
    {
        [HarmonyPrefix]
        private static bool Prefix(
            ScalingWeightRef.Value __instance,
            ScalingInfo scalingInfo,
            ref global::BigDouble __result)
        {
            __result = BigDoubleBridge.ToOld(ScalingWeightRef_Helpers.Adjust(
                __instance, scalingInfo, (BigDouble)__instance.baseValue));
            return false;
        }
    }
}
