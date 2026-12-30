using Definitions.ObjectModels.Graphics;
using Definitions.ObjectModels.Types;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Definitions.ObjectModels.Serialization
{
	public sealed class LocoObjectJsonConverter : JsonConverter<LocoObject>
	{
		private const string ObjectTypeProp = nameof(LocoObject.ObjectType);
		private const string ObjectProp = nameof(LocoObject.Object);
		private const string StringTableProp = nameof(LocoObject.StringTable);
		private const string ImageTableProp = nameof(LocoObject.ImageTable);

		public override LocoObject? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
		{
			using var doc = JsonDocument.ParseValue(ref reader);
			var root = doc.RootElement;

			// Read required fields
			if (!root.TryGetProperty(ObjectTypeProp, out var objTypeEl))
			{
				throw new JsonException($"Missing required property '{ObjectTypeProp}'.");
			}

			if (!root.TryGetProperty(ObjectProp, out var objEl))
			{
				throw new JsonException($"Missing required property '{ObjectProp}'.");
			}

			if (!root.TryGetProperty(StringTableProp, out var stringTableEl))
			{
				throw new JsonException($"Missing required property '{StringTableProp}'.");
			}

			var objectType = objTypeEl.Deserialize<ObjectType>(options);
			var stringTable = stringTableEl.Deserialize<StringTable>(options)
				?? throw new JsonException($"Could not deserialize '{StringTableProp}'.");

			ImageTable? imageTable = null;
			if (root.TryGetProperty(ImageTableProp, out var imageTableEl) && imageTableEl.ValueKind != JsonValueKind.Null)
			{
				imageTable = imageTableEl.Deserialize<ImageTable>(options);
			}

			var concreteType = ObjectTypeMapping.ObjectTypeToStructType(objectType);

			var locoStruct = (ILocoStruct?)objEl.Deserialize(concreteType, options)
				?? throw new JsonException($"Could not deserialize '{ObjectProp}' as '{concreteType}'.");

			if (imageTable != null)
			{
				RegroupImages(imageTable, locoStruct, objectType);
			}

			return new LocoObject(objectType, locoStruct, stringTable, imageTable);
		}

		public override void Write(Utf8JsonWriter writer, LocoObject value, JsonSerializerOptions options)
		{
			if (value is null)
			{
				writer.WriteNullValue();
				return;
			}

			if (value.Object is null)
			{
				throw new JsonException("LocoObject.Object was null during serialization.");
			}

			writer.WriteStartObject();

			// ObjectType
			writer.WritePropertyName(ObjectTypeProp);
			JsonSerializer.Serialize(writer, value.ObjectType, options);

			// Object (serialize using concrete runtime type)
			writer.WritePropertyName(ObjectProp);
			JsonSerializer.Serialize(writer, value.Object, value.Object.GetType(), options);

			// StringTable
			writer.WritePropertyName(StringTableProp);
			JsonSerializer.Serialize(writer, value.StringTable, options);

			// ImageTable (may be null)
			writer.WritePropertyName(ImageTableProp);
			JsonSerializer.Serialize(writer, value.ImageTable, options);

			writer.WriteEndObject();
		}

		static void RegroupImages(ImageTable imageTable, ILocoStruct locoStruct, ObjectType objectType)
		{
			if (imageTable.GraphicsElements.Count == 0)
			{
				return;
			}

			try
			{
				var regrouped = ImageTableGrouper.CreateImageTable(locoStruct, objectType, imageTable.GraphicsElements);
				imageTable.Groups = regrouped.Groups;
			}
			catch (Exception ex) when (ex is InvalidOperationException or JsonException or NotImplementedException or NotSupportedException or ArgumentException or KeyNotFoundException)
			{
				// Names and groups are derived presentation metadata; keep the flat group if naming fails.
			}
		}
	}
}
