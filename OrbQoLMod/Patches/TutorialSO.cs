using System.Collections.Generic;
using HarmonyLib;

namespace OrbQoLMod.Patches
{
    [HarmonyPatch(typeof(TutorialSO), nameof(TutorialSO.HasActiveTutorial))]
    internal static class TutorialSO_HasActiveTutorial
    {
        [HarmonyPrefix]
        private static bool Prefix(IHasTutorial container, ref bool __result)
        {
            if (container == null)
            {
                return true;
            }

            List<TutorialSO> tutorials = container.GetTutorials();
            if (tutorials == null)
            {
                return true;
            }

            for (int i = 0; i < tutorials.Count; i++)
            {
                TutorialSO tutorial = tutorials[i];
                if (tutorial != null && tutorial.IsActive())
                {
                    __result = true;
                    return false;
                }
            }

            __result = false;
            return false;
        }
    }

    [HarmonyPatch(typeof(ViewSO), "InternalHasActiveTutorial")]
    internal static class ViewSO_InternalHasActiveTutorial
    {
        [HarmonyPrefix]
        private static bool Prefix(ViewSO __instance, ref bool __result)
        {
            if (TutorialSO.HasActiveTutorial(__instance)
                || (__instance.discoveryTree != null && __instance.discoveryTree.HasImmediateRequiredDiscover()))
            {
                __result = true;
                return false;
            }

            ViewListVariable subViews = __instance.subViews;
            if (subViews != null)
            {
                List<ViewSO> views = subViews.value;
                if (views != null)
                {
                    for (int i = 0; i < views.Count; i++)
                    {
                        ViewSO view = views[i];
                        if (view != null && view.IsAvailable() && view.HasActiveTutorial())
                        {
                            __result = true;
                            return false;
                        }
                    }
                }
            }

            __result = false;
            return false;
        }
    }
}
