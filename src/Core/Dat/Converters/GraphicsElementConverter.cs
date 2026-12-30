using Dat.Types;
using Definitions.ObjectModels.Graphics;
using Definitions.ObjectModels.Graphics.Dithering;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using System.Runtime.CompilerServices;

namespace Dat.Converters;

public static class GraphicsElementConverter
{
	sealed class SourceEncoding
	{
		public required DatG1ElementFlags Flags { get; init; }
		public required byte[] PixelData { get; init; }
		public required int Width { get; init; }
		public required int Height { get; init; }
		public required short XOffset { get; init; }
		public required short YOffset { get; init; }
		public required short ZoomOffset { get; init; }
	}

	static readonly ConditionalWeakTable<GraphicsElement, SourceEncoding> sourceEncodings = new();

	public static DatG1ElementFlags ToDatFlags(GraphicsElementFlags flags)
	{
		var result = DatG1ElementFlags.None;
		if (flags.HasFlag(GraphicsElementFlags.HasTransparency))
		{
			result |= DatG1ElementFlags.HasTransparency;
		}

		if (flags.HasFlag(GraphicsElementFlags.IsBgr24))
		{
			result |= DatG1ElementFlags.IsBgr24;
		}

		if (flags.HasFlag(GraphicsElementFlags.HasZoomSprites))
		{
			result |= DatG1ElementFlags.HasZoomSprites;
		}

		if (flags.HasFlag(GraphicsElementFlags.OnlyDrawnAtFullZoom))
		{
			result |= DatG1ElementFlags.NoZoomDraw;
		}

		return result;
	}

	public static GraphicsElementFlags ToModelFlags(DatG1ElementFlags flags)
	{
		var result = GraphicsElementFlags.None;
		if (flags.HasFlag(DatG1ElementFlags.HasTransparency))
		{
			result |= GraphicsElementFlags.HasTransparency;
		}

		if (flags.HasFlag(DatG1ElementFlags.IsBgr24))
		{
			result |= GraphicsElementFlags.IsBgr24;
		}

		if (flags.HasFlag(DatG1ElementFlags.HasZoomSprites))
		{
			result |= GraphicsElementFlags.HasZoomSprites;
		}

		if (flags.HasFlag(DatG1ElementFlags.NoZoomDraw))
		{
			result |= GraphicsElementFlags.OnlyDrawnAtFullZoom;
		}

		return result;
	}

	/// <summary>Encodes an in-memory <see cref="GraphicsElement"/> into the DAT serialisation DTO.</summary>
	public static DatG1Element32 ToDatG1Element32(this GraphicsElement graphicsImage, PaletteMap paletteMap)
	{
		var pixelData = GetPixelData(graphicsImage, paletteMap);
		var flags = ToDatFlags(graphicsImage.Flags);

		// Preserve encoding-only DAT flags for unchanged images that were loaded from a DAT file.
		if (sourceEncodings.TryGetValue(graphicsImage, out var source)
			&& source.Width == graphicsImage.Width
			&& source.Height == graphicsImage.Height
			&& source.XOffset == graphicsImage.XOffset
			&& source.YOffset == graphicsImage.YOffset
			&& source.ZoomOffset == graphicsImage.ZoomOffset
			&& source.PixelData.AsSpan().SequenceEqual(pixelData))
		{
			flags |= source.Flags & (DatG1ElementFlags.unk_01 | DatG1ElementFlags.IsRLECompressed | DatG1ElementFlags.DuplicatePrevious);
		}

		return new(
			0U, // Offset is set when writing the image table.
			(int16_t)graphicsImage.Width,
			(int16_t)graphicsImage.Height,
			graphicsImage.XOffset,
			graphicsImage.YOffset,
			flags,
			graphicsImage.ZoomOffset)
		{
			ImageData = pixelData,
		};
	}

	/// <summary>Decodes a DAT image element into the in-memory <see cref="GraphicsElement"/> model.</summary>
	public static GraphicsElement Convert(this DatG1Element32 g1Element)
	{
		var flags = ToModelFlags(g1Element.Flags);
		var palette = PaletteMapLoader.Current;

		GraphicsElement element;
		if (flags.HasFlag(GraphicsElementFlags.IsBgr24))
		{
			element = GraphicsElement.FromRgba(
				flags,
				DecodeImageDataToRgba32Bitmap(g1Element.Width, g1Element.Height, flags, g1Element.ImageData, palette),
				g1Element.XOffset,
				g1Element.YOffset,
				g1Element.ZoomOffset);
		}
		else
		{
			var frame = CreateIndexedImage(g1Element.Width, g1Element.Height, g1Element.ImageData, palette);
			element = GraphicsElement.FromIndexed(flags, frame, g1Element.XOffset, g1Element.YOffset, g1Element.ZoomOffset);
		}

		sourceEncodings.Add(element, new SourceEncoding
		{
			Flags = g1Element.Flags,
			PixelData = [.. g1Element.ImageData],
			Width = g1Element.Width,
			Height = g1Element.Height,
			XOffset = g1Element.XOffset,
			YOffset = g1Element.YOffset,
			ZoomOffset = g1Element.ZoomOffset,
		});

		return element;
	}

