using System;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Stacked;
using OrbQoLMod.Patches;

namespace OrbQoLMod.Helpers
{
    using BigDouble = BreakEternity.BigDouble;

    internal sealed class StackedEntryJsonConverter : JsonConverter
    {
        public override bool CanConvert(Type objectType)
        {
            return objectType.IsGenericType
                && objectType.GetGenericTypeDefinition() == typeof(StackedIdEntry<>);
        }

        public override void WriteJson(
            JsonWriter writer, object value, JsonSerializer serializer)
        {
            Type type = value.GetType();
            FieldInfo idField = type.GetField(
                "idRef", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            BigDouble quantity = StackSidecar_Helpers.GetEntryQuantity(value);

            writer.WriteStartObject();
            writer.WritePropertyName("idRef");
            serializer.Serialize(writer, idField?.GetValue(value));
            writer.WritePropertyName("q");
            if (quantity > int.MaxValue)
            {
                writer.WriteValue(quantity.ToString());
            }
            else
            {
                writer.WriteValue(quantity.ToInt());
            }
            writer.WriteEndObject();
        }

        public override object ReadJson(
            JsonReader reader, Type objectType, object existingValue,
            JsonSerializer serializer)
        {
            if (reader.TokenType == JsonToken.Null)
            {
                return null;
            }

            JObject obj = JObject.Load(reader);
            Type itemType = objectType.GetGenericArguments()[0];
            Type idRefType = typeof(IdObjectRef<>).MakeGenericType(itemType);
            object idRef = obj["idRef"]?.ToObject(idRefType, serializer)
                ?? Activator.CreateInstance(idRefType, new object[] { null });

            JToken token = obj["q"];
            BigDouble quantity = token != null
                && token.Type == JTokenType.String
                ? BigDouble.Parse(token.ToString())
                : new BigDouble(token?.ToObject<int>() ?? 0);

            object entry;
            try
            {
                entry = Activator.CreateInstance(
                    objectType, new object[] { null, quantity.ToInt() });
            }
            catch
            {
                entry = System.Runtime.Serialization.FormatterServices
                    .GetUninitializedObject(objectType);
            }

            FieldInfo idField = objectType.GetField(
                "idRef", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            idField?.SetValue(entry, idRef);

            FieldInfo qField = objectType.GetField(
                "q", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            qField?.SetValue(entry, quantity.ToInt());

            StackSidecar_Helpers.SetEntryQuantity(entry, quantity);
            return entry;
        }
    }

    internal sealed class ConsumableCountJsonConverter : JsonConverter
    {
        public override bool CanConvert(Type objectType)
        {
            return objectType == typeof(ConsumableCount);
        }

        public override void WriteJson(
            JsonWriter writer, object value, JsonSerializer serializer)
        {
            ConsumableCount count = (ConsumableCount)value;
            BigDouble quantity = ConsumableCount_Helpers.GetQuantity(count);
            BigDouble free = ConsumableCount_Helpers.GetFree(count);

            writer.WriteStartObject();
            writer.WritePropertyName("si");
            serializer.Serialize(writer, count.si);
            writer.WritePropertyName("qa");
            if (quantity > int.MaxValue)
            {
                writer.WriteValue(quantity.ToString());
            }
            else
            {
                writer.WriteValue(quantity.ToInt());
            }
            writer.WritePropertyName("fr");
            if (free > int.MaxValue)
            {
                writer.WriteValue(free.ToString());
            }
            else
            {
                writer.WriteValue(free.ToInt());
            }
            writer.WriteEndObject();
        }

        public override object ReadJson(
            JsonReader reader, Type objectType, object existingValue,
            JsonSerializer serializer)
        {
            if (reader.TokenType == JsonToken.Null)
            {
                return null;
            }

            JObject obj = JObject.Load(reader);
            ConsumableCount count = new();
            count.si = obj["si"]?.ToObject<ScalingInfo>(serializer) ?? new ScalingInfo();

            JToken qa = obj["qa"];
            BigDouble quantity = qa != null && qa.Type == JTokenType.String
                ? BigDouble.Parse(qa.ToString())
                : new BigDouble(qa?.ToObject<int>() ?? 0);
            JToken fr = obj["fr"];
            BigDouble free = fr != null && fr.Type == JTokenType.String
                ? BigDouble.Parse(fr.ToString())
                : new BigDouble(fr?.ToObject<int>() ?? 0);

            count.qa = quantity.ToInt();
            count.fr = free.ToInt();
            ConsumableCount_Helpers.SetQuantityRaw(count, quantity);
            ConsumableCount_Helpers.SetFreeRaw(count, free);
            return count;
        }
    }
    internal static class StackedEntryJson
    {
        public static void Install()
        {
            JsonSerializerSettings current = JsonConvert.DefaultSettings?.Invoke();
            JsonConvert.DefaultSettings = () =>
            {
                JsonSerializerSettings settings = current ?? new JsonSerializerSettings();
                if (!settings.Converters.OfType<StackedEntryJsonConverter>().Any())
                {
                    settings.Converters.Add(new StackedEntryJsonConverter());
                }
                if (!settings.Converters.OfType<ConsumableCountJsonConverter>().Any())
                {
                    settings.Converters.Add(new ConsumableCountJsonConverter());
                }
                return settings;
            };
        }
    }
}
