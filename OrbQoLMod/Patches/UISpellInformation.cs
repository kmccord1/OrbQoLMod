using System.Runtime.CompilerServices;
using HarmonyLib;

namespace OrbQoLMod.Patches
{
    [HarmonyPatch(typeof(UISpellInformation), "QuickRender")]
    internal static class UISpellInformation_QuickRender
    {
        private sealed class Box
        {
            public int Version;
            public bool Initialized;
        }

        private static readonly ConditionalWeakTable<UISpellInformation, Box> Versions = new();

        [HarmonyPostfix]
        private static void Postfix(UISpellInformation __instance)
        {
            Spell spell = __instance.spell;
            if (spell == null || spell.IsEmpty())
            {
                return;
            }

            Box box = Versions.GetValue(__instance, static _ => new Box());
            int version = GlyphSO_Refresh.Version;
            if (!box.Initialized)
            {
                box.Initialized = true;
                box.Version = version;
                return;
            }

            if (box.Version == version)
            {
                return;
            }

            box.Version = version;
            if (__instance.augGlyphs != null)
            {
                __instance.augGlyphs.Setup(spell.GetAugmentGlyphs());
            }
            __instance.RenderLevelElements();
        }
    }
}
