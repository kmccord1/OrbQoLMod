using System.Runtime.CompilerServices;
using HarmonyLib;

namespace OrbQoLMod.Patches
{
    using BigDouble = BreakEternity.BigDouble;

    internal static class IntVariable_Helpers
    {
        private sealed class Box
        {
            public BigDouble Value;
        }

        private static readonly ConditionalWeakTable<IntVariable, Box> Sidecars = new();

        private static Box GetBox(IntVariable variable)
        {
            return Sidecars.GetValue(variable, static _ => new Box());
        }

        public static BigDouble GetValue(IntVariable variable)
        {
            if (variable == null)
            {
                return BigDouble.Zero;
            }

            BigDouble value = BigDoubleBridge.ToNew(variable.value.AsBigDouble());
            GetBox(variable).Value = value;
            return value;
        }

        public static BigDouble GetValue(NumberVariable variable)
        {
            return variable is IntVariable intVariable
                ? GetValue(intVariable)
                : variable == null
                    ? BigDouble.Zero
                    : BigDoubleBridge.ToNew(variable.value.AsBigDouble());
        }

        public static void SetValue(IntVariable variable, BigDouble value)
        {
            if (variable == null)
            {
                return;
            }
            variable.SetValue(BigDoubleBridge.ToOld(value));
            GetBox(variable).Value = value;
        }

        public static bool ShouldPreserveLargeValue(IntVariable variable, int value)
        {
            if (variable == null || value != int.MaxValue)
            {
                return false;
            }
            return GetValue(variable) > int.MaxValue;
        }

        public static void SyncSidecar(IntVariable variable)
        {
            if (variable != null)
            {
                GetValue(variable);
            }
        }
    }

    [HarmonyPatch(typeof(IntVariable), nameof(IntVariable.SetValue), new[] { typeof(int) })]
    internal static class IntVariable_SetValue
    {
        [HarmonyPrefix]
        private static bool Prefix(IntVariable __instance, int val)
        {
            return !IntVariable_Helpers.ShouldPreserveLargeValue(__instance, val);
        }

        [HarmonyPostfix]
        private static void Postfix(IntVariable __instance)
        {
            IntVariable_Helpers.SyncSidecar(__instance);
        }
    }
}
