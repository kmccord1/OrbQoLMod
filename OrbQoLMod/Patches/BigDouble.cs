using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using HarmonyLib;
using Newtonsoft.Json;
using OldBigDouble = global::BigDouble;
using NewBigDouble = BreakEternity.BigDouble;

using Random = System.Random;

namespace BreakEternity {
    using System;
    using System.Globalization;
    using Random = Random;


    public class LRUCache<K, V> where K : notnull {
        private readonly Dictionary<K, ListNode<K, V>> map = new Dictionary<K, ListNode<K, V>>();
        private ListNode<K, V> first;
        private ListNode<K, V> last;
        public readonly double maxSize;

        public LRUCache(double maxSize) {
            this.maxSize = maxSize;
        }

        public double Count => map.Count;

        public bool TryGet(K key, out V value) {
            if (!map.TryGetValue(key, out ListNode<K, V> node) || node == null) {
                value = default;
                return false;
            }

            if (node != first) {
                if (node == last) {
                    last = node.prev;
                    last.next = null;
                }
                else {
                    node.prev.next = node.next;
                    node.next.prev = node.prev;
                }

                node.next = first;
                first.prev = node;
                first = node;
            }

            value = node.value;
            return true;
        }

        public V get(K key) {
            return TryGet(key, out V value) ? value : default;
        }

        public void set(K key, V value) {
            if (maxSize < 1) {
                return;
            }

            if (map.ContainsKey(key)) {
                throw new ArgumentException("Cannot update existing keys in the cache");
            }

            var node = new ListNode<K, V>(key, value);

            if (first == null) {
                first = node;
                last = node;
            }
            else {
                node.next = first;
                first.prev = node;
                first = node;
            }

            map[key] = node;

            while (map.Count > maxSize) {
                ListNode<K, V> lastNode = last;
                map.Remove(lastNode.key);
                last = lastNode.prev;
                last.next = null;
            }
        }
    }

    public class ListNode<K, V> {
        public K key;
        public V value;
        public ListNode<K, V> next;
        public ListNode<K, V> prev;

        public ListNode(K key, V value) {
            this.key = key;
            this.value = value;
        }
    }

// I'm not sure if there's a "Yes, this is Unity" define symbol
// (#if UNITY doesn't seem to work). If you happen to know one - please create
// an issue here https://github.com/Razenpok/BreakInfinity.cs/issues.
#if UNITY_2017_1_OR_NEWER
using UnityEngine;
#endif
#if UNITY_2017_1_OR_NEWER
[Serializable]
#endif
    internal sealed class BigDoubleExternal
    {
        public readonly double Sign;
        public readonly double Mag;
        public readonly double Layer;

        public BigDoubleExternal(double sign, double mag, double layer)
        {
            Sign = sign;
            Mag = mag;
            Layer = layer;
        }
    }

    internal static class BigDoubleExternals
    {
        private static readonly object Sync = new();
        private static readonly List<BigDoubleExternal> Values = new();
        private static readonly Dictionary<(double, double, double), int> Lookup = new();

        public static int Add(double sign, double mag, double layer)
        {
            lock (Sync)
            {
                (double, double, double) key = (sign, mag, layer);
                if (Lookup.TryGetValue(key, out int index))
                {
                    return index;
                }

                index = Values.Count;
                Values.Add(new BigDoubleExternal(sign, mag, layer));
                Lookup[key] = index;
                return index;
            }
        }

        public static BigDoubleExternal Get(int index)
        {
            lock (Sync)
            {
                return Values[index];
            }
        }
    }

    [Serializable]
    [StructLayout(LayoutKind.Sequential)]
    public struct BigDouble : IComparable, IComparable<BigDouble>, IEquatable<BigDouble>, IFormattable {
        private const long MAX_SIGNIFICANT_DIGITS = 17; //Maximum number of digits of precision to assume in Number

        private const double
            EXP_LIMIT = 9e15; //If we're ABOVE this value, increase a layer. (9e15 is close to the largest integer that can fit in a Number.)

        private static readonly double LAYER_DOWN = Math.Log10(9e15);

        //At layer 0, smaller non-zero numbers than this become layer 1 numbers with negative mag. After that the pattern continues as normal.
        private const double FIRST_NEG_LAYER = 1 / 9e15;

        //the largest exponent that can appear in a Double, though not all mantissas are valid here.
        private const long DOUBLE_EXP_MAX = 308;

        //The smallest exponent that can appear in a Double, though not all mantissas are valid here.
        private const long DOUBLE_EXP_MIN = -324;

        private const long
            MAX_ES_IN_A_ROW = 5; //For default toString behaviour, when to swap from eee... to (e^n) syntax.

        // The default size of the LRU cache used to cache dec.fromString.
        private const long DEFAULT_FROM_STRING_CACHE_SIZE = (1 << 10) - 1;

        private const bool IGNORE_COMMAS = true;

        private static readonly double[] powersOf10 = buildPowersOf10();

        private static double[] buildPowersOf10() {
            var table = new double[DOUBLE_EXP_MAX - DOUBLE_EXP_MIN + 1];

            for (var i = 0; i < table.Length; i++) {
                table[i] = ParseNumber("1e" + (i + DOUBLE_EXP_MIN));
            }

            return table;
        }

        public static double powerOf10(int power) {
            if (power < DOUBLE_EXP_MIN) {
                power = (int)DOUBLE_EXP_MIN;
            }
            else if (power > DOUBLE_EXP_MAX) {
                power = (int)DOUBLE_EXP_MAX;
            }

            return powersOf10[power - (int)DOUBLE_EXP_MIN];
        }

        //tetration/slog to real height stuff
//background info and tables of values for critical functions taken here: https://github.com/Patashu/break_eternity.js/issues/22
        private static readonly double[] criticalHeaders = { 2, Math.E, 3, 4, 5, 6, 7, 8, 9, 10 };

        private static readonly double[,] criticalTetrValues = {
            {
                // Base 2 (using http://myweb.astate.edu/wpaulsen/tetcalc/tetcalc.html )
                1, 1.0891180521811202527, 1.1789767925673958433, 1.2701455431742086633, 1.3632090180450091941,
                1.4587818160364217007, 1.5575237916251418333, 1.6601571006859253673, 1.7674858188369780435,
                1.8804192098842727359,
                2,
            }, {
                // Base E (using http://myweb.astate.edu/wpaulsen/tetcalc/tetcalc.html )
                1, //0.0
                1.1121114330934078681, //0.1
                1.2310389249316089299, //0.2
                1.3583836963111376089, //0.3
                1.4960519303993531879, //0.4
                1.6463542337511945810, //0.5
                1.8121385357018724464, //0.6
                1.9969713246183068478, //0.7
                2.2053895545527544330, //0.8
                2.4432574483385252544, //0.9

                Math.E, //1.0
            }, {
                // Base 3
                1, 1.1187738849693603, 1.2464963939368214, 1.38527004705667, 1.5376664685821402,
                1.7068895236551784, 1.897001227148399, 2.1132403089001035, 2.362480153784171,
                2.6539010333870774, 3,
            }, {
                // Base 4
                1, 1.1367350847096405, 1.2889510672956703, 1.4606478703324786, 1.6570295196661111,
                1.8850062585672889, 2.1539465047453485, 2.476829779693097, 2.872061932789197,
                3.3664204535587183, 4,
            }, {
                // Base 5
                1, 1.1494592900767588, 1.319708228183931, 1.5166291280087583, 1.748171114438024,
                2.0253263297298045, 2.3636668498288547, 2.7858359149579424, 3.3257226212448145,
                4.035730287722532, 5,
            }, {
                // Base 6
                1, 1.159225940787673, 1.343712473580932, 1.5611293155111927, 1.8221199554561318,
                2.14183924486326, 2.542468319282638, 3.0574682501653316, 3.7390572020926873, 4.6719550537360774,
                6,
            }, {
                // Base 7
                1, 1.1670905356972596, 1.3632807444991446, 1.5979222279405536, 1.8842640123816674,
                2.2416069644878687, 2.69893426559423, 3.3012632110403577, 4.121250340630164, 5.281493033448316,
                7,
            }, {
                // Base 8
                1, 1.1736630594087796, 1.379783782386201, 1.6292821855668218, 1.9378971836180754,
                2.3289975651071977, 2.8384347394720835, 3.5232708454565906, 4.478242031114584,
                5.868592169644505, 8,
            }, {
                // Base 9
                1, 1.1793017514670474, 1.394054150657457, 1.65664127441059, 1.985170999970283,
                2.4069682290577457, 2.9647310119960752, 3.7278665320924946, 4.814462547283592,
                6.436522247411611, 9,
            }, {
                // Base 10 (using http://myweb.astate.edu/wpaulsen/tetcalc/tetcalc.html )
                1, 1.1840100246247336579, 1.4061375836156954169, 1.6802272208863963918, 2.026757028388618927,
                2.4770056063449647580, 3.0805252717554819987, 3.9191964192627283911, 5.1351528408331864230,
                6.9899611795347148455, 10,
            }
        };

        private static readonly double[,] criticalSlogValues = {
            {
                // Base 2
                -1, -0.9194161097107025, -0.8335625019330468, -0.7425599821143978, -0.6466611521029437,
                -0.5462617907227869, -0.4419033816638769, -0.3342645487554494, -0.224140440909962,
                -0.11241087890006762, 0,
            }, {
                // Base E
                -1, //0.0
                -0.90603157029014, //0.1
                -0.80786507256596, //0.2
                -0.7064666939634, //0.3
                -0.60294836853664, //0.4
                -0.49849837513117, //0.5
                -0.39430303318768, //0.6
                -0.29147201034755, //0.7
                -0.19097820800866, //0.8
                -0.09361896280296, //0.9
                0, //1.0
            }, {
                // Base 3
                -1, -0.9021579584316141, -0.8005762598234203, -0.6964780623319391, -0.5911906810998454,
                -0.486050182576545, -0.3823089430815083, -0.28106046722897615, -0.1831906535795894,
                -0.08935809204418144, 0,
            }, {
                // Base 4
                -1, -0.8917227442365535, -0.781258746326964, -0.6705130326902455, -0.5612813129406509,
                -0.4551067709033134, -0.35319256652135966, -0.2563741554088552, -0.1651412821106526,
                -0.0796919581982668, 0,
            }, {
                // Base 5
                -1, -0.8843387974366064, -0.7678744063886243, -0.6529563724510552, -0.5415870994657841,
                -0.4352842206588936, -0.33504449124791424, -0.24138853420685147, -0.15445285440944467,
                -0.07409659641336663, 0,
            }, {
                // Base 6
                -1, -0.8786709358426346, -0.7577735191184886, -0.6399546189952064, -0.527284921869926,
                -0.4211627631006314, -0.3223479611761232, -0.23107655627789858, -0.1472057700818259,
                -0.07035171210706326, 0,
            }, {
                // Base 7
                -1, -0.8740862815291583, -0.7497032990976209, -0.6297119746181752, -0.5161838335958787,
                -0.41036238255751956, -0.31277212146489963, -0.2233976621705518, -0.1418697367979619,
                -0.06762117662323441, 0,
            }, {
                // Base 8
                -1, -0.8702632331800649, -0.7430366914122081, -0.6213373075161548, -0.5072025698095242,
                -0.40171437727184167, -0.30517930701410456, -0.21736343968190863, -0.137710238299109,
                -0.06550774483471955, 0,
            }, {
                // Base 9
                -1, -0.8670016295947213, -0.7373984232432306, -0.6143173985094293, -0.49973884395492807,
                -0.394584953527678, -0.2989649949848695, -0.21245647317021688, -0.13434688362382652,
                -0.0638072667348083, 0,
            }, {
                // Base 10
                -1, -0.8641642839543857, -0.732534623168535, -0.6083127477059322, -0.4934049257184696,
                -0.3885773075899922, -0.29376029055315767, -0.2083678561173622, -0.13155653399373268,
                -0.062401588652553186, 0,
            }
        };

        public static double decPlaces(double value, double places) {
            var len = places + 1;
            var numDigits = Math.Ceiling(Math.Log10(Math.Abs(value)));
            var rounded = Math.Round(value * Math.Pow(10, len - numDigits)) * Math.Pow(10, numDigits - len);
            return ParseNumber(rounded.ToString("N" + Math.Max(len - numDigits, 0)));
        }

        public static double f_magLog10(double n) => Math.Sign(n) * Math.Log10(Math.Abs(n));

        //from HyperCalc source code
        public static double f_gamma(double n) {
            if (!IsFinite(n)) {
                return n;
            }

            if (n < -50) {
                if (n == Math.Truncate(n)) {
                    return double.NegativeInfinity;
                }

                return 0;
            }

            double scal1 = 1;
            while (n < 10) {
                scal1 *= n;
                ++n;
            }

            n -= 1;
            var l = 0.9189385332046727; //0.5*Math.Log(2*Math.PI)
            l += (n + 0.5) * Math.Log(n);
            l -= n;
            var n2 = n * n;
            var np = n;
            l += 1 / (12 * np);
            np *= n2;
            l += 1 / (360 * np);
            np *= n2;
            l += 1 / (1260 * np);
            np *= n2;
            l += 1 / (1680 * np);
            np *= n2;
            l += 1 / (1188 * np);
            np *= n2;
            l += 691 / (360360 * np);
            np *= n2;
            l += 7 / (1092 * np);
            np *= n2;
            l += 3617 / (122400 * np);

            return Math.Exp(l) / scal1;
        }

        const double TWO_PI = 6.2831853071795864769252842; // 2*pi
        const double EXP_N1 = 0.36787944117144232159553; // exp(-1)

        const double OMEGA = 0.56714329040978387299997; // W(1, 0)

//from https://math.stackexchange.com/a/465183
// The evaluation can become inaccurate very close to the branch point
        public double f_lambertw(double z, double tol = 1e-10) {
            double w;
            double wn;

            if (!IsFinite(z)) {
                return z;
            }

            switch (z) {
                case 0:
                    return z;
                case 1:
                    return OMEGA;
                case < 10:
                    w = 0;
                    break;
                default:
                    w = Math.Log(z) - Math.Log(Math.Log(z));
                    break;
            }

            for (var i = 0; i < 100; ++i) {
                wn = (z * Math.Exp(-w) + w * w) / (w + 1);
                if (Math.Abs(wn - w) < tol * Math.Abs(wn)) {
                    return wn;
                }
                else {
                    w = wn;
                }
            }

            throw new Exception($"Iteration failed to converge: ${z.ToString(CultureInfo.InvariantCulture)}");
            //return Number.NaN;
        }

//from https://github.com/scipy/scipy/blob/8dba340293fe20e62e173bdf2c10ae208286692f/scipy/special/lambertw.pxd
// The evaluation can become inaccurate very close to the branch point
// at ``-1/e``. In some corner cases, `lambertw` might currently
// fail to converge, or can end up on the wrong branch.
        public BigDouble d_lambertw(BigDouble z, double tol = 1e-10) {
            BigDouble w;
            BigDouble ew, wewz, wn;

            if (!IsFinite(z.mag)) {
                return z;
            }

            if (z.eq(dZero)) {
                return z;
            }

            if (z.eq(dOne)) {
                //Split out this case because the asymptotic series blows up
                return fromDouble(OMEGA);
            }

            //Get an initial guess for Halley's method
            w = ln(z);

            //Halley's method; see 5.9 in [1]

            for (var i = 0; i < 100; ++i) {
                ew = w.neg().exp();
                wewz = w.sub(z.mul(ew));
                wn = w.sub(wewz.div(w.add(1).sub(w.add(2).mul(wewz).div(mul(2, w).add(2)))));
                if (abs(wn.sub(w)).lt(abs(wn).mul(tol))) {
                    return wn;
                }

                w = wn;
            }

            throw new ArithmeticException($"Iteration failed to converge: ${z.ToString()}");
            //return dec.dNaN;
        }

        private static BigDouble D(BigDouble value) {
            return fromValueNoAlloc(value);
        }

        private static BigDouble D(double value) {
            return fromValueNoAlloc(value);
        }

        private static BigDouble D(string value) {
            return fromValueNoAlloc(value);
        }

        private static BigDouble FC(double sign, double layer, double mag) {
            return fromComponents(sign, layer, mag);
        }

        private static BigDouble FC_NN(double sign, double layer, double mag) {
            return fromComponentsNoNormalize(sign, layer, mag);
        }

        private static BigDouble ME(double mantissa, double exponent) {
            return fromMantissaExponent(mantissa, exponent);
        }

        private static BigDouble ME_NN(double mantissa, double exponent) {
            return fromMantissaExponentNoNormalize(mantissa, exponent);
        }

        public static readonly BigDouble dZero = FC_NN(0, 0, 0);
        public static readonly BigDouble dOne = FC_NN(1, 0, 1);
        public static readonly BigDouble dNegOne = FC_NN(-1, 0, 1);
        public static readonly BigDouble dTwo = FC_NN(1, 0, 2);
        public static readonly BigDouble dTen = FC_NN(1, 0, 10);
        public static readonly BigDouble dNaN = FC_NN(double.NaN, double.NaN, double.NaN);
        public static readonly BigDouble dInf = FC_NN(1, double.PositiveInfinity, double.PositiveInfinity);
        public static readonly BigDouble dNegInf = FC_NN(-1, double.NegativeInfinity, double.NegativeInfinity);
        public static readonly BigDouble dNumberMax = FC(1, 0, double.MaxValue);
        public static readonly BigDouble dNumberMin = FC(1, 0, double.MinValue);

        private static readonly LRUCache<string, BigDouble> fromStringCache = new(DEFAULT_FROM_STRING_CACHE_SIZE);

        private const ulong NEW_FORMAT_MARKER = 0x8000000000000000UL;
        private const ulong EXTERNAL_MARKER = 0xC000000000000000UL;
        private const ulong MARKER_BITS_MASK = 0xC000000000000000UL;
        private const ulong EXTERNAL_INDEX_MASK = 0x3FFFFFFFFFFFFFFFUL;
        private const ulong SIGN_BITS_MASK = 0x3000000000000000UL;
        private const ulong LAYER_BITS_MASK = 0x0FFFFFFFFFFFFFFFUL;
        private const double MAX_LAYER = 1152921504606846975.0;

        private bool IsExternal => (layerStorage & MARKER_BITS_MASK) == EXTERNAL_MARKER;

        private int ExternalIndex => (int)(layerStorage & EXTERNAL_INDEX_MASK);

        public double sign {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get {
                if ((layerStorage & MARKER_BITS_MASK) == EXTERNAL_MARKER) {
                    return BigDoubleExternals.Get(ExternalIndex).Sign;
                }
                if (layerStorage == 0) {
                    return 0;
                }

                return (int)((layerStorage & SIGN_BITS_MASK) >> 60) - 1;
            }
            set {
                if ((layerStorage & MARKER_BITS_MASK) == EXTERNAL_MARKER) {
                    BigDoubleExternal current = BigDoubleExternals.Get(ExternalIndex);
                    SetExternal(value, current.Mag, current.Layer);
                    return;
                }

                ulong signCode = value > 0 ? 2UL : value < 0 ? 0UL : 1UL;
                layerStorage = NEW_FORMAT_MARKER | signCode << 60 | layerStorage & LAYER_BITS_MASK;
            }
        }

