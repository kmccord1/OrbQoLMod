using HarmonyLib;

namespace OrbQoLMod.Patches
{
    using BigDouble = BreakEternity.BigDouble;

    internal static class UINumberVariableAdjuster_Helpers
    {
        public static BigDouble GetMin(UINumberVariableAdjuster adjuster)
        {
            if (adjuster == null)
            {
                return BigDouble.Zero;
            }
            if (!adjuster.minVariable)
            {
                return UIValueSelectButton_Helpers.GetMin(adjuster.valueSelectButton);
            }
            return BigDoubleBridge.ToNew(adjuster.minVariableAdjust.Adjust(adjuster.minVariable));
        }

        public static BigDouble GetMax(UINumberVariableAdjuster adjuster)
        {
            if (adjuster == null)
            {
                return BigDouble.Zero;
            }
            if (!adjuster.maxVariable)
            {
                return UIValueSelectButton_Helpers.GetMax(adjuster.valueSelectButton);
            }
            return BigDoubleBridge.ToNew(adjuster.maxVariableAdjust.Adjust(adjuster.maxVariable));
        }

        public static BigDouble GetValue(UINumberVariableAdjuster adjuster)
        {
            return adjuster == null || adjuster.item == null
                ? BigDouble.Zero
                : BigDoubleBridge.ToNew(adjuster.item.value);
        }

        public static void SetValue(NumberVariable variable, BigDouble value)
        {
            if (variable == null)
            {
                return;
            }

            BigDouble baseValue = BigDoubleBridge.ToNew(variable.value.baseValue);
            variable.value.Add(ValueModifier.Raw(
                variable.GetGuid(), BigDoubleBridge.ToOld(value - baseValue)));
        }
    }

    [HarmonyPatch(typeof(UINumberVariableAdjuster), nameof(UINumberVariableAdjuster.PostSetup))]
    internal static class UINumberVariableAdjuster_PostSetup
    {
        [HarmonyPostfix]
        private static void Postfix(UINumberVariableAdjuster __instance)
        {
            UIValueSelectButton button = __instance.valueSelectButton;
            if (button == null)
            {
                return;
            }

            UIValueSelectButton_Helpers.SetBigOnChange(button, value =>
                UINumberVariableAdjuster_Helpers.SetValue(__instance.item, value));
        }
    }

    [HarmonyPatch(typeof(UINumberVariableAdjuster), nameof(UINumberVariableAdjuster.RenderContent))]
    internal static class UINumberVariableAdjuster_RenderContent
    {
        [HarmonyPostfix]
        private static void Postfix(UINumberVariableAdjuster __instance)
        {
            UIValueSelectButton button = __instance.valueSelectButton;
            if (button == null)
            {
                return;
            }

            UIValueSelectButton_Helpers.SetClamp(
                button,
                UINumberVariableAdjuster_Helpers.GetMin(__instance),
                UINumberVariableAdjuster_Helpers.GetMax(__instance));
            UIValueSelectButton_Helpers.SetValue(
                button, UINumberVariableAdjuster_Helpers.GetValue(__instance));
        }
    }
}
