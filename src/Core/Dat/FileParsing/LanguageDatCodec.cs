using Dat.Types;
using Microsoft.Extensions.Logging;
using System.Text;

namespace Dat.FileParsing;

/// <summary>
/// Reads and writes Locomotion language glyph DAT files.
/// </summary>
/// <remarks>
/// Double-byte files (hang.dat, ch.dat, tai.dat) store 24-byte 12x12 glyphs, 192 records per page,
/// indexed by lead byte and trail byte 0x40..0xFF. kanji.dat stores 32-byte records (24-byte glyph
/// plus an 8-byte opaque tail), 256 records per page, with the JIS X 0208 positions laid out across
/// the logical record indices. Both formats are preserved verbatim on round-trip.
/// </remarks>
public static class LanguageDatCodec
{
	static readonly Lazy<Encoding> eucJp = new(() => CreateStrictEncoding(51932));
	static readonly Lazy<Encoding> gbk = new(() => CreateStrictEncoding(936));
	static readonly Lazy<Encoding> eucKr = new(() => CreateStrictEncoding(949));
	static readonly Lazy<Encoding> big5 = new(() => CreateStrictEncoding(950));

	public static LanguageDat ReadFile(
		string filename,
		ILogger? logger = null,
		LanguageDatFormat? formatHint = null,
		LanguageDatEncoding? encodingHint = null)
		=> Read(File.ReadAllBytes(filename), filename, logger, formatHint, encodingHint);

	public static LanguageDat Read(
		Stream stream,
		string? fileName = null,
		ILogger? logger = null,
		LanguageDatFormat? formatHint = null,
		LanguageDatEncoding? encodingHint = null)
	{
		ArgumentNullException.ThrowIfNull(stream);
		using var ms = new MemoryStream();
		stream.CopyTo(ms);
		return Read(ms.ToArray(), fileName, logger, formatHint, encodingHint);
	}

	public static LanguageDat Read(
		ReadOnlySpan<byte> data,
		string? fileName = null,
		ILogger? logger = null,
		LanguageDatFormat? formatHint = null,
		LanguageDatEncoding? encodingHint = null)
	{
		if (data.IsEmpty)
		{
			throw new InvalidDataException("Language DAT file is empty.");
		}

		var format = ResolveFormat(data, fileName, formatHint);
		return format switch
		{
			LanguageDatFormat.Kanji => ReadKanji(data, logger, encodingHint),
			LanguageDatFormat.DoubleByte => ReadDoubleByte(data, fileName, logger, encodingHint),
			_ => throw new InvalidDataException($"Unsupported language DAT format '{format}'."),
		};
	}

	public static void WriteFile(string filename, LanguageDat languageDat)
	{
		ArgumentNullException.ThrowIfNull(languageDat);
		File.WriteAllBytes(filename, languageDat.ToBytes());
	}

	public static void Write(Stream stream, LanguageDat languageDat)
	{
		ArgumentNullException.ThrowIfNull(stream);
		ArgumentNullException.ThrowIfNull(languageDat);
		var bytes = languageDat.ToBytes();
		stream.Write(bytes, 0, bytes.Length);
	}

	static LanguageDatFormat ResolveFormat(ReadOnlySpan<byte> data, string? fileName, LanguageDatFormat? formatHint)
	{
		if (formatHint is { } hint)
		{
			return hint;
		}

		var stem = GetFileStem(fileName);
		if (stem.Contains("kanji", StringComparison.Ordinal))
		{
			return LanguageDatFormat.Kanji;
		}

		if (DetectEncodingFromFileName(fileName) is not null)
		{
			return LanguageDatFormat.DoubleByte;
		}

		if (IsKanjiLayout(data))
		{
			return LanguageDatFormat.Kanji;
		}

		if (data.Length % LanguageDatLayout.DoubleByteRecordSize == 0)
		{
			return LanguageDatFormat.DoubleByte;
		}

		throw new InvalidDataException($"Language DAT length {data.Length} is not a multiple of {LanguageDatLayout.DoubleByteRecordSize} (double-byte glyph) or {LanguageDatLayout.KanjiRecordSize} (kanji) bytes.");
	}

	static string GetFileStem(string? fileName)
		=> Path.GetFileNameWithoutExtension(fileName ?? string.Empty).ToLowerInvariant();

	static LanguageDatEncoding? DetectEncodingFromFileName(string? fileName)
	{
		var stem = GetFileStem(fileName);
		if (stem.StartsWith("hang", StringComparison.Ordinal))
		{
			return LanguageDatEncoding.EucKr;
		}

		if (stem.StartsWith("tai", StringComparison.Ordinal))
		{
			return LanguageDatEncoding.Big5;
		}

		if (stem is "ch" or "chs" or "gbk"
			|| stem.StartsWith("ch-", StringComparison.Ordinal)
			|| stem.StartsWith("ch_", StringComparison.Ordinal)
			|| stem.StartsWith("gbk", StringComparison.Ordinal))
		{
			return LanguageDatEncoding.Gbk;
		}

		return null;
	}

