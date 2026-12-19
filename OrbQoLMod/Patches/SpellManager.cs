using HarmonyLib;
using System.Collections.Generic;
using System.Diagnostics;

namespace OrbQoLMod.Patches
{
    // fix level all button causing large freeze and/or crash
    [HarmonyPatch(typeof(SpellManager), "TryLevelAllSpells", [])]
    public static class SpellManager_TryLevelAllSpells
    {
        [HarmonyPrefix]
        public static bool Prefix(SpellManager __instance)
        {
            bool leveled = false;
            Stopwatch sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds <= 250)
            {
                foreach (SpellRecipeSO spellRecipeSO in __instance.availableSpellRecipes)
                {
                    if (!spellRecipeSO.IsDiscovered() || !spellRecipeSO.CanLevel())
                    {
                        continue;
                    }
                    ResourceCostList levelCost = spellRecipeSO.GetLevelCost();
                    if (!levelCost.HasEnough())
                    {
                        continue;
                    }
                    levelCost.PerformCost();
                    spellRecipeSO.PurchaseLevel();
                    leveled = true;
                }
            }
            if (leveled)
            {
                GlobalVariables.GetLevelPurchaseSfx().Play();
            }
            return false;
        }
    }

    [HarmonyPatch(typeof(SpellManager), "CheckExceededBandwidth")]
    internal static class SpellManager_CheckExceededBandwidth
    {
        [HarmonyPrefix]
        private static bool Prefix(SpellManager __instance)
        {
            bool flag = false;
            List<ResourceSO> weights = __instance.spellWeightVariables.ToList();
            for (int i = 0; i < weights.Count; i++)
            {
                if (weights[i].UsageExceedsMaximum())
                {
                    flag = true;
                    break;
                }
            }
            if (!__instance.overEncumbered & flag)
            {
                __instance.ApplyOverEncumbrance();
            }
            else if (__instance.overEncumbered && !flag)
            {
                __instance.RemoveOverEncumbrance();
            }
            return false;
        }
    }
}
