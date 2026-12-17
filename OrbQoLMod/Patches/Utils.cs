using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection.Emit;
using System.Text;
using HarmonyLib;

namespace OrbQoLMod.Patches
{
    using BigDouble = BreakEternity.BigDouble;


    [HarmonyPatch(
        typeof(Utils),
        nameof(Utils.GetMagnitude),
        new[] { typeof(global::BigDouble), typeof(global::BigDouble), typeof(double) })]
    public static class Utils_GetMagnitude
    {
        [HarmonyPrefix]
        public static bool Prefix(
            global::BigDouble startValue,
            global::BigDouble endValue,
            double magRatio,
            ref global::BigDouble __result)
        {
            BigDouble start = BigDoubleBridge.ToNew(startValue);
            BigDouble end = BigDoubleBridge.ToNew(endValue);
            if (start == 0)
            {
                start = BigDouble.One;
            }

            __result = BigDoubleBridge.ToOld(
                BigDouble.Abs(end / start).log10() / Math.Log10(magRatio));
            return false;
        }
    }
    // clean up number formatting
    [HarmonyPatch(typeof(Utils), "BeautifyNumber", [typeof(global::BigDouble), typeof(bool), typeof(global::BigDouble)])]
    public static class Utils_BeautifyNumber
    {
        [HarmonyPrefix]
        public static bool Prefix(ref global::BigDouble number, ref bool space, ref global::BigDouble accuracy, ref string __result)
        {
            BigDouble value = BigDoubleBridge.ToNew(number);
            if (BigDouble.IsNaN(value))
            {
                __result = "NaN";
                return false;
            }
            if (BigDouble.IsInfinity(value))
            {
                __result = value.sign < 0 ? "-Infinity" : "Infinity";
                return false;
            }
            if (value == 0)
            {
                __result = "0";
                return false;
            }
            if (value < 0)
            {
                __result = "-" + Utils.BeautifyNumber(-number, space, accuracy);
                return false;
            }
            if (accuracy != 0 && number > accuracy && number < accuracy + 0.1
                && Utils.HasDecimals(number.ToDouble() * 100.0))
            {
                __result = Utils.ToDecimalPlace(number.ToDouble(), 3);
                return false;
            }

            string option = SettingsManager.GetNumberDisplayOption();
            __result = Utils_Helpers.FormatBigDouble(value, space, option == "Scientific");
            return false;
        }
    }


    // clean up number formatting
    [HarmonyPatch(typeof(Utils), "BeautifyNumberNamed", [typeof(global::BigDouble), typeof(bool)])]
    public static class Utils_BeautifyNumberNamed
    {
        [HarmonyPrefix]
        public static bool Prefix(ref global::BigDouble number, ref bool space, ref string __result)
        {
            BigDouble value = BigDoubleBridge.ToNew(number);
            if (BigDouble.IsNaN(value))
            {
                __result = "NaN";
                return false;
            }
            if (BigDouble.IsInfinity(value))
            {
                __result = value.sign < 0 ? "-Infinity" : "Infinity";
                return false;
            }
            if (value == 0)
            {
                __result = "0";
                return false;
            }
            if (value < 0)
            {
                __result = "-" + Utils.BeautifyNumberNamed(-number, space);
                return false;
            }

            __result = Utils_Helpers.FormatBigDouble(value, space, false);
            return false;
        }
    }


    // clean up number formatting
    [HarmonyPatch(typeof(Utils), "BeautifyNumberScientific", [typeof(global::BigDouble), typeof(bool)])]
    public static class Utils_BeautifyNumberScientific
    {
        [HarmonyPrefix]
        public static bool Prefix(ref global::BigDouble number, ref bool space, ref string __result)
        {
            if (number < 0)
            {
                __result = "-" + Utils.BeautifyNumberScientific(BigDoubleExtensions.Abs(number), space);
                return false;
            }
            if (number < 1000 && number >= 0.001)
            {
                __result = Utils.BeautifyNumberSimplify(number);
                return false;
            }
            long exponent = number.Exponent;
            long num = Math.Abs(exponent);
            if (num >= 1000L)
            {
                string str = Utils.BeautifyNumberScientific(new BigDouble((double)num), space);
                __result = "e" + ((exponent < 0L) ? "-" : "") + str;
                return false;
            }
            __result = number.Mantissa.ToString("F2") + "e" + exponent.ToString();
            return false;
        }
    }
    // clean up roman numeral formatting and remove limits
    [HarmonyPatch(typeof(Utils), "ToRoman", [typeof(int)])]
    public static class Utils_ToRoman
    {
        public static bool Prefix(ref int number, ref string __result)
        {
            if (number <= 0 || number > 100)
            {
                __result = Utils.BeautifyNumber(number);
                return false;
            }
            if (number == 100)
            {
                __result = "C";
                return false;
            }
            __result = Utils_Helpers.TensRoman[number / 10] + Utils_Helpers.OnesRoman[number % 10];
            return false;
        }
    }