	static bool IsKanjiLayout(ReadOnlySpan<byte> data)
	{
		if (data.Length % LanguageDatLayout.KanjiRecordSize != 0)
		{
			return false;
		}

		var recordCount = data.Length / LanguageDatLayout.KanjiRecordSize;
		if (recordCount == 0 || recordCount > LanguageDatLayout.KanjiExpectedRecordCount)
		{
			return false;
		}

		for (var i = 0; i < recordCount; i++)
		{
			var record = data.Slice(i * LanguageDatLayout.KanjiRecordSize, LanguageDatLayout.KanjiRecordSize);
			for (var y = 0; y < LanguageDatLayout.GlyphHeight; y++)
			{
				if ((record[(y * 2) + 1] & 0x0F) != 0)
				{
					return false;
				}
			}

			for (var t = 0; t < LanguageDatLayout.KanjiTailSize / 2; t++)
			{
				var offset = LanguageDatLayout.GlyphSize + (t * 2);
				var word = (record[offset] << 8) | record[offset + 1];
				if (word != 0 && (record[offset + 1] & 0x0F) != 0x0F)
				{
					return false;
				}
			}
		}

		return true;
	}

	static LanguageDat ReadKanji(ReadOnlySpan<byte> data, ILogger? logger, LanguageDatEncoding? encodingHint)
	{
		if (encodingHint is not (null or LanguageDatEncoding.Unknown or LanguageDatEncoding.KanjiJis))
		{
			throw new InvalidDataException($"The {encodingHint} encoding cannot be used with the kanji record format.");
		}

		if (data.Length % LanguageDatLayout.KanjiRecordSize != 0)
		{
			throw new InvalidDataException($"Kanji language DAT length {data.Length} is not a multiple of {LanguageDatLayout.KanjiRecordSize} bytes.");
		}

		var recordCount = data.Length / LanguageDatLayout.KanjiRecordSize;
		if (recordCount > LanguageDatLayout.KanjiExpectedRecordCount)
		{
			throw new InvalidDataException($"Kanji language DAT contains {recordCount} records, which exceeds the maximum of {LanguageDatLayout.KanjiExpectedRecordCount}.");
		}

		var glyphs = new LanguageGlyph[recordCount];
		for (var i = 0; i < recordCount; i++)
		{
			var offset = i * LanguageDatLayout.KanjiRecordSize;
			var glyphData = data.Slice(offset, LanguageDatLayout.GlyphSize).ToArray();
			var tail = data.Slice(offset + LanguageDatLayout.GlyphSize, LanguageDatLayout.KanjiTailSize).ToArray();
			glyphs[i] = CreateKanjiGlyph(i, glyphData, tail);
		}

		if (recordCount < LanguageDatLayout.KanjiExpectedRecordCount)
		{
			logger?.LogWarning("Kanji language DAT is truncated: {RecordCount} of {ExpectedRecordCount} records present", recordCount, LanguageDatLayout.KanjiExpectedRecordCount);
		}

		return new LanguageDat(
			LanguageDatFormat.Kanji,
			LanguageDatEncoding.KanjiJis,
			LanguageDatLayout.KanjiRecordSize,
			LanguageDatLayout.KanjiPageSize,
			0,
			glyphs,
			LanguageDatLayout.KanjiExpectedRecordCount);
	}

	static LanguageGlyph CreateKanjiGlyph(int index, byte[] data, byte[] tail)
	{
		if (index <= 94)
		{
			var ascii = 0x20 + index;
			return new LanguageGlyph(index, data, $"ASCII 0x{ascii:X2}", ((char)ascii).ToString(), tail: tail);
		}

		if (!TryGetKanjiJisPosition(index, out var row, out var column))
		{
			return new LanguageGlyph(index, data, "Padding", isPadding: true, tail: tail);
		}

		var character = DecodeJis(row, column);
		if (character is null && IsPlaceholderGlyph(data))
		{
			return new LanguageGlyph(index, data, "Padding", isPadding: true, tail: tail);
		}

		return new LanguageGlyph(index, data, $"JIS {row}-{column}", character, jisRow: row, jisColumn: column, tail: tail);
	}

