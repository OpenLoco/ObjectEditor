using Definitions.ObjectModels.Graphics;
using SixLabors.ImageSharp;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Definitions.ObjectModels.Serialization;

/// <summary>
/// Serialises a <see cref="GraphicsElement"/> as clean metadata plus a PNG data URI. Palette images
/// use indexed PNGs so company/remap and reserved colour indices round-trip exactly; Bgr24
/// images use regular PNGs.
/// </summary>
public sealed class GraphicsElementJsonConverter : JsonConverter<GraphicsElement>
{
	const string FlagsProp = nameof(GraphicsElement.Flags);
	const string WidthProp = nameof(GraphicsElement.Width);
	const string HeightProp = nameof(GraphicsElement.Height);
	const string XOffsetProp = nameof(GraphicsElement.XOffset);
	const string YOffsetProp = nameof(GraphicsElement.YOffset);
	const string ZoomOffsetProp = nameof(GraphicsElement.ZoomOffset);
	const string ImageTableIndexProp = nameof(GraphicsElement.ImageTableIndex);
	const string ImageProp = "Image";
	const string PngDataUriPrefix = "data:image/png;base64,";

	public override GraphicsElement Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
	{
		using var doc = JsonDocument.ParseValue(ref reader);
		var root = doc.RootElement;

		var flags = ReadProperty<GraphicsElementFlags>(root, FlagsProp, options);
		var width = ReadProperty<int>(root, WidthProp, options);
		var height = ReadProperty<int>(root, HeightProp, options);
		var xOffset = ReadProperty<short>(root, XOffsetProp, options);
		var yOffset = ReadProperty<short>(root, YOffsetProp, options);
		var zoomOffset = ReadProperty<short>(root, ZoomOffsetProp, options);
		var imageTableIndex = ReadProperty<int>(root, ImageTableIndexProp, options);
		var imageDataUri = ReadProperty<string>(root, ImageProp, options);

		if (width <= 0 || height <= 0)
		{
			throw new JsonException($"'{WidthProp}' and '{HeightProp}' must be positive (got {width}x{height}).");
		}

		var base64 = imageDataUri.StartsWith(PngDataUriPrefix, StringComparison.OrdinalIgnoreCase)
			? imageDataUri[PngDataUriPrefix.Length..]
			: imageDataUri;

		byte[] pngBytes;
		try
		{
			pngBytes = Convert.FromBase64String(base64);
		}
		catch (FormatException ex)
		{
			throw new JsonException($"'{ImageProp}' must be a base64 PNG data URI.", ex);
		}

		GraphicsElement element;
		try
		{
			element = ImagePngCodec.DecodePng(pngBytes, flags, xOffset, yOffset, zoomOffset, imageTableIndex, PaletteMapLoader.Current);
		}
		catch (Exception ex) when (ex is ImageFormatException or InvalidDataException or ArgumentException)
		{
			throw new JsonException($"Could not decode the PNG image in '{ImageProp}'.", ex);
		}

		if (element.Width != width || element.Height != height)
		{
			var actualWidth = element.Width;
			var actualHeight = element.Height;
			element.Dispose();
			throw new JsonException($"PNG dimensions {actualWidth}x{actualHeight} do not match declared {width}x{height}.");
		}

		return element;
	}

	public override void Write(Utf8JsonWriter writer, GraphicsElement value, JsonSerializerOptions options)
	{
		writer.WriteStartObject();

		writer.WritePropertyName(FlagsProp);
		JsonSerializer.Serialize(writer, value.Flags, options);

		writer.WriteNumber(WidthProp, value.Width);
		writer.WriteNumber(HeightProp, value.Height);
		writer.WriteNumber(XOffsetProp, value.XOffset);
		writer.WriteNumber(YOffsetProp, value.YOffset);
		writer.WriteNumber(ZoomOffsetProp, value.ZoomOffset);
		writer.WriteNumber(ImageTableIndexProp, value.ImageTableIndex);

		var png = ImagePngCodec.EncodePng(value, PaletteMapLoader.Current);
		writer.WriteString(ImageProp, PngDataUriPrefix + Convert.ToBase64String(png));

		writer.WriteEndObject();
	}

	static T ReadProperty<T>(JsonElement root, string propertyName, JsonSerializerOptions options)
	{
		if (!root.TryGetProperty(propertyName, out var element))
		{
			throw new JsonException($"Missing required property '{propertyName}'.");
		}

		return element.Deserialize<T>(options)
			?? throw new JsonException($"Could not deserialize '{propertyName}'.");
	}
}
