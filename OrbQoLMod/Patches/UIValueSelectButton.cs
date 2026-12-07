using System;
using System.Runtime.CompilerServices;
using HarmonyLib;
using OrbQoLMod.Helpers;

namespace OrbQoLMod.Patches
{
    using BigDouble = BreakEternity.BigDouble;

    internal static class UIValueSelectButton_Helpers
    {
        internal sealed class Box
        {
            public BigDouble Value;
            public BigDouble Min;
            public BigDouble Max;
            public Action<int> IntOnChange;
            public Action<BigDouble> BigOnChange;
            public int MirrorValue;
            public int MirrorMin;
            public int MirrorMax;
        }

        private static readonly ConditionalWeakTable<UIValueSelectButton, Box> Boxes = new();

        private static Box GetBox(UIValueSelectButton button)
        {
            Box box = Boxes.GetValue(button, static b => new Box
            {
                Value = b.value,
                Min = b.minValue,
                Max = b.maxValue,
                MirrorValue = b.value,
                MirrorMin = b.minValue,
                MirrorMax = b.maxValue
            });

            if (button.value != box.MirrorValue)
            {
                box.Value = button.value;
                box.MirrorValue = button.value;
            }
            if (button.minValue != box.MirrorMin)
            {
                box.Min = button.minValue;
                box.MirrorMin = button.minValue;
            }
            if (button.maxValue != box.MirrorMax)
            {
                box.Max = button.maxValue;
                box.MirrorMax = button.maxValue;
            }
            return box;
        }

        public static BigDouble GetValue(UIValueSelectButton button)
        {
            return button == null ? BigDouble.Zero : GetBox(button).Value;
        }

        public static BigDouble GetMin(UIValueSelectButton button)
        {
            return button == null ? BigDouble.Zero : GetBox(button).Min;
        }

        public static BigDouble GetMax(UIValueSelectButton button)
        {
            return button == null ? BigDouble.Zero : GetBox(button).Max;
        }

        public static void SetValue(UIValueSelectButton button, BigDouble value)
        {
            if (button == null)
            {
                return;
            }
            Box box = GetBox(button);
            box.Value = Sanitize(value);
            button.value = box.Value.ToInt();
            box.MirrorValue = button.value;
        }

        public static void SetClamp(UIValueSelectButton button, BigDouble min, BigDouble max)
        {
            if (button == null)
            {
                return;
            }
            Box box = GetBox(button);
            box.Min = Sanitize(min);
            box.Max = BigDouble.Max(box.Min, Sanitize(max));
            button.minValue = box.Min.ToInt();
            button.maxValue = box.Max.ToInt();
            box.MirrorMin = button.minValue;
            box.MirrorMax = button.maxValue;
        }

        public static void SetIntOnChange(UIValueSelectButton button, Action<int> onChange)
        {
            if (button != null)
            {
                GetBox(button).IntOnChange = onChange;
            }
        }

        public static void SetBigOnChange(UIValueSelectButton button, Action<BigDouble> onChange)
        {
            if (button != null)
            {
                GetBox(button).BigOnChange = onChange;
            }
        }

        public static void Render(UIValueSelectButton button)
        {
            Box box = GetBox(button);
            if (button.textElement != null)
            {
                string text = (button.textPrefix ?? string.Empty) + " "
                    + Utils.BeautifyNumber(BigDoubleBridge.ToOld(box.Value));
                if (button.showMax)
                {
                    text += "<space=0.1em>/<space=0.1em>"
                        + Utils.BeautifyNumber(BigDoubleBridge.ToOld(box.Max));
                }
                button.textElement.text = text;
            }
            if (button.decrementButton != null)
            {
                button.decrementButton.interactable = !button.disabled && box.Value > box.Min;
            }
            if (button.incrementButton != null)
            {
                button.incrementButton.interactable = !button.disabled && box.Value < box.Max;
            }
        }

        public static void Decrement(UIValueSelectButton button)
        {
            Box box = GetBox(button);
            int selection = MultiBuy_Helpers.Selection;
            BigDouble next = selection >= MultiBuy_Helpers.MaxOption
                ? box.Min
                : BigDouble.Max(box.Value - GetChange(button, box), box.Min);
            SetValue(button, next);
            Notify(button, box);
            Flash(button);
        }

