using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace OrbQoLMod.Patches
{
    // Tooltip nodes are cloned, assigned new text and aligned during Update.
    // That first alignment still uses the previous frame's preferred sizes:
    // the node list and its top box resize again on the next frame, visibly
    // moving a newly shown box into place. Finish the alignment after all
    // Update methods have populated the text and before Unity renders.
    [HarmonyPatch(typeof(UITooltipNodeList), nameof(UITooltipNodeList.Align))]
    internal static class UITooltipNodeList_Align
    {
        [HarmonyPostfix]
        private static void Postfix(UITooltipNodeList __instance)
        {
            if (__instance == null)
            {
                return;
            }

            UITooltipNodeList_AlignDriver driver = __instance.GetComponent<UITooltipNodeList_AlignDriver>();
            if (driver == null)
            {
                driver = __instance.gameObject.AddComponent<UITooltipNodeList_AlignDriver>();
            }
            driver.RequestAlign();
        }
    }

    internal sealed class UITooltipNodeList_AlignDriver : MonoBehaviour
    {
        private UITooltipNodeList list;
        private bool pending;

        private void Awake()
        {
            list = GetComponent<UITooltipNodeList>();
        }

        internal void RequestAlign()
        {
            pending = true;
            enabled = true;
        }

        private void LateUpdate()
        {
            if (!pending)
            {
                return;
            }
            pending = false;
            enabled = false;

            if (list == null)
            {
                return;
            }

            // Let TMP finish generating the new labels before rebuilding their
            // parent node list, so the very first rendered frame uses final sizes.
            TMP_Text[] labels = list.GetComponentsInChildren<TMP_Text>(false);
            for (int i = 0; i < labels.Length; i++)
            {
                TMP_Text label = labels[i];
                if (label != null && label.gameObject.activeInHierarchy)
                {
                    label.ForceMeshUpdate();
                }
            }
            LayoutRebuilder.ForceRebuildLayoutImmediate(list.transform as RectTransform);
        }
    }
}