        private double magBits;
        private ulong layerStorage;

        public double mag {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get => (layerStorage & MARKER_BITS_MASK) == EXTERNAL_MARKER ? BigDoubleExternals.Get(ExternalIndex).Mag : magBits;
            set {
                if ((layerStorage & MARKER_BITS_MASK) == EXTERNAL_MARKER) {
                    BigDoubleExternal current = BigDoubleExternals.Get(ExternalIndex);
                    SetExternal(current.Sign, value, current.Layer);
                    return;
                }

                magBits = value;
            }
        }

        public double layer {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get => (layerStorage & MARKER_BITS_MASK) == EXTERNAL_MARKER ? BigDoubleExternals.Get(ExternalIndex).Layer : layerStorage & LAYER_BITS_MASK;
            set {
                double currentSign = sign;
                double currentMag = mag;

                if (double.IsNaN(value) || !(value > 0)) {
                    SetInline(currentSign, currentMag, 0);
                    return;
                }
                if (double.IsInfinity(value) || value >= MAX_LAYER) {
                    if (!double.IsNaN(value) && !double.IsInfinity(value) && value > MAX_LAYER) {
                        SetExternal(currentSign, currentMag, value);
                    }
                    else {
                        SetInline(currentSign, currentMag, MAX_LAYER);
                    }
                    return;
                }

                SetInline(currentSign, currentMag, value);
            }
        }

        private void SetExternal(double signValue, double magValue, double layerValue)
        {
            int index = BigDoubleExternals.Add(signValue, magValue, layerValue);
            magBits = magValue;
            layerStorage = EXTERNAL_MARKER | (ulong)(uint)index;
        }

        private void SetInline(double signValue, double magValue, double layerValue)
        {
            ulong signCode = signValue > 0 ? 2UL : signValue < 0 ? 0UL : 1UL;
            ulong layerBits;

            if (double.IsInfinity(layerValue) || layerValue >= MAX_LAYER) {
                layerBits = LAYER_BITS_MASK;
            }
            else if (!(layerValue > 0)) {
                layerBits = 0;
            }
            else {
                layerBits = (ulong)layerValue & LAYER_BITS_MASK;
            }

            magBits = magValue;
            layerStorage = NEW_FORMAT_MARKER | signCode << 60 | layerBits;
        }

        public BigDouble(BigDouble value) {
            // shut up compiler
            mag = 0;
            layerStorage = 0;
            replaceFromBigDouble(value);
        }

        public BigDouble(double value) {
            mag = 0;
            layerStorage = 0;
            replaceFromDouble(value);
        }

        public BigDouble(string value) {
            mag = 0;
            layerStorage = 0;
            replaceFromString(value);
        }

        public static BigDouble PositiveInfinity = new(double.PositiveInfinity);

        public static bool isPositiveInfinity(BigDouble value) {
            return double.IsPositiveInfinity(value.mag);
        }

        public static BigDouble NegativeInfinity = new(double.NegativeInfinity);

        public static bool isNegativeInfinity(BigDouble value) {
            return double.IsNegativeInfinity(value.mag);
        }

        public static bool isInfinity(BigDouble value) {
            return double.IsInfinity(value.mag);
        }

        public double m {
            get {
                if (sign == 0) {
                    return 0;
                }

                switch (layer) {
                    case 0: {
                        if (mag == 0 || double.IsNaN(mag)) {
                            return 0;
                        }

                        var exp = Math.Floor(Math.Log10(mag));
                        //handle special case 5e-324
                        double man;
                        if (mag == 5e-324) {
                            man = 5;
                        }
                        else {
                            int exponent;
                            if (double.IsNaN(exp)) {
                                return 0;
                            }
                            else if (exp <= DOUBLE_EXP_MIN) {
                                exponent = (int)DOUBLE_EXP_MIN;
                            }
                            else if (exp >= DOUBLE_EXP_MAX) {
                                exponent = (int)DOUBLE_EXP_MAX;
                            }
                            else {
                                exponent = (int)exp;
                            }

                            man = mag / powerOf10(exponent);
                        }

                        return sign * man;
                    }
                    case 1: {
                        var residue = mag - Math.Floor(mag);
                        return sign * Math.Pow(10, residue);
                    }
                    default:
                        //mantissa stops being relevant past 1e9e15 / ee15.954
                        return sign;
                }
            }
            set {
                if (layer <= 2) {
                    replaceFromMantissaExponent(value, e);
                }
                else {
                    //don't even pretend mantissa is meaningful
                    sign = Math.Sign(value);
                    if (sign == 0) {
                        layer = 0;
                        exponent = 0;
                    }
                }
            }
        }

        public double e {
            get {
                if (sign == 0) {
                    return 0;
                }

                return layer switch {
                    0 => Math.Floor(Math.Log10(mag)),
                    1 => Math.Floor(mag),
                    2 => Math.Floor(Math.Sign(mag) * Math.Pow(10, Math.Abs(mag))),
                    _ => mag * double.PositiveInfinity
                };
            }
            set => replaceFromMantissaExponent(m, value);
        }

        public double s {
            get => sign;
            set {
                if (value == 0) {
                    sign = 0;
                    layer = 0;
                    mag = 0;
                }
                else {
                    sign = value;
                }
            }
        }

        public double mantissa {
            get => m;
            set => m = value;
        }

        public double exponent {
            get => e;
            set => e = value;
        }

        public static BigDouble fromComponents(double sign, double layer, double mag) {
            return new BigDouble().replaceFromComponents(sign, layer, mag);
        }

        public static BigDouble fromComponentsNoNormalize(double sign, double layer, double mag) {
            return new BigDouble().replaceFromComponentsNoNormalize(sign, layer, mag);
        }

        public static BigDouble fromMantissaExponent(double mantissa, double exponent) {
            return new BigDouble().replaceFromMantissaExponent(mantissa, exponent);
        }

        public static BigDouble fromMantissaExponentNoNormalize(double mantissa, double exponent) {
            return new BigDouble().replaceFromMantissaExponentNoNormalize(mantissa, exponent);
        }

        public static BigDouble fromBigDouble(BigDouble value) {
            return new BigDouble().replaceFromBigDouble(value);
        }

        public static BigDouble fromDouble(double value) {
            return new BigDouble().replaceFromDouble(value);
        }

        public static BigDouble fromString(string value) {
            return new BigDouble().replaceFromString(value);
        }

        public static BigDouble fromValue(BigDouble value) {
            return new BigDouble().replaceFromBigDouble(value);
        }

        public static BigDouble fromValue(double value) {
            return new BigDouble().replaceFromDouble(value);
        }

        public static BigDouble fromValue(string value) {
            return new BigDouble().replaceFromString(value);
        }

        /**
   * Converts a decSource to a dec, without constructing a new dec
   * if the provided value is already a dec.
   *
   * As the return value could be the provided value itself, this function
   * returns a read-only dec to prevent accidental mutations of the value.
   * Use `new dec(value)` to explicitly create a writeable copy if mutation
   * is required.
   */
        private static BigDouble fromValueNoAlloc(BigDouble value) {
            return value;
        }

        private static BigDouble fromValueNoAlloc(double value) {
            return fromDouble(value);
        }

        private static BigDouble fromValueNoAlloc(string value) {
            if (fromStringCache.TryGet(value, out BigDouble cached)) {
                return cached;
            }

            return fromString(value);
        }

        public static BigDouble abs(BigDouble value) {
            return value.abs();
        }

        public static BigDouble neg(BigDouble value) {
            return value.neg();
        }

        public static BigDouble negate(BigDouble value) {
            return value.neg();
        }

        public static BigDouble negated(BigDouble value) {
            return value.neg();
        }

        public static BigDouble signum(BigDouble value) {
            return value.sign;
        }

        public static BigDouble sgn(BigDouble value) {
            return value.sign;
        }

        public static BigDouble round(BigDouble value) {
            return value.round();
        }

        public static BigDouble floor(BigDouble value) {
            return value.floor();
        }

        public static BigDouble ceil(BigDouble value) {
            return value.ceil();
        }

        public static BigDouble trunc(BigDouble value) {
            return value.trunc();
        }

        public static BigDouble add(BigDouble value, BigDouble other) {
            return value.add(other);
        }

        public static BigDouble plus(BigDouble value, BigDouble other) {
            return value.add(other);
        }

        public static BigDouble sub(BigDouble value, BigDouble other) {
            return value.sub(other);
        }

        public static BigDouble subtract(BigDouble value, BigDouble other) {
            return value.sub(other);
        }

        public static BigDouble minus(BigDouble value, BigDouble other) {
            return value.sub(other);
        }

        public static BigDouble mul(BigDouble value, BigDouble other) {
            return value.mul(other);
        }

        public static BigDouble multiply(BigDouble value, BigDouble other) {
            return value.mul(other);
        }

        public static BigDouble times(BigDouble value, BigDouble other) {
            return value.mul(other);
        }

        public static BigDouble div(BigDouble value, BigDouble other) {
            return value.div(other);
        }

        public static BigDouble divide(BigDouble value, BigDouble other) {
            return value.div(other);
        }

        public static BigDouble recip(BigDouble value) {
            return value.recip();
        }

        public static BigDouble reciprocal(BigDouble value) {
            return value.recip();
        }

        public static BigDouble reciprocate(BigDouble value) {
            return value.reciprocate();
        }

        public static int cmp(BigDouble value, BigDouble other) {
            return value.cmp(other);
        }

        public static int cmpabs(BigDouble value, BigDouble other) {
            return value.cmpabs(other);
        }

        public static int compare(BigDouble value, BigDouble other) {
            return value.cmp(other);
        }

        public static bool isNaN(BigDouble value) {
            if ((value.layerStorage & MARKER_BITS_MASK) == NEW_FORMAT_MARKER) {
                return double.IsNaN(value.magBits);
            }
            return double.IsNaN(value.sign) || double.IsNaN(value.layer) || double.IsNaN(value.mag);
        }

        public static bool isFinite(BigDouble value) {
            if ((value.layerStorage & MARKER_BITS_MASK) == NEW_FORMAT_MARKER) {
                return IsFinite(value.magBits);
            }
            return IsFinite(value.sign) && IsFinite(value.layer) && IsFinite(value.mag);
        }

        public static bool eq(BigDouble value, BigDouble other) {
            return value.eq(other);
        }

        public static bool equals(BigDouble value, BigDouble other) {
            return value.eq(other);
        }

        public static bool neq(BigDouble value, BigDouble other) {
            return value.neq(other);
        }

        public static bool notEquals(BigDouble value, BigDouble other) {
            return value.notEquals(other);
        }

        public static bool lt(BigDouble value, BigDouble other) {
            return value.lt(other);
        }

        public static bool lte(BigDouble value, BigDouble other) {
            return value.lte(other);
        }

        public static bool gt(BigDouble value, BigDouble other) {
            return value.gt(other);
        }

        public static bool gte(BigDouble value, BigDouble other) {
            return value.gte(other);
        }

        public static BigDouble max(BigDouble value, BigDouble other) {
            return value.max(other);
        }

        public static BigDouble min(BigDouble value, BigDouble other) {
            return value.min(other);
        }

        public static BigDouble minabs(BigDouble value, BigDouble other) {
            return value.minabs(other);
        }

        public static BigDouble maxabs(BigDouble value, BigDouble other) {
            return value.maxabs(other);
        }

        public static BigDouble clamp(BigDouble value, BigDouble min, BigDouble max) {
            return value.clamp(min, max);
        }

        public static BigDouble clampMin(BigDouble value, BigDouble min) {
            return value.clampMin(min);
        }

        public static BigDouble clampMax(BigDouble value, BigDouble max) {
            return value.clampMax(max);
        }

        public static int cmpTolerance(BigDouble value, BigDouble other, double tolerance) {
            return value.cmpTolerance(other, tolerance);
        }

        public static int compareTolerance(BigDouble value, BigDouble other, double tolerance) {
            return value.cmpTolerance(other, tolerance);
        }

        public static bool eqTolerance(BigDouble value, BigDouble other, double tolerance) {
            return value.eqTolerance(other, tolerance);
        }

        public static bool equalsTolerance(BigDouble value, BigDouble other, double tolerance) {
            return value.eqTolerance(other, tolerance);
        }

        public static bool neqTolerance(BigDouble value, BigDouble other, double tolerance) {
            return value.neqTolerance(other, tolerance);
        }

        public static bool notEqualsTolerance(BigDouble value, BigDouble other, double tolerance) {
            return value.notEqualsTolerance(other, tolerance);
        }

        public static bool ltTolerance(BigDouble value, BigDouble other, double tolerance) {
            return value.ltTolerance(other, tolerance);
        }

        public static bool lteTolerance(BigDouble value, BigDouble other, double tolerance) {
            return value.lteTolerance(other, tolerance);
        }

        public static bool gtTolerance(BigDouble value, BigDouble other, double tolerance) {
            return value.gtTolerance(other, tolerance);
        }

        public static bool gteTolerance(BigDouble value, BigDouble other, double tolerance) {
            return value.gteTolerance(other, tolerance);
        }

        public static BigDouble pLog10(BigDouble value) {
            return value.pLog10();
        }

        public static BigDouble absLog10(BigDouble value) {
            return value.absLog10();
        }

        public static BigDouble log10(BigDouble value) {
            return value.log10();
        }

        public static BigDouble log(BigDouble value, BigDouble @base) {
            return value.log(@base);
        }

        public static BigDouble log2(BigDouble value) {
            return value.log2();
        }

        public static BigDouble ln(BigDouble value) {
            return value.ln();
        }

        public static BigDouble logarithm(BigDouble value, BigDouble @base) {
            return value.logarithm(@base);
        }

        public static BigDouble pow(BigDouble value, BigDouble other) {
            return value.pow(other);
        }

        public static BigDouble pow10(BigDouble value) {
            return value.pow10();
        }

        public static BigDouble root(BigDouble value, BigDouble other) {
            return value.root(other);
        }

        public static BigDouble factorial(BigDouble value) {
            return value.factorial();
        }

        public static BigDouble gamma(BigDouble value) {
            return value.gamma();
        }

        public static BigDouble lngamma(BigDouble value) {
            return value.lngamma();
        }

        public static BigDouble exp(BigDouble value) {
            return value.exp();
        }

        public static BigDouble sqr(BigDouble value) {
            return value.sqr();
        }

        public static BigDouble sqrt(BigDouble value) {
            return value.sqrt();
        }

        public static BigDouble cube(BigDouble value) {
            return value.cube();
        }

        public static BigDouble cbrt(BigDouble value) {
            return value.cbrt();
        }

        public static BigDouble tetrate(BigDouble value, double height = 2, BigDouble? payload = null) {
            payload ??= FC_NN(1, 0, 1);

            return value.tetrate(height, payload.Value);
        }

        public static BigDouble iteratedexp(BigDouble value, double height = 2, BigDouble? payload = null) {
            payload ??= FC_NN(1, 0, 1);

            return value.iteratedexp(height, payload);
        }

        public static BigDouble iteratedlog(BigDouble value, BigDouble? @base = null, double times = 1) {
            if (@base == null) {
                @base = 10;
            }

            return value.iteratedlog(@base, times);
        }

        public static BigDouble layeradd10(BigDouble value, BigDouble diff) {
            return value.layeradd10(diff);
        }

        public static BigDouble layeradd(BigDouble value, double diff, double @base = 10) {
            return value.layeradd(diff, @base);
        }

        public static BigDouble slog(BigDouble value, double @base = 10) {
            return value.slog(@base);
        }

        public static BigDouble lambertw(BigDouble value) {
            return value.lambertw();
        }

        public static BigDouble ssqrt(BigDouble value) {
            return value.ssqrt();
        }

        public static BigDouble pentate(BigDouble value, double height = 2, BigDouble? payload = null) {
            payload ??= FC_NN(1, 0, 1);

            return value.pentate(height, payload);
        }

        /**
   * If you're willing to spend 'resourcesAvailable' and want to buy something
   * with exponentially increasing cost each purchase (start at priceStart,
   * multiply by priceRatio, already own currentOwned), how much of it can you buy?
   * Adapted from Trimps source code.
   */
        public static BigDouble affordGeometricSeries(
            BigDouble resourcesAvailable,
            BigDouble priceStart,
            BigDouble priceRatio,
            BigDouble currentOwned) {
            return affordGeometricSeries_core(
                resourcesAvailable,
                priceStart,
                priceRatio,
                currentOwned
            );
        }

        /**
   * How much resource would it cost to buy (numItems) items if you already have currentOwned,
   * the initial price is priceStart and it multiplies by priceRatio each purchase?
   */
        public static BigDouble sumGeometricSeries(
            BigDouble numItems,
            BigDouble priceStart,
            BigDouble priceRatio,
            BigDouble currentOwned) {
            return sumGeometricSeries_core(numItems, D(priceStart), D(priceRatio), currentOwned);
        }

        /**
   * If you're willing to spend 'resourcesAvailable' and want to buy something with additively
   * increasing cost each purchase (start at priceStart, add by priceAdd, already own currentOwned),
   * how much of it can you buy?
   */
        public static BigDouble affordArithmeticSeries(
            BigDouble resourcesAvailable,
            BigDouble priceStart,
            BigDouble priceAdd,
            BigDouble currentOwned) {
            return affordArithmeticSeries_core(resourcesAvailable, priceStart, priceAdd, currentOwned);
        }

        /**
   * How much resource would it cost to buy (numItems) items if you already have currentOwned,
   * the initial price is priceStart and it adds priceAdd each purchase?
   * Adapted from http://www.mathwords.com/a/arithmetic_series.htm
   */
        public static BigDouble sumArithmeticSeries(
            BigDouble numItems,
            BigDouble priceStart,
            BigDouble priceAdd,
            BigDouble currentOwned) {
            return sumArithmeticSeries_core(numItems, priceStart, priceAdd, currentOwned);
        }

        /**
   * When comparing two purchases that cost (resource) and increase your resource/sec by (deltaRpS),
   * the lowest efficiency score is the better one to purchase.
   * From Frozen Cookies:
   * http://cookieclicker.wikia.com/wiki/Frozen_Cookies_(JavaScript_Add-on)#Efficiency.3F_What.27s_that.3F
   */
        public static BigDouble efficiencyOfPurchase(
            BigDouble cost,
            BigDouble currentRpS,
            BigDouble deltaRpS) {
            return efficiencyOfPurchase_core(D(cost), D(currentRpS), D(deltaRpS));
        }

