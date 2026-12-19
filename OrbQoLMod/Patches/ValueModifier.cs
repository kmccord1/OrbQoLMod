using System;
using System.Collections.Generic;
using HarmonyLib;

namespace OrbQoLMod.Patches
{
    using BigDouble = BreakEternity.BigDouble;

    internal static class ValueModifier_Helpers
    {
        private static readonly Comparison<ValueModifier> OrderComparison = CompareOrder;

        [ThreadStatic]
        private static List<ValueModifier> _sortBuffer;

        [ThreadStatic]
        private static bool _sortBufferInUse;

        [ThreadStatic]
        private static List<ValueModifier> _exponentSortBuffer;

        [ThreadStatic]
        private static bool _exponentSortBufferInUse;

        private static int CompareOrder(ValueModifier left, ValueModifier right)
        {
            return left.order.CompareTo(right.order);
        }

        private static List<ValueModifier> BeginBuffer()
        {
            if (_sortBufferInUse)
            {
                return new List<ValueModifier>();
            }
            _sortBufferInUse = true;
            List<ValueModifier> buffer = _sortBuffer;
            if (buffer == null)
            {
                buffer = new List<ValueModifier>();
                _sortBuffer = buffer;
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
            if (ReferenceEquals(buffer, _sortBuffer))
            {
                _sortBufferInUse = false;
            }
        }

        private static List<ValueModifier> BeginExponentBuffer()
        {
            if (_exponentSortBufferInUse)
            {
                return new List<ValueModifier>();
            }
            _exponentSortBufferInUse = true;
            List<ValueModifier> buffer = _exponentSortBuffer;
            if (buffer == null)
            {
                buffer = new List<ValueModifier>();
                _exponentSortBuffer = buffer;
            }
            else
            {
                buffer.Clear();
            }
            return buffer;
        }

        private static void EndExponentBuffer(List<ValueModifier> buffer)
        {
            buffer.Clear();
            if (ReferenceEquals(buffer, _exponentSortBuffer))
            {
                _exponentSortBufferInUse = false;
            }
        }

        // Mirrors ValueModifier.AdjustWith(BigDouble, IEnumerable<ValueModifier>) without
        // allocating sorted lists, per-order group lists, combined prototypes, or GUIDs.
        // Modifiers are still sorted with the same order comparison and combined per type
        // before being applied, so the resulting math is unchanged.
        public static BigDouble AdjustWith(BigDouble baseValue, IEnumerable<ValueModifier> modifiers)
        {
            if (modifiers == null)
            {
                throw new ArgumentNullException(nameof(modifiers));
            }

            List<ValueModifier> buffer = BeginBuffer();
            try
            {
                if (modifiers is List<ValueModifier> list)
                {
                    for (int i = 0; i < list.Count; i++)
                    {
                        buffer.Add(list[i]);
                    }
                }
                else
                {
                    foreach (ValueModifier modifier in modifiers)
                    {
                        buffer.Add(modifier);
                    }
                }
                return ApplySorted(baseValue, buffer);
            }
            finally
            {
                EndBuffer(buffer);
            }
        }

        public static BigDouble AdjustWithScaled(List<ValueModifier> modifiers, BigDouble scalar, BigDouble baseValue)
        {
            if (modifiers == null)
            {
                throw new ArgumentNullException(nameof(modifiers));
            }
            if (modifiers.Count == 0)
            {
                return baseValue;
            }

            List<ValueModifier> buffer = BeginBuffer();
            try
            {
                for (int i = 0; i < modifiers.Count; i++)
                {
                    buffer.Add(modifiers[i].MultiplyScalar(scalar));
                }
                return ApplySorted(baseValue, buffer);
            }
            finally
            {
                EndBuffer(buffer);
            }
        }

        public static BigDouble AdjustWith(BigDouble baseValue, ModifierRecord record)
        {
            if (record == null)
            {
                throw new ArgumentNullException(nameof(record));
            }
            if (record.IsEmpty())
            {
                return baseValue;
            }

            List<ValueModifier> buffer = BeginBuffer();
            try
            {
                foreach (KeyValuePair<Guid, ValueModifier> entry in record.passiveModifiers)
                {
                    buffer.Add(entry.Value);
                }
                foreach (KeyValuePair<Guid, ValueModifier> entry in record.activeModifiers)
                {
                    buffer.Add(entry.Value);
                }
                return ApplySorted(baseValue, buffer);
            }
            finally
            {
                EndBuffer(buffer);
            }
        }

        private struct ModifierGroup
        {
            public BigDouble Raw;
            public BigDouble Diminishing;
            public BigDouble Stacking;
            public BigDouble Reduction;
            public BigDouble Exponent;
            public bool HasRaw;
            public bool HasDiminishing;
            public bool HasStacking;
            public bool HasReduction;
            public bool HasExponent;
        }

        private static ModifierGroup AggregateGroup(List<ValueModifier> modifiers, int start, int end)
        {
            ModifierGroup group = new ModifierGroup
            {
                Raw = BigDouble.Zero,
                Diminishing = BigDouble.Zero,
                Stacking = BigDouble.One,
                Reduction = BigDouble.Zero,
                Exponent = BigDouble.One,
            };
            for (int index = start; index < end; index++)
            {
                ValueModifier modifier = modifiers[index];
                BigDouble adjust = BigDoubleBridge.ToNew(modifier.adjustReal);
                switch (modifier.type)
                {
                    case ValueModifier.ValueModifierType.Raw:
                        group.Raw += adjust;
                        break;
                    case ValueModifier.ValueModifierType.MultiDiminishing:
                        group.Diminishing += adjust;
                        break;
                    case ValueModifier.ValueModifierType.MultiStacking:
                        group.Stacking *= adjust;
                        break;
                    case ValueModifier.ValueModifierType.Reduction:
                        group.Reduction += adjust;
                        break;
                    case ValueModifier.ValueModifierType.Exponent:
                        group.Exponent *= adjust;
                        break;
                }
            }
            group.HasRaw = group.Raw != BigDouble.Zero;
            group.HasDiminishing = group.Diminishing != BigDouble.Zero;
            group.HasStacking = group.Stacking != BigDouble.One;
            group.HasReduction = group.Reduction != BigDouble.Zero;
            group.HasExponent = group.Exponent != BigDouble.One;
            return group;
        }

        private static BigDouble AdjustSingle(
            ValueModifier.ValueModifierType type, BigDouble adjust, BigDouble value)
        {
            switch (type)
            {
                case ValueModifier.ValueModifierType.Raw:
                    return value + adjust;
                case ValueModifier.ValueModifierType.MultiDiminishing:
                    return value * (BigDouble.One + adjust);
                case ValueModifier.ValueModifierType.MultiStacking:
                    return value * adjust;
                case ValueModifier.ValueModifierType.Reduction:
                    return value / (BigDouble.One + adjust);
                case ValueModifier.ValueModifierType.Exponent:
                    return BigDouble.Pow(value,
                        (value > BigDouble.Zero && value < BigDouble.One) ? adjust.Invert() : adjust);
                default:
                    return value;
            }
        }

        private static BigDouble ApplyGroup(BigDouble value, ModifierGroup group)
        {
            if (group.HasRaw)
            {
                value = value + group.Raw;
            }
            if (group.HasDiminishing)
            {
                value = value * (BigDouble.One + group.Diminishing);
            }
            if (group.HasStacking)
            {
                value = value * group.Stacking;
            }
            if (group.HasReduction)
            {
                value = value / (BigDouble.One + group.Reduction);
            }
            if (group.HasExponent)
            {
                BigDouble appliedExponent = (value > BigDouble.Zero && value < BigDouble.One)
                    ? group.Exponent.Invert()
                    : group.Exponent;
                value = BigDouble.Pow(value, appliedExponent);
            }
            return value;
        }

        private static BigDouble ApplyGroup(BigDouble value, List<ValueModifier> modifiers, int start, int end)
        {
            return ApplyGroup(value, AggregateGroup(modifiers, start, end));
        }

        private static void TransformGroup(ref ModifierGroup baseGroup, ModifierGroup exponents)
        {
            if (exponents.HasRaw)
            {
                TransformGroupType(ref baseGroup, ValueModifier.ValueModifierType.Raw, exponents.Raw);
            }
            if (exponents.HasDiminishing)
            {
                TransformGroupType(ref baseGroup, ValueModifier.ValueModifierType.MultiDiminishing, exponents.Diminishing);
            }
            if (exponents.HasStacking)
            {
                TransformGroupType(ref baseGroup, ValueModifier.ValueModifierType.MultiStacking, exponents.Stacking);
            }
            if (exponents.HasReduction)
            {
                TransformGroupType(ref baseGroup, ValueModifier.ValueModifierType.Reduction, exponents.Reduction);
            }
            if (exponents.HasExponent)
            {
                TransformGroupType(ref baseGroup, ValueModifier.ValueModifierType.Exponent, exponents.Exponent);
            }
        }

        private static void TransformGroupType(
            ref ModifierGroup baseGroup, ValueModifier.ValueModifierType exponentType, BigDouble exponentAdjust)
        {
            BigDouble exponentAtOne = AdjustSingle(exponentType, exponentAdjust, BigDouble.One);
            if (baseGroup.HasRaw)
            {
                baseGroup.Raw = AdjustSingle(exponentType, exponentAdjust, baseGroup.Raw);
            }
            if (baseGroup.HasDiminishing)
            {
                baseGroup.Diminishing = AdjustSingle(exponentType, exponentAdjust, baseGroup.Diminishing);
            }
            if (baseGroup.HasStacking)
            {
                baseGroup.Stacking = BigDouble.Pow(baseGroup.Stacking, exponentAtOne);
            }
            if (baseGroup.HasReduction)
            {
                baseGroup.Reduction = AdjustSingle(exponentType, exponentAdjust, baseGroup.Reduction);
            }
            if (baseGroup.HasExponent)
            {
                baseGroup.Exponent = BigDouble.Pow(baseGroup.Exponent, exponentAtOne);
            }
        }

        // Mirrors ValueModifier.AdjustWith(BigDouble, IEnumerable<ValueModifier>, IEnumerable<ValueModifier>)
        // without CombineSameOrderLists' LINQ iterators, per-order lists, or prototype GUIDs.
        public static BigDouble AdjustWith(
            BigDouble baseValue, IEnumerable<ValueModifier> modifiers, IEnumerable<ValueModifier> exponents)
        {
            if (modifiers == null)
            {
                throw new ArgumentNullException(nameof(modifiers));
            }
            if (exponents == null)
            {
                throw new ArgumentNullException(nameof(exponents));
            }
            List<ValueModifier> buffer = BeginBuffer();
            try
            {
                if (modifiers is List<ValueModifier> list)
                {
                    for (int i = 0; i < list.Count; i++)
                    {
                        buffer.Add(list[i]);
                    }
                }
                else
                {
                    foreach (ValueModifier modifier in modifiers)
                    {
                        buffer.Add(modifier);
                    }
                }
                if (buffer.Count == 0)
                {
                    return baseValue;
                }
                List<ValueModifier> exponentBuffer = BeginExponentBuffer();
                try
                {
                    if (exponents is List<ValueModifier> exponentList)
                    {
                        for (int i = 0; i < exponentList.Count; i++)
                        {
                            exponentBuffer.Add(exponentList[i]);
                        }
                    }
                    else
                    {
                        foreach (ValueModifier exponent in exponents)
                        {
                            exponentBuffer.Add(exponent);
                        }
                    }
                    buffer.Sort(OrderComparison);
                    if (exponentBuffer.Count > 0)
                    {
                        exponentBuffer.Sort(OrderComparison);
                    }
                    int baseIndex = 0;
                    while (baseIndex < buffer.Count)
                    {
                        int order = buffer[baseIndex].order;
                        int start = baseIndex;
                        while (baseIndex < buffer.Count && buffer[baseIndex].order == order)
                        {
                            baseIndex++;
                        }
                        ModifierGroup baseGroup = AggregateGroup(buffer, start, baseIndex);
                        int exponentIndex = 0;
                        while (exponentIndex < exponentBuffer.Count)
                        {
                            int exponentOrder = exponentBuffer[exponentIndex].order;
                            int exponentStart = exponentIndex;
                            while (exponentIndex < exponentBuffer.Count
                                && exponentBuffer[exponentIndex].order == exponentOrder)
                            {
                                exponentIndex++;
                            }
                            TransformGroup(ref baseGroup,
                                AggregateGroup(exponentBuffer, exponentStart, exponentIndex));
                        }
                        baseValue = ApplyGroup(baseValue, baseGroup);
                    }
                    return baseValue;
                }
                finally
                {
                    EndExponentBuffer(exponentBuffer);
                }
            }
            finally
            {
                EndBuffer(buffer);
            }
        }

        private static BigDouble ApplySorted(BigDouble value, List<ValueModifier> modifiers)
        {
            if (modifiers.Count == 0)
            {
                return value;
            }

            modifiers.Sort(OrderComparison);
            int index = 0;
            while (index < modifiers.Count)
            {
                int order = modifiers[index].order;
                int start = index;
                while (index < modifiers.Count && modifiers[index].order == order)
                {
                    index++;
                }
                value = ApplyGroup(value, modifiers, start, index);
            }
            return value;
        }

        // Mirrors OrderedMultiplierRecord.CollectOrderedMultipliers without
        // CombineSameOrderLists' prototype GUIDs, LINQ iterators, or intermediate lists.
        public static List<ValueModifier> CollectOrderedMultipliers(
            ModifierRecord record, Dictionary<int, Guid> orderGuid, ITooltipable reference,
            List<ValueModifier> ordered = null)
        {
            List<ValueModifier> buffer = BeginBuffer();
            try
            {
                foreach (KeyValuePair<Guid, ValueModifier> entry in record.passiveModifiers)
                {
                    buffer.Add(entry.Value);
                }
                foreach (KeyValuePair<Guid, ValueModifier> entry in record.activeModifiers)
                {
                    buffer.Add(entry.Value);
                }
                buffer.Sort(OrderComparison);
                if (ordered == null)
                {
                    ordered = new List<ValueModifier>();
                }
                else
                {
                    ordered.Clear();
                }
                int index = 0;
                while (index < buffer.Count)
                {
                    int order = buffer[index].order;
                    int start = index;
                    while (index < buffer.Count && buffer[index].order == order)
                    {
                        index++;
                    }
                    BigDouble value = ApplyGroup((BigDouble)100, buffer, start, index).AsPercent();
                    Guid guid;
                    if (!orderGuid.TryGetValue(order, out guid))
                    {
                        guid = Guid.NewGuid();
                        orderGuid[order] = guid;
                    }
                    ordered.Add(ValueModifier.StackingRaw(guid, value).SetOrder(order).SetReference(reference));
                }
                return ordered;
            }
            finally
            {
                EndBuffer(buffer);
            }
        }
    }

