using System;
using System.Linq;
using HarmonyLib;

namespace OrbQoLMod.Patches
{
    using BigDouble = BreakEternity.BigDouble;

    internal static class TimeAdvancement_Helpers
    {
        internal static readonly Guid ResetCountModifierGuid = Guid.NewGuid();
        internal static readonly Guid MaxQuantityModifierGuid = Guid.NewGuid();

        public static void RemoveByReference(
            ValueModifierRecord record, ITooltipable reference)
        {
            if (record == null || reference == null)
            {
                return;
            }
            foreach (ValueModifier modifier in record.GetAllModifiers().ToList())
            {
                if (ReferenceEquals(modifier.GetReference(), reference))
                {
                    record.Remove(modifier.GetGuid());
                }
            }
        }

        public static string Format(BigDouble value)
        {
            return Utils.BeautifyNumber(BigDoubleBridge.ToOld(value));
        }

        public static string Format(IntVariable variable)
        {
            return Format(IntVariable_Helpers.GetValue(variable));
        }
    }

    [HarmonyPatch(typeof(PersistentResetManager), nameof(PersistentResetManager.UpdateValues))]
    internal static class PersistentResetManager_UpdateValues
    {
        [HarmonyPrefix]
        private static bool Prefix(PersistentResetManager __instance)
        {
            BigDouble value = IntVariable_Helpers.GetValue(__instance.persistValue);
            BigDouble last = IntVariable_Helpers.GetValue(__instance.persistValueLast);
            IntVariable_Helpers.SetValue(__instance.persistValueNew, value - last);
            return false;
        }
    }

    [HarmonyPatch(typeof(PersistentResetManager), nameof(PersistentResetManager.SetupPersistentValues))]
    internal static class PersistentResetManager_SetupPersistentValues
    {
        [HarmonyPrefix]
        private static bool Prefix(PersistentResetManager __instance)
        {
            AttributeSO attribute = GlobalVariables.GetAttribute("Alert:WorldResetComplete");
            BigDouble resetCount = IntVariable_Helpers.GetValue(__instance.persistentResetCount);
            TimeAdvancement_Helpers.RemoveByReference(
                __instance.persistValue.value, __instance.persistentResetCount);
            TimeAdvancement_Helpers.RemoveByReference(
                __instance.persistValue.value, attribute);
            __instance.persistValue.Add(
                ValueModifier.Raw(2)
                    .MultiplyScalar(BigDoubleBridge.ToOld(resetCount))
                    .SetGuid(TimeAdvancement_Helpers.ResetCountModifierGuid)
                    .SetReference(__instance.persistentResetCount));
            __instance.persistValue.Add(
                ValueModifier.Raw(2)
                    .MultiplyScalar(__instance.hasCompleteWorldCycle.GetValue() ? 1 : 0)
                    .SetGuid(attribute.GetGuid())
                    .SetReference(attribute));
            __instance.UpdateValues();
            return false;
        }
    }

    [HarmonyPatch(typeof(PersistentResetManager), nameof(PersistentResetManager.SetPersistentResource))]
    internal static class PersistentResetManager_SetPersistentResource
    {
        [HarmonyPrefix]
        private static bool Prefix(PersistentResetManager __instance)
        {
            BigDouble last = IntVariable_Helpers.GetValue(__instance.persistValueLast);
            TimeAdvancement_Helpers.RemoveByReference(
                __instance.persistentResource.maxQuantity, __instance.persistValue);
            __instance.persistentResource.maxQuantity.Add(
                ValueModifier.Raw(1)
                    .MultiplyScalar(BigDoubleBridge.ToOld(last))
                    .SetGuid(TimeAdvancement_Helpers.MaxQuantityModifierGuid)
                    .SetReference(__instance.persistValue));
            return false;
        }
    }

    [HarmonyPatch(typeof(PersistentResetManager), "PersistentResetLogic")]
    internal static class PersistentResetManager_PersistentResetLogic
    {
        [HarmonyPrefix]
        private static bool Prefix(PersistentResetManager __instance)
        {
            __instance.SetupPersistentValues();
            BigDouble value = IntVariable_Helpers.GetValue(__instance.persistValue);
            BigDouble resetCount = IntVariable_Helpers.GetValue(__instance.persistentResetCount);
            GameManager.PersistentResetGameState();
            __instance.hasCompleteWorldCycle.SetValue(valueN: false);
            __instance.hasFetchedChallenges.SetValue(valueN: false);
            IntVariable_Helpers.SetValue(__instance.persistValueLast, value);
            __instance.resetTimePassed.SetValue(0);
            __instance.allChallenges.ActivateRewards();
            __instance.activeChallenges.Activate();
            IntVariable_Helpers.SetValue(
                __instance.persistentResetCount, resetCount + BigDouble.One);
            __instance.SetPersistentResource();
            GameManager.CleanGame();
            return false;
        }
    }
}






