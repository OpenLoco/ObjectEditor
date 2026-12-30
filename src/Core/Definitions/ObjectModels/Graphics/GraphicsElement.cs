using Definitions.ObjectModels.Graphics.Dithering;
using Definitions.ObjectModels.Serialization;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;
using System.Text.Json.Serialization;

namespace Definitions.ObjectModels.Graphics;

/// <summary>
/// The uniform in-memory representation of an image used throughout the editor: dimensions, placement
/// metadata, and pixel storage.
/// <para />
/// An image is stored in one of two representations:
///  - palette images use an <see cref="IndexedImageFrame{Rgba32}"/> of indices into the shared
///    256-colour palette, preserving company/remap and reserved colours;
///  - Bgr24 images use an <see cref="Image{Rgba32}"/>.
/// Exactly one of <see cref="Indexed"/> or <see cref="Rgba"/> is populated.
/// </summary>
[JsonConverter(typeof(GraphicsElementJsonConverter))]
public sealed class GraphicsElement : IDisposable
{
	bool isDisposed;

	GraphicsElement(GraphicsElementFlags flags, int width, int height, short xOffset, short yOffset, short zoomOffset, string name, int imageTableIndex, IndexedImageFrame<Rgba32>? indexed, Image<Rgba32>? rgba)
	{
		if (indexed == null == (rgba == null))
		{
			throw new ArgumentException("Exactly one of IndexedImageFrame / Image<Rgba32> must be supplied.");
		}

		Flags = flags;
		Width = width;
		Height = height;
		XOffset = xOffset;
		YOffset = yOffset;
		ZoomOffset = zoomOffset;
		Name = name;
		ImageTableIndex = imageTableIndex;
		Indexed = indexed;
		Rgba = rgba;
	}

	public GraphicsElementFlags Flags { get; set; }
	public int Width { get; set; }
	public int Height { get; set; }
	public short XOffset { get; set; }
	public short YOffset { get; set; }
	public short ZoomOffset { get; set; }

	[JsonIgnore]
	public string Name { get; set; } = string.Empty;

	public int ImageTableIndex { get; set; }

	/// <summary>Palette-indexed pixels; set for palette images and null for Bgr24 images.</summary>
	[JsonIgnore]
	public IndexedImageFrame<Rgba32>? Indexed { get; private set; }

	/// <summary>RGBA pixels; set for Bgr24 images and null for palette images.</summary>
	[JsonIgnore]
	public Image<Rgba32>? Rgba { get; private set; }

	public static GraphicsElement FromIndexed(GraphicsElementFlags flags, IndexedImageFrame<Rgba32> frame, short xOffset = 0, short yOffset = 0, short zoomOffset = 0, string name = "", int imageTableIndex = 0)
	{
		ArgumentNullException.ThrowIfNull(frame);
		return new GraphicsElement(flags, frame.Width, frame.Height, xOffset, yOffset, zoomOffset, name, imageTableIndex, frame, null);
	}

	/// <summary>Creates an element backed by RGBA pixels. Bgr24 images use this representation;
	/// palette images are converted to an indexed frame and created with <see cref="FromIndexed"/>.</summary>
	public static GraphicsElement FromRgba(GraphicsElementFlags flags, Image<Rgba32> image, short xOffset = 0, short yOffset = 0, short zoomOffset = 0, string name = "", int imageTableIndex = 0)
	{
		ArgumentNullException.ThrowIfNull(image);
		if (!flags.HasFlag(GraphicsElementFlags.IsBgr24))
		{
			throw new ArgumentException("RGBA storage is only used for Bgr24 images; palette images must be stored as an IndexedImageFrame.", nameof(flags));
		}

		return new GraphicsElement(flags, image.Width, image.Height, xOffset, yOffset, zoomOffset, name, imageTableIndex, null, image);
	}

	public Image<Rgba32> ToRgba(PaletteMap paletteMap, ColourSwatch primary = ColourSwatch.PrimaryRemap, ColourSwatch secondary = ColourSwatch.SecondaryRemap)
		=> Render(paletteMap, primary, secondary);

	/// <summary>Renders the element to RGBA applying the given remap swatches, returning a fresh,
	/// caller-owned image. Use for display/previews so the result reflects the current swatches.</summary>
	public Image<Rgba32> Render(PaletteMap paletteMap, ColourSwatch primary, ColourSwatch secondary)
	{
		ObjectDisposedException.ThrowIf(isDisposed, this);
		ArgumentNullException.ThrowIfNull(paletteMap);

		if (Indexed != null)
		{
			return paletteMap.ConvertIndexedImageToRgba32Bitmap(Indexed, Flags, primary, secondary);
		}

		// Bgr24 images have no palette remap to apply, so return a caller-owned clone.
		return Rgba!.Clone(_ => { });
	}