        public static void Increment(UIValueSelectButton button)
        {
            Box box = GetBox(button);
            int selection = MultiBuy_Helpers.Selection;
            BigDouble next = selection >= MultiBuy_Helpers.MaxOption
                ? box.Max
                : BigDouble.Min(box.Value + GetChange(button, box), box.Max);
            SetValue(button, next);
            Notify(button, box);
            Flash(button);
        }

        public static BigDouble GetChangeBig(UIValueSelectButton button)
        {
            return GetChange(button, GetBox(button));
        }

        private static BigDouble GetChange(UIValueSelectButton button, Box box)
        {
            if (!button.useMultiBuy)
            {
                return BigDouble.One;
            }

            int selection = MultiBuy_Helpers.Selection;
            if (selection <= 1)
            {
                return BigDouble.One;
            }
            if (selection >= MultiBuy_Helpers.MaxOption)
            {
                return BigDouble.Max(box.Max - box.Min, BigDouble.One);
            }

            BigDouble step = (box.Max * selection / 100.0).ceil();
            return BigDouble.Max(step, BigDouble.One);
        }

        private static void Notify(UIValueSelectButton button, Box box)
        {
            if (box.BigOnChange != null)
            {
                box.BigOnChange(box.Value);
                return;
            }
            box.IntOnChange?.Invoke(box.Value.ToInt());
        }

        private static void Flash(UIValueSelectButton button)
        {
            if (button.imageEffects != null)
            {
                button.imageEffects.FlashOnce(0.2f);
            }
        }

        private static BigDouble Sanitize(BigDouble value)
        {
            if (BigDouble.IsNaN(value) || value < 0)
            {
                return BigDouble.Zero;
            }
            return value;
        }
    }

    [HarmonyPatch(typeof(UIValueSelectButton), nameof(UIValueSelectButton.Render))]
    internal static class UIValueSelectButton_Render
    {
        [HarmonyPrefix]
        private static bool Prefix(UIValueSelectButton __instance)
        {
            UIValueSelectButton_Helpers.Render(__instance);
            return false;
        }
    }

    [HarmonyPatch(typeof(UIValueSelectButton), "Decrement")]
    internal static class UIValueSelectButton_Decrement
    {
        [HarmonyPrefix]
        private static bool Prefix(UIValueSelectButton __instance)
        {
            UIValueSelectButton_Helpers.Decrement(__instance);
            return false;
        }
    }

    [HarmonyPatch(typeof(UIValueSelectButton), "Increment")]
    internal static class UIValueSelectButton_Increment
    {
        [HarmonyPrefix]
        private static bool Prefix(UIValueSelectButton __instance)
        {
            UIValueSelectButton_Helpers.Increment(__instance);
            return false;
        }
    }

    [HarmonyPatch(typeof(UIValueSelectButton), nameof(UIValueSelectButton.SetValue))]
    internal static class UIValueSelectButton_SetValue
    {
        [HarmonyPostfix]
        private static void Postfix(UIValueSelectButton __instance)
        {
            UIValueSelectButton_Helpers.GetValue(__instance);
        }
    }

    [HarmonyPatch(typeof(UIValueSelectButton), nameof(UIValueSelectButton.SetClamp))]
    internal static class UIValueSelectButton_SetClamp
    {
        [HarmonyPostfix]
        private static void Postfix(UIValueSelectButton __instance)
        {
            UIValueSelectButton_Helpers.GetValue(__instance);
        }
    }

    [HarmonyPatch(typeof(UIValueSelectButton), "GetChange")]
    internal static class UIValueSelectButton_GetChange
    {
        [HarmonyPrefix]
        private static bool Prefix(UIValueSelectButton __instance, ref int __result)
        {
            __result = UIValueSelectButton_Helpers.GetChangeBig(__instance).ToInt();
            return false;
        }
    }

    [HarmonyPatch(typeof(UIValueSelectButton), nameof(UIValueSelectButton.SetOnChange))]
    internal static class UIValueSelectButton_SetOnChange
    {
        [HarmonyPostfix]
        private static void Postfix(UIValueSelectButton __instance, Action<int> onChangeN)
        {
            UIValueSelectButton_Helpers.SetIntOnChange(__instance, onChangeN);
        }
    }
}