        public static BigDouble randomBigDoubleForTesting(double maxLayers) {
            var rand = new Random();
            // NOTE: This doesn't follow any kind of sane random distribution, so use this for testing purposes only.
            //5% of the time, return 0
            if (rand.NextDouble() * 20 < 1) {
                return FC_NN(0, 0, 0);
            }

            var randomsign = new Random().NextDouble() > 0.5 ? 1 : -1;

            //5% of the time, return 1 or -1
            if (rand.NextDouble() * 20 < 1) {
                return FC_NN(randomsign, 0, 1);
            }

            //pick a random layer
            var layer = Math.Floor(rand.NextDouble() * (maxLayers + 1));

            var randomexp = layer == 0 ? rand.NextDouble() * 616 - 308 : rand.NextDouble() * 16;
            //10% of the time, make it a simple power of 10
            if (rand.NextDouble() > 0.9) {
                randomexp = Math.Truncate(randomexp);
            }

            var randommag = Math.Pow(10, randomexp);
            //10% of the time, trunc mag
            if (rand.NextDouble() > 0.9) {
                randommag = Math.Truncate(randommag);
            }

            return FC(randomsign, layer, randommag);
        }

        private static BigDouble affordGeometricSeries_core(
            BigDouble resourcesAvailable,
            BigDouble priceStart,
            BigDouble priceRatio,
            BigDouble currentOwned) {
            var actualStart = priceStart.mul(priceRatio.pow(currentOwned));
            return floor(
                resourcesAvailable
                    .div(actualStart)
                    .mul(priceRatio.sub(1))
                    .add(1)
                    .log10()
                    .div(priceRatio.log10())
            );
        }

        private static BigDouble sumGeometricSeries_core(
            BigDouble numItems,
            BigDouble priceStart,
            BigDouble priceRatio,
            BigDouble currentOwned) {
            return priceStart
                .mul(priceRatio.pow(currentOwned))
                .mul(sub(1, priceRatio.pow(numItems)))
                .div(sub(1, priceRatio));
        }

        private static BigDouble affordArithmeticSeries_core(
            BigDouble resourcesAvailable,
            BigDouble priceStart,
            BigDouble priceAdd,
            BigDouble currentOwned) {
            // n = (-(a-d/2) + sqrt((a-d/2)^2+2dS))/d
            // where a is actualStart, d is priceAdd and S is resourcesAvailable
            // then floor it and you're done!
            if (isNaN(resourcesAvailable)) {
                return resourcesAvailable;
            }
            if (isInfinity(resourcesAvailable)) {
                return resourcesAvailable;
            }
            var actualStart = priceStart.add(currentOwned.mul(priceAdd));
            var b = actualStart.sub(priceAdd.div(2));
            var root = b.pow(2).add(priceAdd.mul(resourcesAvailable).mul(2)).sqrt();
            BigDouble count;
            if (b >= 0) {
                var denominator = root.add(b);
                count = denominator > 0
                    ? resourcesAvailable.mul(2).div(denominator)
                    : BigDouble.Zero;
            } else {
                count = root.sub(b).div(priceAdd);
            }
            return count.floor();
        }

        private static BigDouble sumArithmeticSeries_core(
            BigDouble numItems,
            BigDouble priceStart,
            BigDouble priceAdd,
            BigDouble currentOwned) {
            var actualStart = priceStart.add(currentOwned.mul(priceAdd)); // (n/2)*(2*a+(n-1)*d)

            return numItems.div(2).mul(actualStart.mul(2).plus(numItems.sub(1).mul(priceAdd)));
        }

        public static BigDouble efficiencyOfPurchase_core(
            BigDouble cost,
            BigDouble currentRpS,
            BigDouble deltaRpS) {
            return cost.div(currentRpS).add(cost.div(deltaRpS));
        }

        public BigDouble normalize() {
            // External handles and legacy values keep the property-based path.
            if ((layerStorage & MARKER_BITS_MASK) != NEW_FORMAT_MARKER) {
                return normalizeSlow();
            }

            // Inline values are normalized entirely in locals. Writing the tuple once
            // avoids repeated sign/mag/layer getter and setter calls on the hot path.
            double signValue = (int)((layerStorage & SIGN_BITS_MASK) >> 60) - 1;
            double magValue = magBits;
            double layerValue = layerStorage & LAYER_BITS_MASK;

            if (signValue == 0 || (magValue == 0 && layerValue == 0)) {
                SetInline(0, 0, 0);
                return this;
            }

            // Most values reaching here are already in normalized form. Avoid the
            // loop and the redundant SetInline rewrite in that common case.
            if (layerValue == 0) {
                if (magValue >= FIRST_NEG_LAYER && magValue < EXP_LIMIT) {
                    return this;
                }
            }
            else {
                double currentAbsMag = Math.Abs(magValue);
                if (currentAbsMag >= LAYER_DOWN && currentAbsMag < EXP_LIMIT) {
                    return this;
                }
            }

            if (layerValue == 0 && magValue < 0) {
                magValue = -magValue;
                signValue = -signValue;
            }

            if (layerValue == 0 && magValue < FIRST_NEG_LAYER) {
                layerValue += 1;
                magValue = Math.Log10(magValue);
                WriteNormalizedComponents(signValue, magValue, layerValue);
                return this;
            }

            double absmag = Math.Abs(magValue);
            double signmag = Math.Sign(magValue);

            if (absmag >= EXP_LIMIT) {
                layerValue += 1;
                magValue = signmag * Math.Log10(absmag);
                WriteNormalizedComponents(signValue, magValue, layerValue);
                return this;
            }

            while (absmag < LAYER_DOWN && layerValue > 0) {
                layerValue -= 1;
                if (layerValue == 0) {
                    magValue = Math.Pow(10, magValue);
                }
                else {
                    magValue = signmag * Math.Pow(10, absmag);
                    absmag = Math.Abs(magValue);
                    signmag = Math.Sign(magValue);
                }
            }

            if (layerValue == 0) {
                if (magValue < 0) {
                    magValue = -magValue;
                    signValue = -signValue;
                }
                else if (magValue == 0) {
                    signValue = 0;
                }
            }

            WriteNormalizedComponents(signValue, magValue, layerValue);
            return this;
        }

        private void WriteNormalizedComponents(double signValue, double magValue, double layerValue) {
            if (!double.IsNaN(layerValue) && !double.IsInfinity(layerValue) && layerValue > MAX_LAYER) {
                SetExternal(signValue, magValue, layerValue);
            }
            else {
                SetInline(signValue, magValue, layerValue);
            }
        }

        private BigDouble normalizeSlow() {
            if (sign == 0 || (mag == 0 && layer == 0)) {
                sign = 0;
                mag = 0;
                layer = 0;
                return this;
            }

            if (layer == 0 && mag < 0) {
                mag = -mag;
                sign = -sign;
            }

            if (layer == 0 && mag < FIRST_NEG_LAYER) {
                layer += 1;
                mag = Math.Log10(mag);
                return this;
            }

            var absmag = Math.Abs(mag);
            var signmag = Math.Sign(mag);

            if (absmag >= EXP_LIMIT) {
                layer += 1;
                mag = signmag * Math.Log10(absmag);
                return this;
            }

            while (absmag < LAYER_DOWN && layer > 0) {
                layer -= 1;
                if (layer == 0) {
                    mag = Math.Pow(10, mag);
                }
                else {
                    mag = signmag * Math.Pow(10, absmag);
                    absmag = Math.Abs(mag);
                    signmag = Math.Sign(mag);
                }
            }

            if (layer == 0) {
                if (mag < 0) {
                    mag = -mag;
                    sign = -sign;
                }
                else if (mag == 0) {
                    sign = 0;
                }
            }

            return this;
        }

        public BigDouble replaceFromComponents(double sign, double layer, double mag) {
            this.sign = sign;
            this.layer = layer;
            this.mag = mag;

            normalize();
            return this;
        }

        public BigDouble replaceFromComponentsNoNormalize(double sign, double layer, double mag) {
            this.sign = sign;
            this.layer = layer;
            this.mag = mag;
            return this;
        }

        public BigDouble replaceFromMantissaExponent(double mantissa, double exponent) {
            if (double.IsNaN(mantissa)) {
                return replaceFromBigDouble(dNaN);
            }

            if (double.IsPositiveInfinity(mantissa)) {
                return replaceFromBigDouble(dInf);
            }

            if (double.IsNegativeInfinity(mantissa)) {
                return replaceFromBigDouble(dNegInf);
            }

            layer = 1;
            sign = Math.Sign(mantissa);
            mantissa = Math.Abs(mantissa);
            mag = exponent + Math.Log10(mantissa);

            normalize();
            return this;
        }

        public BigDouble replaceFromMantissaExponentNoNormalize(double mantissa, double exponent) {
            //The idea of 'normalizing' a break_infinity.js style dec doesn't really apply. So just do the same thing.
            replaceFromMantissaExponent(mantissa, exponent);
            return this;
        }

        public BigDouble replaceFromBigDouble(BigDouble value) {
            sign = value.sign;
            layer = value.layer;
            mag = value.mag;
            return this;
        }

        public BigDouble replaceFromDouble(double value) {
            if (double.IsNaN(value)) {
                return replaceFromBigDouble(dNaN);
            }

            if (double.IsPositiveInfinity(value)) {
                return replaceFromBigDouble(dInf);
            }

            if (double.IsNegativeInfinity(value)) {
                return replaceFromBigDouble(dNegInf);
            }

            if (value == 0) {
                SetInline(0, 0, 0);
                return this;
            }

            double magnitude = Math.Abs(value);
            if (magnitude >= FIRST_NEG_LAYER && magnitude < EXP_LIMIT) {
                SetInline(Math.Sign(value), magnitude, 0);
                return this;
            }

            SetInline(Math.Sign(value), magnitude, 0);
            normalize();
            return this;
        }

        public BigDouble replaceFromString(string value) {
            var originalValue = value;
            if (fromStringCache.TryGet(originalValue, out BigDouble cached)) {
                return replaceFromBigDouble(cached);
            }

            var special = value.Trim().ToLowerInvariant();
            if (special == "nan") {
                return replaceFromBigDouble(dNaN);
            }

            if (special == "infinity" || special == "+infinity") {
                return replaceFromBigDouble(dInf);
            }

            if (special == "-infinity") {
                return replaceFromBigDouble(dNegInf);
            }

            if (IGNORE_COMMAS) {
                value = value.Replace(",", "");
            }

            //Handle x^^^y format.
            var pentationparts = value.Split(new[] { "^^^" }, StringSplitOptions.None);
            double @base;
            double height;
            if (pentationparts.Length == 2) {
                @base = ParseNumber(pentationparts[0]);
                height = ParseNumber(pentationparts[1]);
                var heightparts = pentationparts[1].Split(new[] { ";" }, StringSplitOptions.None);
                var payload = 1d;
                if (heightparts.Length == 2) {
                    payload = ParseNumber(heightparts[1]);
                    if (!isFinite(payload)) {
                        payload = 1;
                    }
                }

                if (isFinite(@base) && isFinite(height)) {
                    var result = pentate(@base, height, payload);
                    sign = result.sign;
                    layer = result.layer;
                    mag = result.mag;
                    if (fromStringCache.maxSize >= 1) {
                        fromStringCache.set(originalValue, fromBigDouble(this));
                    }

                    return this;
                }
            }

            //Handle x^^y format.
            var tetrationparts = value.Split(new[] { "^^" }, StringSplitOptions.None);
            if (tetrationparts.Length == 2) {
                @base = ParseNumber(tetrationparts[0]);
                height = ParseNumber(tetrationparts[1]);
                var heightparts = tetrationparts[1].Split(new[] { ";" }, StringSplitOptions.None);
                var payload = 1d;
                if (heightparts.Length == 2) {
                    payload = ParseNumber(heightparts[1]);
                    if (!isFinite(payload)) {
                        payload = 1;
                    }
                }

                if (isFinite(@base) && isFinite(height)) {
                    var result = tetrate(@base, height, payload);
                    sign = result.sign;
                    layer = result.layer;
                    mag = result.mag;
                    if (fromStringCache.maxSize >= 1) {
                        fromStringCache.set(originalValue, fromBigDouble(this));
                    }

                    return this;
                }
            }

            //Handle x^y format.
            var powparts = value.Split(new[] { "^" }, StringSplitOptions.None);
            double exponent;
            if (powparts.Length == 2) {
                @base = ParseNumber(powparts[0]);
                exponent = ParseNumber(powparts[1]);
                if (isFinite(@base) && isFinite(exponent)) {
                    var result = pow(@base, exponent);
                    sign = result.sign;
                    layer = result.layer;
                    mag = result.mag;
                    if (fromStringCache.maxSize >= 1) {
                        fromStringCache.set(originalValue, fromBigDouble(this));
                    }

                    return this;
                }
            }

            //Handle various cases involving it being a Big Number.
            value = value.Trim().ToLower(CultureInfo.InvariantCulture);

            //handle X PT Y format.
            var ptparts = value.Split(new[] { "pt" }, StringSplitOptions.None);
            if (ptparts.Length == 2) {
                @base = 10;
                height = ParseNumber(ptparts[0]);
                ptparts[1] = ptparts[1].Replace("(", "");
                ptparts[1] = ptparts[1].Replace(")", "");
                var payload = ParseNumber(ptparts[1]);
                if (!isFinite(payload)) {
                    payload = 1;
                }

                if (isFinite(@base) && isFinite(height)) {
                    var result = tetrate(@base, height, payload);
                    sign = result.sign;
                    layer = result.layer;
                    mag = result.mag;
                    if (fromStringCache.maxSize >= 1) {
                        fromStringCache.set(originalValue, fromBigDouble(this));
                    }

                    return this;
                }
            }

            //handle XpY format (it's the same thing just with p).
            ptparts = value.Split(new[] { "p" }, StringSplitOptions.None);
            if (ptparts.Length == 2) {
                @base = 10;
                height = ParseNumber(ptparts[0]);
                ptparts[1] = ptparts[1].Replace("(", "");
                ptparts[1] = ptparts[1].Replace(")", "");
                var payload = ParseNumber(ptparts[1]);
                if (!isFinite(payload)) {
                    payload = 1;
                }

                if (isFinite(@base) && isFinite(height)) {
                    var result = tetrate(@base, height, payload);
                    sign = result.sign;
                    layer = result.layer;
                    mag = result.mag;
                    if (fromStringCache.maxSize >= 1) {
                        fromStringCache.set(originalValue, fromBigDouble(this));
                    }

                    return this;
                }
            }

            var parts = value.Split(new[] { "e" }, StringSplitOptions.None);
            var ecount = parts.Length - 1;

            //Handle numbers that are exactly floats (0 or 1 es).
            if (ecount == 0) {
                var numberAttempt = ParseNumber(value);
                if (isFinite(numberAttempt)) {
                    replaceFromDouble(numberAttempt);
                    if (fromStringCache.Count >= 1) {
                        fromStringCache.set(originalValue, fromBigDouble(this));
                    }

                    return this;
                }
            }
            else if (ecount == 1) {
                //Very small numbers ("2e-3000" and so on) may look like valid floats but round to 0.
                var numberAttempt = ParseNumber(value);
                if (isFinite(numberAttempt) && numberAttempt != 0) {
                    replaceFromDouble(numberAttempt);
                    if (fromStringCache.maxSize >= 1) {
                        fromStringCache.set(originalValue, fromBigDouble(this));
                    }

                    return this;
                }
            }

            //Handle new (e^N)X format.
            var newparts = value.Split(new[] { "e^" }, StringSplitOptions.None);
            if (newparts.Length == 2) {
                sign = 1;
                if (newparts[0][0] == '-') {
                    sign = -1;
                }

                var layerstring = "";
                for (var i = 0; i < newparts[1].Length; ++i) {
                    var chrcode = newparts[1][i];
                    if ((chrcode >= 43 && chrcode <= 57) || chrcode == 101) {
                        //is "0" to "9" or "+" or "-" or "." or "e" (or "," or "/")
                        layerstring += newparts[1][i];
                    } //we found the end of the layer count
                    else {
                        layer = ParseNumber(layerstring);
                        mag = ParseNumber(newparts[1].Substring(i + 1));
                        normalize();
                        if (fromStringCache.maxSize >= 1) {
                            fromStringCache.set(originalValue, fromBigDouble(this));
                        }

                        return this;
                    }
                }
            }

            if (ecount < 1) {
                sign = 0;
                layer = 0;
                mag = 0;
                if (fromStringCache.maxSize >= 1) {
                    fromStringCache.set(originalValue, fromBigDouble(this));
                }

                return this;
            }

            var mantissa = ParseNumber(parts[0]);
            if (mantissa == 0) {
                sign = 0;
                layer = 0;
                mag = 0;
                if (fromStringCache.maxSize >= 1) {
                    fromStringCache.set(originalValue, fromBigDouble(this));
                }

                return this;
            }

            exponent = ParseNumber(parts[parts.Length - 1]);
            //handle numbers like AeBeC and AeeeeBeC
            if (ecount >= 2) {
                var me = ParseNumber(parts[parts.Length - 2]);
                if (isFinite(me)) {
                    exponent *= Math.Sign(me);
                    exponent += f_magLog10(me);
                }
            }

            //Handle numbers written like eee... (N es) X
            if (!isFinite(mantissa)) {
                sign = parts[0] == "-" ? -1 : 1;
                layer = ecount;
                mag = exponent;
            }
            //Handle numbers written like XeY
            else if (ecount == 1) {
                sign = Math.Sign(mantissa);
                layer = 1;
                //Example: 2e10 is equal to 10^log10(2e10) which is equal to 10^(10+log10(2))
                mag = exponent + Math.Log10(Math.Abs(mantissa));
            }
            //Handle numbers written like Xeee... (N es) Y
            else {
                sign = Math.Sign(mantissa);
                layer = ecount;
                if (ecount == 2) {
                    var result = mul(FC(1, 2, exponent), D(mantissa));
                    sign = result.sign;
                    layer = result.layer;
                    mag = result.mag;
                    if (fromStringCache.maxSize >= 1) {
                        fromStringCache.set(originalValue, fromBigDouble(this));
                    }

                    return this;
                }
                else {
                    //at eee and above, mantissa is too small to be recognizable!
                    mag = exponent;
                }
            }

            normalize();
            if (fromStringCache.maxSize >= 1) {
                fromStringCache.set(originalValue, fromBigDouble(this));
            }

            return this;
        }

        public BigDouble replaceFromValue(BigDouble value) {
            return fromBigDouble(value);
        }

        public BigDouble replaceFromValue(double value) {
            return fromDouble(value);
        }

        public BigDouble replaceFromValue(string value) {
            return fromString(value);
        }


        public double toDouble() {
            if (double.IsNaN(sign) || double.IsNaN(layer) || double.IsNaN(mag)) {
                return double.NaN;
            }

            if (double.IsPositiveInfinity(mag) || double.IsPositiveInfinity(layer)) {
                return sign < 0 ? double.NegativeInfinity : double.PositiveInfinity;
            }

            if (double.IsNegativeInfinity(mag) || double.IsNegativeInfinity(layer)) {
                return sign > 0 ? double.PositiveInfinity : double.NegativeInfinity;
            }

            return layer switch {
                0 => sign * mag,
                1 => sign * Math.Pow(10, mag),
                _ => mag > 0 ? sign > 0 ? double.PositiveInfinity : double.NegativeInfinity : 0
            };
        }