	static bool TryGetKanjiJisPosition(int index, out int row, out int column)
	{
		row = 0;
		column = 0;
		switch (index)
		{
			case <= 95: return false;
			case <= 158: row = 1; column = index - 95; return true;
			case 159: return false;
			case <= 190: row = 1; column = index - 96; return true;
			case <= 284: row = 2; column = index - 190; return true;
			case <= 366: return false;
			case <= 376: row = 3; column = index - 351; return true;
			case <= 383: return false;
			case <= 409: row = 3; column = index - 351; return true;
			case <= 416: return false;
			case <= 442: row = 3; column = index - 352; return true;
			case <= 446: return false;
			case <= 529: row = 4; column = index - 446; return true;
			case <= 607: return false;
			case <= 670: row = 5; column = index - 607; return true;
			case 671: return false;
			case <= 694: row = 5; column = index - 607; return true;
			case <= 702: return false;
			case <= 726: row = 6; column = index - 702; return true;
			case <= 734: return false;
			case <= 758: row = 6; column = index - 702; return true;
			case <= 863: return false;
			case <= 896: row = 7; column = index - 863; return true;
			case <= 911: return false;
			case <= 926: row = 7; column = index - 863; return true;
			case 927: return false;
			case <= 945: row = 7; column = index - 863; return true;
			case <= 958: return false;
			case <= 990: row = 8; column = index - 958; return true;
			case 991: return false;
			case <= 1085: row = 16; column = index - 991; return true;
			case <= 1088: return false;
		}

		if (index is >= 1089 and <= 4928)
		{
			var page = (index - 1089) / 256;
			var trail = (index - 1089) % 256;
			return TryMapStandardKanjiTrail(trail, 17 + (page * 2), out row, out column);
		}

		if (index is >= 4929 and <= 5152)
		{
			var relative = index - 4929;
			if (relative is >= 64 and <= 114)
			{
				row = 47;
				column = relative - 63;
				return true;
			}

			if (relative is >= 127 and <= 220)
			{
				row = 48;
				column = relative - 126;
				return true;
			}

			return false;
		}

		if (index is >= 5153 and <= 6688)
		{
			var page = (index - 5153) / 256;
			var trail = (index - 5153) % 256;
			return TryMapStandardKanjiTrail(trail, 49 + (page * 2), out row, out column);
		}

		if (index is >= 6689 and <= 6943)
		{
			return TryMapStandardKanjiTrail(index - 6689, 61, out row, out column);
		}

		if (index is >= 6944 and <= 7135)
		{
			return TryMapStandardKanjiTrail((index - 6944) + 0x40, 63, out row, out column);
		}

		if (index is >= 7136 and <= 9439)
		{
			var page = (index - 7136) / 256;
			var trail = (index - 7136) % 256;
			return TryMapStandardKanjiTrail(trail, 65 + (page * 2), out row, out column);
		}

		return TryMapStandardKanjiTrail(index - 9440, 83, out row, out column);
	}

	static bool TryMapStandardKanjiTrail(int trail, int pageRow, out int row, out int column)
	{
		if (trail is >= 0x40 and <= 0x7E)
		{
			row = pageRow;
			column = trail - 0x3F;
			return true;
		}

		if (trail is >= 0x80 and <= 0x9E)
		{
			row = pageRow;
			column = trail - 0x40;
			return true;
		}

		if (trail is >= 0x9F and <= 0xFC)
		{
			row = pageRow + 1;
			column = trail - 0x9E;
			return true;
		}

		row = 0;
		column = 0;
		return false;
	}

