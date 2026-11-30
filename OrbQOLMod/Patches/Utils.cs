using System;
using HarmonyLib;

namespace OrbQoLMod.Patches
{
    // clean up number formatting
    [HarmonyPatch(typeof(Utils), "BeautifyNumber", [typeof(BigDouble), typeof(bool), typeof(BigDouble)])]
    public static class Utils_BeautifyNumber
    {
        [HarmonyPrefix]
        public static bool Prefix(ref BigDouble number, ref bool space, ref BigDouble accuracy, ref string __result)
        {
            __result = BigDoubleBridge.ToNew(number).ToString();
            return false;
            double mantissa = number.Mantissa;
            if (double.IsNaN(mantissa))
            {
                __result = "NaN";
                return false;
            }
            if (double.IsPositiveInfinity(mantissa))
            {
                __result = "Infinity";
                return false;
            }
            if (double.IsNegativeInfinity(mantissa))
            {
                __result = "-Infinity";
                return false;
            }
            if (number.Exponent == 9223372036854775807L)
            {
                if (mantissa >= 0.0)
                {
                    __result = "Infinity";
                    return false;
                }
                __result = "-Infinity";
                return false;
            }
            else
            {
                if (number.Exponent == -9223372036854775808L)
                {
                    __result = "e-Infinity";
                    return false;
                }
                if (mantissa == 0.0)
                {
                    __result = "0";
                    return false;
                }
                if (mantissa < 0.0)
                {
                    __result = "-" + Utils.BeautifyNumber(-number, space, accuracy);
                    return false;
                }
                if (accuracy != 0 && number > accuracy && number < accuracy + 0.1 && Utils.HasDecimals(number.ToDouble() * 100.0))
                {
                    __result = Utils.ToDecimalPlace(number.ToDouble(), 3);
                    return false;
                }
                __result = Utils.BeautifyNumberSwitch(number, space);
                return false;
            }
        }
    }
    // clean up number formatting
    [HarmonyPatch(typeof(Utils), "BeautifyNumberNamed", [typeof(BigDouble), typeof(bool)])]
    public static class Utils_BeautifyNumberNamed
    {
        [HarmonyPrefix]
        public static bool Prefix(ref BigDouble number, ref bool space, ref string __result)
        {
            if (number < 0)
            {
                __result = "-" + Utils.BeautifyNumberNamed(BigDoubleExtensions.Abs(number), space);
                return false;
            }
            if (number < 1000 && number >= 0.1)
            {
                __result = Utils.BeautifyNumberSimplify(number);
                return false;
            }
            long exponent = number.Exponent;
            if (number < 0.1)
            {
                long num = Math.Abs(exponent);
                if (num >= 1000L)
                {
                    __result = "e-" + Utils.BeautifyNumberNamed((BigDouble)num, space);
                    return false;
                }
                __result = number.Mantissa.ToString("F2") + "e" + exponent.ToString();
                return false;
            }
            else
            {
                long num2 = exponent / 3L - 1L;
                if (num2 >= 0L && num2 < (long)Utils.NumberCategories.Count)
                {
                    string item = Utils.BeautifyNumberThirds(number).Item1;
                    string str = Utils.NumberCategories[(int)num2];
                    __result = item + (space ? "<space=0.1em>" : "") + str;
                    return false;
                }
                if (exponent >= 1000L)
                {
                    __result = "e" + Utils.BeautifyNumberNamed((BigDouble)exponent, space);
                    return false;
                }
                __result = number.Mantissa.ToString("F2") + "e" + exponent.ToString();
                return false;
            }
        }
    }
    // clean up number formatting
    [HarmonyPatch(typeof(Utils), "BeautifyNumberScientific", [typeof(BigDouble), typeof(bool)])]
    public static class Utils_BeautifyNumberScientific
    {
        [HarmonyPrefix]
        public static bool Prefix(ref BigDouble number, ref bool space, ref string __result)
        {
            if (number < 0)
            {
                __result = "-" + Utils.BeautifyNumberScientific(BigDoubleExtensions.Abs(number), space);
                return false;
            }
            if (number < 1000 && number >= 0.1)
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
    public static class Utils_Helpers
    {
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