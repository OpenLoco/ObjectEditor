using Dat.FileParsing;
using Dat.Types;
using Microsoft.Extensions.Logging.Abstractions;
using NUnit.Framework;

namespace Tests;

[TestFixture]
public class LanguageDatTests
{
	const int RecordSize = LanguageDatLayout.DoubleByteRecordSize;
	const int KanjiRecordSize = LanguageDatLayout.KanjiRecordSize;

	static readonly byte[] dotPlaceholder =
	[
		0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x06, 0x00,
		0x06, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
		0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
	];

	static readonly byte[] kanjiTailA = [0x00, 0x0F, 0x12, 0x3F, 0xAB, 0xCF, 0xFF, 0xFF];
	static readonly byte[] kanjiTailB = [0x01, 0x2F, 0x45, 0x6F, 0x78, 0x9F, 0xBC, 0xDF];

	static byte[] CreateGlyph(params (int X, int Y)[] pixels)
	{
		var glyph = new byte[LanguageDatLayout.GlyphSize];
		foreach (var (x, y) in pixels)
		{
			SetPixel(glyph, x, y);
		}

		return glyph;
	}

	static void SetPixel(byte[] glyph, int x, int y)
	{
		var offset = y * 2;
		var word = (ushort)((glyph[offset] << 8) | glyph[offset + 1]);
		word |= (ushort)(1 << (15 - x));
		glyph[offset] = (byte)(word >> 8);
		glyph[offset + 1] = (byte)word;
	}

	static byte[] BuildDoubleByte(int recordCount, params (int Index, byte[] Data)[] records)
	{
		var bytes = new byte[recordCount * RecordSize];
		foreach (var (index, data) in records)
		{
			data.CopyTo(bytes, index * RecordSize);
		}

		return bytes;
	}

	static byte[] BuildKanji(int recordCount, params (int Index, byte[] Glyph, byte[]? Tail)[] records)
	{
		var bytes = new byte[recordCount * KanjiRecordSize];
		foreach (var (index, glyph, tail) in records)
		{
			var offset = index * KanjiRecordSize;
			glyph.CopyTo(bytes, offset);
			if (tail is not null)
			{
				tail.CopyTo(bytes, offset + LanguageDatLayout.GlyphSize);
			}
		}

		return bytes;
	}