        public double mantissaWithdecPlaces(double places) {
            // https://stackoverflow.com/a/37425022
            if (double.IsNaN(m)) {
                return double.NaN;
            }

            if (m == 0) {
                return 0;
            }

            return decPlaces(m, places);
        }

        public double magnitudeWithdecPlaces(double places) {
            // https://stackoverflow.com/a/37425022
            if (double.IsNaN(mag)) {
                return double.NaN;
            }

            if (mag == 0) {
                return 0;
            }

            return decPlaces(mag, places);
        }

        public override string ToString() {
            if (double.IsNaN(layer) || double.IsNaN(sign) || double.IsNaN(mag)) {
                return "NaN";
            }

            if (double.IsInfinity(mag) || double.IsInfinity(layer)) {
                return sign < 0 ? "-Infinity" : "Infinity";
            }

            if (layer == 0) {
                if ((mag < 1e21 && mag > 1e-7) || mag == 0) {
                    return (sign * mag).ToString(CultureInfo.InvariantCulture);
                }

                return m + "e" + e;
            }

            if (layer == 1) {
                return m + "e" + e;
            }

            //layer 2+
            if (layer <= MAX_ES_IN_A_ROW) {
                return (sign == -1 ? "-" : "") + "e".repeat((int)layer) + mag;
            }

            return (sign == -1 ? "-" : "") + "(e^" + layer + ")" + mag;
        }

        public string toExponential(double places) {
            if (layer == 0) {
                return (sign * mag).ToString("E" + places);
            }

            return toStringWithdecPlaces(places);
        }

        public string toFixed(double places) {
            if (layer == 0) {
                return (sign * mag).ToString("N" + places);
            }

            return toStringWithdecPlaces(places);
        }

        public string toPrecision(double places) {
            if (e <= -7) {
                return toExponential(places - 1);
            }

            if (places > e) {
                return toFixed(places - exponent - 1);
            }

            return toExponential(places - 1);
        }

        public string valueOf() {
            return ToString();
        }

        public string toJSON() {
            return ToString();
        }

        public string toStringWithdecPlaces(double places) {
            if (layer == 0) {
                if ((mag < 1e21 && mag > 1e-7) || mag == 0) {
                    return (sign * mag).ToString("N" + places);
                }

                return decPlaces(m, places) + "e" + decPlaces(e, places);
            }

            if (layer == 1) {
                return decPlaces(m, places) + "e" + decPlaces(e, places);
            }

            //layer 2+
            if (layer <= MAX_ES_IN_A_ROW) {
                return (sign == -1 ? "-" : "") + "e".repeat((int)layer) + decPlaces(mag, places);
            }

            return (sign == -1 ? "-" : "") + "(e^" + layer + ")" + decPlaces(mag, places);
        }

        public BigDouble abs() {
            return FC_NN(sign == 0 ? 0 : 1, layer, mag);
        }

        public BigDouble neg() {
            return FC_NN(-sign, layer, mag);
        }

        public BigDouble negate() {
            return neg();
        }

        public BigDouble negated() {
            return neg();
        }

        public BigDouble signum() {
            return new BigDouble(sign);
        }

        public BigDouble sgn() {
            return new BigDouble(sign);
        }

        public BigDouble round() {
            if (mag < 0) {
                return dZero;
            }

            if (layer == 0) {
                return FC(sign, 0, Math.Round(mag));
            }

            return this;
        }

        public BigDouble floor() {
            if (mag < 0) {
                return dZero;
            }

            if (layer == 0) {
                return FC(sign, 0, Math.Floor(mag));
            }

            return this;
        }

        public BigDouble ceil() {
            if (mag < 0) {
                return dZero;
            }

            if (layer == 0) {
                return FC(sign, 0, Math.Ceiling(mag));
            }

            return this;
        }

        public BigDouble trunc() {
            if (mag < 0) {
                return dZero;
            }

            if (layer == 0) {
                return FC(sign, 0, Math.Truncate(mag));
            }

            return this;
        }

        public BigDouble add(BigDouble value) {
            //inf/nan check
            if (!IsFinite(layer)) {
                return this;
            }

            if (!IsFinite(value.layer)) {
                return value;
            }

            //Special case - if one of the numbers is 0, return the other number.
            if (sign == 0) {
                return value;
            }

            if (value.sign == 0) {
                return this;
            }

            //Special case - Adding a number to its negation produces 0, no matter how large.
            if (sign == -value.sign && layer == value.layer && mag == value.mag) {
                return FC_NN(0, 0, 0);
            }

            BigDouble a;
            BigDouble b;

            //Special case: If one of the numbers is layer 2 or higher, just take the bigger number.
            if (layer >= 2 || value.layer >= 2) {
                return this.maxabs(value);
            }

            if (cmpabs(this, value) > 0) {
                a = this;
                b = value;
            }
            else {
                a = value;
                b = this;
            }

            if (a.layer == 0 && b.layer == 0) {
                return fromDouble(a.sign * a.mag + b.sign * b.mag);
            }

            var layera = a.layer * Math.Sign(a.mag);
            var layerb = b.layer * Math.Sign(b.mag);

            //If one of the numbers is 2+ layers higher than the other, just take the bigger number.
            if (layera - layerb >= 2) {
                return a;
            }

            double magdiff;
            double mantissa;
            if (layera == 0 && layerb == -1) {
                if (Math.Abs(b.mag - Math.Log10(a.mag)) > MAX_SIGNIFICANT_DIGITS) {
                    return a;
                }

                magdiff = Math.Pow(10, Math.Log10(a.mag) - b.mag);
                mantissa = b.sign + a.sign * magdiff;
                return FC(Math.Sign(mantissa), 1, b.mag + Math.Log10(Math.Abs(mantissa)));
            }

            if (layera == 1 && layerb == 0) {
                if (Math.Abs(a.mag - Math.Log10(b.mag)) > MAX_SIGNIFICANT_DIGITS) {
                    return a;
                }
                else {
                    magdiff = Math.Pow(10, a.mag - Math.Log10(b.mag));
                    mantissa = b.sign + a.sign * magdiff;
                    return FC(Math.Sign(mantissa), 1, Math.Log10(b.mag) + Math.Log10(Math.Abs(mantissa)));
                }
            }

            if (Math.Abs(a.mag - b.mag) > MAX_SIGNIFICANT_DIGITS) {
                return a;
            }

            magdiff = Math.Pow(10, a.mag - b.mag);
            mantissa = b.sign + a.sign * magdiff;
            return FC(Math.Sign(mantissa), 1, b.mag + Math.Log10(Math.Abs(mantissa)));
        }

        public BigDouble plus(BigDouble value) {
            return add(value);
        }

        public BigDouble sub(BigDouble value) {
            return add(value.neg());
        }

        public BigDouble subtract(BigDouble value) {
            return sub(value);
        }

        public BigDouble minus(BigDouble value) {
            return sub(value);
        }

        public BigDouble mul(BigDouble value) {
            //inf/nan check
            if (!IsFinite(layer)) {
                return this;
            }

            if (!IsFinite(value.layer)) {
                return value;
            }

            //Special case - if one of the numbers is 0, return 0.
            if (sign == 0 || value.sign == 0) {
                return FC_NN(0, 0, 0);
            }

            //Special case - Multiplying a number by its own reciprocal yields +/- 1, no matter how large.
            if (layer == value.layer && mag == -value.mag) {
                return FC_NN(sign * value.sign, 0, 1);
            }

            BigDouble a;
            BigDouble b;

            //Which number is bigger in terms of its multiplicative distance from 1?
            if (
                layer > value.layer ||
                (layer == value.layer && Math.Abs(mag) > Math.Abs(value.mag))
            ) {
                a = this;
                b = value;
            }
            else {
                a = value;
                b = this;
            }

            if (a.layer == 0 && b.layer == 0) {
                return value.replaceFromDouble(a.sign * b.sign * a.mag * b.mag);
            }

            //Special case: If one of the numbers is layer 3 or higher or one of the numbers is 2+ layers bigger than the other, just take the bigger number.
            if (a.layer >= 3 || a.layer - b.layer >= 2) {
                return FC(a.sign * b.sign, a.layer, a.mag);
            }

            if (a.layer == 1 && b.layer == 0) {
                return FC(a.sign * b.sign, 1, a.mag + Math.Log10(b.mag));
            }

            if (a.layer == 1 && b.layer == 1) {
                return FC(a.sign * b.sign, 1, a.mag + b.mag);
            }

            if (a.layer == 2 && b.layer == 1) {
                var newmag = FC(Math.Sign(a.mag), a.layer - 1, Math.Abs(a.mag)).add(
                    FC(Math.Sign(b.mag), b.layer - 1, Math.Abs(b.mag))
                );
                return FC(a.sign * b.sign, newmag.layer + 1, newmag.sign * newmag.mag);
            }

            if (a.layer == 2 && b.layer == 2) {
                var newmag = FC(Math.Sign(a.mag), a.layer - 1, Math.Abs(a.mag)).add(
                    FC(Math.Sign(b.mag), b.layer - 1, Math.Abs(b.mag))
                );
                return FC(a.sign * b.sign, newmag.layer + 1, newmag.sign * newmag.mag);
            }

            throw new ArgumentException("Bad arguments to mul: " + ToString() + ", " + value.ToString());
        }

        public BigDouble multiply(BigDouble value) {
            return mul(value);
        }

        public BigDouble times(BigDouble value) {
            return mul(value);
        }

        public BigDouble div(BigDouble value) {
            BigDouble dec = value;
            return mul(dec.recip());
        }

        public BigDouble divide(BigDouble value) {
            return div(value);
        }

        public BigDouble divideBy(BigDouble value) {
            return div(value);
        }

        public BigDouble dividedBy(BigDouble value) {
            return div(value);
        }

        public BigDouble recip() {
            if (mag == 0) {
                return dNaN;
            }

            if (layer == 0) {
                return FC(sign, 0, 1 / mag);
            }

            return FC(sign, layer, -mag);
        }

        public BigDouble reciprocal() {
            return recip();
        }

        public BigDouble reciprocate() {
            return recip();
        }

        /**
   * -1 for less than value, 0 for equals value, 1 for greater than value
   */
        public int cmp(BigDouble value) {
            if (sign > value.sign) {
                return 1;
            }

            if (sign < value.sign) {
                return -1;
            }

            return (int)sign * cmpabs(value);
        }

        public int cmpabs(BigDouble value) {
            double magA = mag;
            double magB = value.mag;
            bool layerAInfinity = double.IsInfinity(magA);
            bool layerBInfinity = double.IsInfinity(magB);
            if (layerAInfinity || layerBInfinity)
            {
                if (layerAInfinity && layerBInfinity)
                {
                    return 0;
                }
                return layerAInfinity ? 1 : -1;
            }

            double layerA = layer;
            double layerB = value.layer;
            var layera = magA > 0 ? layerA : -layerA;
            var layerb = magB > 0 ? layerB : -layerB;
            if (layera > layerb) {
                return 1;
            }

            if (layera < layerb) {
                return -1;
            }

            if (magA > magB) {
                return 1;
            }

            if (magA < magB) {
                return -1;
            }

            return 0;
        }

        public int compare(BigDouble value) {
            return cmp(value);
        }

        public bool isNan() {
            return isNaN(this);
        }

        public bool isFinite() {
            return isFinite(this);
        }

        public bool eq(BigDouble value) {
            if (((layerStorage & MARKER_BITS_MASK) == NEW_FORMAT_MARKER)
                && ((value.layerStorage & MARKER_BITS_MASK) == NEW_FORMAT_MARKER))
            {
                return layerStorage == value.layerStorage && magBits == value.magBits;
            }
            return sign == value.sign && layer == value.layer && mag == value.mag;
        }

        public bool equals(BigDouble value) {
            return eq(value);
        }

        public bool neq(BigDouble value) {
            return !eq(value);
        }

        public bool notEquals(BigDouble value) {
            return neq(value);
        }

        public bool lt(BigDouble value) {
            return cmp(value) == -1;
        }

        public bool lte(BigDouble value) {
            return !gt(value);
        }

        public bool gt(BigDouble value) {
            return cmp(value) == 1;
        }

        public bool gte(BigDouble value) {
            return !lt(value);
        }

        public BigDouble max(BigDouble value) {
            return lt(value) ? value : this;
        }

        public BigDouble min(BigDouble value) {
            return gt(value) ? value : this;
        }

        public BigDouble maxabs(BigDouble value) {
            return cmpabs(value) < 0 ? value : this;
        }

        public BigDouble minabs(BigDouble value) {
            return cmpabs(value) > 0 ? value : this;
        }

        public BigDouble clamp(BigDouble min, BigDouble max) {
            return this.max(min).min(max);
        }

        public BigDouble clampMin(BigDouble min) {
            return max(min);
        }

        public BigDouble clampMax(BigDouble max) {
            return min(max);
        }

        public int cmpTolerance(BigDouble value, double tolerance) {
            return eqTolerance(value, tolerance) ? 0 : cmp(value);
        }

        public int compareTolerance(BigDouble value, double tolerance) {
            return cmpTolerance(value, tolerance);
        }

        /**
   * Tolerance is a relative tolerance, multiplied by the greater of the magnitudes of the two arguments.
   * For example, if you put in 1e-9, then any number closer to the
   * larger number than (larger number)*1e-9 will be considered equal.
   */
        public bool eqTolerance(BigDouble value, double tolerance) {
            // https://stackoverflow.com/a/33024979
            //Numbers that are too far away are never close.
            if (sign != value.sign) {
                return false;
            }

            if (Math.Abs(layer - value.layer) > 1) {
                return false;
            }

            // return abs(a-b) <= tolerance * max(abs(a), abs(b))
            var magA = mag;
            var magB = value.mag;
            if (layer > value.layer) {
                magB = f_magLog10(magB);
            }

            if (layer < value.layer) {
                magA = f_magLog10(magA);
            }

            return Math.Abs(magA - magB) <= tolerance * Math.Max(Math.Abs(magA), Math.Abs(magB));
        }

        public bool equalsTolerance(BigDouble value, double tolerance) {
            return eqTolerance(value, tolerance);
        }

        public bool neqTolerance(BigDouble value, double tolerance) {
            return !eqTolerance(value, tolerance);
        }

        public bool notEqualsTolerance(BigDouble value, double tolerance) {
            return neqTolerance(value, tolerance);
        }

        public bool ltTolerance(BigDouble value, double tolerance) {
            return !eqTolerance(value, tolerance) && lt(value);
        }

        public bool lteTolerance(BigDouble value, double tolerance) {
            return eqTolerance(value, tolerance) || lt(value);
        }

        public bool gtTolerance(BigDouble value, double tolerance) {
            return !eqTolerance(value, tolerance) && gt(value);
        }

        public bool gteTolerance(BigDouble value, double tolerance) {
            return eqTolerance(value, tolerance) || gt(value);
        }

        public BigDouble pLog10() {
            return lt(dZero) ? dZero : log10();
        }

        public BigDouble absLog10() {
            if (sign == 0) {
                return dNaN;
            }

            if (layer > 0) {
                return FC(Math.Sign(mag), layer - 1, Math.Abs(mag));
            }

            return FC(1, 0, Math.Log10(mag));
        }

        public BigDouble log10() {
            if (sign <= 0) {
                return dNaN;
            }

            if (layer > 0) {
                return FC(Math.Sign(mag), layer - 1, Math.Abs(mag));
            }

            return FC(sign, 0, Math.Log10(mag));
        }

        public BigDouble log(BigDouble b) {
            if (sign <= 0) {
                return dNaN;
            }

            if (b.sign <= 0) {
                return dNaN;
            }

            if (b.sign == 1 && b.layer == 0 && b.mag == 1) {
                return dNaN;
            }

            if (layer == 0 && b.layer == 0) {
                return FC(this.sign, 0, Math.Log(this.mag) / Math.Log(b.mag));
            }

            return div(log10(), b.log10());
        }

        public BigDouble log2() {
            if (sign <= 0) {
                return dNaN;
            }

            switch (layer) {
                case 0:
                    return FC(sign, 0, Math.Log(mag) / Math.Log(2));
                case 1:
                    return FC(Math.Sign(mag), 0, Math.Abs(mag) * 3.321928094887362); //log2(10)
                case 2:
                    return FC(Math.Sign(mag), 1, Math.Abs(mag) + 0.5213902276543247); //-log10(log10(2))
                default:
                    return FC(Math.Sign(mag), layer - 1, Math.Abs(mag));
            }
        }

        public BigDouble ln() {
            if (sign <= 0) {
                return dNaN;
            }

            switch (layer) {
                case 0:
                    return FC(sign, 0, Math.Log(mag));
                case 1:
                    return FC(Math.Sign(mag), 0, Math.Abs(mag) * 2.302585092994046); //ln(10)
                case 2:
                    return FC(Math.Sign(mag), 1, Math.Abs(mag) + 0.36221568869946325); //log10(log10(e))
                default:
                    return FC(Math.Sign(mag), layer - 1, Math.Abs(mag));
            }
        }

        public BigDouble logarithm(BigDouble b) {
            return log(b);
        }

        public BigDouble pow(BigDouble value) {
            var a = this;
            var b = value;

            //special case: if a is 0, then return 0 (UNLESS b is 0, then return 1)
            if (a.sign == 0) {
                return b.eq(0) ? FC_NN(1, 0, 1) : a;
            }

            //special case: if a is 1, then return 1
            if (a.sign == 1 && a.layer == 0 && a.mag == 1) {
                return a;
            }

            //special case: if b is 0, then return 1
            if (b.sign == 0) {
                return FC_NN(1, 0, 1);
            }

            //special case: if b is 1, then return a
            if (b.sign == 1 && b.layer == 0 && b.mag == 1) {
                return a;
            }

            var result = a.absLog10().mul(b).pow10();

            if (sign == -1) {
                if (Math.Abs(b.toDouble() % 2) % 2 == 1) {
                    return result.neg();
                }

                if (Math.Abs(b.toDouble() % 2) % 2 == 0) {
                    return result;
                }

                return dNaN;
            }

            return result;
        }

        public BigDouble pow10() {
            /*
            There are four cases we need to consider:
            1) positive sign, positive mag (e15, ee15): +1 layer (e.g. 10^15 becomes e15, 10^e15 becomes ee15)
            2) negative sign, positive mag (-e15, -ee15): +1 layer but sign and mag sign are flipped (e.g. 10^-15 becomes e-15, 10^-e15 becomes ee-15)
            3) positive sign, negative mag (e-15, ee-15): layer 0 case would have been handled in the Math.Pow check, so just return 1
            4) negative sign, negative mag (-e-15, -ee-15): layer 0 case would have been handled in the Math.Pow check, so just return 1
            */

            if (!IsFinite(layer) || !IsFinite(mag)) {
                return dNaN;
            }

            var a = this;

            //handle layer 0 case - if no precision is lost just use Math.Pow, else promote one layer
            if (a.layer == 0) {
                var newmag = Math.Pow(10, a.sign * a.mag);
                if (IsFinite(newmag) && Math.Abs(newmag) >= 0.1) {
                    return FC(1, 0, newmag);
                }

                if (a.sign == 0) {
                    return dOne;
                }

                a = FC_NN(a.sign, a.layer + 1, Math.Log10(a.mag));
            }

            //handle all 4 layer 1+ cases individually
            if (a.sign > 0 && a.mag >= 0) {
                return FC(a.sign, a.layer + 1, a.mag);
            }

            if (a.sign < 0 && a.mag >= 0) {
                return FC(-a.sign, a.layer + 1, -a.mag);
            }

            //both the negative mag cases are identical: one +/- rounding error
            return dOne;
        }

