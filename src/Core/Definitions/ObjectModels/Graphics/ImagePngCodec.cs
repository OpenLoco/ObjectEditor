using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace Definitions.ObjectModels.Graphics;

/// <summary>
/// Encodes and decodes <see cref="GraphicsElement"/> images as PNG.
/// Palette images are written as 8-bit indexed PNGs so their palette indices (including company/remap
/// and reserved colours) survive a round-trip exactly. Bgr24 images are written as regular PNGs.
/// </summary>
public static class ImagePngCodec
{
	static readonly byte[] pngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
	static readonly uint[] crcTable = CreateCrcTable();

	public static byte[] EncodePng(GraphicsElement image, PaletteMap paletteMap)
	{
		ArgumentNullException.ThrowIfNull(image);
		ArgumentNullException.ThrowIfNull(paletteMap);

		if (image.Indexed is { } indexed)
		{
			var palette = paletteMap.GetRenderedPalette(image.Flags.HasFlag(GraphicsElementFlags.HasTransparency));
			return EncodeIndexedPng(indexed.Width, indexed.Height, ExtractIndexedPixels(indexed), palette);
		}

		if (image.Rgba is { } rgba)
		{
			using var ms = new MemoryStream();
			rgba.SaveAsPng(ms);
			return ms.ToArray();
		}

		throw new InvalidOperationException("GraphicsElement has no pixel data.");
	}