	[Test]
	public void ReadHangFile_DecodesKoreanLabelsAndPageSlots()
	{
		const int gaIndex = 2_977; // lead 0xB0, trail 0xA1
		const int hanIndex = 7_441; // lead 0xC7, trail 0xD1
		var bytes = BuildDoubleByte(
			LanguageDatLayout.EucKrExpectedRecordCount,
			(gaIndex, CreateGlyph((0, 0))),
			(hanIndex, CreateGlyph((1, 1))));

		var model = LanguageDatCodec.Read(bytes, "hang.dat", NullLogger.Instance);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(model.Format, Is.EqualTo(LanguageDatFormat.DoubleByte));
			Assert.That(model.Encoding, Is.EqualTo(LanguageDatEncoding.EucKr));
			Assert.That(model.RecordSize, Is.EqualTo(24));
			Assert.That(model.PageSize, Is.EqualTo(192));
			Assert.That(model.BaseLead, Is.EqualTo(0xA1));
			Assert.That(model.ExpectedRecordCount, Is.EqualTo(18_240));
			Assert.That(model.PageCount, Is.EqualTo(95));
			Assert.That(model.FileSizeBytes, Is.EqualTo(18_240 * 24));
			Assert.That(model.IsComplete, Is.True);
			Assert.That(model.IsTruncated, Is.False);
			Assert.That(model.HasTail, Is.False);
			Assert.That(model.ActiveGlyphCount, Is.EqualTo(2));
			Assert.That(model.GetPageLead(0), Is.EqualTo(0xA1));
			Assert.That(model.GetPageLead(94), Is.EqualTo(0xFF));
			Assert.That(model.GetPageGlyphs(0), Has.Length.EqualTo(192));
			Assert.That(model.GetPageGlyphs(-1), Is.Empty);
			Assert.That(model.GetPageGlyphs(95), Is.Empty);

			var ga = model.Glyphs[gaIndex];
			Assert.That(ga.Lead, Is.EqualTo(0xB0));
			Assert.That(ga.Trail, Is.EqualTo(0xA1));
			Assert.That(ga.Code, Is.EqualTo("B0A1"));
			Assert.That(ga.Character, Is.EqualTo("\uAC00"));
			Assert.That(ga.IsPadding, Is.False);

			var han = model.Glyphs[hanIndex];
			Assert.That(han.Lead, Is.EqualTo(0xC7));
			Assert.That(han.Trail, Is.EqualTo(0xD1));
			Assert.That(han.Code, Is.EqualTo("C7D1"));
			Assert.That(han.Character, Is.EqualTo("\uD55C"));

			var excludedTrail = model.Glyphs[63];
			Assert.That(excludedTrail.Lead, Is.EqualTo(0xA1));
			Assert.That(excludedTrail.Trail, Is.EqualTo(0x7F));
			Assert.That(excludedTrail.Character, Is.Null);
			Assert.That(excludedTrail.IsPadding, Is.True);
			Assert.That(excludedTrail.IsBlank, Is.True);
		}
	}

	[Test]
	public void ReadChFile_DecodesSimplifiedChineseLabels()
	{
		const int yiIndex = 15_675; // lead 0xD2, trail 0xBB
		const int zhongIndex = 16_464; // lead 0xD6, trail 0xD0
		var bytes = BuildDoubleByte(
			LanguageDatLayout.GbkExpectedRecordCount,
			(yiIndex, CreateGlyph((0, 0))),
			(zhongIndex, CreateGlyph((2, 2))));

		var model = LanguageDatCodec.Read(bytes, "ch.dat", NullLogger.Instance);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(model.Encoding, Is.EqualTo(LanguageDatEncoding.Gbk));
			Assert.That(model.BaseLead, Is.EqualTo(0x81));
			Assert.That(model.PageCount, Is.EqualTo(127));
			Assert.That(model.ExpectedRecordCount, Is.EqualTo(24_384));
			Assert.That(model.IsComplete, Is.True);
			Assert.That(model.GetPageLead(0), Is.EqualTo(0x81));
			Assert.That(model.GetPageLead(126), Is.EqualTo(0xFF));

			var yi = model.Glyphs[yiIndex];
			Assert.That(yi.Lead, Is.EqualTo(0xD2));
			Assert.That(yi.Trail, Is.EqualTo(0xBB));
			Assert.That(yi.Code, Is.EqualTo("D2BB"));
			Assert.That(yi.Character, Is.EqualTo("\u4E00"));

			var zhong = model.Glyphs[zhongIndex];
			Assert.That(zhong.Lead, Is.EqualTo(0xD6));
			Assert.That(zhong.Trail, Is.EqualTo(0xD0));
			Assert.That(zhong.Code, Is.EqualTo("D6D0"));
			Assert.That(zhong.Character, Is.EqualTo("\u4E2D"));

			var excludedTrail = model.Glyphs[63];
			Assert.That(excludedTrail.Lead, Is.EqualTo(0x81));
			Assert.That(excludedTrail.Trail, Is.EqualTo(0x7F));
			Assert.That(excludedTrail.Character, Is.Null);
			Assert.That(excludedTrail.IsPadding, Is.True);
		}
	}

	[Test]
	public void ReadTaiFile_DecodesTraditionalChineseLabels()
	{
		const int yiIndex = 576; // lead 0xA4, trail 0x40
		const int taiIndex = 824; // lead 0xA5, trail 0x78
		const int wanIndex = 7_127; // lead 0xC6, trail 0x57
		var bytes = BuildDoubleByte(
			LanguageDatLayout.Big5ExpectedRecordCount,
			(yiIndex, CreateGlyph((0, 0))),
			(taiIndex, CreateGlyph((1, 1))),
			(wanIndex, CreateGlyph((2, 2))));

		var model = LanguageDatCodec.Read(bytes, "tai.dat", NullLogger.Instance);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(model.Encoding, Is.EqualTo(LanguageDatEncoding.Big5));
			Assert.That(model.BaseLead, Is.EqualTo(0xA1));
			Assert.That(model.PageCount, Is.EqualTo(95));
			Assert.That(model.ExpectedRecordCount, Is.EqualTo(18_240));
			Assert.That(model.IsComplete, Is.True);

			var yi = model.Glyphs[yiIndex];
			Assert.That(yi.Lead, Is.EqualTo(0xA4));
			Assert.That(yi.Trail, Is.EqualTo(0x40));
			Assert.That(yi.Character, Is.EqualTo("\u4E00"));

			var tai = model.Glyphs[taiIndex];
			Assert.That(tai.Lead, Is.EqualTo(0xA5));
			Assert.That(tai.Trail, Is.EqualTo(0x78));
			Assert.That(tai.Character, Is.EqualTo("\u53F0"));

			var wan = model.Glyphs[wanIndex];
			Assert.That(wan.Lead, Is.EqualTo(0xC6));
			Assert.That(wan.Trail, Is.EqualTo(0x57));
			Assert.That(wan.Character, Is.EqualTo("\u7063"));
		}
	}

	[TestCase("ch.dat", LanguageDatEncoding.Gbk)]
	[TestCase("CHS.DAT", LanguageDatEncoding.Gbk)]
	[TestCase("ch-en.dat", LanguageDatEncoding.Gbk)]
	[TestCase("gbk.dat", LanguageDatEncoding.Gbk)]
	[TestCase("hang.dat", LanguageDatEncoding.EucKr)]
	[TestCase("HANGUL.DAT", LanguageDatEncoding.EucKr)]
	[TestCase("tai.dat", LanguageDatEncoding.Big5)]
	[TestCase("TAIWAN.DAT", LanguageDatEncoding.Big5)]
	[TestCase("other.dat", LanguageDatEncoding.Unknown)]
	[TestCase(null, LanguageDatEncoding.Unknown)]
	public void DoubleByte_InferencesEncodingFromFileName(string? fileName, LanguageDatEncoding expected)
	{
		var model = LanguageDatCodec.Read(new byte[RecordSize], fileName);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(model.Format, Is.EqualTo(LanguageDatFormat.DoubleByte));
			Assert.That(model.Encoding, Is.EqualTo(expected));
			Assert.That(model.IsTruncated, Is.True);
		}
	}

	[Test]
	public void DoubleByte_WithoutFileName_InfersGbkForFullSizedFile()
	{
		var bytes = new byte[LanguageDatLayout.GbkExpectedRecordCount * RecordSize];

		var model = LanguageDatCodec.Read(bytes);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(model.Encoding, Is.EqualTo(LanguageDatEncoding.Gbk));
			Assert.That(model.BaseLead, Is.EqualTo(0x81));
			Assert.That(model.PageCount, Is.EqualTo(127));
			Assert.That(model.IsComplete, Is.True);
		}
	}

	[TestCase(null)]
	[TestCase("unknown.dat")]
	public void DoubleByte_WithoutRecognisedFileName_LeavesEncodingUnknown(string? fileName)
	{
		var bytes = new byte[LanguageDatLayout.EucKrExpectedRecordCount * RecordSize];

		var model = LanguageDatCodec.Read(bytes, fileName);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(model.Encoding, Is.EqualTo(LanguageDatEncoding.Unknown));
			Assert.That(model.BaseLead, Is.EqualTo(0xA1));
			Assert.That(model.ExpectedRecordCount, Is.EqualTo(18_240));
			Assert.That(model.PageCount, Is.EqualTo(95));
			Assert.That(model.IsComplete, Is.True);
			Assert.That(model.Glyphs[0].Character, Is.Null);
			Assert.That(model.Glyphs[0].IsPadding, Is.True);
		}
	}

	[Test]
	public void DoubleByte_ExplicitHintsOverrideFileNameAndDetection()
	{
		var bytes = new byte[RecordSize];

		var big5 = LanguageDatCodec.Read(bytes, "hang.dat", NullLogger.Instance, LanguageDatFormat.DoubleByte, LanguageDatEncoding.Big5);
		var gbk = LanguageDatCodec.Read(bytes, "hang.dat", NullLogger.Instance, encodingHint: LanguageDatEncoding.Gbk);
		var unknown = LanguageDatCodec.Read(bytes, "hang.dat", NullLogger.Instance, encodingHint: LanguageDatEncoding.Unknown);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(big5.Encoding, Is.EqualTo(LanguageDatEncoding.Big5));
			Assert.That(big5.BaseLead, Is.EqualTo(0xA1));
			Assert.That(gbk.Encoding, Is.EqualTo(LanguageDatEncoding.Gbk));
			Assert.That(gbk.BaseLead, Is.EqualTo(0x81));
			Assert.That(unknown.Encoding, Is.EqualTo(LanguageDatEncoding.Unknown));
			Assert.That(unknown.BaseLead, Is.EqualTo(0xA1));
		}
	}

	[Test]
	public void DoubleByte_RejectsKanjiHints()
	{
		var bytes = new byte[RecordSize];

		using (Assert.EnterMultipleScope())
		{
			Assert.Throws<InvalidDataException>(() => LanguageDatCodec.Read(bytes, formatHint: LanguageDatFormat.Kanji));
			Assert.Throws<InvalidDataException>(() => LanguageDatCodec.Read(bytes, encodingHint: LanguageDatEncoding.KanjiJis));
		}
	}

	[Test]
	public void DoubleByte_DistinguishesPaddingFromUnmappedDrawnGlyphs()
	{
		var blank = LanguageDatCodec.Read(new byte[RecordSize], "hang.dat");
		var dot = LanguageDatCodec.Read(BuildDoubleByte(1, (0, dotPlaceholder)), "hang.dat");
		var drawn = LanguageDatCodec.Read(BuildDoubleByte(1, (0, CreateGlyph((0, 0)))), "hang.dat");

		using (Assert.EnterMultipleScope())
		{
			var blankGlyph = blank.Glyphs[0];
			Assert.That(blankGlyph.Character, Is.Null);
			Assert.That(blankGlyph.IsBlank, Is.True);
			Assert.That(blankGlyph.IsPlaceholder, Is.True);
			Assert.That(blankGlyph.IsPadding, Is.True);
			Assert.That(blankGlyph.HasPixels, Is.False);

			var dotGlyph = dot.Glyphs[0];
			Assert.That(dotGlyph.Character, Is.Null);
			Assert.That(dotGlyph.IsBlank, Is.False);
			Assert.That(dotGlyph.IsDotPlaceholder, Is.True);
			Assert.That(dotGlyph.IsPlaceholder, Is.True);
			Assert.That(dotGlyph.IsPadding, Is.True);
			Assert.That(dotGlyph.HasPixels, Is.True);

			var drawnGlyph = drawn.Glyphs[0];
			Assert.That(drawnGlyph.Character, Is.Null);
			Assert.That(drawnGlyph.IsPadding, Is.False);
			Assert.That(drawnGlyph.IsPlaceholder, Is.False);
			Assert.That(drawnGlyph.HasPixels, Is.True);
		}
	}

	[Test]
	public void DoubleByte_TruncatedFile_ReportsIncompleteLayout()
	{
		var model = LanguageDatCodec.Read(new byte[RecordSize * 2], "hang.dat", NullLogger.Instance);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(model.Glyphs, Has.Count.EqualTo(2));
			Assert.That(model.PageCount, Is.EqualTo(1));
			Assert.That(model.ExpectedRecordCount, Is.EqualTo(18_240));
			Assert.That(model.IsTruncated, Is.True);
			Assert.That(model.IsComplete, Is.False);
			Assert.That(model.GetPageGlyphs(0), Has.Length.EqualTo(2));
		}
	}

	[Test]
	public void ReadKanjiFile_MapsAsciiAndJisPositions()
	{
		const int asciiSpace = 0;
		const int asciiTilde = 94;
		const int jisRow1Col94 = 190;
		const int row2Col66 = 256;
		const int row5Col87 = 694;
		const int row16Col1 = 992;
		const int row16Col94 = 1_085;
		const int row17Col1 = 1_153;
		const int row17Col64 = 1_217;
		const int row17Col94 = 1_247;
		const int row18Col1 = 1_248;
		const int row47Col1 = 4_993;
		const int row48Col1 = 5_056;
		const int row61Col1 = 6_753;
		const int row63Col1 = 6_944;
		const int row83Col1 = 9_504;
		const int row84Col1 = 9_599;
		const int row84Col6 = 9_604;

		var bytes = BuildKanji(
			LanguageDatLayout.KanjiExpectedRecordCount,
			(asciiSpace, CreateGlyph((0, 0)), kanjiTailA),
			(asciiTilde, CreateGlyph((1, 1)), kanjiTailB),
			(95, CreateGlyph((2, 2)), null),
			(159, CreateGlyph((3, 3)), null),
			(jisRow1Col94, CreateGlyph((4, 4)), null),
			(row2Col66, CreateGlyph((5, 5)), null),
			(366, CreateGlyph((6, 6)), null),
			(671, CreateGlyph((7, 7)), null),
			(row5Col87, CreateGlyph((8, 8)), null),
			(row16Col1, CreateGlyph((9, 9)), null),
			(row16Col94, CreateGlyph((10, 10)), null),
			(1_086, CreateGlyph((11, 11)), null),
			(1_152, CreateGlyph((0, 1)), null),
			(row17Col1, CreateGlyph((1, 2)), null),
			(1_216, CreateGlyph((2, 3)), null),
			(row17Col64, CreateGlyph((3, 4)), null),
			(row17Col94, CreateGlyph((4, 5)), null),
			(row18Col1, CreateGlyph((5, 6)), null),
			(4_929, CreateGlyph((6, 7)), null),
			(row47Col1, CreateGlyph((7, 8)), null),
			(5_044, CreateGlyph((8, 9)), null),
			(5_055, CreateGlyph((9, 10)), null),
			(row48Col1, CreateGlyph((10, 11)), null),
			(5_150, CreateGlyph((0, 2)), null),
			(6_689, CreateGlyph((1, 3)), null),
			(row61Col1, CreateGlyph((2, 4)), null),
			(6_943, CreateGlyph((3, 5)), null),
			(row63Col1, CreateGlyph((4, 6)), null),
			(9_440, CreateGlyph((5, 7)), null),
			(row83Col1, CreateGlyph((6, 8)), null),
			(row84Col1, CreateGlyph((7, 9)), null),
			(row84Col6, CreateGlyph((8, 10)), null));

		var model = LanguageDatCodec.Read(bytes, "kanji.dat", NullLogger.Instance);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(model.Format, Is.EqualTo(LanguageDatFormat.Kanji));
			Assert.That(model.Encoding, Is.EqualTo(LanguageDatEncoding.KanjiJis));
			Assert.That(model.RecordSize, Is.EqualTo(32));
			Assert.That(model.PageSize, Is.EqualTo(256));
			Assert.That(model.BaseLead, Is.EqualTo(0));
			Assert.That(model.ExpectedRecordCount, Is.EqualTo(9_616));
			Assert.That(model.PageCount, Is.EqualTo(38));
			Assert.That(model.FileSizeBytes, Is.EqualTo(9_616 * 32));
			Assert.That(model.IsComplete, Is.True);
			Assert.That(model.IsTruncated, Is.False);
			Assert.That(model.HasTail, Is.True);
			Assert.That(model.GetPageGlyphs(0), Has.Length.EqualTo(256));
			Assert.That(model.GetPageGlyphs(37), Has.Length.EqualTo(144));
			Assert.That(model.GetPageGlyphs(38), Is.Empty);
			Assert.That(model.GetPageLead(0), Is.Null);

			var space = model.Glyphs[asciiSpace];
			Assert.That(space.Code, Is.EqualTo("ASCII 0x20"));
			Assert.That(space.Character, Is.EqualTo(" "));
			Assert.That(space.JisRow, Is.Null);
			Assert.That(space.IsPadding, Is.False);
			Assert.That(space.TailHex, Is.EqualTo("000F123FABCFFFFF"));

			var tilde = model.Glyphs[asciiTilde];
			Assert.That(tilde.Code, Is.EqualTo("ASCII 0x7E"));
			Assert.That(tilde.Character, Is.EqualTo("~"));
			Assert.That(tilde.TailHex, Is.EqualTo("012F456F789FBCDF"));

			var jisRow1 = model.Glyphs[jisRow1Col94];
			Assert.That(jisRow1.Code, Is.EqualTo("JIS 1-94"));
			Assert.That(jisRow1.Character, Is.EqualTo("\u25C7"));
			Assert.That(jisRow1.JisRow, Is.EqualTo(1));
			Assert.That(jisRow1.JisColumn, Is.EqualTo(94));

			var row2 = model.Glyphs[row2Col66];
			Assert.That(row2.Character, Is.EqualTo("\u2252"));
			Assert.That(row2.JisRow, Is.EqualTo(2));
			Assert.That(row2.JisColumn, Is.EqualTo(66));

			var unmapped = model.Glyphs[row5Col87];
			Assert.That(unmapped.Character, Is.Null);
			Assert.That(unmapped.IsPadding, Is.False);
			Assert.That(unmapped.Code, Is.EqualTo("JIS 5-87"));
			Assert.That(unmapped.JisRow, Is.EqualTo(5));
			Assert.That(unmapped.JisColumn, Is.EqualTo(87));

			var row16 = model.Glyphs[row16Col1];
			Assert.That(row16.Character, Is.EqualTo("\u4E9C"));
			Assert.That(row16.JisRow, Is.EqualTo(16));
			Assert.That(row16.JisColumn, Is.EqualTo(1));

			var row16End = model.Glyphs[row16Col94];
			Assert.That(row16End.JisRow, Is.EqualTo(16));
			Assert.That(row16End.JisColumn, Is.EqualTo(94));

			var row17 = model.Glyphs[row17Col1];
			Assert.That(row17.Character, Is.EqualTo("\u9662"));
			Assert.That(row17.JisRow, Is.EqualTo(17));
			Assert.That(row17.JisColumn, Is.EqualTo(1));

			var row17Mid = model.Glyphs[row17Col64];
			Assert.That(row17Mid.JisRow, Is.EqualTo(17));
			Assert.That(row17Mid.JisColumn, Is.EqualTo(64));

			var row17End = model.Glyphs[row17Col94];
			Assert.That(row17End.JisRow, Is.EqualTo(17));
			Assert.That(row17End.JisColumn, Is.EqualTo(94));

			var row18 = model.Glyphs[row18Col1];
			Assert.That(row18.JisRow, Is.EqualTo(18));
			Assert.That(row18.JisColumn, Is.EqualTo(1));

			var row47 = model.Glyphs[row47Col1];
			Assert.That(row47.Character, Is.EqualTo("\u84EE"));
			Assert.That(row47.JisRow, Is.EqualTo(47));
			Assert.That(row47.JisColumn, Is.EqualTo(1));

			var row48 = model.Glyphs[row48Col1];
			Assert.That(row48.Character, Is.EqualTo("\u5F0C"));
			Assert.That(row48.JisRow, Is.EqualTo(48));
			Assert.That(row48.JisColumn, Is.EqualTo(1));

			var row61 = model.Glyphs[row61Col1];
			Assert.That(row61.Character, Is.EqualTo("\u6A97"));
			Assert.That(row61.JisRow, Is.EqualTo(61));

			var row63 = model.Glyphs[row63Col1];
			Assert.That(row63.Character, Is.EqualTo("\u6F3E"));

			var row83 = model.Glyphs[row83Col1];
			Assert.That(row83.Character, Is.EqualTo("\u9D5D"));
			Assert.That(row83.JisRow, Is.EqualTo(83));

			var row84 = model.Glyphs[row84Col1];
			Assert.That(row84.Character, Is.EqualTo("\u582F"));

			var row84Col6Glyph = model.Glyphs[row84Col6];
			Assert.That(row84Col6Glyph.Character, Is.EqualTo("\u7199"));
			Assert.That(row84Col6Glyph.JisRow, Is.EqualTo(84));
			Assert.That(row84Col6Glyph.JisColumn, Is.EqualTo(6));

			foreach (var index in new[] { 95, 159, 366, 671, 1_086, 1_152, 1_216, 4_929, 5_044, 5_055, 5_150, 6_689, 6_943, 9_440 })
			{
				var padding = model.Glyphs[index];
				Assert.That(padding.IsPadding, Is.True, $"index {index}");
				Assert.That(padding.Character, Is.Null, $"index {index}");
				Assert.That(padding.Code, Is.EqualTo("Padding"), $"index {index}");
				Assert.That(padding.JisRow, Is.Null, $"index {index}");
				Assert.That(padding.JisColumn, Is.Null, $"index {index}");
				Assert.That(padding.Tail.Length, Is.EqualTo(8), $"index {index}");
			}
		}
	}

	[Test]
	public void ReadKanjiFile_TruncatedFilePreservesTailsAndRoundTrips()
	{
		var bytes = BuildKanji(
			3,
			(0, CreateGlyph((0, 0)), kanjiTailA),
			(1, dotPlaceholder, kanjiTailB),
			(2, CreateGlyph((11, 11)), null));

		var model = LanguageDatCodec.Read(bytes, "kanji.dat");
		var roundTripped = model.ToBytes();

		using (Assert.EnterMultipleScope())
		{
			Assert.That(model.IsTruncated, Is.True);
			Assert.That(model.IsComplete, Is.False);
			Assert.That(model.PageCount, Is.EqualTo(1));
			Assert.That(model.Glyphs, Has.Count.EqualTo(3));
			Assert.That(model.Glyphs[0].TailHex, Is.EqualTo("000F123FABCFFFFF"));
			Assert.That(model.Glyphs[1].TailHex, Is.EqualTo("012F456F789FBCDF"));
			Assert.That(model.Glyphs[2].Tail.ToArray(), Is.All.EqualTo(0));
			Assert.That(roundTripped, Is.EqualTo(bytes));
		}
	}

	[Test]
	public void KanjiLayout_IsDetectedWithoutFileNameWhenShapeMatches()
	{
		var bytes = BuildKanji(
			4,
			(0, CreateGlyph((0, 0)), kanjiTailA),
			(3, CreateGlyph((11, 11)), kanjiTailB));

		var detected = LanguageDatCodec.Read(bytes);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(detected.Format, Is.EqualTo(LanguageDatFormat.Kanji));
			Assert.That(detected.Encoding, Is.EqualTo(LanguageDatEncoding.KanjiJis));
			Assert.That(detected.Glyphs[3].TailHex, Is.EqualTo("012F456F789FBCDF"));
		}
	}

	[Test]
	public void FileNameHint_OverridesKanjiShapeHeuristic()
	{
		var bytes = new byte[96];
		bytes[0] = 0x80;

		var detected = LanguageDatCodec.Read(bytes);
		var doubleByteByName = LanguageDatCodec.Read(bytes, "hang.dat");
		var doubleByteByHint = LanguageDatCodec.Read(bytes, formatHint: LanguageDatFormat.DoubleByte);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(detected.Format, Is.EqualTo(LanguageDatFormat.Kanji));
			Assert.That(detected.Glyphs, Has.Count.EqualTo(3));
			Assert.That(doubleByteByName.Format, Is.EqualTo(LanguageDatFormat.DoubleByte));
			Assert.That(doubleByteByName.Glyphs, Has.Count.EqualTo(4));
			Assert.That(doubleByteByHint.Format, Is.EqualTo(LanguageDatFormat.DoubleByte));
			Assert.That(doubleByteByHint.Glyphs, Has.Count.EqualTo(4));
		}
	}

	[Test]
	public void ReadKanjiFile_RejectsMalformedInput()
	{
		var validKanji = BuildKanji(1, (0, CreateGlyph((0, 0)), kanjiTailA));

		using (Assert.EnterMultipleScope())
		{
			Assert.Throws<InvalidDataException>(() => LanguageDatCodec.Read(new byte[31], "kanji.dat"));
			Assert.Throws<InvalidDataException>(() => LanguageDatCodec.Read(new byte[(LanguageDatLayout.KanjiExpectedRecordCount + 1) * KanjiRecordSize], "kanji.dat"));
			Assert.Throws<InvalidDataException>(() => LanguageDatCodec.Read(new byte[RecordSize], "kanji.dat"));
			Assert.Throws<InvalidDataException>(() => LanguageDatCodec.Read(validKanji, "kanji.dat", encodingHint: LanguageDatEncoding.Gbk));
		}
	}

	[Test]
	public void Read_RejectsEmptyAndMalformedLengths()
	{
		using (Assert.EnterMultipleScope())
		{
			Assert.Throws<InvalidDataException>(() => LanguageDatCodec.Read(Array.Empty<byte>()));
			Assert.Throws<InvalidDataException>(() => LanguageDatCodec.Read(new byte[1]));
			Assert.Throws<InvalidDataException>(() => LanguageDatCodec.Read(new byte[25]));
			Assert.Throws<InvalidDataException>(() => LanguageDatCodec.Read(new byte[1], "ch.dat"));
			Assert.Throws<InvalidDataException>(() => LanguageDatCodec.Read(new byte[(LanguageDatLayout.EucKrExpectedRecordCount + 1) * RecordSize], "hang.dat"));
		}
	}

	[Test]
	public void CodecAndSawyerStreams_RoundTripVerbatim()
	{
		var doubleBytes = BuildDoubleByte(3, (0, CreateGlyph((0, 0))), (1, dotPlaceholder), (2, CreateGlyph((11, 11))));
		var kanjiBytes = BuildKanji(2, (0, CreateGlyph((0, 0)), kanjiTailA), (1, CreateGlyph((1, 1)), kanjiTailB));

		var doubleModel = SawyerStreamReader.LoadLanguageDat(new MemoryStream(doubleBytes), "hang.dat");
		using var doubleOutput = new MemoryStream();
		SawyerStreamWriter.SaveLanguageDat(doubleOutput, doubleModel);

		using var codecOutput = new MemoryStream();
		LanguageDatCodec.Write(codecOutput, doubleModel);

		var kanjiModel = SawyerStreamReader.LoadLanguageDat(new MemoryStream(kanjiBytes), "kanji.dat");
		using var kanjiOutput = new MemoryStream();
		SawyerStreamWriter.SaveLanguageDat(kanjiOutput, kanjiModel);

		var tempDir = Path.Combine(Path.GetTempPath(), "ObjectEditorTests", Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(tempDir);
		try
		{
			var kanjiPath = Path.Combine(tempDir, "kanji.dat");
			var savedPath = Path.Combine(tempDir, "copy.dat");
			File.WriteAllBytes(kanjiPath, kanjiBytes);

			var fromFile = SawyerStreamReader.LoadLanguageDat(kanjiPath);
			LanguageDatCodec.WriteFile(savedPath, fromFile);
			var fileRoundTrip = File.ReadAllBytes(savedPath);

			using (Assert.EnterMultipleScope())
			{
				Assert.That(doubleOutput.ToArray(), Is.EqualTo(doubleBytes));
				Assert.That(codecOutput.ToArray(), Is.EqualTo(doubleBytes));
				Assert.That(kanjiOutput.ToArray(), Is.EqualTo(kanjiBytes));
				Assert.That(fileRoundTrip, Is.EqualTo(kanjiBytes));
				Assert.That(LanguageDatCodec.ReadFile(savedPath).Glyphs, Has.Count.EqualTo(2));
			}
		}
		finally
		{
			Directory.Delete(tempDir, recursive: true);
		}
	}

	[Test]
	public void LanguageGlyph_ReportsPixelsAndValidation()
	{
		var data = CreateGlyph((0, 0), (11, 5), (5, 3));
		var glyph = new LanguageGlyph(7, data, "ABCD", "X", lead: 0xA1, trail: 0x40);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(glyph.GetRowWord(0), Is.EqualTo(0x8000));
			Assert.That(glyph.GetRowWord(3), Is.EqualTo(0x0400));
			Assert.That(glyph.GetRowWord(5), Is.EqualTo(0x0010));
			Assert.That(glyph.IsPixelSet(0, 0), Is.True);
			Assert.That(glyph.IsPixelSet(5, 3), Is.True);
			Assert.That(glyph.IsPixelSet(11, 5), Is.True);
			Assert.That(glyph.IsPixelSet(4, 3), Is.False);
			Assert.That(glyph.IsPixelSet(-1, 0), Is.False);
			Assert.That(glyph.IsPixelSet(12, 0), Is.False);
			Assert.That(glyph.IsPixelSet(0, 12), Is.False);
			Assert.That(glyph.IsBlank, Is.False);
			Assert.That(glyph.IsDotPlaceholder, Is.False);
			Assert.That(glyph.HasPixels, Is.True);
			Assert.That(glyph.Hex, Is.EqualTo(Convert.ToHexString(data)));
			Assert.That(glyph.TailHex, Is.Null);
			Assert.That(glyph.DisplayLabel, Is.EqualTo("X"));
			Assert.That(glyph.Description, Does.Contain("ABCD").And.Contain("index 7"));

			Assert.Throws<ArgumentOutOfRangeException>(() => glyph.GetRowWord(-1));
			Assert.Throws<ArgumentOutOfRangeException>(() => glyph.GetRowWord(LanguageGlyph.Height));
			Assert.Throws<ArgumentOutOfRangeException>(() => new LanguageGlyph(-1, data, "ABCD"));
			Assert.Throws<ArgumentException>(() => new LanguageGlyph(0, new byte[23], "ABCD"));
			Assert.Throws<ArgumentException>(() => new LanguageGlyph(0, data, "ABCD", tail: new byte[7]));
		}
	}

	[Test]
	public void DotPlaceholder_HasExpectedPixelsAndClassification()
	{
		var glyph = new LanguageGlyph(0, dotPlaceholder, "0040");

		using (Assert.EnterMultipleScope())
		{
			Assert.That(glyph.IsBlank, Is.False);
			Assert.That(glyph.IsDotPlaceholder, Is.True);
			Assert.That(glyph.IsPlaceholder, Is.True);
			Assert.That(glyph.IsPadding, Is.False);
			Assert.That(glyph.HasPixels, Is.True);
			Assert.That(glyph.IsPixelSet(5, 3), Is.True);
			Assert.That(glyph.IsPixelSet(6, 4), Is.True);
			Assert.That(glyph.IsPixelSet(4, 3), Is.False);
			Assert.That(glyph.GetRowWord(3), Is.EqualTo(0x0600));
			Assert.That(glyph.GetRowWord(4), Is.EqualTo(0x0600));
		}
	}

	[Test]
	public void LanguageDat_ProvidesDisplayNames()
	{
		var hang = LanguageDatCodec.Read(new byte[RecordSize], "hang.dat");
		var kanji = LanguageDatCodec.Read(BuildKanji(1), "kanji.dat");
		var unknown = LanguageDatCodec.Read(new byte[RecordSize]);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(hang.FormatDisplayName, Does.Contain("Double-byte"));
			Assert.That(hang.EncodingDisplayName, Does.Contain("EUC-KR"));
			Assert.That(kanji.FormatDisplayName, Does.Contain("Kanji"));
			Assert.That(kanji.EncodingDisplayName, Does.Contain("JIS"));
			Assert.That(unknown.EncodingDisplayName, Does.Contain("Unknown"));
		}
	}
}