	public static byte[] GetPixelData(GraphicsElement image, PaletteMap paletteMap)
	{
		ArgumentNullException.ThrowIfNull(image);
		ArgumentNullException.ThrowIfNull(paletteMap);

		if (image.Indexed != null)
		{
			return ExtractIndexedPixels(image.Indexed);
		}

		var rgba = image.Rgba ?? throw new InvalidOperationException("GraphicsElement has no pixel data.");
		var bytes = new byte[rgba.Width * rgba.Height * 3];
		var index = 0;
		for (var y = 0; y < rgba.Height; ++y)
		{
			for (var x = 0; x < rgba.Width; ++x)
			{
				var pixel = rgba[x, y];
				bytes[index++] = pixel.B;
				bytes[index++] = pixel.G;
				bytes[index++] = pixel.R;
			}
		}

		return bytes;
	}

	public static byte[] ExtractIndexedPixels(IndexedImageFrame<Rgba32> frame)
	{
		ArgumentNullException.ThrowIfNull(frame);

		var bytes = new byte[frame.Width * frame.Height];
		for (var y = 0; y < frame.Height; ++y)
		{
			var row = frame.DangerousGetRowSpan(y);
			for (var x = 0; x < frame.Width; ++x)
			{
				bytes[(y * frame.Width) + x] = row[x];
			}
		}

		return bytes;
	}

	public static IndexedImageFrame<Rgba32> CreateIndexedImage(int width, int height, ReadOnlySpan<byte> imageData, PaletteMap paletteMap)
	{
		ArgumentNullException.ThrowIfNull(paletteMap);

		var frame = paletteMap.CreateIndexedImageFrame(width, height);
		var index = 0;
		for (var y = 0; y < height; ++y)
		{
			var row = frame.GetWritablePixelRowSpanUnsafe(y);
			for (var x = 0; x < width; ++x)
			{
				row[x] = index < imageData.Length ? imageData[index] : (byte)0;
				index++;
			}
		}

		return frame;
	}

	public static bool TryCreateIndexedImage(int width, int height, GraphicsElementFlags flags, byte[] imageData, PaletteMap paletteMap, out IndexedImageFrame<Rgba32> frame)
	{
		if (flags.HasFlag(GraphicsElementFlags.IsBgr24))
		{
			frame = null!;
			return false;
		}

		frame = CreateIndexedImage(width, height, imageData, paletteMap);
		return true;
	}

	public static byte[] EncodeRgba32ImageToPixelData(Image<Rgba32> img, GraphicsElementFlags flags, PaletteMap paletteMap, DitheringMethod? method = null)
	{
		ArgumentNullException.ThrowIfNull(img);
		ArgumentNullException.ThrowIfNull(paletteMap);

		if (flags.HasFlag(GraphicsElementFlags.IsBgr24))
		{
			var bytes = new byte[img.Width * img.Height * 3];
			var index = 0;
			for (var y = 0; y < img.Height; ++y)
			{
				for (var x = 0; x < img.Width; ++x)
				{
					var pixel = img[x, y];
					bytes[index++] = pixel.B;
					bytes[index++] = pixel.G;
					bytes[index++] = pixel.R;
				}
			}

			return bytes;
		}

		if (method.HasValue && method.Value != DitheringMethod.None)
		{
			using var dithered = paletteMap.ConvertRgba32ImageToIndexedImageDithering(img, flags, method.Value);
			return ExtractIndexedPixels(dithered);
		}

		using var indexed = paletteMap.ConvertRgba32ImageToIndexedImage(img, flags);
		return ExtractIndexedPixels(indexed);
	}

	public static Image<Rgba32> DecodeImageDataToRgba32Bitmap(int width, int height, GraphicsElementFlags flags, byte[] imageData, PaletteMap paletteMap, ColourSwatch primary = ColourSwatch.PrimaryRemap, ColourSwatch secondary = ColourSwatch.SecondaryRemap)
	{
		ArgumentNullException.ThrowIfNull(paletteMap);

		if (!flags.HasFlag(GraphicsElementFlags.IsBgr24))
		{
			using var frame = CreateIndexedImage(width, height, imageData, paletteMap);
			return paletteMap.ConvertIndexedImageToRgba32Bitmap(frame, flags, primary, secondary);
		}

		var image = new Image<Rgba32>(width, height);
		var index = 0;
		for (var y = 0; y < height; ++y)
		{
			for (var x = 0; x < width; ++x)
			{
				if (index + 2 >= imageData.Length)
				{
					return image;
				}

				var b = imageData[index++];
				var g = imageData[index++];
				var r = imageData[index++];
				image[x, y] = new Rgba32(r, g, b);
			}
		}

		return image;
	}

	public static bool TryDecodeImageDataToRgba32(int width, int height, GraphicsElementFlags flags, byte[] imageData, PaletteMap paletteMap, ColourSwatch primary, ColourSwatch secondary, out Image<Rgba32>? image)
	{
		image = DecodeImageDataToRgba32Bitmap(width, height, flags, imageData, paletteMap, primary, secondary);
		return true;
	}
}