        public BigDouble powBase(BigDouble value) {
            return value.pow(this);
        }

        public BigDouble root(BigDouble value) {
            BigDouble dec = value;
            return pow(dec.recip());
        }

        public BigDouble factorial() {
            if (mag < 0) {
                return add(1).gamma();
            }

            switch (layer) {
                case 0:
                    return add(1).gamma();
                case 1:
                    return exp(mul(this, ln(this).sub(1)));
                default:
                    return exp(this);
            }
        }

        //from HyperCalc source code
        public BigDouble gamma() {
            if (mag < 0) {
                return recip();
            }

            switch (layer) {
                case 0 when this.lt(FC_NN(1, 0, 24)):
                    return fromDouble(f_gamma(sign * mag));
                case 0: {
                    var t = mag - 1;
                    var l = 0.9189385332046727; //0.5*Math.Log(2*Math.PI)
                    l += (t + 0.5) * Math.Log(t);
                    l -= t;
                    var n2 = t * t;
                    var np = t;
                    var lm = 12 * np;
                    var adj = 1 / lm;
                    var l2 = l + adj;
                    if (l2 == l) {
                        return exp(l);
                    }

                    l = l2;
                    np *= n2;
                    lm = 360 * np;
                    adj = 1 / lm;
                    l2 = l - adj;
                    if (l2 == l) {
                        return exp(l);
                    }

                    l = l2;
                    np *= n2;
                    lm = 1260 * np;
                    var lt = 1 / lm;
                    l += lt;
                    np *= n2;
                    lm = 1680 * np;
                    lt = 1 / lm;
                    l -= lt;
                    return exp(l);
                }
                case 1:
                    return exp(mul(this, ln(this).sub(1)));
                default:
                    return exp(this);
            }
        }

        public BigDouble lngamma() {
            return gamma().ln();
        }

        public BigDouble exp() {
            if (mag < 0) {
                return dOne;
            }

            switch (layer) {
                case 0 when mag <= 709.7:
                    return fromDouble(Math.Exp(sign * mag));
                case 0:
                    return FC(1, 1, sign * Math.Log10(Math.E) * mag);
                case 1:
                    return FC(1, 2, sign * (Math.Log10(0.4342944819032518) + mag));
                default:
                    return FC(1, layer + 1, sign * mag);
            }
        }

        public BigDouble sqr() {
            return pow(2);
        }

        public BigDouble sqrt() {
            switch (layer) {
                case 0:
                    return fromDouble(Math.Sqrt(sign * mag));
                case 1:
                    return FC(1, 2, Math.Log10(mag) - 0.3010299956639812);
                default: {
                    var result = div(FC_NN(sign, layer - 1, mag), FC_NN(1, 0, 2));
                    result.layer += 1;
                    result.normalize();
                    return result;
                }
            }
        }

        public BigDouble cube() {
            return pow(3);
        }

        public BigDouble cbrt() {
            return pow(1 / 3);
        }

        //Tetration/tetrate: The result of exponentiating 'this' to 'this' 'height' times in a row.  https://en.wikipedia.org/wiki/Tetration
        //If payload != 1, then this is 'iterated exponentiation', the result of exping (payload) to base (this) (height) times. https://andydude.github.io/tetration/archives/tetration2/ident.html
        //Works with negative and positive real heights.
        public BigDouble tetrate(double height = 2, BigDouble? payload = null) {
            payload ??= FC_NN(1, 0, 1);
            // shut up compiler
            BigDouble p = payload.Value;

            //x^^1 == x
            if (height == 1) {
                return pow(this, p);
            }

            //x^^0 == 1
            if (height == 0) {
                return new BigDouble(p);
            }

            //1^^x == 1
            if (eq(dOne)) {
                return dOne;
            }

            //-1^^x == -1
            if (eq(-1)) {
                return pow(this, p);
            }

            if (double.IsPositiveInfinity(height)) {
                var this_num = this.toDouble();
                switch (this_num) {
                    //within the convergence range?
                    //hotfix for the very edge of the number range not being handled properly
                    case <= 1.44466786100976613366 and >= 0.06598803584531253708 and > 1.444667861009099:
                        return fromDouble(Math.E);
                    //Formula for infinite height power tower.
                    case <= 1.44466786100976613366 and >= 0.06598803584531253708: {
                        var negln = ln(this).neg();
                        return negln.lambertw().div(negln);
                    }
                    case > 1.44466786100976613366:
                        //explodes to infinity
                        // TODO: replace this with dec.dInf
                        return fromDouble(double.PositiveInfinity);
                    default:
                        //0.06598803584531253708 > this_num >= 0: never converges
                        //this_num < 0: quickly becomes a complex number
                        return dNaN;
                }
            }

            //0^^x oscillates if we define 0^0 == 1 (which in javascript land we do), since then 0^^1 is 0, 0^^2 is 1, 0^^3 is 0, etc. payload is ignored
            //using the linear approximation for height (TODO: don't know a better way to calculate it ATM, but it wouldn't surprise me if it's just NaN)
            if (eq(dZero)) {
                var result = Math.Abs((height + 1) % 2);
                if (result > 1) {
                    result = 2 - result;
                }

                return fromDouble(result);
            }

            if (height < 0) {
                return iteratedlog(p, this, -height);
            }

            var oldheight = height;
            height = Math.Truncate(height);
            var fracheight = oldheight - height;

            if (gt(dZero) && this.lte(1.44466786100976613366)) {
                //similar to 0^^n, flip-flops between two values, converging slowly (or if it's below 0.06598803584531253708, never. so once again, the fractional part at the end will be a linear approximation (TODO: again pending knowledge of how to approximate better, although tbh I think it should in reality just be NaN)
                height = Math.Min(10000, height);
                for (var i = 0; i < height; ++i) {
                    var old_payload = p;
                    p = pow(p);
                    //stop early if we converge
                    if (old_payload.eq(p)) {
                        return p;
                    }
                }

                if (fracheight != 0) {
                    var next_payload = this.pow(p);
                    return p.mul(1 - fracheight).add(next_payload.mul(fracheight));
                }

                return p;
            }
            //TODO: base < 0, but it's hard for me to reason about (probably all non-integer heights are NaN automatically?)

            if (fracheight != 0) {
                if (p.eq(dOne)) {
                    //TODO: for bases above 10, revert to old linear approximation until I can think of something better
                    if (gt(10)) {
                        p = pow(fracheight);
                    }
                    else {
                        p = fromDouble(tetrateCritical(toDouble(), fracheight));
                        //TODO: until the critical section grid can handle numbers below 2, scale them to the base
                        //TODO: maybe once the critical section grid has very large bases, this math can be appropriate for them too? I'll think about it
                        if (lt(2)) {
                            p = p.sub(1).mul(minus(1)).plus(1);
                        }
                    }
                }
                else {
                    p = eq(10) ? p.layeradd10(fracheight) : p.layeradd(fracheight, this);
                }
            }

            for (var i = 0; i < height; ++i) {
                p = pow(p);
                //bail if we're NaN
                if (!isFinite(p.layer) || !isFinite(p.mag)) {
                    return p.normalize();
                }

                //shortcut
                if (p.layer - layer > 3) {
                    return FC_NN(p.sign, p.layer + (height - i - 1), p.mag);
                }

                //give up after 10000 iterations if nothing is happening
                if (i > 10000) {
                    return p;
                }
            }

            return p;
        }

        //iteratedexp/iterated exponentiation: - all cases handled in tetrate, so just call it
        public BigDouble iteratedexp(double height = 2, BigDouble? payload = null) {
            payload ??= FC_NN(1, 0, 1);
            return tetrate(height, payload);
        }

        //iterated log/repeated log: The result of applying log(base) 'times' times in a row. Approximately equal to subtracting (times) from the number's slog representation. Equivalent to tetrating to a negative height.
        //Works with negative and positive real heights.
        public BigDouble iteratedlog(BigDouble? @base = null, double times = 1) {
            @base ??= 10;
            BigDouble b = @base.Value;
            if (times < 0) {
                return tetrate(b, -times, this);
            }

            var result = fromBigDouble(this);
            var fulltimes = times;
            times = Math.Truncate(times);
            var fraction = fulltimes - times;
            if (result.layer - b.layer > 3) {
                var layerloss = Math.Min(times, result.layer - b.layer - 3);
                times -= layerloss;
                result.layer -= layerloss;
            }

            for (var i = 0; i < times; ++i) {
                result = result.log(b);
                //bail if we're NaN
                if (!isFinite(result.layer) || !isFinite(result.mag)) {
                    return result.normalize();
                }

                //give up after 10000 iterations if nothing is happening
                if (i > 10000) {
                    return result;
                }
            }

            //handle fractional part
            if (fraction > 0 && fraction < 1) {
                if (b.eq(10)) {
                    result = result.layeradd10(-fraction);
                }
                else {
                    result = result.layeradd(-fraction, b);
                }
            }

            return result;
        }

        //Super-logarithm, one of tetration's inverses, tells you what size power tower you'd have to tetrate base to to get number. By definition, will never be higher than 1.8e308 in break_eternity.js, since a power tower 1.8e308 numbers tall is the largest representable number.
        // https://en.wikipedia.org/wiki/Super-logarithm
        // NEW: Accept a number of iterations, and use binary search to, after making an initial guess, hone in on the true value, assuming tetration as the ground truth.
        public BigDouble slog(BigDouble? @base = null, int iterations = 100) {
            @base ??= 10;
            BigDouble b = @base.Value;
            var step_size = 0.001;
            var has_changed_directions_once = false;
            var previously_rose = false;
            var result = slogTnternal(b).toDouble();
            for (var i = 1; i < iterations; ++i) {
                var new_dec = new BigDouble(b).tetrate(result);
                var currently_rose = new_dec.gt(this);
                if (i > 1) {
                    if (previously_rose != currently_rose) {
                        has_changed_directions_once = true;
                    }
                }

                previously_rose = currently_rose;
                if (has_changed_directions_once) {
                    step_size /= 2;
                }
                else {
                    step_size *= 2;
                }

                step_size = Math.Abs(step_size) * (currently_rose ? -1 : 1);
                result += step_size;
                if (step_size == 0) {
                    break;
                }
            }

            return fromDouble(result);
        }

        public BigDouble slogTnternal(BigDouble? @base) {
            @base ??= 10;
            BigDouble b = @base.Value;

            //special cases:
            //slog base 0 or lower is NaN
            if (b.lte(dZero)) {
                return dNaN;
            }

            //slog base 1 is NaN
            if (b.eq(dOne)) {
                return dNaN;
            }

            //need to handle these small, wobbling bases specially
            if (b.lt(dOne)) {
                if (eq(dOne)) {
                    return dZero;
                }

                if (eq(dZero)) {
                    return dNegOne;
                }

                //0 < this < 1: ambiguous (happens multiple times)
                //this < 0: impossible (as far as I can tell)
                //this > 1: partially complex (http://myweb.astate.edu/wpaulsen/tetcalc/tetcalc.html base 0.25 for proof)
                return dNaN;
            }

            //slog_n(0) is -1
            if (mag < 0 || eq(dZero)) {
                return dNegOne;
            }

            var result = 0;
            var copy = fromBigDouble(this);
            if (copy.layer - b.layer > 3) {
                var layerloss = (int)(copy.layer - b.layer - 3);
                result += layerloss;
                copy.layer -= layerloss;
            }

            for (var i = 0; i < 100; ++i) {
                if (copy.lt(dZero)) {
                    copy = pow(b, copy);
                    result -= 1;
                }
                else if (copy.lte(dOne)) {
                    return fromDouble(result + slogCritical(b.toDouble(), copy.toDouble()));
                }
                else {
                    result += 1;
                    copy = log(copy, b);
                }
            }

            return fromDouble(result);
        }

        //background info and tables of values for critical functions taken here: https://github.com/Patashu/break_eternity.js/issues/22
        public static double slogCritical(double @base, double height) {
            //TODO: for bases above 10, revert to old linear approximation until I can think of something better
            if (@base > 10) {
                return height - 1;
            }

            return criticalSection(@base, height, criticalSlogValues);
        }

        public static double tetrateCritical(double @base, double height) {
            return criticalSection(@base, height, criticalTetrValues);
        }

        public static double criticalSection(double @base, double height, double[,] grid) {
            //this part is simple at least, since it's just 0.1 to 0.9
            height *= 10;
            if (height < 0) {
                height = 0;
            }

            if (height > 10) {
                height = 10;
            }

            //have to do this complicated song and dance since one of the criticalHeaders is Math.E, and in the future I'd like 1.5 as well
            if (@base < 2) {
                @base = 2;
            }

            if (@base > 10) {
                @base = 10;
            }

            var lower = 0d;
            var upper = 0d;
            //basically, if we're between bases, we interpolate each bases' relevant values together
            //then we interpolate based on what the fractional height is.
            //accuracy could be improved by doing a non-linear interpolation (maybe), by adding more bases and heights (definitely) but this is AFAIK the best you can get without running some pari.gp or mathematica program to calculate exact values
            //however, do note http://myweb.astate.edu/wpaulsen/tetcalc/tetcalc.html can do it for arbitrary heights but not for arbitrary bases (2, e, 10 present)
            for (var i = 0; i < criticalHeaders.Length; ++i) {
                if (criticalHeaders[i] == @base) {
                    // exact match
                    lower = grid[i, (int)Math.Floor(height)];
                    upper = grid[i, (int)Math.Ceiling(height)];
                    break;
                }
                else if (criticalHeaders[i] < @base && criticalHeaders[i + 1] > @base) {
                    // interpolate between this and the next
                    var basefrac =
                        (@base - criticalHeaders[i]) / (criticalHeaders[i + 1] - criticalHeaders[i]);
                    lower =
                        grid[i, (int)Math.Floor(height)] * (1 - basefrac) +
                        grid[i + 1, (int)Math.Floor(height)] * basefrac;
                    upper =
                        grid[i, (int)Math.Ceiling(height)] * (1 - basefrac) +
                        grid[i + 1, (int)Math.Ceiling(height)] * basefrac;
                    break;
                }
            }

            var frac = height - Math.Floor(height);
            //improvement - you get more accuracy (especially around 0.9-1.0) by doing log, then frac, then powing the result
            //(we could pre-log the lookup table, but then fractional bases would get Weird)
            //also, use old linear for slog (values 0 or less in critical section). maybe something else is better but haven't thought about what yet
            if (lower <= 0 || upper <= 0) {
                return lower * (1 - frac) + upper * frac;
            }

            return Math.Pow(@base,
                (Math.Log(lower) / Math.Log(@base)) * (1 - frac) + (Math.Log(upper) / Math.Log(@base)) * frac);
        }

        //Function for adding/removing layers from a dec, even fractional layers (e.g. its slog10 representation).
        //Moved this over to use the same critical section as tetrate/slog.
        public BigDouble layeradd10(BigDouble diff) {
            diff = fromValueNoAlloc(diff).toDouble();
            var result = fromBigDouble(this);
            if (diff >= 1) {
                //bug fix: if result is very smol (mag < 0, layer > 0) turn it into 0 first
                if (result.mag < 0 && result.layer > 0) {
                    result.sign = 0;
                    result.mag = 0;
                    result.layer = 0;
                }
                else if (result.sign == -1 && result.layer == 0) {
                    //bug fix - for stuff like -3.layeradd10(1) we need to move the sign to the mag
                    result.sign = 1;
                    result.mag = -result.mag;
                }

                var layeradd = Math.Truncate(diff.toDouble());
                diff -= layeradd;
                result.layer += layeradd;
            }

            if (diff <= -1) {
                var layeradd = Math.Truncate(diff.toDouble());
                diff -= layeradd;
                result.layer += layeradd;
                if (result.layer < 0) {
                    for (var i = 0; i < 100; ++i) {
                        result.layer++;
                        result.mag = Math.Log10(result.mag);
                        if (!isFinite(result.mag)) {
                            //another bugfix: if we hit -Infinity mag, then we should return negative infinity, not 0. 0.layeradd10(-1) h its this
                            if (result.sign == 0) {
                                result.sign = 1;
                            }

                            //also this, for 0.layeradd10(-2)
                            if (result.layer < 0) {
                                result.layer = 0;
                            }

                            return result.normalize();
                        }

                        if (result.layer >= 0) {
                            break;
                        }
                    }
                }
            }

            while (result.layer < 0) {
                result.layer++;
                result.mag = Math.Log10(result.mag);
            }

            //bugfix: before we normalize: if we started with 0, we now need to manually fix a layer ourselves!
            if (result.sign == 0) {
                result.sign = 1;
                if (result.mag == 0 && result.layer >= 1) {
                    result.layer -= 1;
                    result.mag = 1;
                }
            }

            result.normalize();

            //layeradd10: like adding 'diff' to the number's slog(base) representation. Very similar to tetrate base 10 and iterated log base 10. Also equivalent to adding a fractional amount to the number's layer in its break_eternity.js representation.
            if (diff != 0) {
                return
                    result.layeradd(diff.toDouble(),
                        10); //safe, only calls positive height 1 payload tetration, slog and log
            }

            return result;
        }

        //layeradd: like adding 'diff' to the number's slog(base) representation. Very similar to tetrate base 'base' and iterated log base 'base'.
        public BigDouble layeradd(double diff, BigDouble @base) {
            var slogthis = slog(@base).toDouble();
            var slogdest = slogthis + diff;
            if (slogdest >= 0) {
                return tetrate(@base, slogdest);
            }

            if (!IsFinite(slogdest)) {
                return dNaN;
            }

            if (slogdest >= -1) {
                return log(tetrate(@base, slogdest + 1), @base);
            }

            return log(log(tetrate(@base, slogdest + 2), @base), @base);
        }

        //The Lambert W function, also called the omega function or product logarithm, is the solution W(x) === x*e^x.
        // https://en.wikipedia.org/wiki/Lambert_W_function
        //Some special values, for testing: https://en.wikipedia.org/wiki/Lambert_W_function#Special_values
        public BigDouble lambertw() {
            if (lt(-0.3678794411710499)) {
                throw new ArgumentException("lambertw is unimplemented for results less than -1, sorry!");
            }

            if (mag < 0) {
                return fromDouble(f_lambertw(this.toDouble()));
            }

            switch (layer) {
                case 0:
                    return fromDouble(f_lambertw(sign * mag));
                case 1:
                    return d_lambertw(this);
                case 2:
                    return d_lambertw(this);
                case >= 3:
                    return FC_NN(sign, layer - 1, mag);
                default:
                    throw new ArgumentException("Unhandled behavior in lambertw()");
            }
        }

