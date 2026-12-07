using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Stacked;

namespace OrbQoLMod.Patches
{
    using BigDouble = BreakEternity.BigDouble;

    internal static class SaveStateManager_QueueSidecar
    {
        private static readonly Dictionary<ActionableListVariable, Dictionary<Guid, BigDouble>>
            Pending = new();

        public static void WriteSaveInfo(SaveStateManager.SaveInfo info)
        {
            if (info?.savedData == null)
            {
                return;
            }

            foreach (JsonSaveData saved in info.savedData)
            {
                if (!(IdScriptableObject.GetInstance(saved.guidContainer)
                    is ActionableListVariable list)
                    || !(saved.obj?["stack"]?["list"] is JArray entries))
                {
                    continue;
                }

                bool changed = false;
                foreach (JToken token in entries)
                {
                    if (!Guid.TryParse(token["idRef"]?["idStr"]?.ToString(), out Guid id))
                    {
                        continue;
                    }
                    IActionable item = list.itemStack.GetItems()
                        .FirstOrDefault(candidate => candidate != null && candidate.GetGuid() == id);
                    if (item == null)
                    {
                        continue;
                    }
                    BigDouble quantity = QueueStack_Helpers
                        .GetEntryQuantity(list.itemStack, item);
                    if (quantity > int.MaxValue)
                    {
                        token["q"] = quantity.ToString();
                        changed = true;
                    }
                }
                if (changed)
                {
                    saved.data = saved.obj.ToString(Formatting.None);
                }
            }
        }

        public static void PrepareLoad(SaveStateManager manager)
        {
            Pending.Clear();
            if (manager?.saveInfo?.savedData == null)
            {
                return;
            }

            foreach (JsonSaveData saved in manager.saveInfo.savedData)
            {
                if (!(IdScriptableObject.GetInstance(saved.guidContainer)
                    is ActionableListVariable list)
                    || !(saved.obj?["stack"]?["list"] is JArray entries))
                {
                    continue;
                }

                Dictionary<Guid, BigDouble> quantities =
                    new Dictionary<Guid, BigDouble>();
                foreach (JToken token in entries)
                {
                    Guid id = Guid.Parse(token["idRef"]?["idStr"]?.ToString());
                    string raw = token["q"]?.ToString();
                    if (string.IsNullOrEmpty(raw))
                    {
                        continue;
                    }
                    BigDouble quantity = BigDouble.Parse(raw);
                    token["q"] = quantity.ToInt();
                    if (quantity > int.MaxValue)
                    {
                        quantities[id] = quantity;
                    }
                }

                if (quantities.Count > 0)
                {
                    Pending[list] = quantities;
                    saved.data = saved.obj.ToString(Formatting.None);
                }
            }
        }

        public static void ApplyLoad(SaveStateManager manager)
        {
            foreach (KeyValuePair<ActionableListVariable, Dictionary<Guid, BigDouble>> pair
                in Pending)
            {
                foreach (KeyValuePair<Guid, BigDouble> quantity in pair.Value)
                {
                    IActionable item = pair.Key.itemStack.GetItems()
                        .FirstOrDefault(candidate => candidate != null
                            && candidate.GetGuid() == quantity.Key);
                    StackedIdEntry<IActionable> entry = item == null
                        ? null
                        : pair.Key.itemStack.GetEntry(item) as StackedIdEntry<IActionable>;
                    if (entry != null)
                    {
                        QueueStack_Helpers.SetEntryQuantity(entry, quantity.Value);
                    }
                }
                QueueStack_Helpers.RecalculateTotal(pair.Key.itemStack);
            }
            Pending.Clear();
        }
    }

    [HarmonyPatch(typeof(SaveStateManager.SaveInfo), nameof(SaveStateManager.SaveInfo.Compress))]
    internal static class SaveStateManager_SaveInfo_Compress
    {
        [HarmonyPrefix]
        private static void Prefix(SaveStateManager.SaveInfo __instance)
        {
            SaveStateManager_QueueSidecar.WriteSaveInfo(__instance);
        }
    }

    [HarmonyPatch(typeof(SaveStateManager), nameof(SaveStateManager.ImplementLoadedJson))]
    internal static class SaveStateManager_ImplementLoadedJson
    {
        [HarmonyPrefix]
        private static void Prefix(SaveStateManager __instance)
        {
            SaveStateManager_QueueSidecar.PrepareLoad(__instance);
        }

        [HarmonyPostfix]
        private static void Postfix(SaveStateManager __instance)
        {
            SaveStateManager_QueueSidecar.ApplyLoad(__instance);
        }
    }
}
