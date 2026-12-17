using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Stacked;

using OrbQoLMod.Helpers;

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

    internal static class SaveStateManager_HarvestSidecar
    {
        private static readonly Dictionary<HarvestActionInstanceListVariable, List<BigDouble>>
            Pending = new();

        private static List<HarvestActionInstance> Items(
            HarvestActionInstanceListVariable list)
        {
            List<HarvestActionInstance> items = new List<HarvestActionInstance>();
            using IEnumerator<HarvestActionInstance> enumerator = list.GetEnumerator();
            while (enumerator.MoveNext())
            {
                items.Add(enumerator.Current);
            }
            return items;
        }

        public static void WriteSaveInfo(SaveStateManager.SaveInfo info)
        {
            if (info?.savedData == null)
            {
                return;
            }

            foreach (JsonSaveData saved in info.savedData)
            {
                if (!(IdScriptableObject.GetInstance(saved.guidContainer)
                    is HarvestActionInstanceListVariable list)
                    || !(saved.obj?["value"] is JArray entries))
                {
                    continue;
                }

                List<HarvestActionInstance> items = Items(list);
                bool changed = false;
                for (int i = 0; i < entries.Count && i < items.Count; i++)
                {
                    BigDouble quantity = HarvestActionInstance_Helpers.Get(items[i]);
                    if (quantity > int.MaxValue)
                    {
                        entries[i]["instances"] = quantity.ToString();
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
                    is HarvestActionInstanceListVariable list)
                    || !(saved.obj?["value"] is JArray entries))
                {
                    continue;
                }

                List<BigDouble> quantities = new List<BigDouble>(entries.Count);
                bool restored = false;
                foreach (JToken token in entries)
                {
                    string raw = token["instances"]?.ToString();
                    BigDouble quantity = BigDouble.Zero;
                    bool parsed = false;
                    if (!string.IsNullOrEmpty(raw))
                    {
                        try
                        {
                            quantity = BigDouble.Parse(raw);
                            parsed = true;
                        }
                        catch
                        {
                            parsed = false;
                        }
                    }

                    if (parsed)
                    {
                        quantities.Add(quantity);
                        token["instances"] = quantity.ToInt();
                        restored = true;
                    }
                    else
                    {
                        quantities.Add(BigDouble.Zero);
                    }
                }

                if (restored)
                {
                    Pending[list] = quantities;
                    saved.data = saved.obj.ToString(Formatting.None);
                }
            }
        }

        public static void ApplyLoad(SaveStateManager manager)
        {
            foreach (KeyValuePair<HarvestActionInstanceListVariable, List<BigDouble>> pair
                in Pending)
            {
                List<HarvestActionInstance> items = Items(pair.Key);
                int count = Math.Min(items.Count, pair.Value.Count);
                for (int i = 0; i < count; i++)
                {
                    if (pair.Value[i] > 0)
                    {
                        HarvestActionInstance_Helpers.Set(items[i], pair.Value[i]);
                    }
                }
            }
            Pending.Clear();
        }
    }

    internal static class SaveStateManager_GlyphSidecar
    {
        private static readonly Dictionary<GlyphListVariable, Dictionary<Guid, BigDouble>>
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
                    is GlyphListVariable list)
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
                    GlyphSO glyph = list.itemStack.GetItems()
                        .FirstOrDefault(candidate => candidate != null
                            && candidate.GetGuid() == id);
                    if (glyph == null)
                    {
                        continue;
                    }
                    BigDouble quantity = GlyphStack_Helpers.GetEntryQuantity(
                        list.itemStack.GetEntry(glyph) as StackedIdEntry<GlyphSO>);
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
                    is GlyphListVariable list)
                    || !(saved.obj?["stack"]?["list"] is JArray entries))
                {
                    continue;
                }

                Dictionary<Guid, BigDouble> quantities = new();
                foreach (JToken token in entries)
                {
                    string raw = token["q"]?.ToString();
                    if (string.IsNullOrEmpty(raw)
                        || !Guid.TryParse(token["idRef"]?["idStr"]?.ToString(), out Guid id))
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
            foreach (KeyValuePair<GlyphListVariable, Dictionary<Guid, BigDouble>> pair
                in Pending)
            {
                foreach (KeyValuePair<Guid, BigDouble> quantity in pair.Value)
                {
                    GlyphSO glyph = pair.Key.itemStack.GetItems()
                        .FirstOrDefault(candidate => candidate != null
                            && candidate.GetGuid() == quantity.Key);
                    StackedIdEntry<GlyphSO> entry = glyph == null
                        ? null
                        : pair.Key.itemStack.GetEntry(glyph) as StackedIdEntry<GlyphSO>;
                    if (entry != null)
                    {
                        GlyphStack_Helpers.SetEntryQuantity(entry, quantity.Value);
                    }
                }
                GlyphStack_Helpers.RecalculateTotal(pair.Key.itemStack);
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
            SaveStateManager_StackSidecar.WriteSaveInfo(__instance);
            SaveStateManager_GlyphSidecar.WriteSaveInfo(__instance);
            SaveStateManager_QueueSidecar.WriteSaveInfo(__instance);
            SaveStateManager_HarvestSidecar.WriteSaveInfo(__instance);
        }
    }

    [HarmonyPatch(typeof(SaveStateManager), nameof(SaveStateManager.ImplementLoadedJson))]
    internal static class SaveStateManager_ImplementLoadedJson
    {
        [HarmonyPrefix]
        private static void Prefix(SaveStateManager __instance)
        {
            SaveStateManager_StackSidecar.PrepareLoad(__instance);
            SaveStateManager_GlyphSidecar.PrepareLoad(__instance);
            SaveStateManager_QueueSidecar.PrepareLoad(__instance);
            SaveStateManager_HarvestSidecar.PrepareLoad(__instance);
        }

        [HarmonyPostfix]
        private static void Postfix(SaveStateManager __instance)
        {
            SaveStateManager_StackSidecar.ApplyLoad(__instance);
            SaveStateManager_GlyphSidecar.ApplyLoad(__instance);
            SaveStateManager_QueueSidecar.ApplyLoad(__instance);
            SaveStateManager_HarvestSidecar.ApplyLoad(__instance);
        }
    }

    internal static class SaveStateManager_StackSidecar
    {
        private sealed class RecordAccess
        {
            public FieldInfo Field;
            public MethodInfo GetItems;
            public MethodInfo GetEntry;
            public MethodInfo GetGuid;
        }

        private static readonly Dictionary<Type, RecordAccess> Records = new();
        private static readonly Dictionary<Type, MethodInfo> Guids = new();
        private static readonly Dictionary<object, Dictionary<Guid, BigDouble>> Pending = new();

        private static RecordAccess GetAccess(Type listType)
        {
            if (Records.TryGetValue(listType, out RecordAccess access))
            {
                return access;
            }

            FieldInfo field = null;
            for (Type current = listType; current != null && field == null; current = current.BaseType)
            {
                field = current.GetField(
                    "itemStack", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            }
            if (field == null)
            {
                access = null;
            }
            else
            {
                Type recordType = field.FieldType;
                Type itemType = recordType.GetGenericArguments()[0];
                access = new RecordAccess
                {
                    Field = field,
                    GetItems = recordType.GetMethod("GetItems", BindingFlags.Instance | BindingFlags.Public),
                    GetEntry = recordType.GetMethod(
                        "GetEntry",
                        BindingFlags.Instance | BindingFlags.Public,
                        null,
                        new[] { itemType },
                        null),
                    GetGuid = itemType.GetMethod("GetGuid", BindingFlags.Instance | BindingFlags.Public)
                };
            }
            Records[listType] = access;
            return access;
        }

        private static object GetRecord(object list)
        {
            RecordAccess access = GetAccess(list.GetType());
            return access?.Field?.GetValue(list);
        }

        private static IEnumerable<object> GetItems(object record, RecordAccess access)
        {
            if (record == null || access?.GetItems == null)
            {
                yield break;
            }

            if (access.GetItems.Invoke(record, null) is IEnumerable items)
            {
                foreach (object item in items)
                {
                    yield return item;
                }
            }
        }

        private static object FindItem(object record, RecordAccess access, Guid id)
        {
            foreach (object item in GetItems(record, access))
            {
                if (item == null)
                {
                    continue;
                }
                MethodInfo guid = Guids.TryGetValue(item.GetType(), out MethodInfo cached)
                    ? cached
                    : Guids[item.GetType()] = access.GetGuid;
                if (guid != null && guid.Invoke(item, null) is Guid itemGuid && itemGuid == id)
                {
                    return item;
                }
            }
            return null;
        }

        public static void WriteSaveInfo(SaveStateManager.SaveInfo info)
        {
            if (info?.savedData == null)
            {
                return;
            }

            foreach (JsonSaveData saved in info.savedData)
            {
                object list = IdScriptableObject.GetInstance(saved.guidContainer);
                JArray entries = saved.obj?["stack"]?["list"] as JArray;
                if (list == null || entries == null)
                {
                    continue;
                }

                RecordAccess access = GetAccess(list.GetType());
                object record = access?.Field?.GetValue(list);
                if (record == null || access.GetEntry == null)
                {
                    continue;
                }

                bool changed = false;
                foreach (JToken token in entries)
                {
                    string rawId = token["idRef"]?["idStr"]?.ToString();
                    if (!Guid.TryParse(rawId, out Guid id))
                    {
                        continue;
                    }
                    object item = FindItem(record, access, id);
                    object entry = item == null ? null : access.GetEntry.Invoke(record, new[] { item });
                    BigDouble quantity = StackSidecar_Helpers.GetEntryQuantity(entry);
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
                object list = IdScriptableObject.GetInstance(saved.guidContainer);
                JArray entries = saved.obj?["stack"]?["list"] as JArray;
                if (list == null || entries == null)
                {
                    continue;
                }

                Dictionary<Guid, BigDouble> quantities = new();
                foreach (JToken token in entries)
                {
                    string raw = token["q"]?.ToString();
                    if (string.IsNullOrEmpty(raw)
                        || !Guid.TryParse(token["idRef"]?["idStr"]?.ToString(), out Guid id))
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
            foreach (KeyValuePair<object, Dictionary<Guid, BigDouble>> pair in Pending)
            {
                RecordAccess access = GetAccess(pair.Key.GetType());
                object record = access?.Field?.GetValue(pair.Key);
                if (record == null || access?.GetEntry == null)
                {
                    continue;
                }

                foreach (KeyValuePair<Guid, BigDouble> quantity in pair.Value)
                {
                    object item = FindItem(record, access, quantity.Key);
                    if (item == null)
                    {
                        continue;
                    }
                    object entry = access.GetEntry.Invoke(record, new[] { item });
                    StackSidecar_Helpers.SetEntryQuantity(entry, quantity.Value);
                }
                StackSidecar_Helpers.SetTotal(record, StackSidecar_Helpers.GetTotal(record));
            }
            Pending.Clear();
        }
    }
    internal static class SaveStateManager_Safety
    {
        public static void SaveFailed(string context, Exception exception)
        {
            string message = $"[SafeSave] Save failed during {context}; the save was aborted "
                + $"and no file was written. Error: {exception}";
            ModLogger.Warn(message);
        }

        public static void LoadFailed(string context, Exception exception)
        {
            string message = $"[SafeLoad] Save load failed during {context}; aborting the "
                + $"application to avoid corrupting the save. Error: {exception}";
            ModLogger.Error(message);

            try
            {
                System.Diagnostics.Process.GetCurrentProcess().Kill();
            }
            catch
            {
                UnityEngine.Application.Quit();
            }
        }

        public static void ValidateLoadedSave(string context, SaveStateManager manager)
        {
            if (manager != null && manager.isSaveFileFound && !manager.isValidSaveFound)
            {
                LoadFailed(context, new Exception(
                    "save file was found but could not be validated"));
            }
        }
    }

    [HarmonyPatch(typeof(SaveStateManager), nameof(SaveStateManager.SaveGameState))]
    internal static class SaveStateManager_SafeSaveGameState
    {
        [HarmonyFinalizer]
        private static Exception Finalizer(Exception __exception)
        {
            if (__exception != null)
            {
                SaveStateManager_Safety.SaveFailed("SaveGameState", __exception);
            }
            return null;
        }
    }

    [HarmonyPatch(typeof(SaveStateManager), nameof(SaveStateManager.SaveGameStateAs))]
    internal static class SaveStateManager_SafeSaveGameStateAs
    {
        [HarmonyFinalizer]
        private static Exception Finalizer(Exception __exception)
        {
            if (__exception != null)
            {
                SaveStateManager_Safety.SaveFailed("SaveGameStateAs", __exception);
            }
            return null;
        }
    }

    [HarmonyPatch(typeof(SaveStateManager), nameof(SaveStateManager.SaveToFile), new[] { typeof(int) })]
    internal static class SaveStateManager_SafeSaveToFile
    {
        [HarmonyFinalizer]
        private static Exception Finalizer(Exception __exception)
        {
            if (__exception != null)
            {
                SaveStateManager_Safety.SaveFailed("SaveToFile", __exception);
            }
            return null;
        }
    }

    [HarmonyPatch(typeof(SaveStateManager), nameof(SaveStateManager.SaveToFile), new[] { typeof(int), typeof(string) })]
    internal static class SaveStateManager_SafeSaveToFileData
    {
        [HarmonyFinalizer]
        private static Exception Finalizer(Exception __exception)
        {
            if (__exception != null)
            {
                SaveStateManager_Safety.SaveFailed("SaveToFile(data)", __exception);
            }
            return null;
        }
    }

    [HarmonyPatch(typeof(SaveStateManager), nameof(SaveStateManager.SaveToFileCustom))]
    internal static class SaveStateManager_SafeSaveToFileCustom
    {
        [HarmonyFinalizer]
        private static Exception Finalizer(Exception __exception)
        {
            if (__exception != null)
            {
                SaveStateManager_Safety.SaveFailed("SaveToFileCustom", __exception);
            }
            return null;
        }
    }

    [HarmonyPatch(typeof(SaveStateManager), nameof(SaveStateManager.SavePlayerPrefs), new Type[0])]
    internal static class SaveStateManager_SafeSavePlayerPrefs
    {
        [HarmonyFinalizer]
        private static Exception Finalizer(Exception __exception)
        {
            if (__exception != null)
            {
                SaveStateManager_Safety.SaveFailed("SavePlayerPrefs", __exception);
            }
            return null;
        }
    }

    [HarmonyPatch(typeof(SaveStateManager), nameof(SaveStateManager.ReadSaveState))]
    internal static class SaveStateManager_SafeReadSaveState
    {
        [HarmonyFinalizer]
        private static Exception Finalizer(Exception __exception)
        {
            if (__exception != null)
            {
                SaveStateManager_Safety.LoadFailed("ReadSaveState", __exception);
            }
            return __exception;
        }

        [HarmonyPostfix]
        private static void Postfix(SaveStateManager __instance)
        {
            SaveStateManager_Safety.ValidateLoadedSave("ReadSaveState", __instance);
        }
    }

    [HarmonyPatch(typeof(SaveStateManager), nameof(SaveStateManager.ReadJsonData))]
    internal static class SaveStateManager_SafeReadJsonData
    {
        [HarmonyFinalizer]
        private static Exception Finalizer(Exception __exception)
        {
            if (__exception != null)
            {
                SaveStateManager_Safety.LoadFailed("ReadJsonData", __exception);
            }
            return __exception;
        }
    }

    [HarmonyPatch(typeof(SaveStateManager), nameof(SaveStateManager.LoadSaveState))]
    internal static class SaveStateManager_SafeLoadSaveState
    {
        [HarmonyFinalizer]
        private static Exception Finalizer(Exception __exception)
        {
            if (__exception != null)
            {
                SaveStateManager_Safety.LoadFailed("LoadSaveState", __exception);
            }
            return __exception;
        }
    }

    [HarmonyPatch(typeof(SaveStateManager), nameof(SaveStateManager.LoadFromFile))]
    internal static class SaveStateManager_SafeLoadFromFile
    {
        [HarmonyFinalizer]
        private static Exception Finalizer(Exception __exception)
        {
            if (__exception != null)
            {
                SaveStateManager_Safety.LoadFailed("LoadFromFile", __exception);
            }
            return __exception;
        }

        [HarmonyPostfix]
        private static void Postfix(SaveStateManager __instance)
        {
            SaveStateManager_Safety.ValidateLoadedSave("LoadFromFile", __instance);
        }
    }

    [HarmonyPatch(typeof(SaveStateManager), nameof(SaveStateManager.ImplementLoadedJson))]
    internal static class SaveStateManager_SafeImplementLoadedJson
    {
        [HarmonyFinalizer]
        private static Exception Finalizer(Exception __exception)
        {
            if (__exception != null)
            {
                SaveStateManager_Safety.LoadFailed("ImplementLoadedJson", __exception);
            }
            return __exception;
        }
    }
}