        //The super square-root function - what number, tetrated to height 2, equals this?
        //Other sroots are possible to calculate probably through guess and check methods, this one is easy though.
        // https://en.wikipedia.org/wiki/Tetration#Super-root
        public BigDouble ssqrt() {
            if (sign == 1 && layer >= 3) {
                return FC_NN(sign, layer - 1, mag);
            }

            var lnx = ln();
            return lnx.div(lnx.lambertw());
        }

        //Pentation/pentate: The result of tetrating 'height' times in a row. An absurdly strong operator - dec.pentate(2, 4.28) and dec.pentate(10, 2.37) are already too huge for break_eternity.js!
        // https://en.wikipedia.org/wiki/Pentation
        public BigDouble pentate(double height = 2, BigDouble? payload = null) {
            if (payload is null) {
                payload = FC_NN(1, 0, 1);
            }

            BigDouble p = payload.Value;
            var oldheight = height;
            height = Math.Truncate(height);
            var fracheight = oldheight - height;

            //I have no idea if this is a meaningful approximation for pentation to continuous heights, but it is monotonic and continuous.
            if (fracheight != 0) {
                if (p.eq(dOne)) {
                    ++height;
                    p = fromDouble(fracheight);
                }
                else {
                    if (eq(10)) {
                        p = p.layeradd10(fracheight);
                    }
                    else {
                        p = p.layeradd(fracheight, this);
                    }
                }
            }

            for (var i = 0; i < height; ++i) {
                p = tetrate(p.toDouble());
                //bail if we're NaN
                if (!isFinite(p.layer) || !isFinite(p.mag)) {
                    return p.normalize();
                }

                //give up after 10 iterations if nothing is happening
                if (i > 10) {
                    return p;
                }
            }

            return p;
        }

        // trig functions!
        public BigDouble sin() {
            if (mag < 0) {
                return this;
            }

            if (layer == 0) {
                return fromDouble(Math.Sin(sign * mag));
            }

            return FC_NN(0, 0, 0);
        }

        public BigDouble cos() {
            if (mag < 0) {
                return dOne;
            }

            if (layer == 0) {
                return fromDouble(Math.Cos(sign * mag));
            }

            return FC_NN(0, 0, 0);
        }

        public BigDouble tan() {
            if (mag < 0) {
                return this;
            }

            if (layer == 0) {
                return fromDouble(Math.Tan(sign * mag));
            }

            return FC_NN(0, 0, 0);
        }

        public BigDouble asin() {
            if (mag < 0) {
                return this;
            }

            if (layer == 0) {
                return fromDouble(Math.Asin(sign * mag));
            }

            return FC_NN(double.NaN, double.NaN, double.NaN);
        }

        public BigDouble acos() {
            if (mag < 0) {
                return fromDouble(Math.Acos(this.toDouble()));
            }

            if (layer == 0) {
                return fromDouble(Math.Acos(sign * mag));
            }

            return FC_NN(double.NaN, double.NaN, double.NaN);
        }

        public BigDouble atan() {
            if (mag < 0) {
                return this;
            }

            if (layer == 0) {
                return fromDouble(Math.Atan(sign * mag));
            }

            return fromDouble(Math.Atan(sign * 1.79e308d));
        }

        public BigDouble sinh() {
            return exp().sub(negate().exp()).div(2);
        }

        public BigDouble cosh() {
            return exp().add(negate().exp()).div(2);
        }

        public BigDouble tanh() {
            return sinh().div(cosh());
        }

        public BigDouble asinh() {
            return ln(add(sqr().add(1).sqrt()));
        }

        public BigDouble acosh() {
            return ln(add(sqr().sub(1).sqrt()));
        }

        public BigDouble atanh() {
            if (abs().gte(1)) {
                return FC_NN(double.NaN, double.NaN, double.NaN);
            }

            return ln(add(1).div(fromDouble(1).sub(this))).div(2);
        }

        /**
   * Joke function from Realm Grinder
   */
        public BigDouble ascensionPenalty(BigDouble ascensions) {
            return ascensions == 0 ? this : root(pow(10, ascensions));
        }

        /**
   * Joke function from Cookie Clicker. It's 'egg'
   */
        public BigDouble egg() {
            return add(9);
        }

        public bool lessThanOrEqualTo(BigDouble other) {
            return cmp(other) < 1;
        }

        public bool lessThan(BigDouble other) {
            return cmp(other) < 0;
        }

        public bool greaterThanOrEqualTo(BigDouble other) {
            return cmp(other) > -1;
        }

        public bool greaterThan(BigDouble other) {
            return cmp(other) > 0;
        }

        public int CompareTo(object obj) {
            if (obj == null) {
                return 1;
            }

            if (obj is BigDouble bigDouble) {
                return CompareTo(bigDouble);
            }

            throw new ArgumentException("The parameter must be a BigDouble.");
        }

        public int CompareTo(BigDouble other) {
            return compare(other);
        }

        public bool Equals(BigDouble other) {
            return equals(other);
        }

        /// <summary>
        /// We need this lookup table because Math.pow(10, exponent) when exponent's absolute value
        /// is large is slightly inaccurate. you can fix it with the power of math... or just make
        /// a lookup table. Faster AND simpler.
        /// </summary>
        private static class PowersOf10 {
            private static double[] powers { get; } = new double[DOUBLE_EXP_MAX - DOUBLE_EXP_MIN];

            private const long indexOf0 = -DOUBLE_EXP_MIN - 1;

            static PowersOf10() {
                var index = 0;
                for (var i = 0; i < powers.Length; i++) {
                    powers[index++] = ParseNumber("1e" + (i - indexOf0));
                }
            }

            public static double lookup(long power) {
                return powers[indexOf0 + power];
            }
        }

        public override bool Equals(object obj) {
            return obj is BigDouble bigDouble && Equals(bigDouble);
        }

        public static bool operator ==(BigDouble left, BigDouble right) {
            return left.Equals(right);
        }

        public static bool operator !=(BigDouble left, BigDouble right) {
            return !(left == right);
        }

        public static bool operator <(BigDouble left, BigDouble right) {
            return left.lessThan(right);
        }

        public static bool operator <=(BigDouble left, BigDouble right) {
            return left.lessThanOrEqualTo(right);
        }

        public static bool operator >(BigDouble left, BigDouble right) {
            return left.greaterThan(right);
        }

        public static bool operator >=(BigDouble left, BigDouble right) {
            return left.greaterThanOrEqualTo(right);
        }

        public static BigDouble operator +(BigDouble left, BigDouble right) {
            return left.add(right);
        }

        public static BigDouble operator -(BigDouble left, BigDouble right) {
            return left.sub(right);
        }

        public static BigDouble operator -(BigDouble value) {
            return value.neg();
        }

        public static BigDouble operator *(BigDouble left, BigDouble right) {
            return left.mul(right);
        }

        public static BigDouble operator /(BigDouble left, BigDouble right) {
            return left.div(right);
        }

        public static implicit operator BigDouble(double value) {
            return fromDouble(value);
        }

        public static implicit operator BigDouble(string value) {
            return fromString(value);
        }

        // Interop with the game's legacy 16-byte type. These make the patched
        // game API usable directly from BE BigDouble math without manual bridging.
        public static implicit operator BigDouble(global::BigDouble value) {
            return OrbQoLMod.Patches.BigDoubleBridge.ToNew(value);
        }

        public static implicit operator global::BigDouble(BigDouble value) {
            return OrbQoLMod.Patches.BigDoubleBridge.ToOld(value);
        }

        public override int GetHashCode() {
            unchecked {
                int hash = 17;
                hash = hash * 31 + sign.GetHashCode();
                hash = hash * 31 + mag.GetHashCode();
                hash = hash * 31 + layer.GetHashCode();
                return hash;
            }
        }

        public static readonly BigDouble Zero = dZero;
        public static readonly BigDouble One = dOne;
        public static readonly BigDouble Two = dTwo;
        public static readonly BigDouble MaxValue = fromMantissaExponent(1, long.MaxValue);
        public static readonly BigDouble MinValue = fromMantissaExponent(-1, long.MaxValue);
        public static readonly BigDouble MaxDouble = fromMantissaExponent(1, 308);
        public static readonly BigDouble MinDouble = fromMantissaExponent(-1, 308);
        public static readonly BigDouble Pi = fromDouble(Math.PI);
        public static readonly BigDouble Eulers = fromDouble(Math.E);
        public static readonly BigDouble NaN = dNaN;

        public double Mantissa {
            get {
                if (isNaN(this)) {
                    return double.NaN;
                }

                if (isPositiveInfinity(this)) {
                    return double.PositiveInfinity;
                }

                if (isNegativeInfinity(this)) {
                    return double.NegativeInfinity;
                }

                return m;
            }
        }

        public long Exponent {
            get {
                if (isNaN(this)) {
                    return long.MinValue;
                }

                if (isPositiveInfinity(this) || isNegativeInfinity(this)) {
                    return long.MaxValue;
                }

                return ToLongExponent(e);
            }
        }

        public double Ma {
            get => Mantissa;
            set => m = value;
        }

        public long Ex {
            get => Exponent;
            set => e = value;
        }

        public BigDouble(double mantissa, long exponent) {
            this = fromMantissaExponent(mantissa, exponent);
        }

        public BigDouble(double sign, double layer, double magnitude, bool noNormalize) {
            this = noNormalize
                ? fromComponentsNoNormalize(sign, layer, magnitude)
                : fromComponents(sign, layer, magnitude);
        }

        private static long ToLongExponent(double value) {
            if (double.IsNaN(value)) {
                return long.MinValue;
            }

            if (value >= 9.2233720368547758E+18) {
                return long.MaxValue;
            }

            if (value <= -9.2233720368547758E+18) {
                return long.MinValue;
            }

            return (long)value;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static bool IsFinite(double value) {
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }

        private static double ParseNumber(string value) {
            if (string.IsNullOrEmpty(value) || value == "-" || value == "+") {
                return double.NaN;
            }

            return double.TryParse(value, NumberStyles.Float | NumberStyles.AllowThousands, CultureInfo.InvariantCulture, out double result)
                ? result
                : double.NaN;
        }

        private static bool AreSameInfinity(BigDouble first, BigDouble second) {
            return isPositiveInfinity(first) && isPositiveInfinity(second)
                   || isNegativeInfinity(first) && isNegativeInfinity(second);
        }

        public static BigDouble Normalize(double mantissa, long exponent) {
            return fromMantissaExponent(mantissa, exponent);
        }

        public static BigDouble FromMantissaExponentNoNormalize(double mantissa, long exponent) {
            return fromMantissaExponent(mantissa, exponent);
        }

        public static BigDouble FromDouble(double value) {
            return fromDouble(value);
        }

        public static BigDouble FromString(string value) {
            return Parse(value);
        }

        public static bool IsNaN(BigDouble value) {
            return isNaN(value);
        }

        public static bool IsPositiveInfinity(BigDouble value) {
            return isPositiveInfinity(value);
        }

        public static bool IsNegativeInfinity(BigDouble value) {
            return isNegativeInfinity(value);
        }

        public static bool IsInfinity(BigDouble value) {
            return isInfinity(value);
        }

        public static BigDouble Parse(string value) {
            if (string.IsNullOrEmpty(value)) {
                return dZero;
            }

            switch (value.Trim().ToLowerInvariant()) {
                case "nan":
                    return dNaN;
                case "infinity":
                case "+infinity":
                    return dInf;
                case "-infinity":
                    return dNegInf;
            }

            return fromString(value);
        }

        public double ToDouble() {
            if (isPositiveInfinity(this)) {
                return double.PositiveInfinity;
            }

            if (isNegativeInfinity(this)) {
                return double.NegativeInfinity;
            }

            return toDouble();
        }

        public int ToInt() {
            double value = ToDouble();

            if (double.IsNaN(value)) {
                return 0;
            }

            if (value >= int.MaxValue) {
                return int.MaxValue;
            }

            if (value <= int.MinValue) {
                return int.MinValue;
            }

            return (int)value;
        }

        public long ToLong() {
            double value = ToDouble();

            if (double.IsNaN(value)) {
                return 0L;
            }

            if (value >= 9.2233720368547758E+18) {
                return long.MaxValue;
            }

            if (value <= -9.2233720368547758E+18) {
                return long.MinValue;
            }

            return (long)value;
        }

        public float ToFloat() {
            return (float)ToDouble();
        }

        public BigDouble AsPercent() {
            // Equivalent to mul(0.01), without allocating/reciprocating a
            // temporary BigDouble for the scalar.
            double currentLayer = layer;
            if (!IsFinite(currentLayer)) {
                return this;
            }

            if (sign == 0) {
                return dZero;
            }

            if (currentLayer == 0) {
                return fromDouble(sign * mag * 0.01);
            }

            if (currentLayer == 1) {
                return FC(sign, 1, mag - 2);
            }

            return FC(sign, currentLayer, mag);
        }

        public BigDouble AsPenaltyPercent() {
            return dOne.sub(div(100));
        }

        public BigDouble Invert() {
            return dOne.div(this);
        }

        public BigDouble InvertExponent() {
            return fromMantissaExponent(m, -e);
        }

        public static BigDouble CleanToBigDouble(double value) {
            if (double.IsNaN(value)) {
                return dZero;
            }

            if (double.IsPositiveInfinity(value)) {
                return MaxDouble;
            }

            if (double.IsNegativeInfinity(value)) {
                return MinDouble;
            }

            return fromDouble(value);
        }

        public static double CleanToDouble(BigDouble value) {
            if (value.gt(MaxDouble)) {
                return double.MaxValue;
            }

            if (value.lt(MinDouble)) {
                return double.MinValue;
            }

            return value.ToDouble();
        }

        public double CleanToDouble() {
            return CleanToDouble(this);
        }

        public static BigDouble Abs(BigDouble value) {
            return value.abs();
        }

        public static BigDouble Negate(BigDouble value) {
            return value.neg();
        }

        public static int Sign(BigDouble value) {
            return (int)value.sign;
        }

        public static BigDouble Round(BigDouble value) {
            if (isNaN(value)) {
                return value;
            }

            if (value.e < -1) {
                return dZero;
            }

            if (value.e < 17) {
                return fromDouble(Math.Round(value.ToDouble()));
            }

            return value;
        }

        public static BigDouble Round(BigDouble value, MidpointRounding mode) {
            if (isNaN(value)) {
                return value;
            }

            if (value.e < -1) {
                return dZero;
            }

            if (value.e < 17) {
                return fromDouble(Math.Round(value.ToDouble(), mode));
            }

            return value;
        }

        public static BigDouble Floor(BigDouble value) {
            if (isNaN(value)) {
                return value;
            }

            if (value.e < -1) {
                return value.sign < 0 ? dNegOne : dZero;
            }

            if (value.e < 17) {
                return fromDouble(Math.Floor(value.ToDouble()));
            }

            return value;
        }

        public static BigDouble Ceiling(BigDouble value) {
            if (isNaN(value)) {
                return value;
            }

            if (value.e < -1) {
                return value.sign > 0 ? dOne : dZero;
            }

            if (value.e < 17) {
                return fromDouble(Math.Ceiling(value.ToDouble()));
            }

            return value;
        }

        public static BigDouble Truncate(BigDouble value) {
            if (isNaN(value)) {
                return value;
            }

            if (value.e < 0) {
                return dZero;
            }

            if (value.e < 17) {
                return fromDouble(Math.Truncate(value.ToDouble()));
            }

            return value;
        }

        public static BigDouble Add(BigDouble left, BigDouble right) {
            return left.add(right);
        }

        public static BigDouble Mod(BigDouble value, BigDouble modulus) {
            if (isNaN(value) || isNaN(modulus)) {
                return value;
            }

            return value.sub(value.div(modulus).floor().mul(modulus));
        }

        public static BigDouble Subtract(BigDouble left, BigDouble right) {
            return left.sub(right);
        }

        public static BigDouble Multiply(BigDouble left, BigDouble right) {
            return left.mul(right);
        }

        public static BigDouble Divide(BigDouble left, BigDouble right) {
            return left.div(right);
        }

        public static BigDouble Reciprocate(BigDouble value) {
            return value.recip();
        }

        public static implicit operator BigDouble(int value) {
            return fromDouble(value);
        }

        public static implicit operator BigDouble(long value) {
            return fromDouble(value);
        }

        public static implicit operator BigDouble(float value) {
            return fromDouble(value);
        }

        public static BigDouble operator ++(BigDouble value) {
            return value.add(dOne);
        }

        public static BigDouble operator --(BigDouble value) {
            return value.sub(dOne);
        }

        public static BigDouble Max(BigDouble left, BigDouble right) {
            if (isNaN(left) || isNaN(right)) {
                return dNaN;
            }

            return left.gt(right) ? left : right;
        }

        public static BigDouble Min(BigDouble left, BigDouble right) {
            if (isNaN(left) || isNaN(right)) {
                return dNaN;
            }

            return left.lt(right) ? left : right;
        }

        public static double AbsLog10(BigDouble value) {
            return value.absLog10().ToDouble();
        }

        public static double Log10(BigDouble value) {
            return value.log10().ToDouble();
        }

        public static double Log(BigDouble value, BigDouble @base) {
            return value.log(@base).ToDouble();
        }

        public static double Log(BigDouble value, double @base) {
            return value.log(fromDouble(@base)).ToDouble();
        }

        public static double Log2(BigDouble value) {
            return value.log2().ToDouble();
        }

        public static double Ln(BigDouble value) {
            return value.ln().ToDouble();
        }

        public static BigDouble Sum<T>(List<T> elements, Func<T, BigDouble> receiver) {
            BigDouble total = dZero;

            for (int i = 0; i < elements.Count; i++) {
                total = total.add(receiver(elements[i]));
            }

            return total;
        }

        public static BigDouble Average<T>(List<T> elements, Func<T, BigDouble> receiver) {
            return Sum(elements, receiver).div(fromDouble(elements.Count));
        }

        public static BigDouble Pow10(double power) {
            return fromMantissaExponent(1, power);
        }

        public static BigDouble Pow10(long power) {
            return fromMantissaExponent(1, power);
        }

        public static BigDouble Pow(BigDouble value, BigDouble power) {
            return value.pow(power);
        }

        public static BigDouble Pow(BigDouble value, long power) {
            return value.pow(fromDouble(power));
        }

        public static BigDouble Pow(BigDouble value, double power) {
            return value.pow(fromDouble(power));
        }

        public static BigDouble Factorial(BigDouble value) {
            return value.factorial();
        }

        public static BigDouble Exp(BigDouble value) {
            return value.exp();
        }

        public static BigDouble Sqrt(BigDouble value) {
            return value.sqrt();
        }

        public static BigDouble Cbrt(BigDouble value) {
            return value.cbrt();
        }

        public static BigDouble Sinh(BigDouble value) {
            return value.sinh();
        }

        public static BigDouble Cosh(BigDouble value) {
            return value.cosh();
        }

        public static BigDouble Tanh(BigDouble value) {
            return value.tanh();
        }

        public static double Asinh(BigDouble value) {
            return value.asinh().ToDouble();
        }

        public static double Acosh(BigDouble value) {
            return value.acosh().ToDouble();
        }

        public static double Atanh(BigDouble value) {
            return value.atanh().ToDouble();
        }

        public bool Equals(BigDouble other, double tolerance) {
            if (isNaN(this) || isNaN(other)) {
                return false;
            }

            if (AreSameInfinity(this, other)) {
                return true;
            }

            return sub(other).abs().lte(abs().max(other.abs()).mul(fromDouble(tolerance)));
        }

        public string ToString(string format) {
            return ToString();
        }

        public string ToString(string format, IFormatProvider formatProvider) {
            return ToString();
        }

    }

