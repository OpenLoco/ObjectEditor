namespace Dat.Types;

public enum LanguageDatFormat
{
	DoubleByte,
	Kanji,
}

public enum LanguageDatEncoding
{
	Unknown,
	KanjiJis,
	Gbk,
	EucKr,
	Big5,
}

public static class LanguageDatLayout
{
	public const int GlyphWidth = 12;
	public const int GlyphHeight = 12;
	public const int GlyphSize = 24;
	public const int KanjiRecordSize = 32;
	public const int KanjiTailSize = KanjiRecordSize - GlyphSize;
	public const int KanjiPageSize = 256;
	public const int KanjiExpectedRecordCount = 9616;

	public const int DoubleByteRecordSize = GlyphSize;
	public const int DoubleBytePageSize = 192;
	public const byte GbkBaseLead = 0x81;
	public const byte EucKrBaseLead = 0xA1;
	public const byte Big5BaseLead = 0xA1;
	public const int GbkPageCount = 127;
	public const int EucKrPageCount = 95;
	public const int Big5PageCount = 95;
	public const int GbkExpectedRecordCount = GbkPageCount * DoubleBytePageSize;
	public const int EucKrExpectedRecordCount = EucKrPageCount * DoubleBytePageSize;
	public const int Big5ExpectedRecordCount = Big5PageCount * DoubleBytePageSize;
}

/// <summary>
/// A parsed Locomotion language glyph DAT file (for example kanji.dat, hang.dat, ch.dat or tai.dat).
/// </summary>
public sealed class LanguageDat
{
	internal LanguageDat(
		LanguageDatFormat format,
		LanguageDatEncoding encoding,
		int recordSize,
		int pageSize,
		int baseLead,
		IReadOnlyList<LanguageGlyph> glyphs,
		int expectedRecordCount)
	{
		Format = format;
		Encoding = encoding;
		RecordSize = recordSize;
		PageSize = pageSize;
		BaseLead = baseLead;
		Glyphs = glyphs;
		ExpectedRecordCount = expectedRecordCount;
	}

	public LanguageDatFormat Format { get; }
	public LanguageDatEncoding Encoding { get; }
	public int RecordSize { get; }
	public int PageSize { get; }
	public int BaseLead { get; }
	public IReadOnlyList<LanguageGlyph> Glyphs { get; }
	public int ExpectedRecordCount { get; }
	public int FileSizeBytes => Glyphs.Count * RecordSize;
	public int PageCount => Glyphs.Count == 0 ? 0 : (Glyphs.Count + PageSize - 1) / PageSize;
	public int ExpectedPageCount => (ExpectedRecordCount + PageSize - 1) / PageSize;
	public bool IsComplete => Glyphs.Count >= ExpectedRecordCount;
	public bool IsTruncated => !IsComplete;
	public bool HasTail => RecordSize > LanguageDatLayout.GlyphSize;
	public int ActiveGlyphCount => Glyphs.Count(static glyph => !glyph.IsPadding && glyph.HasPixels);
	public int CharacterCount => Glyphs.Count(static glyph => !glyph.IsPadding && glyph.Character != null);

	public string FormatDisplayName
		=> Format == LanguageDatFormat.Kanji ? "Kanji (32-byte records)" : "Double-byte (24-byte records)";

	public string EncodingDisplayName => Encoding switch
	{
		LanguageDatEncoding.KanjiJis => "JIS X 0208 (EUC-JP)",
		LanguageDatEncoding.Gbk => "Simplified Chinese (GBK, CP936)",
		LanguageDatEncoding.EucKr => "Korean (EUC-KR / CP949)",
		LanguageDatEncoding.Big5 => "Traditional Chinese (Big5, CP950)",
		_ => "Unknown double-byte encoding",
	};

	public LanguageGlyph[] GetPageGlyphs(int pageIndex)
	{
		if (pageIndex < 0 || pageIndex >= PageCount)
		{
			return [];
		}

		var start = pageIndex * PageSize;
		var count = Math.Min(PageSize, Glyphs.Count - start);
		var page = new LanguageGlyph[count];
		for (var i = 0; i < count; i++)
		{
			page[i] = Glyphs[start + i];
		}

		return page;
	}

	public int? GetPageLead(int pageIndex)
		=> Format == LanguageDatFormat.DoubleByte && pageIndex >= 0 && pageIndex < PageCount
			? BaseLead + pageIndex
			: null;

	public byte[] ToBytes()
	{
		var bytes = new byte[Glyphs.Count * RecordSize];
		var offset = 0;
		foreach (var glyph in Glyphs)
		{
			glyph.Data.Span.CopyTo(bytes.AsSpan(offset, LanguageDatLayout.GlyphSize));
			offset += LanguageDatLayout.GlyphSize;

			if (HasTail)
			{
				if (glyph.Tail.Length != LanguageDatLayout.KanjiTailSize)
				{
					throw new InvalidDataException($"Glyph {glyph.Index} does not have a {LanguageDatLayout.KanjiTailSize}-byte tail required by the {Format} format.");
				}

				glyph.Tail.Span.CopyTo(bytes.AsSpan(offset, LanguageDatLayout.KanjiTailSize));
				offset += LanguageDatLayout.KanjiTailSize;
			}
		}

		return bytes;
	}
}
