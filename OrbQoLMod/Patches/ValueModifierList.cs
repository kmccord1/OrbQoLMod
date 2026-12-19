using System.Collections.Generic;
using System.Runtime.Serialization;
using HarmonyLib;

namespace OrbQoLMod.Patches
{
    internal static class ValueModifierList_Helpers
    {
        public static ValueModifierList CreateOwned(List<ValueModifier> modifiers, List<ValueModifier> exponents)
        {
            ValueModifierList result = (ValueModifierList)FormatterServices.GetUninitializedObject(typeof(ValueModifierList));
            result.modifiers = modifiers;
            result.exponents = exponents;
            return result;
        }
    }

    [HarmonyPatch(typeof(ValueModifierList), nameof(ValueModifierList.MultiplyScalar))]
    internal static class ValueModifierList_MultiplyScalar
    {
        [HarmonyPrefix]
        private static bool Prefix(ValueModifierList __instance, global::BigDouble scalar, ref ValueModifierList __result)
        {
            List<ValueModifier> mods = __instance.modifiers;
            List<ValueModifier> exps = __instance.exponents;
            List<ValueModifier> newMods = new List<ValueModifier>(mods.Count);
            for (int i = 0; i < mods.Count; i++)
            {
                newMods.Add(mods[i].MultiplyScalar(scalar));
            }
            List<ValueModifier> newExps = new List<ValueModifier>(exps.Count);
            for (int i = 0; i < exps.Count; i++)
            {
                newExps.Add(exps[i].MultiplyScalar(scalar));
            }
            __result = ValueModifierList_Helpers.CreateOwned(newMods, newExps);
            return false;
        }
    }

    [HarmonyPatch(typeof(ValueModifierList), nameof(ValueModifierList.MultiplyScalarExpBonus))]
    internal static class ValueModifierList_MultiplyScalarExpBonus
    {
        [HarmonyPrefix]
        private static bool Prefix(ValueModifierList __instance, global::BigDouble scalar, global::BigDouble expBonus, ref ValueModifierList __result)
        {
            List<ValueModifier> mods = __instance.modifiers;
            List<ValueModifier> exps = __instance.exponents;
            List<ValueModifier> newMods = new List<ValueModifier>(mods.Count);
            for (int i = 0; i < mods.Count; i++)
            {
                newMods.Add(mods[i].MultiplyScalar(scalar));
            }
            global::BigDouble exponentScalar = scalar + expBonus;
            List<ValueModifier> newExps = new List<ValueModifier>(exps.Count);
            for (int i = 0; i < exps.Count; i++)
            {
                newExps.Add(exps[i].MultiplyScalar(exponentScalar));
            }
            __result = ValueModifierList_Helpers.CreateOwned(newMods, newExps);
            return false;
        }
    }

    [HarmonyPatch(typeof(ValueModifierList), nameof(ValueModifierList.MultiplyScalarModOnly))]
    internal static class ValueModifierList_MultiplyScalarModOnly
    {
        [HarmonyPrefix]
        private static bool Prefix(ValueModifierList __instance, global::BigDouble scalar, ref ValueModifierList __result)
        {
            List<ValueModifier> mods = __instance.modifiers;
            List<ValueModifier> newMods = new List<ValueModifier>(mods.Count);
            for (int i = 0; i < mods.Count; i++)
            {
                newMods.Add(mods[i].MultiplyScalar(scalar));
            }
            __result = ValueModifierList_Helpers.CreateOwned(newMods, new List<ValueModifier>(__instance.exponents));
            return false;
        }
    }

    [HarmonyPatch(typeof(ValueModifierList), nameof(ValueModifierList.MultiplyScalarExpOnly))]
    internal static class ValueModifierList_MultiplyScalarExpOnly
    {
        [HarmonyPrefix]
        private static bool Prefix(ValueModifierList __instance, global::BigDouble scalar, ref ValueModifierList __result)
        {
            List<ValueModifier> exps = __instance.exponents;
            List<ValueModifier> newExps = new List<ValueModifier>(exps.Count);
            for (int i = 0; i < exps.Count; i++)
            {
                newExps.Add(exps[i].MultiplyScalar(scalar));
            }
            __result = ValueModifierList_Helpers.CreateOwned(new List<ValueModifier>(__instance.modifiers), newExps);
            return false;
        }
    }
}