    public static class StringExtensions {
        public static string repeat(this string s, int n)
            => new StringBuilder(s.Length * n).Insert(0, s, n).ToString();
    }
}


namespace OrbQoLMod.Patches
{
    [StructLayout(LayoutKind.Explicit)]
    internal struct BigDoubleUnion
    {
        [FieldOffset(0)] public OldBigDouble Old;

        [FieldOffset(0)] public NewBigDouble New;
    }

    [StructLayout(LayoutKind.Explicit)]
    internal struct BigDoubleOldFields
    {
        [FieldOffset(0)] public OldBigDouble Value;

        [FieldOffset(0)] public double Mantissa;

        [FieldOffset(8)] public long Exponent;
    }

    internal static class BigDoubleBridge
    {
        private const ulong FormatTagMask = 0xC000000000000000UL;
        private const ulong FormatTag = 0x8000000000000000UL;
        private const ulong ExternalTag = 0xC000000000000000UL;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static NewBigDouble ToNew(OldBigDouble value)
        {
            var fields = new BigDoubleOldFields { Value = value };
            ulong rawExponent = (ulong)fields.Exponent;

            if ((rawExponent & FormatTagMask) >= FormatTag)
            {
                return new BigDoubleUnion { Old = value }.New;
            }

            return NewBigDouble.Normalize(fields.Mantissa, fields.Exponent);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static OldBigDouble ToOld(NewBigDouble value)
        {
            return new BigDoubleUnion { New = value }.Old;
        }
    }

    // Helpers for deciding when a value is too small to affect a BE calculation.
    // BreakEternity addition collapses to the larger operand once the inputs are
    // more than ~16 orders of magnitude apart, so callers can skip the work and
    // use the larger value directly. Layers are not a magnitude ordering (a
    // layer-0 value can be close to a layer-1 value), so compare actual
    // log10 magnitudes instead.
    internal static class BigDoubleMath
    {
        private static double Log10Magnitude(NewBigDouble value)
        {
            if (value.sign == 0)
            {
                return double.NegativeInfinity;
            }

            double mag = Math.Abs(value.mag);
            if (value.layer <= 0)
            {
                return mag == 0 ? 0 : Math.Log10(mag);
            }

            if (value.layer == 1)
            {
                return mag;
            }

            if (value.layer == 2 && mag < 308)
            {
                return Math.Pow(10, mag);
            }

            return double.PositiveInfinity;
        }

        public static bool IsNegligible(NewBigDouble value, NewBigDouble reference)
        {
            if (value.sign == 0)
            {
                return true;
            }

            if (reference.sign == 0)
            {
                return false;
            }

            return Log10Magnitude(value) + 16.0 < Log10Magnitude(reference);
        }

        public static bool CanRepresentDifference(NewBigDouble left, NewBigDouble right)
        {
            double leftLog = Log10Magnitude(left);
            double rightLog = Log10Magnitude(right);
            if (double.IsInfinity(leftLog) || double.IsInfinity(rightLog))
            {
                return false;
            }

            return Math.Abs(leftLog - rightLog) <= 16.0;
        }

        public static NewBigDouble SubtractOrKeep(NewBigDouble value, NewBigDouble other)
        {
            if (value <= other)
            {
                return NewBigDouble.Zero;
            }

            if (IsNegligible(other, value))
            {
                return value;
            }

            if (!CanRepresentDifference(value, other))
            {
                return NewBigDouble.Zero;
            }

            return value - other;
        }
    }

    internal static class BigDoublePatch
    {
        public static void InitializeStaticValues()
        {
            OldBigDouble.Zero = BigDoubleBridge.ToOld(NewBigDouble.Zero);
            OldBigDouble.One = BigDoubleBridge.ToOld(NewBigDouble.One);
            OldBigDouble.Two = BigDoubleBridge.ToOld(NewBigDouble.Two);
            OldBigDouble.MaxValue = BigDoubleBridge.ToOld(NewBigDouble.MaxValue);
            OldBigDouble.MinValue = BigDoubleBridge.ToOld(NewBigDouble.MinValue);
            OldBigDouble.MaxDouble = BigDoubleBridge.ToOld(NewBigDouble.MaxDouble);
            OldBigDouble.MinDouble = BigDoubleBridge.ToOld(NewBigDouble.MinDouble);
            OldBigDouble.Pi = BigDoubleBridge.ToOld(NewBigDouble.Pi);
            OldBigDouble.Eulers = BigDoubleBridge.ToOld(NewBigDouble.Eulers);
            OldBigDouble.NaN = BigDoubleBridge.ToOld(NewBigDouble.NaN);
            OldBigDouble.PositiveInfinity = BigDoubleBridge.ToOld(NewBigDouble.PositiveInfinity);
            OldBigDouble.NegativeInfinity = BigDoubleBridge.ToOld(NewBigDouble.NegativeInfinity);
        }


    }

    internal static class BigDoubleForwarders
    {
        public static OldBigDouble FW_Normalize(double arg0, long arg1)
        {
            return BigDoubleBridge.ToOld(NewBigDouble.Normalize(arg0, arg1));
        }

        public static double FW_get_Mantissa(ref OldBigDouble self)
        {
            var __value = BigDoubleBridge.ToNew(self);
            return __value.Mantissa;
        }

        public static long FW_get_Exponent(ref OldBigDouble self)
        {
            var __value = BigDoubleBridge.ToNew(self);
            return __value.Exponent;
        }

        public static double FW_get_Ma(ref OldBigDouble self)
        {
            var __value = BigDoubleBridge.ToNew(self);
            return __value.Ma;
        }

        public static void FW_set_Ma(ref OldBigDouble self, double arg0)
        {
            var __value = BigDoubleBridge.ToNew(self);
            __value.Ma = arg0;
            self = BigDoubleBridge.ToOld(__value);
        }

        public static long FW_get_Ex(ref OldBigDouble self)
        {
            var __value = BigDoubleBridge.ToNew(self);
            return __value.Ex;
        }

        public static void FW_set_Ex(ref OldBigDouble self, long arg0)
        {
            var __value = BigDoubleBridge.ToNew(self);
            __value.Ex = arg0;
            self = BigDoubleBridge.ToOld(__value);
        }

        public static OldBigDouble FW_FromMantissaExponentNoNormalize(double arg0, long arg1)
        {
            return BigDoubleBridge.ToOld(NewBigDouble.FromMantissaExponentNoNormalize(arg0, arg1));
        }

        public static bool FW_IsNaN(OldBigDouble arg0)
        {
            return NewBigDouble.IsNaN(BigDoubleBridge.ToNew(arg0));
        }

        public static bool FW_IsPositiveInfinity(OldBigDouble arg0)
        {
            return NewBigDouble.IsPositiveInfinity(BigDoubleBridge.ToNew(arg0));
        }

        public static bool FW_IsNegativeInfinity(OldBigDouble arg0)
        {
            return NewBigDouble.IsNegativeInfinity(BigDoubleBridge.ToNew(arg0));
        }

        public static bool FW_IsInfinity(OldBigDouble arg0)
        {
            return NewBigDouble.IsInfinity(BigDoubleBridge.ToNew(arg0));
        }

        public static OldBigDouble FW_Parse(string arg0)
        {
            return BigDoubleBridge.ToOld(NewBigDouble.Parse(arg0));
        }

        public static double FW_ToDouble(ref OldBigDouble self)
        {
            return BigDoubleBridge.ToNew(self).ToDouble();
        }

        public static int FW_ToInt(ref OldBigDouble self)
        {
            return BigDoubleBridge.ToNew(self).ToInt();
        }

        public static long FW_ToLong(ref OldBigDouble self)
        {
            return BigDoubleBridge.ToNew(self).ToLong();
        }

        public static float FW_ToFloat(ref OldBigDouble self)
        {
            return BigDoubleBridge.ToNew(self).ToFloat();
        }

        public static OldBigDouble FW_AsPercent(ref OldBigDouble self)
        {
            return BigDoubleBridge.ToOld(BigDoubleBridge.ToNew(self).AsPercent());
        }

        public static OldBigDouble FW_AsPenaltyPercent(ref OldBigDouble self)
        {
            return BigDoubleBridge.ToOld(BigDoubleBridge.ToNew(self).AsPenaltyPercent());
        }

        public static OldBigDouble FW_Invert(ref OldBigDouble self)
        {
            return BigDoubleBridge.ToOld(BigDoubleBridge.ToNew(self).Invert());
        }

        public static OldBigDouble FW_InvertExponent(ref OldBigDouble self)
        {
            return BigDoubleBridge.ToOld(BigDoubleBridge.ToNew(self).InvertExponent());
        }

        public static OldBigDouble FW_CleanToBigDouble(double arg0)
        {
            return BigDoubleBridge.ToOld(NewBigDouble.CleanToBigDouble(arg0));
        }

        public static double FW_CleanToDouble(OldBigDouble arg0)
        {
            return NewBigDouble.CleanToDouble(BigDoubleBridge.ToNew(arg0));
        }

        public static double FW_CleanToDouble(ref OldBigDouble self)
        {
            return BigDoubleBridge.ToNew(self).CleanToDouble();
        }

        public static OldBigDouble FW_Abs(OldBigDouble arg0)
        {
            return BigDoubleBridge.ToOld(NewBigDouble.Abs(BigDoubleBridge.ToNew(arg0)));
        }

        public static OldBigDouble FW_Negate(OldBigDouble arg0)
        {
            return BigDoubleBridge.ToOld(NewBigDouble.Negate(BigDoubleBridge.ToNew(arg0)));
        }

        public static int FW_Sign(OldBigDouble arg0)
        {
            return NewBigDouble.Sign(BigDoubleBridge.ToNew(arg0));
        }

        public static OldBigDouble FW_Round(OldBigDouble arg0)
        {
            return BigDoubleBridge.ToOld(NewBigDouble.Round(BigDoubleBridge.ToNew(arg0)));
        }

        public static OldBigDouble FW_Round(OldBigDouble arg0, MidpointRounding arg1)
        {
            return BigDoubleBridge.ToOld(NewBigDouble.Round(BigDoubleBridge.ToNew(arg0), arg1));
        }

        public static OldBigDouble FW_Floor(OldBigDouble arg0)
        {
            return BigDoubleBridge.ToOld(NewBigDouble.Floor(BigDoubleBridge.ToNew(arg0)));
        }

        public static OldBigDouble FW_Ceiling(OldBigDouble arg0)
        {
            return BigDoubleBridge.ToOld(NewBigDouble.Ceiling(BigDoubleBridge.ToNew(arg0)));
        }

        public static OldBigDouble FW_Truncate(OldBigDouble arg0)
        {
            return BigDoubleBridge.ToOld(NewBigDouble.Truncate(BigDoubleBridge.ToNew(arg0)));
        }

        public static OldBigDouble FW_Add(OldBigDouble arg0, OldBigDouble arg1)
        {
            return BigDoubleBridge.ToOld(NewBigDouble.Add(BigDoubleBridge.ToNew(arg0), BigDoubleBridge.ToNew(arg1)));
        }

        public static OldBigDouble FW_Mod(OldBigDouble arg0, OldBigDouble arg1)
        {
            return BigDoubleBridge.ToOld(NewBigDouble.Mod(BigDoubleBridge.ToNew(arg0), BigDoubleBridge.ToNew(arg1)));
        }

        public static OldBigDouble FW_Subtract(OldBigDouble arg0, OldBigDouble arg1)
        {
            return BigDoubleBridge.ToOld(NewBigDouble.Subtract(BigDoubleBridge.ToNew(arg0), BigDoubleBridge.ToNew(arg1)));
        }

        public static OldBigDouble FW_Multiply(OldBigDouble arg0, OldBigDouble arg1)
        {
            return BigDoubleBridge.ToOld(NewBigDouble.Multiply(BigDoubleBridge.ToNew(arg0), BigDoubleBridge.ToNew(arg1)));
        }

        public static OldBigDouble FW_Divide(OldBigDouble arg0, OldBigDouble arg1)
        {
            return BigDoubleBridge.ToOld(NewBigDouble.Divide(BigDoubleBridge.ToNew(arg0), BigDoubleBridge.ToNew(arg1)));
        }

        public static OldBigDouble FW_Reciprocate(OldBigDouble arg0)
        {
            return BigDoubleBridge.ToOld(NewBigDouble.Reciprocate(BigDoubleBridge.ToNew(arg0)));
        }

        public static OldBigDouble FW_op_Implicit(double arg0)
        {
            return BigDoubleBridge.ToOld((NewBigDouble)arg0);
        }

        public static OldBigDouble FW_op_Implicit(int arg0)
        {
            return BigDoubleBridge.ToOld((NewBigDouble)arg0);
        }

        public static OldBigDouble FW_op_Implicit(long arg0)
        {
            return BigDoubleBridge.ToOld((NewBigDouble)arg0);
        }

        public static OldBigDouble FW_op_Implicit(float arg0)
        {
            return BigDoubleBridge.ToOld((NewBigDouble)arg0);
        }

        public static OldBigDouble FW_op_UnaryNegation(OldBigDouble arg0)
        {
            return BigDoubleBridge.ToOld(-BigDoubleBridge.ToNew(arg0));
        }

        public static OldBigDouble FW_op_Addition(OldBigDouble arg0, OldBigDouble arg1)
        {
            return BigDoubleBridge.ToOld(BigDoubleBridge.ToNew(arg0) + BigDoubleBridge.ToNew(arg1));
        }

        public static OldBigDouble FW_op_Subtraction(OldBigDouble arg0, OldBigDouble arg1)
        {
            return BigDoubleBridge.ToOld(BigDoubleBridge.ToNew(arg0) - BigDoubleBridge.ToNew(arg1));
        }

        public static OldBigDouble FW_op_Multiply(OldBigDouble arg0, OldBigDouble arg1)
        {
            return BigDoubleBridge.ToOld(BigDoubleBridge.ToNew(arg0) * BigDoubleBridge.ToNew(arg1));
        }

        public static OldBigDouble FW_op_Division(OldBigDouble arg0, OldBigDouble arg1)
        {
            return BigDoubleBridge.ToOld(BigDoubleBridge.ToNew(arg0) / BigDoubleBridge.ToNew(arg1));
        }

        public static OldBigDouble FW_op_Increment(OldBigDouble arg0)
        {
            return BigDoubleBridge.ToOld(BigDoubleBridge.ToNew(arg0) + NewBigDouble.One);
        }

        public static OldBigDouble FW_op_Decrement(OldBigDouble arg0)
        {
            return BigDoubleBridge.ToOld(BigDoubleBridge.ToNew(arg0) - NewBigDouble.One);
        }

        public static int FW_CompareTo(ref OldBigDouble self, OldBigDouble arg0)
        {
            return BigDoubleBridge.ToNew(self).CompareTo(BigDoubleBridge.ToNew(arg0));
        }

        public static int FW_GetHashCode(ref OldBigDouble self)
        {
            return BigDoubleBridge.ToNew(self).GetHashCode();
        }

        public static bool FW_Equals(ref OldBigDouble self, OldBigDouble arg0)
        {
            return BigDoubleBridge.ToNew(self).Equals(BigDoubleBridge.ToNew(arg0));
        }

        public static bool FW_Equals(ref OldBigDouble self, OldBigDouble arg0, double arg1)
        {
            return BigDoubleBridge.ToNew(self).Equals(BigDoubleBridge.ToNew(arg0), arg1);
        }

        public static bool FW_op_Equality(OldBigDouble arg0, OldBigDouble arg1)
        {
            return BigDoubleBridge.ToNew(arg0) == BigDoubleBridge.ToNew(arg1);
        }

        public static bool FW_op_Inequality(OldBigDouble arg0, OldBigDouble arg1)
        {
            return BigDoubleBridge.ToNew(arg0) != BigDoubleBridge.ToNew(arg1);
        }

        public static bool FW_op_LessThan(OldBigDouble arg0, OldBigDouble arg1)
        {
            return BigDoubleBridge.ToNew(arg0) < BigDoubleBridge.ToNew(arg1);
        }

        public static bool FW_op_LessThanOrEqual(OldBigDouble arg0, OldBigDouble arg1)
        {
            return BigDoubleBridge.ToNew(arg0) <= BigDoubleBridge.ToNew(arg1);
        }

        public static bool FW_op_GreaterThan(OldBigDouble arg0, OldBigDouble arg1)
        {
            return BigDoubleBridge.ToNew(arg0) > BigDoubleBridge.ToNew(arg1);
        }

        public static bool FW_op_GreaterThanOrEqual(OldBigDouble arg0, OldBigDouble arg1)
        {
            return BigDoubleBridge.ToNew(arg0) >= BigDoubleBridge.ToNew(arg1);
        }

        public static OldBigDouble FW_Max(OldBigDouble arg0, OldBigDouble arg1)
        {
            return BigDoubleBridge.ToOld(NewBigDouble.Max(BigDoubleBridge.ToNew(arg0), BigDoubleBridge.ToNew(arg1)));
        }

        public static OldBigDouble FW_Min(OldBigDouble arg0, OldBigDouble arg1)
        {
            return BigDoubleBridge.ToOld(NewBigDouble.Min(BigDoubleBridge.ToNew(arg0), BigDoubleBridge.ToNew(arg1)));
        }

        public static double FW_AbsLog10(OldBigDouble arg0)
        {
            return NewBigDouble.AbsLog10(BigDoubleBridge.ToNew(arg0));
        }

        public static double FW_Log10(OldBigDouble arg0)
        {
            return NewBigDouble.Log10(BigDoubleBridge.ToNew(arg0));
        }

        public static double FW_Log(OldBigDouble arg0, OldBigDouble arg1)
        {
            return NewBigDouble.Log(BigDoubleBridge.ToNew(arg0), BigDoubleBridge.ToNew(arg1));
        }

        public static double FW_Log(OldBigDouble arg0, double arg1)
        {
            return NewBigDouble.Log(BigDoubleBridge.ToNew(arg0), arg1);
        }

        public static double FW_Log2(OldBigDouble arg0)
        {
            return NewBigDouble.Log2(BigDoubleBridge.ToNew(arg0));
        }

