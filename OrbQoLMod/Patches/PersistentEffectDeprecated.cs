using System.Runtime.CompilerServices;
using HarmonyLib;

namespace OrbQoLMod.Patches
{
    using BigDouble = BreakEternity.BigDouble;

    internal static class PersistentEffectDeprecated_LevelHelpers
    {
        private sealed class Box
        {
            public BigDouble Level;
            public int Mirror;
        }

        private static readonly ConditionalWeakTable<PersistentEffectDeprecated.Scaling, Box> Levels = new();

        public static BigDouble GetLevel(PersistentEffectDeprecated.Scaling scaling)
        {
            Box box = Levels.GetValue(scaling, static s => new Box
            {
                Level = s.levelInstance,
                Mirror = s.levelInstance
            });
            if (scaling.levelInstance != box.Mirror)
            {
                box.Level = scaling.levelInstance;
                box.Mirror = scaling.levelInstance;
            }
            return box.Level;
        }

        public static void SetLevel(
            PersistentEffectDeprecated.Scaling scaling, BigDouble level)
        {
            Box box = Levels.GetValue(scaling, static s => new Box());
            box.Level = BigDouble.Max(level, BigDouble.One);
            scaling.levelInstance = box.Level.ToInt();
            box.Mirror = scaling.levelInstance;
        }

        public static void SetLevelAndPower(
            PersistentEffectDeprecated.Scaling scaling, ScalingInfo scalingInfo)
        {
            BigDouble level = BigDoubleBridge.ToNew(scalingInfo.GetLevel());
            SetLevel(scaling, level);
            scaling.powerInstance = scalingInfo.GetPower();
            if (scaling is PersistentEffectDeprecated.ScalingProperty property)
            {
                property.propertyModifiers.PauseDirtying(pauseDirtyN: true);
                property.propertyModifiers.Add(
                    property.effectScaling.perLevel.MultiplyScalar(
                        BigDoubleBridge.ToOld(level - BigDouble.One)));
                property.propertyModifiers.Add(
                    property.effectScaling.perPower.MultiplyScalar(
                        scaling.powerInstance - 100));
                property.propertyModifiers.PauseDirtying(pauseDirtyN: false);
            }
        }
    }

    [HarmonyPatch(typeof(PersistentEffectDeprecated.Scaling), nameof(PersistentEffectDeprecated.Scaling.GetRecord))]
    internal static class PersistentEffectDeprecated_Scaling_GetRecord
    {
        [HarmonyPrefix]
        private static bool Prefix(
            PersistentEffectDeprecated.Scaling __instance, ref ModifierRecord __result)
        {
            BigDouble level = PersistentEffectDeprecated_LevelHelpers.GetLevel(__instance);
            __result = new ModifierRecord(
                __instance.effectScaling.perLevel.MultiplyScalar(
                    BigDoubleBridge.ToOld(level - BigDouble.One)),
                __instance.effectScaling.perPower.MultiplyScalar(
                    __instance.powerInstance - 100));
            return false;
        }
    }

    [HarmonyPatch(typeof(PersistentEffectDeprecated), nameof(PersistentEffectDeprecated.ApplyEffects), new[] { typeof(ScalingInfo), typeof(global::BigDouble) })]
    internal static class PersistentEffectDeprecated_ApplyEffects_ScalingInfo
    {
        [HarmonyPrefix]
        private static bool Prefix(
            PersistentEffectDeprecated __instance, ScalingInfo scalingInfo, global::BigDouble ratio)
        {
            if (!(__instance is PersistentEffectDeprecated.Scaling scaling))
            {
                return true;
            }

            PersistentEffectDeprecated_LevelHelpers.SetLevelAndPower(scaling, scalingInfo);
            __instance.ApplyEffects(__instance.GetRecord(), ratio);
            return false;
        }
    }

    [HarmonyPatch(typeof(PersistentEffectDeprecated), nameof(PersistentEffectDeprecated.GetTooltipNodes), new[] { typeof(ScalingInfo), typeof(global::BigDouble) })]
    internal static class PersistentEffectDeprecated_GetTooltipNodes_ScalingInfo
    {
        [HarmonyPrefix]
        private static bool Prefix(
            PersistentEffectDeprecated __instance,
            ScalingInfo scalingInfo,
            global::BigDouble ratio,
            ref System.Collections.Generic.List<TooltipNode> __result)
        {
            if (!(__instance is PersistentEffectDeprecated.Scaling scaling))
            {
                return true;
            }

            PersistentEffectDeprecated_LevelHelpers.SetLevelAndPower(scaling, scalingInfo);
            __result = __instance.GetTooltipNodes(__instance.GetRecord(), ratio);
            return false;
        }
    }

    [HarmonyPatch(typeof(PersistentEffectDeprecated), nameof(PersistentEffectDeprecated.GetBypassedTooltipNodes), new[] { typeof(ScalingInfo), typeof(global::BigDouble) })]
    internal static class PersistentEffectDeprecated_GetBypassedTooltipNodes_ScalingInfo
    {
        [HarmonyPrefix]
        private static bool Prefix(
            PersistentEffectDeprecated __instance,
            ScalingInfo scalingInfo,
            global::BigDouble ratio,
            ref System.Collections.Generic.List<TooltipNode> __result)
        {
            if (!(__instance is PersistentEffectDeprecated.Scaling scaling))
            {
                return true;
            }

            PersistentEffectDeprecated_LevelHelpers.SetLevelAndPower(scaling, scalingInfo);
            __result = __instance.GetBypassedTooltipNodes(__instance.GetRecord(), ratio);
            return false;
        }
    }
}