    [HarmonyPatch(typeof(ValueModifier), nameof(ValueModifier.AdjustWith),
        new[] { typeof(global::BigDouble), typeof(IEnumerable<ValueModifier>) })]
    internal static class ValueModifier_AdjustWith_BigDouble
    {
        [HarmonyPrefix]
        private static bool Prefix(
            global::BigDouble baseValue,
            IEnumerable<ValueModifier> modifiers,
            ref global::BigDouble __result)
        {
            __result = BigDoubleBridge.ToOld(
                ValueModifier_Helpers.AdjustWith(BigDoubleBridge.ToNew(baseValue), modifiers));
            return false;
        }
    }

    [HarmonyPatch(typeof(ValueModifier), nameof(ValueModifier.AdjustWith),
        new[] { typeof(global::BigDouble), typeof(IEnumerable<ValueModifier>), typeof(IEnumerable<ValueModifier>) })]
    internal static class ValueModifier_AdjustWith_BigDouble_Exponents
    {
        [HarmonyPrefix]
        private static bool Prefix(
            global::BigDouble baseValue,
            IEnumerable<ValueModifier> modifiers,
            IEnumerable<ValueModifier> exponents,
            ref global::BigDouble __result)
        {
            __result = BigDoubleBridge.ToOld(
                ValueModifier_Helpers.AdjustWith(BigDoubleBridge.ToNew(baseValue), modifiers, exponents));
            return false;
        }
    }

    [HarmonyPatch(typeof(ValueModifier), nameof(ValueModifier.ToStringValue))]
    internal static class ValueModifier_ToStringValue
    {
        [HarmonyPrefix]
        private static bool Prefix(
            ref ValueModifier __instance, bool useSpace, ref string __result)
        {
            if (__instance.type != ValueModifier.ValueModifierType.MultiStacking)
            {
                return true;
            }

            BigDouble adjust = BigDoubleBridge.ToNew(__instance.adjustReal);
            if (!(adjust > 0) || !(adjust < 1))
            {
                return true;
            }

            BigDouble inverse = BigDouble.One / adjust;
            __result = "/" + Utils.BeautifyNumber(
                BigDoubleBridge.ToOld(inverse), useSpace, 1);
            return false;
        }
    }
}