    [HarmonyPatch(typeof(Utils), nameof(Utils.AdjustGeometricMagSequence), [typeof(global::BigDouble), typeof(global::BigDouble), typeof(global::BigDouble), typeof(long)])]
    public static class Utils_AdjustGeometricMagSequence
    {
        [HarmonyTranspiler]
        public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, ILGenerator ilGenerator)
        {
            return Transpilers.ReplaceWith(
                AccessTools.Method(typeof(Utils_Helpers), nameof(Utils_Helpers.AdjustGeometricMagSequence)),
                ilGenerator);
        }
    }

    public static class Utils_Helpers
    {
        private static readonly string[] NamedCategories =
        [
            "K", "M", "B", "T", "Qa", "Qt", "Sx", "Sp", "Oc", "No", "Dc"
        ];

        private const double NamedLogLimit = 36.0;
        private const double FThreshold = 5.0;

        public static global::BigDouble AdjustGeometricMagSequence(global::BigDouble value, global::BigDouble magnitude, global::BigDouble ratio, long softCapOrder)
        {
            BigDouble valueNew = BigDoubleBridge.ToNew(value);
            BigDouble magnitudeNew = BigDoubleBridge.ToNew(magnitude);
            BigDouble ratioNew = BigDoubleBridge.ToNew(ratio);

            BigDouble capped = BigDouble.Pow(magnitudeNew, softCapOrder);
            if (valueNew <= capped || IsApproximatelyOne(ratioNew))
            {
                return value;
            }

            BigDouble exponent = valueNew.log(magnitudeNew) - 1 - softCapOrder;
            BigDouble stepRatio = magnitudeNew * ratioNew;
            BigDouble result = SumGeometricSequence((capped - capped / magnitudeNew) * stepRatio, stepRatio, exponent) + capped;
            return BigDoubleBridge.ToOld(result);
        }

        private static BigDouble SumGeometricSequence(BigDouble first, BigDouble ratio, BigDouble count)
        {
            if (ratio == BigDouble.One)
            {
                return first * (count + 1);
            }

            return first * (1 - BigDouble.Pow(ratio, count + 1)) / (1 - ratio);
        }

        private static bool IsApproximatelyOne(BigDouble value)
        {
            return (value - BigDouble.One).abs() < 1e-5;
        }

        public static string FormatBigDouble(BigDouble value, bool space, bool scientific)
        {
            if (BigDouble.IsNaN(value))
            {
                return "NaN";
            }
            if (BigDouble.IsInfinity(value))
            {
                return value.sign < 0 ? "-Infinity" : "Infinity";
            }
            if (value == 0)
            {
                return "0";
            }
            if (value < 0)
            {
                return "-" + FormatBigDouble(-value, space, scientific);
            }

            if (value < 0.001)
            {
                return FormatTiny(value, space, scientific);
            }
            if (value < 1000)
            {
                return Simplify(value);
            }

            if (!scientific && value < 1e36)
            {
                string named = FormatNamed(Math.Log10(value.toDouble()), space);
                if (named != null)
                {
                    return named;
                }
            }

            if (value.layer >= 2)
            {
                double height = ApproxSlog(value);
                if (height >= FThreshold)
                {
                    return FormatF(height, space, scientific);
                }
                return "e" + FormatBigDouble(value.log10(), space, scientific);
            }

            double log = value.layer == 0 ? Math.Log10(value.mag) : value.mag;
            double layerHeight = ApproxSlog(value);
            if (layerHeight >= FThreshold)
            {
                return FormatF(layerHeight, space, scientific);
            }
            return FormatLayer1(log, space, scientific);
        }

        private static string FormatLayer1(double log, bool space, bool scientific)
        {
            double exponent = Math.Floor(log);
            double mantissa = Math.Pow(10, log - exponent);

            if (!scientific)
            {
                string named = FormatNamed(log, space);
                if (named != null)
                {
                    return named;
                }

                if (exponent < 1000)
                {
                    string prefix = IsOne(mantissa) ? "" : FormatMantissa(mantissa);
                    return prefix + "e" + FormatCompactDouble(exponent);
                }
                return "e" + FormatNamedBase(exponent, space);
            }

            if (exponent < 1000)
            {
                string mantissaText = IsOne(mantissa) ? "" : FormatMantissa(mantissa);
                return mantissaText + "e" + FormatCompactDouble(exponent);
            }
            return "e" + FormatScientificBase(exponent);
        }

        private static string FormatNamed(double log, bool space)
        {
            int exponent = (int)Math.Floor(log);
            if (exponent < 3 || exponent > 35)
            {
                return null;
            }

            int group = exponent / 3;
            int index = group - 1;
            if (index < 0 || index >= NamedCategories.Length)
            {
                return null;
            }

            double mantissa = Math.Pow(10, log - exponent);
            double display = mantissa * Math.Pow(10, exponent - group * 3);
            return FormatMantissa(display) + (space ? Utils.SmallSpace : "") + NamedCategories[index];
        }

        private static string FormatNamedBase(double value, bool space)
        {
            if (value < 1000)
            {
                return FormatCompactDouble(value);
            }
            if (value < 1e36)
            {
                string named = FormatNamed(Math.Log10(value), space);
                if (named != null)
                {
                    return named;
                }
            }
            return "e" + FormatNamedBase(Math.Log10(value), space);
        }

        private static string FormatScientificBase(double value)
        {
            if (value < 1000)
            {
                return FormatCompactDouble(value);
            }

            double log = Math.Log10(value);
            int exponent = (int)Math.Floor(log);
            double mantissa = Math.Pow(10, log - exponent);
            string mantissaText = FormatMantissa(mantissa);

            if (exponent < 1000)
            {
                return mantissaText + "e" + exponent.ToString(CultureInfo.InvariantCulture);
            }
            return mantissaText + "e" + FormatScientificBase(exponent);
        }

        private static string FormatF(double height, bool space, bool scientific)
        {
            double abs = Math.Abs(height);
            bool negative = height < 0;

            if (abs < 1000)
            {
                double top = Math.Floor(abs * 100.0) / 100.0;
                string topText = FormatCompactDouble(top);
                if (negative)
                {
                    return "F-" + topText;
                }

                double bottom = Math.Pow(10, abs - Math.Floor(abs));
                return FormatCompactDouble(bottom) + "F" + topText;
            }

            string layerText = scientific || abs >= 1e36
                ? FormatScientificBase(abs)
                : FormatNamedBase(abs, space);
            return (negative ? "F-" : "F") + layerText;
        }

        private static string FormatTiny(BigDouble value, bool space, bool scientific)
        {
            double height = ApproxSlog(value);
            if (double.IsNaN(height) && value.layer < 0)
            {
                height = value.layer;
            }
            if (height <= -FThreshold)
            {
                return FormatF(height, space, scientific);
            }
            if (value.layer < 0 && double.IsFinite(value.mag))
            {
                // Degenerate negative-layer tiny (for example layer -2 or
                // layer -3). Formatting it through the normal exponent path
                // would negate an already-negative log and print a doubled
                // minus like "e--e-...". Use explicit e-nesting instead.
                int depth = (int)Math.Min(-value.layer, 64);
                StringBuilder text = new StringBuilder("e-");
                for (int i = 1; i < depth; i++)
                {
                    text.Append('e');
                }
                text.Append(FormatCompactDouble(Math.Abs(value.mag)));
                return text.ToString();
            }

            BigDouble exponent = -value.log10();
            if (!(exponent > 0))
            {
                // Defensive: never let a non-positive inner exponent through,
                // which is the other way a doubled minus can appear.
                exponent = BigDouble.Abs(exponent);
            }
            return "e-" + FormatBigDouble(exponent, space, scientific);
        }

        private static double ApproxSlog(BigDouble value)
        {
            if (value < 1)
            {
                BigDouble reciprocal = BigDouble.One / value;
                if (BigDouble.IsInfinity(reciprocal))
                {
                    return double.NegativeInfinity;
                }
                return -ApproxSlog(reciprocal);
            }

            if (value.layer <= 0)
            {
                return SlogSmall(value.toDouble());
            }
            return value.layer + SlogSmall(value.mag);
        }

        private static double SlogSmall(double value)
        {
            if (value <= 0)
            {
                return double.NaN;
            }
            if (value <= 1)
            {
                return value;
            }

            double result = 0;
            for (int i = 0; i < 64 && value > 1; i++)
            {
                value = Math.Log10(value);
                result += 1;
            }
            return result + (value - 1);
        }

        private static string Simplify(BigDouble value)
        {
            double number = value.toDouble();
            if (number == Math.Floor(number))
            {
                return ((long)number).ToString(CultureInfo.InvariantCulture);
            }
            if (number < 1)
            {
                return number.ToString("0.###", CultureInfo.InvariantCulture);
            }
            if (number < 10)
            {
                return number.ToString("0.##", CultureInfo.InvariantCulture);
            }
            if (number < 100)
            {
                return number.ToString("0.#", CultureInfo.InvariantCulture);
            }
            return number.ToString("0", CultureInfo.InvariantCulture);
        }

        private static string FormatMantissa(double value)
        {
            if (value < 10)
            {
                return value.ToString("0.##", CultureInfo.InvariantCulture);
            }
            if (value < 100)
            {
                return value.ToString("0.#", CultureInfo.InvariantCulture);
            }
            return value.ToString("0", CultureInfo.InvariantCulture);
        }

        private static string FormatCompactDouble(double value)
        {
            if (Math.Abs(value - Math.Round(value)) < 1e-9)
            {
                return ((long)Math.Round(value)).ToString(CultureInfo.InvariantCulture);
            }
            return value.ToString("0.##", CultureInfo.InvariantCulture);
        }

        private static bool IsOne(double value)
        {
            return Math.Abs(value - 1.0) < 1e-9;
        }

        public static readonly string[] TensRoman =
    [
        "",
        "X",
        "XX",
        "XXX",
        "XL",
        "L",
        "LX",
        "LXX",
        "LXXX",
        "XC"
    ];
        public static readonly string[] OnesRoman =
        [
        "",
        "I",
        "II",
        "III",
        "IV",
        "V",
        "VI",
        "VII",
        "VIII",
        "IX"
        ];
    }
}