	public static GraphicsElement DecodePng(byte[] png, GraphicsElementFlags flags, short xOffset, short yOffset, short zoomOffset, int imageTableIndex, PaletteMap paletteMap)
	{
		ArgumentNullException.ThrowIfNull(png);
		ArgumentNullException.ThrowIfNull(paletteMap);

		if (flags.HasFlag(GraphicsElementFlags.IsBgr24))
		{
			var rgba = Image.Load<Rgba32>(png);
			return GraphicsElement.FromRgba(flags, rgba, xOffset, yOffset, zoomOffset, string.Empty, imageTableIndex);
		}

		if (TryDecodeIndexedPng(png, out var width, out var height, out var indices))
		{
			var frame = CreateIndexedFrame(width, height, indices, paletteMap);
			return GraphicsElement.FromIndexed(flags, frame, xOffset, yOffset, zoomOffset, string.Empty, imageTableIndex);
		}

		using var source = Image.Load<Rgba32>(png);
		var converted = paletteMap.ConvertRgba32ImageToIndexedImage(source, flags);
		return GraphicsElement.FromIndexed(flags, converted, xOffset, yOffset, zoomOffset, string.Empty, imageTableIndex);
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

	public static IndexedImageFrame<Rgba32> CreateIndexedFrame(int width, int height, ReadOnlySpan<byte> indices, PaletteMap paletteMap)
	{
		ArgumentNullException.ThrowIfNull(paletteMap);

		var frame = paletteMap.CreateIndexedImageFrame(width, height);
		var index = 0;
		for (var y = 0; y < height; ++y)
		{
			var row = frame.GetWritablePixelRowSpanUnsafe(y);
			for (var x = 0; x < width; ++x)
			{
				row[x] = index < indices.Length ? indices[index] : (byte)0;
				index++;
			}
		}

		return frame;
	}

	public static byte[] EncodeIndexedPng(int width, int height, ReadOnlySpan<byte> indices, ReadOnlySpan<Rgba32> palette)
	{
		if (width <= 0 || height <= 0)
		{
			throw new ArgumentException("PNG dimensions must be positive.");
		}

		if (indices.Length < width * height)
		{
			throw new ArgumentException("Not enough indexed pixel data for the PNG dimensions.", nameof(indices));
		}

		using var output = new MemoryStream();
		output.Write(pngSignature);

		var ihdr = new byte[13];
		BinaryPrimitives.WriteInt32BigEndian(ihdr.AsSpan(0, 4), width);
		BinaryPrimitives.WriteInt32BigEndian(ihdr.AsSpan(4, 4), height);
		ihdr[8] = 8; // bit depth
		ihdr[9] = 3; // indexed colour
		ihdr[10] = 0; // compression
		ihdr[11] = 0; // filter
		ihdr[12] = 0; // interlace
		WriteChunk(output, "IHDR", ihdr);

		var plte = new byte[256 * 3];
		var trns = new byte[256];
		var anyAlpha = false;
		for (var i = 0; i < 256; ++i)
		{
			var colour = i < palette.Length ? palette[i] : default;
			plte[(i * 3) + 0] = colour.R;
			plte[(i * 3) + 1] = colour.G;
			plte[(i * 3) + 2] = colour.B;
			trns[i] = colour.A;
			anyAlpha |= colour.A != 255;
		}

		WriteChunk(output, "PLTE", plte);
		if (anyAlpha)
		{
			WriteChunk(output, "tRNS", trns);
		}

		using var compressed = new MemoryStream();
		using (var zlib = new ZLibStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
		{
			for (var y = 0; y < height; ++y)
			{
				zlib.WriteByte(0); // filter type: None
				zlib.Write(indices.Slice(y * width, width));
			}
		}

		WriteChunk(output, "IDAT", compressed.ToArray());
		WriteChunk(output, "IEND", []);
		return output.ToArray();
	}

	public static bool TryDecodeIndexedPng(byte[] png, out int width, out int height, out byte[] indices)
	{
		width = 0;
		height = 0;
		indices = [];

		if (png.Length < pngSignature.Length || !png.AsSpan(0, pngSignature.Length).SequenceEqual(pngSignature))
		{
			return false;
		}

		var pos = pngSignature.Length;
		var sawIhdr = false;
		var sawIend = false;
		using var idat = new MemoryStream();

		while (pos + 12 <= png.Length)
		{
			var length = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(pos, 4));
			pos += 4;
			if (length < 0 || pos + 4 + length + 4 > png.Length)
			{
				return false;
			}

			var type = Encoding.ASCII.GetString(png, pos, 4);
			pos += 4;
			var data = png.AsSpan(pos, length);
			pos += length;
			pos += 4; // CRC

			switch (type)
			{
				case "IHDR":
					if (length != 13 || data[8] != 8 || data[9] != 3 || data[10] != 0 || data[11] != 0 || data[12] != 0)
					{
						return false;
					}

					width = BinaryPrimitives.ReadInt32BigEndian(data[..4]);
					height = BinaryPrimitives.ReadInt32BigEndian(data[4..8]);
					if (width <= 0 || height <= 0)
					{
						return false;
					}

					sawIhdr = true;
					break;
				case "IDAT":
					idat.Write(data);
					break;
				case "IEND":
					sawIend = true;
					break;
			}

			if (sawIend)
			{
				break;
			}
		}

		if (!sawIhdr || !sawIend || idat.Length == 0)
		{
			return false;
		}

		idat.Position = 0;
		using var zlib = new ZLibStream(idat, CompressionMode.Decompress, leaveOpen: true);
		using var raw = new MemoryStream();
		zlib.CopyTo(raw);
		var rawBytes = raw.ToArray();
		var stride = width + 1;
		if (rawBytes.Length < stride * height)
		{
			return false;
		}

		indices = new byte[width * height];
		var previous = new byte[width];
		var current = new byte[width];
		for (var y = 0; y < height; ++y)
		{
			var filter = rawBytes[y * stride];
			var rowOffset = (y * stride) + 1;
			for (var x = 0; x < width; ++x)
			{
				var value = rawBytes[rowOffset + x];
				var left = x > 0 ? current[x - 1] : (byte)0;
				var up = previous[x];
				var upLeft = x > 0 ? previous[x - 1] : (byte)0;
				current[x] = filter switch
				{
					0 => value,
					1 => (byte)(value + left),
					2 => (byte)(value + up),
					3 => (byte)(value + ((left + up) >> 1)),
					4 => (byte)(value + Paeth(left, up, upLeft)),
					_ => throw new InvalidDataException($"Unsupported PNG filter type {filter}."),
				};
			}

			Array.Copy(current, 0, indices, y * width, width);
			(previous, current) = (current, previous);
		}

		return true;
	}

	static byte Paeth(byte a, byte b, byte c)
	{
		var p = a + b - c;
		var pa = Math.Abs(p - a);
		var pb = Math.Abs(p - b);
		var pc = Math.Abs(p - c);
		if (pa <= pb && pa <= pc)
		{
			return a;
		}

		return pb <= pc ? b : c;
	}

	static void WriteChunk(Stream stream, string type, ReadOnlySpan<byte> data)
	{
		Span<byte> length = stackalloc byte[4];
		BinaryPrimitives.WriteInt32BigEndian(length, data.Length);
		stream.Write(length);

		var typeBytes = Encoding.ASCII.GetBytes(type);
		stream.Write(typeBytes);
		stream.Write(data);

		var crc = Crc32(typeBytes, data);
		Span<byte> crcBytes = stackalloc byte[4];
		BinaryPrimitives.WriteUInt32BigEndian(crcBytes, crc);
		stream.Write(crcBytes);
	}

	static uint Crc32(ReadOnlySpan<byte> first, ReadOnlySpan<byte> second)
	{
		var crc = 0xFFFFFFFFu;
		foreach (var value in first)
		{
			crc = crcTable[(crc ^ value) & 0xFF] ^ (crc >> 8);
		}

		foreach (var value in second)
		{
			crc = crcTable[(crc ^ value) & 0xFF] ^ (crc >> 8);
		}

		return crc ^ 0xFFFFFFFFu;
	}

	static uint[] CreateCrcTable()
	{
		var table = new uint[256];
		for (var i = 0u; i < table.Length; ++i)
		{
			var c = i;
			for (var k = 0; k < 8; ++k)
			{
				c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
			}

			table[i] = c;
		}

		return table;
	}
}
