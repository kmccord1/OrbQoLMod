using HarmonyLib;

namespace OrbQoLMod.Patches
{
    using BigDouble = BreakEternity.BigDouble;

    internal static class ActionManager_Helpers
    {
        public static void LoadActionBig(IActionable actionable, BigDouble times)
        {
            if (ActionManager.instance == null || actionable == null || times <= 0)
            {
                return;
            }
            ActionableListVariable_Helpers.LoadActionable(
                ActionManager.instance.actionableItems, actionable, times);
        }

        public static void UnloadActionBig(IActionable actionable, BigDouble times)
        {
            if (ActionManager.instance == null || actionable == null || times <= 0)
            {
                return;
            }
            ActionableListVariable_Helpers.UnloadActionable(
                ActionManager.instance.actionableItems, actionable, times);
        }

        public static BigDouble GetRemainingRoomBig()
        {
            return ActionManager.instance == null
                ? BigDouble.Zero
                : ActionableListVariable_Helpers.GetRemainingRoom(
                    ActionManager.instance.actionableItems);
        }

        public static bool HasRoomBig()
        {
            return ActionManager.instance != null
                && ActionableListVariable_Helpers.GetRemainingRoom(
                    ActionManager.instance.actionableItems) > 0;
        }
    }

    [HarmonyPatch(typeof(ActionManager), nameof(ActionManager.LoadAction))]
    internal static class ActionManager_LoadAction
    {
        [HarmonyPrefix]
        private static bool Prefix(IActionable actionable, int times)
        {
            ActionManager_Helpers.LoadActionBig(actionable, times);
            return false;
        }
    }

    [HarmonyPatch(typeof(ActionManager), nameof(ActionManager.UnloadAction))]
    internal static class ActionManager_UnloadAction
    {
        [HarmonyPrefix]
        private static bool Prefix(IActionable actionable, int times)
        {
            ActionManager_Helpers.UnloadActionBig(actionable, times);
            return false;
        }
    }

    [HarmonyPatch(typeof(ActionManager), nameof(ActionManager.GetRemainingRoom))]
    internal static class ActionManager_GetRemainingRoom
    {
        [HarmonyPrefix]
        private static bool Prefix(ref int __result)
        {
            __result = ActionManager_Helpers.GetRemainingRoomBig().ToInt();
            return false;
        }
    }

    [HarmonyPatch(typeof(ActionManager), nameof(ActionManager.HasRoom))]
    internal static class ActionManager_HasRoom
    {
        [HarmonyPrefix]
        private static bool Prefix(ref bool __result)
        {
            __result = ActionManager_Helpers.HasRoomBig();
            return false;
        }
    }

    [HarmonyPatch(typeof(ActionManager), nameof(ActionManager.CanLoadAction))]
    internal static class ActionManager_CanLoadAction
    {
        [HarmonyPrefix]
        private static bool Prefix(IActionable actionable, ref bool __result)
        {
            __result = ActionManager_Helpers.HasRoomBig();
            return false;
        }
    }
}
