using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using OrbQoLMod.Helpers;

namespace OrbQoLMod.Patches
{
    internal static class RaycastTarget_Helpers
    {
        private static bool NeedsPointerInput(GameObject go)
        {
            Component[] components = go.GetComponents<Component>();
            for (int i = 0; i < components.Length; i++)
            {
                Component component = components[i];
                if (component == null)
                {
                    continue;
                }

                // Only actual pointer/selection handlers need their own raycast target.
                // HoverTooltip, UIButtonSfx and UIRenderGroupElement are driven by an
                // ancestor handler (UIEventContainer/Button) rather than owning one.
                if (component is UnityEngine.EventSystems.IEventSystemHandler
                    || component is Selectable)
                {
                    return true;
                }
            }
            return false;
        }

        public static void Optimize(Graphic text)
        {
            if (text == null || !text.raycastTarget)
            {
                return;
            }

            GameObject go = text.gameObject;
            if (NeedsPointerInput(go))
            {
                return;
            }

            Transform parent = go.transform.parent;
            if (parent == null)
            {
                return;
            }

            Transform ancestor = parent;
            while (ancestor != null && !NeedsPointerInput(ancestor.gameObject))
            {
                ancestor = ancestor.parent;
            }

            if (ancestor != null)
            {
                Graphic handlerGraphic = ancestor.GetComponent<Graphic>();
                if (handlerGraphic == null || handlerGraphic is TMP_Text
                    || !handlerGraphic.raycastTarget || !handlerGraphic.enabled)
                {
                    return;
                }
            }

            text.raycastTarget = false;
        }
    }

    [HarmonyPatch(typeof(TextMeshProUGUI), "OnEnable")]
    internal static class TMP_Text_OnEnable
    {
        [HarmonyPostfix]
        private static void Postfix(TextMeshProUGUI __instance)
        {
            RaycastTarget_Helpers.Optimize(__instance);
        }
    }

    [HarmonyPatch(typeof(Graphic), "OnEnable")]
    internal static class Graphic_OnEnable
    {
        [HarmonyPostfix]
        private static void Postfix(Graphic __instance)
        {
            RaycastTarget_Helpers.Optimize(__instance);
        }
    }


    // Do not skip TextMeshProUGUI.InternalUpdate when m_havePropertiesChanged is false:
    // the original still compares lossyScale with m_previousLossyScaleY and updates the
    // mesh's SDF scale when the UI grows or shrinks. Suppressing that leaves text blurry
    // after a parent transform or UI scale change.
}