	public void Dispose()
	{
		if (isDisposed)
		{
			return;
		}

		isDisposed = true;
		Indexed?.Dispose();
		Indexed = null;
		Rgba?.Dispose();
		Rgba = null;
	}

	/// <summary>Returns a clone of <paramref name="image"/> cropped to the bounding box of all
	/// non‑transparent pixels, using the same algorithm as the GUI's CropImage command.</summary>
	public static Image<Rgba32> TrimImage(Image<Rgba32> image)
	{
		ArgumentNullException.ThrowIfNull(image);

		var cropRegion = GraphicsElementOperations.FindCropRegion(image);

		if (cropRegion.Width <= 0 || cropRegion.Height <= 0)
		{
			// Fully transparent image – return a 1×1 transparent pixel.
			return image.Clone(i => i.Crop(new Rectangle(0, 0, 1, 1)));
		}

		return image.Clone(i => i.Crop(cropRegion));
	}

	/// <summary>Returns an <see cref="IndexedImageFrame{Rgba32}"/> cropped to the bounding box of all
	/// non‑transparent (non-zero) palette-index pixels, sharing the original frame's palette.</summary>
	public static IndexedImageFrame<Rgba32> TrimImage(IndexedImageFrame<Rgba32> frame)
	{
		ArgumentNullException.ThrowIfNull(frame);

		var cropRegion = GraphicsElementOperations.FindCropRegion(frame);

		if (cropRegion.Width <= 0 || cropRegion.Height <= 0)
		{
			// Fully transparent image – return a 1×1 transparent pixel.
			return new IndexedImageFrame<Rgba32>(frame.Configuration, 1, 1, frame.Palette);
		}

		var cropped = new IndexedImageFrame<Rgba32>(frame.Configuration, cropRegion.Width, cropRegion.Height, frame.Palette);
		for (var y = 0; y < cropRegion.Height; ++y)
		{
			var src = frame.DangerousGetRowSpan(cropRegion.Top + y);
			var dst = cropped.GetWritablePixelRowSpanUnsafe(y);
			for (var x = 0; x < cropRegion.Width; ++x)
			{
				dst[x] = src[cropRegion.Left + x];
			}
		}

		return cropped;
	}

	/// <summary>Trims this image in its native representation and returns an RGBA image of the result.</summary>
	public Image<Rgba32> TrimmedImage(PaletteMap paletteMap, ColourSwatch primary = ColourSwatch.PrimaryRemap, ColourSwatch secondary = ColourSwatch.SecondaryRemap)
	{
		ObjectDisposedException.ThrowIf(isDisposed, this);
		ArgumentNullException.ThrowIfNull(paletteMap);

		// Crop palette images natively so company/remap indices are preserved.
		if (Indexed != null)
		{
			using var cropped = TrimImage(Indexed);
			return paletteMap.ConvertIndexedImageToRgba32Bitmap(cropped, Flags, primary, secondary);
		}

		if (Rgba != null)
		{
			return TrimImage(Rgba);
		}

		throw new InvalidOperationException("GraphicsElement has neither an indexed frame nor an RGBA image.");
	}

	/// <summary>Replaces the pixel storage in-place. Exactly one of <paramref name="rgba"/> /
	/// <paramref name="indexed"/> must be supplied.</summary>
	public void ReplaceImage(Image<Rgba32>? rgba, IndexedImageFrame<Rgba32>? indexed)
	{
		ObjectDisposedException.ThrowIf(isDisposed, this);
		if (rgba == null == (indexed == null))
		{
			throw new ArgumentException("Exactly one of rgba / indexed must be supplied.");
		}

		Indexed?.Dispose();
		Indexed = indexed;
		Rgba?.Dispose();
		Rgba = rgba;

		if (indexed != null)
		{
			Width = indexed.Width;
			Height = indexed.Height;
		}
		else
		{
			Width = rgba!.Width;
			Height = rgba.Height;
		}
	}

	/// <summary>Transfers ownership of the source element's pixel storage into this element,
	/// replacing this element's existing pixels. The source relinquishes its frames, so this element
	/// and the source never share the same <see cref="Image{Rgba32}"/> or
	/// <see cref="IndexedImageFrame{Rgba32}"/>.</summary>
	public void AdoptImageFrom(GraphicsElement source)
	{
		ObjectDisposedException.ThrowIf(isDisposed, this);
		ArgumentNullException.ThrowIfNull(source);

		var rgba = source.Rgba;
		var indexed = source.Indexed;

		// Relinquish ownership on the source before adopting, so a later Dispose of the source can't free
		// the frames this element now owns.
		source.Rgba = null;
		source.Indexed = null;

		ReplaceImage(rgba, indexed);
	}
}