	static LanguageDat ReadDoubleByte(ReadOnlySpan<byte> data, string? fileName, ILogger? logger, LanguageDatEncoding? encodingHint)
	{
		if (data.Length % LanguageDatLayout.DoubleByteRecordSize != 0)
		{
			throw new InvalidDataException($"Double-byte language DAT length {data.Length} is not a multiple of {LanguageDatLayout.DoubleByteRecordSize} bytes.");
		}

		var recordCount = data.Length / LanguageDatLayout.DoubleByteRecordSize;
		var encoding = encodingHint ?? DetectEncodingFromFileName(fileName) ?? LanguageDatEncoding.Unknown;
		if (encodingHint is null && encoding == LanguageDatEncoding.Unknown && recordCount == LanguageDatLayout.GbkExpectedRecordCount)
		{
			encoding = LanguageDatEncoding.Gbk;
		}

		if (encoding == LanguageDatEncoding.KanjiJis)
		{
			throw new InvalidDataException("The Kanji JIS encoding cannot be used with the double-byte record format.");
		}

		int baseLead;
		int expectedRecordCount;
		int maxRecordCount;
		if (encoding == LanguageDatEncoding.Gbk)
		{
			baseLead = LanguageDatLayout.GbkBaseLead;
			expectedRecordCount = LanguageDatLayout.GbkExpectedRecordCount;
			maxRecordCount = LanguageDatLayout.GbkExpectedRecordCount;
		}
		else if (encoding == LanguageDatEncoding.EucKr)
		{
			baseLead = LanguageDatLayout.EucKrBaseLead;
			expectedRecordCount = LanguageDatLayout.EucKrExpectedRecordCount;
			maxRecordCount = LanguageDatLayout.EucKrExpectedRecordCount;
		}
		else if (encoding == LanguageDatEncoding.Big5)
		{
			baseLead = LanguageDatLayout.Big5BaseLead;
			expectedRecordCount = LanguageDatLayout.Big5ExpectedRecordCount;
			maxRecordCount = LanguageDatLayout.Big5ExpectedRecordCount;
		}
		else if (recordCount > LanguageDatLayout.EucKrExpectedRecordCount)
		{
			baseLead = LanguageDatLayout.GbkBaseLead;
			expectedRecordCount = LanguageDatLayout.GbkExpectedRecordCount;
			maxRecordCount = LanguageDatLayout.GbkExpectedRecordCount;
		}
		else
		{
			baseLead = LanguageDatLayout.EucKrBaseLead;
			expectedRecordCount = recordCount == LanguageDatLayout.EucKrExpectedRecordCount
				? LanguageDatLayout.EucKrExpectedRecordCount
				: LanguageDatLayout.GbkExpectedRecordCount;
			maxRecordCount = LanguageDatLayout.GbkExpectedRecordCount;
		}

		if (recordCount > maxRecordCount)
		{
			throw new InvalidDataException($"Language DAT contains {recordCount} double-byte glyph records, which exceeds the maximum of {maxRecordCount} for {GetEncodingName(encoding)}.");
		}

		var glyphs = new LanguageGlyph[recordCount];
		for (var i = 0; i < recordCount; i++)
		{
			var page = i / LanguageDatLayout.DoubleBytePageSize;
			var slot = i % LanguageDatLayout.DoubleBytePageSize;
			var lead = baseLead + page;
			var trail = 0x40 + slot;
			var glyphData = data.Slice(i * LanguageDatLayout.DoubleByteRecordSize, LanguageDatLayout.GlyphSize).ToArray();
			var character = encoding switch
			{
				LanguageDatEncoding.Gbk => DecodePair(gbk.Value, lead, trail),
				LanguageDatEncoding.EucKr => DecodePair(eucKr.Value, lead, trail),
				LanguageDatEncoding.Big5 => DecodePair(big5.Value, lead, trail),
				_ => null,
			};

			glyphs[i] = new LanguageGlyph(
				i,
				glyphData,
				$"{lead:X2}{trail:X2}",
				character,
				lead,
				trail,
				isPadding: character is null && IsPlaceholderGlyph(glyphData));
		}

		if (recordCount < expectedRecordCount)
		{
			logger?.LogWarning("Language DAT is truncated: {RecordCount} of {ExpectedRecordCount} records present ({Encoding})", recordCount, expectedRecordCount, encoding);
		}

		return new LanguageDat(
			LanguageDatFormat.DoubleByte,
			encoding,
			LanguageDatLayout.DoubleByteRecordSize,
			LanguageDatLayout.DoubleBytePageSize,
			baseLead,
			glyphs,
			expectedRecordCount);
	}

	static string GetEncodingName(LanguageDatEncoding encoding) => encoding switch
	{
		LanguageDatEncoding.Gbk => "GBK",
		LanguageDatEncoding.EucKr => "EUC-KR",
		LanguageDatEncoding.Big5 => "Big5",
		LanguageDatEncoding.KanjiJis => "JIS",
		_ => "unknown",
	};

	static bool IsPlaceholderGlyph(ReadOnlySpan<byte> data)
	{
		var blank = true;
		foreach (var value in data)
		{
			if (value != 0)
			{
				blank = false;
				break;
			}
		}

		return blank || data.SequenceEqual(LanguageGlyph.DotPattern);
	}

	static string? DecodePair(Encoding encoding, int lead, int trail)
	{
		Span<byte> bytes = [(byte)lead, (byte)trail];
		try
		{
			var result = encoding.GetString(bytes);
			return result.Length == 0 ? null : result;
		}
		catch (DecoderFallbackException)
		{
			return null;
		}
	}

	static string? DecodeJis(int row, int column)
	{
		Span<byte> bytes = [(byte)(row + 0xA0), (byte)(column + 0xA0)];
		try
		{
			var result = eucJp.Value.GetString(bytes);
			return result.Length == 0 ? null : result;
		}
		catch (DecoderFallbackException)
		{
			return null;
		}
	}

	static Encoding CreateStrictEncoding(int codePage)
	{
		Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
		return Encoding.GetEncoding(codePage, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
	}
}
