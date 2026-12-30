using Definitions.ObjectModels.Graphics;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Definitions.ObjectModels.Serialization;

/// <summary>
/// Serialises an <see cref="ImageTable"/> as a flat, ordered list of images. Image names and groups are
/// derived presentation metadata and are not stored; they are rebuilt by the object-type grouper when
/// the containing <see cref="LocoObject"/> is deserialized.
/// </summary>
public sealed class ImageTableJsonConverter : JsonConverter<ImageTable>
{
	const string ImagesProp = "Images";

	public override ImageTable Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
	{
		using var doc = JsonDocument.ParseValue(ref reader);
		var root = doc.RootElement;

		JsonElement imagesEl;
		if (root.ValueKind == JsonValueKind.Array)
		{
			imagesEl = root;
		}
		else if (root.ValueKind == JsonValueKind.Object)
		{
			if (!root.TryGetProperty(ImagesProp, out imagesEl))
			{
				throw new JsonException($"Missing required property '{ImagesProp}'.");
			}
		}
		else
		{
			throw new JsonException("ImageTable must be a JSON object with an 'Images' array or a JSON array.");
		}

		var images = imagesEl.Deserialize<List<GraphicsElement>>(options)
			?? throw new JsonException($"Could not deserialize '{ImagesProp}'.");

		var table = new ImageTable();
		if (images.Count > 0)
		{
			table.Groups.Add(new ImageTableGroup("<images>", images));
		}

		return table;
	}

	public override void Write(Utf8JsonWriter writer, ImageTable value, JsonSerializerOptions options)
	{
		writer.WriteStartObject();

		writer.WritePropertyName(ImagesProp);
		JsonSerializer.Serialize(writer, value.GraphicsElements, options);

		writer.WriteEndObject();
	}
}