        public static double FW_Ln(OldBigDouble arg0)
        {
            return NewBigDouble.Ln(BigDoubleBridge.ToNew(arg0));
        }

        public static OldBigDouble FW_Pow10(double arg0)
        {
            return BigDoubleBridge.ToOld(NewBigDouble.Pow10(arg0));
        }

        public static OldBigDouble FW_Pow10(long arg0)
        {
            return BigDoubleBridge.ToOld(NewBigDouble.Pow10(arg0));
        }

        public static OldBigDouble FW_Pow(OldBigDouble arg0, OldBigDouble arg1)
        {
            return BigDoubleBridge.ToOld(NewBigDouble.Pow(BigDoubleBridge.ToNew(arg0), BigDoubleBridge.ToNew(arg1)));
        }

        public static OldBigDouble FW_Pow(OldBigDouble arg0, long arg1)
        {
            return BigDoubleBridge.ToOld(NewBigDouble.Pow(BigDoubleBridge.ToNew(arg0), arg1));
        }

        public static OldBigDouble FW_Pow(OldBigDouble arg0, double arg1)
        {
            return BigDoubleBridge.ToOld(NewBigDouble.Pow(BigDoubleBridge.ToNew(arg0), arg1));
        }

        public static OldBigDouble FW_Factorial(OldBigDouble arg0)
        {
            return BigDoubleBridge.ToOld(NewBigDouble.Factorial(BigDoubleBridge.ToNew(arg0)));
        }

        public static OldBigDouble FW_Exp(OldBigDouble arg0)
        {
            return BigDoubleBridge.ToOld(NewBigDouble.Exp(BigDoubleBridge.ToNew(arg0)));
        }

        public static OldBigDouble FW_Sqrt(OldBigDouble arg0)
        {
            return BigDoubleBridge.ToOld(NewBigDouble.Sqrt(BigDoubleBridge.ToNew(arg0)));
        }

        public static OldBigDouble FW_Cbrt(OldBigDouble arg0)
        {
            return BigDoubleBridge.ToOld(NewBigDouble.Cbrt(BigDoubleBridge.ToNew(arg0)));
        }

        public static OldBigDouble FW_Sinh(OldBigDouble arg0)
        {
            return BigDoubleBridge.ToOld(NewBigDouble.Sinh(BigDoubleBridge.ToNew(arg0)));
        }

        public static OldBigDouble FW_Cosh(OldBigDouble arg0)
        {
            return BigDoubleBridge.ToOld(NewBigDouble.Cosh(BigDoubleBridge.ToNew(arg0)));
        }

        public static OldBigDouble FW_Tanh(OldBigDouble arg0)
        {
            return BigDoubleBridge.ToOld(NewBigDouble.Tanh(BigDoubleBridge.ToNew(arg0)));
        }

        public static double FW_Asinh(OldBigDouble arg0)
        {
            return NewBigDouble.Asinh(BigDoubleBridge.ToNew(arg0));
        }

        public static double FW_Acosh(OldBigDouble arg0)
        {
            return NewBigDouble.Acosh(BigDoubleBridge.ToNew(arg0));
        }

        public static double FW_Atanh(OldBigDouble arg0)
        {
            return NewBigDouble.Atanh(BigDoubleBridge.ToNew(arg0));
        }

        public static void FW_Ctor(ref OldBigDouble self, double arg0, long arg1)
        {
            self = BigDoubleBridge.ToOld(new NewBigDouble(arg0, arg1));
        }

        public static void FW_Ctor(ref OldBigDouble self, OldBigDouble arg0)
        {
            self = BigDoubleBridge.ToOld(new NewBigDouble(BigDoubleBridge.ToNew(arg0)));
        }

        public static void FW_Ctor(ref OldBigDouble self, double arg0)
        {
            self = BigDoubleBridge.ToOld(new NewBigDouble(arg0));
        }

        public static OldBigDouble FW_AsPercentDelegate(OldBigDouble self)
        {
            return FW_AsPercent(ref self);
        }

        public static OldBigDouble FW_AsPenaltyPercentDelegate(OldBigDouble self)
        {
            return FW_AsPenaltyPercent(ref self);
        }

        public static OldBigDouble FW_InvertDelegate(OldBigDouble self)
        {
            return FW_Invert(ref self);
        }

        public static OldBigDouble FW_InvertExponentDelegate(OldBigDouble self)
        {
            return FW_InvertExponent(ref self);
        }

    }

    [HarmonyPatch]
    internal static class BigDoubleRedirectPatch
    {
        private const BindingFlags DeclaredFlags = BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

        private static IEnumerable<MethodBase> TargetMethods()
        {
            foreach (MethodInfo method in typeof(OldBigDouble).GetMethods(DeclaredFlags))
            {
                if (method.IsGenericMethodDefinition)
                {
                    continue;
                }

                if (method.Name == "ToString")
                {
                    continue;
                }

                ParameterInfo[] parameters = method.GetParameters();
                if ((method.Name == "Equals" || method.Name == "CompareTo")
                    && parameters.Length == 1
                    && parameters[0].ParameterType == typeof(object))
                {
                    continue;
                }

                // Harmony #527: value-type 'this' plus struct return corrupts the stack.
                // Those methods are redirected at their call sites instead.
                if (!method.IsStatic && method.ReturnType == typeof(OldBigDouble))
                {
                    continue;
                }

                yield return method;
            }

            // Struct constructors are left unpatched: they call the patched static
            // Normalize/FromMantissaExponentNoNormalize methods and initialize correctly.
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original, ILGenerator ilGenerator)
        {
            MethodBase replacement = FindReplacement(original);
            if (replacement == null)
            {
                return instructions;
            }

            return Transpilers.ReplaceWith(replacement, ilGenerator);
        }

        private static MethodBase FindReplacement(MethodBase original)
        {
            if (original is ConstructorInfo)
            {
                Type[] constructorTypes = new[] { typeof(OldBigDouble).MakeByRefType() }
                    .Concat(original.GetParameters().Select(parameter => parameter.ParameterType))
                    .ToArray();
                return typeof(BigDoubleForwarders).GetMethod("FW_Ctor", BindingFlags.Public | BindingFlags.Static, null, constructorTypes, null);
            }

            Type[] parameterTypes = original.GetParameters().Select(parameter => parameter.ParameterType).ToArray();

            if (!original.IsStatic)
            {
                parameterTypes = new[] { typeof(OldBigDouble).MakeByRefType() }.Concat(parameterTypes).ToArray();
            }

            return typeof(BigDoubleForwarders).GetMethod(
                "FW_" + original.Name,
                BindingFlags.Public | BindingFlags.Static,
                null,
                parameterTypes,
                null);
        }
    }

    [HarmonyPatch]
    internal static class BigDoubleStructCallRedirectPatch
    {
        private static readonly MethodInfo AsPercentMethod = AccessTools.Method(typeof(OldBigDouble), "AsPercent");
        private static readonly MethodInfo AsPenaltyPercentMethod = AccessTools.Method(typeof(OldBigDouble), "AsPenaltyPercent");
        private static readonly MethodInfo InvertMethod = AccessTools.Method(typeof(OldBigDouble), "Invert");
        private static readonly MethodInfo InvertExponentMethod = AccessTools.Method(typeof(OldBigDouble), "InvertExponent");

        private static readonly Dictionary<MethodInfo, MethodInfo> CallRedirects = new Dictionary<MethodInfo, MethodInfo>
        {
            { AsPercentMethod, AccessTools.Method(typeof(BigDoubleForwarders), "FW_AsPercent") },
            { AsPenaltyPercentMethod, AccessTools.Method(typeof(BigDoubleForwarders), "FW_AsPenaltyPercent") },
            { InvertMethod, AccessTools.Method(typeof(BigDoubleForwarders), "FW_Invert") },
            { InvertExponentMethod, AccessTools.Method(typeof(BigDoubleForwarders), "FW_InvertExponent") }
        };

        private static readonly Dictionary<MethodInfo, MethodInfo> DelegateRedirects = new Dictionary<MethodInfo, MethodInfo>
        {
            { AsPercentMethod, AccessTools.Method(typeof(BigDoubleForwarders), "FW_AsPercentDelegate") },
            { AsPenaltyPercentMethod, AccessTools.Method(typeof(BigDoubleForwarders), "FW_AsPenaltyPercentDelegate") },
            { InvertMethod, AccessTools.Method(typeof(BigDoubleForwarders), "FW_InvertDelegate") },
            { InvertExponentMethod, AccessTools.Method(typeof(BigDoubleForwarders), "FW_InvertExponentDelegate") }
        };

        private static readonly OpCode[] OneByteOpCodes = new OpCode[0x100];
        private static readonly OpCode[] TwoByteOpCodes = new OpCode[0x100];
        private static readonly Dictionary<Module, Dictionary<int, MethodBase>> ResolvedMethodTokens = new Dictionary<Module, Dictionary<int, MethodBase>>();

        static BigDoubleStructCallRedirectPatch()
        {
            foreach (FieldInfo field in typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static))
            {
                if (field.FieldType != typeof(OpCode))
                {
                    continue;
                }

                OpCode opcode = (OpCode)field.GetValue(null);
                ushort value = (ushort)opcode.Value;

                if (value < 0x100)
                {
                    OneByteOpCodes[value] = opcode;
                }
                else
                {
                    TwoByteOpCodes[value & 0xFF] = opcode;
                }
            }
        }

        private static IEnumerable<MethodBase> TargetMethods()
        {
            var targets = new HashSet<MethodInfo>(CallRedirects.Keys);
            targets.UnionWith(DelegateRedirects.Keys);

            foreach (Assembly assembly in GameAssemblies())
            {
                Type[] types;

                try
                {
                    types = assembly.GetTypes();
                }
                catch (ReflectionTypeLoadException exception)
                {
                    types = exception.Types.Where(type => type != null).ToArray();
                }
                catch
                {
                    continue;
                }

                foreach (Type type in types)
                {
                    if (type == typeof(OldBigDouble) || type.IsValueType)
                    {
                        continue;
                    }

                    IEnumerable<MethodBase> methods;

                    try
                    {
                        methods = type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly)
                            .Cast<MethodBase>()
                            .Concat(type.GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly));
                    }
                    catch
                    {
                        continue;
                    }

                    foreach (MethodBase method in methods)
                    {
                        if (method.IsAbstract || method.ContainsGenericParameters || method.IsGenericMethodDefinition)
                        {
                            continue;
                        }

                        bool referencesStructReturn;

                        try
                        {
                            referencesStructReturn = ReferencesRedirect(method, targets);
                        }
                        catch
                        {
                            referencesStructReturn = false;
                        }

                        if (referencesStructReturn)
                        {
                            yield return method;
                        }
                    }
                }
            }
        }

        private static IEnumerable<Assembly> GameAssemblies()
        {
            yield return typeof(OldBigDouble).Assembly;
            yield return typeof(BigDoubleStructCallRedirectPatch).Assembly;

            Assembly main = null;

            try
            {
                main = Assembly.Load("Assembly-CSharp");
            }
            catch
            {
                // ignored
            }

            if (main != null)
            {
                yield return main;
            }
        }

        private static bool ReferencesRedirect(MethodBase method, HashSet<MethodInfo> targets)
        {
            MethodBody body;

            try
            {
                body = method.GetMethodBody();
            }
            catch
            {
                return false;
            }

            byte[] il = body?.GetILAsByteArray();

            if (il == null)
            {
                return false;
            }

            Module module = method.Module;
            int index = 0;

            while (index < il.Length)
            {
                OpCode opcode;
                byte code = il[index++];

                if (code == 0xFE)
                {
                    if (index >= il.Length)
                    {
                        return false;
                    }

                    opcode = TwoByteOpCodes[il[index++]];
                }
                else
                {
                    opcode = OneByteOpCodes[code];
                }

                switch (opcode.OperandType)
                {
                    case OperandType.InlineNone:
                        break;
                    case OperandType.ShortInlineI:
                    case OperandType.ShortInlineVar:
                    case OperandType.ShortInlineBrTarget:
                        index += 1;
                        break;
                    case OperandType.InlineVar:
                        index += 2;
                        break;
                    case OperandType.InlineI:
                    case OperandType.InlineBrTarget:
                    case OperandType.InlineField:
                    case OperandType.InlineType:
                    case OperandType.InlineString:
                    case OperandType.InlineSig:
                    case OperandType.InlineTok:
                    case OperandType.ShortInlineR:
                        index += 4;
                        break;
                    case OperandType.InlineI8:
                    case OperandType.InlineR:
                        index += 8;
                        break;
                    case OperandType.InlineSwitch:
                    {
                        if (index + 4 > il.Length)
                        {
                            return false;
                        }

                        int count = BitConverter.ToInt32(il, index);
                        index += 4 + count * 4;
                        break;
                    }
                    case OperandType.InlineMethod:
                    {
                        if (index + 4 > il.Length)
                        {
                            return false;
                        }

                        int token = BitConverter.ToInt32(il, index);
                        index += 4;

                        if (opcode == OpCodes.Call
                            || opcode == OpCodes.Callvirt
                            || opcode == OpCodes.Ldftn
                            || opcode == OpCodes.Ldvirtftn)
                        {
                            MethodBase called = ResolveMethodToken(module, token);

                            if (called is MethodInfo info && targets.Contains(info))
                            {
                                return true;
                            }
                        }

                        break;
                    }
                    default:
                        return false;
                }
            }

            return false;
        }

        private static MethodBase ResolveMethodToken(Module module, int token)
        {
            if (!ResolvedMethodTokens.TryGetValue(module, out Dictionary<int, MethodBase> cache))
            {
                cache = new Dictionary<int, MethodBase>();
                ResolvedMethodTokens[module] = cache;
            }

            if (cache.TryGetValue(token, out MethodBase resolved))
            {
                return resolved;
            }

            try
            {
                resolved = module.ResolveMethod(token);
            }
            catch
            {
                resolved = null;
            }

            cache[token] = resolved;
            return resolved;
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            foreach (CodeInstruction instruction in instructions)
            {
                if (instruction.operand is MethodInfo called)
                {
                    if ((instruction.opcode == OpCodes.Call || instruction.opcode == OpCodes.Callvirt)
                        && CallRedirects.TryGetValue(called, out MethodInfo callReplacement))
                    {
                        instruction.opcode = OpCodes.Call;
                        instruction.operand = callReplacement;
                    }
                    else if ((instruction.opcode == OpCodes.Ldftn || instruction.opcode == OpCodes.Ldvirtftn)
                        && DelegateRedirects.TryGetValue(called, out MethodInfo delegateReplacement))
                    {
                        instruction.opcode = OpCodes.Ldftn;
                        instruction.operand = delegateReplacement;
                    }
                }

                yield return instruction;
            }
        }
    }

    [HarmonyPatch(typeof(BreakInfinity.BigDoubleConverter), nameof(BreakInfinity.BigDoubleConverter.ReadJson))]
    internal static class BigDoubleConverterReadJsonPatch
    {
        [HarmonyTranspiler]
        private static IEnumerable<CodeInstruction> Transpiler(ILGenerator ilGenerator)
        {
            return Transpilers.ReplaceWith(
                AccessTools.Method(typeof(BigDoubleConverterReplacements), nameof(BigDoubleConverterReplacements.ReadJson)),
                ilGenerator);
        }
    }

    [HarmonyPatch(typeof(BreakInfinity.BigDoubleConverter), nameof(BreakInfinity.BigDoubleConverter.WriteJson))]
    internal static class BigDoubleConverterWriteJsonPatch
    {
        [HarmonyTranspiler]
        private static IEnumerable<CodeInstruction> Transpiler(ILGenerator ilGenerator)
        {
            return Transpilers.ReplaceWith(
                AccessTools.Method(typeof(BigDoubleConverterReplacements), nameof(BigDoubleConverterReplacements.WriteJson)),
                ilGenerator);
        }
    }

    internal static class BigDoubleConverterReplacements
    {
        public static OldBigDouble ReadJson(BreakInfinity.BigDoubleConverter instance, JsonReader reader, Type objectType, OldBigDouble existingValue, bool hasExistingValue, JsonSerializer serializer)
        {
            if (reader.TokenType == JsonToken.String)
            {
                return BigDoubleBridge.ToOld(NewBigDouble.Parse(reader.Value as string));
            }

            if (reader.TokenType == JsonToken.Float || reader.TokenType == JsonToken.Integer)
            {
                return BigDoubleBridge.ToOld(new NewBigDouble(Convert.ToDouble(reader.Value, CultureInfo.InvariantCulture)));
            }

            double mantissa = 0.0;
            long exponent = 0L;

            if (reader.TokenType == JsonToken.StartObject)
            {
                reader.Read();
                int remaining = 10;

                while (remaining-- > 0)
                {
                    if (reader.TokenType == JsonToken.EndObject)
                    {
                        break;
                    }

                    if (reader.TokenType != JsonToken.PropertyName)
                    {
                        reader.Read();
                        continue;
                    }

                    string property = reader.Value as string;

                    if (property == "mantissa")
                    {
                        mantissa = reader.ReadAsDouble().GetValueOrDefault();
                    }
                    else if (property == "exponent")
                    {
                        try
                        {
                            exponent = long.Parse(reader.ReadAsString() ?? "0", CultureInfo.InvariantCulture);
                        }
                        catch
                        {
                            exponent = 0L;
                        }
                    }
                    else
                    {
                        reader.Read();
                    }

                    reader.Read();
                }
            }
            else if (reader.TokenType == JsonToken.StartArray)
            {
                mantissa = reader.ReadAsDouble().GetValueOrDefault();

                try
                {
                    exponent = long.Parse(reader.ReadAsString() ?? "0", CultureInfo.InvariantCulture);
                }
                catch
                {
                    exponent = 0L;
                }

                reader.Read();
            }

            return BigDoubleBridge.ToOld(NewBigDouble.Normalize(mantissa, exponent));
        }

        public static void WriteJson(BreakInfinity.BigDoubleConverter instance, JsonWriter writer, OldBigDouble value, JsonSerializer serializer)
        {
            writer.WriteValue(BigDoubleBridge.ToNew(value).ToString());
        }
    }

    [HarmonyPatch(typeof(OldBigDouble), nameof(OldBigDouble.ToString), new Type[0])]
    internal static class BigDouble_ToString
    {
        [HarmonyPrefix]
        private static bool Prefix(ref OldBigDouble __instance, ref string __result)
        {
            __result = Utils.BeautifyNumber(__instance, true, OldBigDouble.Zero);
            return false;
        }
    }

    [HarmonyPatch(typeof(OldBigDouble), nameof(OldBigDouble.ToString), new[] { typeof(string), typeof(IFormatProvider) })]
    internal static class BigDouble_ToStringFormat
    {
        [HarmonyPrefix]
        private static bool Prefix(ref OldBigDouble __instance, ref string __result)
        {
            __result = Utils.BeautifyNumber(__instance, true, OldBigDouble.Zero);
            return false;
        }
    }
}
