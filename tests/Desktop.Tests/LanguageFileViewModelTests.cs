using Avalonia.Headless.NUnit;
using Dat.FileParsing;
using Dat.Types;
using Gui.Models;
using Gui.ViewModels;
using NUnit.Framework;
using System.Reactive;

namespace Tests;

[TestFixture]
public class LanguageFileViewModelTests
{
	const int HangRecordCount = LanguageDatLayout.EucKrExpectedRecordCount;
	const int GaIndex = 2_977; // lead 0xB0, trail 0xA1
	const int HanIndex = 7_441; // lead 0xC7, trail 0xD1

	static readonly byte[] dotPlaceholder =
	[
		0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x06, 0x00,
		0x06, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
		0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
	];

	static readonly byte[] kanjiTailA = [0x00, 0x0F, 0x12, 0x3F, 0xAB, 0xCF, 0xFF, 0xFF];
	static readonly byte[] kanjiTailB = [0x01, 0x2F, 0x45, 0x6F, 0x78, 0x9F, 0xBC, 0xDF];

	static void SetPixel(byte[] glyph, int x, int y)
	{
		var offset = y * 2;
		var word = (ushort)((glyph[offset] << 8) | glyph[offset + 1]);
		word |= (ushort)(1 << (15 - x));
		glyph[offset] = (byte)(word >> 8);
		glyph[offset + 1] = (byte)word;
	}

	static byte[] CreateGlyph(params (int X, int Y)[] pixels)
	{
		var glyph = new byte[LanguageDatLayout.GlyphSize];
		foreach (var (x, y) in pixels)
		{
			SetPixel(glyph, x, y);
		}

		return glyph;
	}

	static byte[] BuildDoubleByte(int recordCount, params (int Index, byte[] Data)[] records)
	{
		var bytes = new byte[recordCount * LanguageDatLayout.DoubleByteRecordSize];
		foreach (var (index, data) in records)
		{
			data.CopyTo(bytes, index * LanguageDatLayout.DoubleByteRecordSize);
		}

		return bytes;
	}

	static byte[] BuildKanji(params (int Index, byte[] Glyph, byte[]? Tail)[] records)
	{
		var bytes = new byte[records.Length == 0 ? 0 : (records.Max(x => x.Index) + 1) * LanguageDatLayout.KanjiRecordSize];
		foreach (var (index, glyph, tail) in records)
		{
			var offset = index * LanguageDatLayout.KanjiRecordSize;
			glyph.CopyTo(bytes, offset);
			tail?.CopyTo(bytes, offset + LanguageDatLayout.GlyphSize);
		}

		return bytes;
	}

	static FileSystemItem LocalFile(string name)
		=> new(name, name, null, null, null, FileLocation.Local);

	static LanguageDat CreateHangModel()
		=> LanguageDatCodec.Read(
			BuildDoubleByte(
				HangRecordCount,
				(0, CreateGlyph((0, 0))),
				(384, dotPlaceholder),
				(GaIndex, CreateGlyph((1, 1))),
				(HanIndex, CreateGlyph((2, 2)))),
			"hang.dat");

	[Test]
	public void HangModel_ShowsSummaryPagesAndFirstDrawnGlyphSelection()
	{
		using var vm = new LanguageFileViewModel(LocalFile("hang.dat"), null!, CreateHangModel());

		using (Assert.EnterMultipleScope())
		{
			Assert.That(vm.HasError, Is.False);
			Assert.That(vm.HasContent, Is.True);
			Assert.That(vm.FormatSummary, Does.Contain("Double-byte").And.Contain("EUC-KR"));
			Assert.That(vm.RecordSummary, Does.Contain("18,240").And.Contain("bytes"));
			Assert.That(vm.HasTruncationWarning, Is.False);
			Assert.That(vm.TruncationWarning, Is.Empty);

			Assert.That(vm.Pages, Has.Count.EqualTo(95));
			Assert.That(vm.Pages[0].Index, Is.EqualTo(0));
			Assert.That(vm.Pages[0].Label, Is.EqualTo("Lead 0xA1"));
			Assert.That(vm.Pages[0].RangeLabel, Is.EqualTo("Lead 0xA1 · 192 slots"));
			Assert.That(vm.Pages[94].Label, Is.EqualTo("Lead 0xFF"));
			Assert.That(vm.SelectedPage, Is.SameAs(vm.Pages[0]));
			Assert.That(vm.PageGlyphs, Has.Count.EqualTo(192));
			Assert.That(vm.PageSummary, Does.Contain("Page 1 of 95"));

			// index 0 has pixels but its codepoint (A1 40) has no Unicode mapping, so it is still drawn
			Assert.That(vm.SelectedGlyph, Is.Not.Null);
			Assert.That(vm.SelectedGlyph!.Index, Is.EqualTo(0));
			Assert.That(vm.SelectedCharacter, Is.EqualTo("(no Unicode mapping)"));
			Assert.That(vm.SelectedCode, Is.EqualTo("A140"));
			Assert.That(vm.SelectedIndex, Is.EqualTo($"{0:N0} (0x0)"));
			Assert.That(vm.SelectedPosition, Is.EqualTo("Lead 0xA1, trail 0x40"));
			Assert.That(vm.SelectedStatus, Is.EqualTo("Mapped slot without a Unicode glyph"));
			Assert.That(vm.SelectedHex, Is.EqualTo(Convert.ToHexString(CreateGlyph((0, 0)))));
			Assert.That(vm.SelectedTailHex, Is.EqualTo("—"));
			Assert.That(vm.HasSelectedGlyph, Is.True);
			Assert.That(vm.HasSelectedTail, Is.False);
		}
	}

	[AvaloniaTest]
	public void SelectingPages_UsesPixelsAndPlaceholderClassification()
	{
		using var vm = new LanguageFileViewModel(LocalFile("hang.dat"), null!, CreateHangModel());

		// page 15 contains the Korean glyph 가 at index 2977
		vm.SelectedPage = vm.Pages[15];

		using (Assert.EnterMultipleScope())
		{
			Assert.That(vm.PageGlyphs, Has.Count.EqualTo(192));
			Assert.That(vm.SelectedGlyph?.Index, Is.EqualTo(GaIndex));
			Assert.That(vm.SelectedCharacter, Is.EqualTo("가"));
			Assert.That(vm.SelectedCode, Is.EqualTo("B0A1"));
			Assert.That(vm.SelectedPosition, Is.EqualTo("Lead 0xB0, trail 0xA1"));
			Assert.That(vm.SelectedStatus, Is.EqualTo("Glyph"));
			Assert.That(vm.SelectedIndex, Is.EqualTo($"{GaIndex:N0} (0x{GaIndex:X})"));
			Assert.That(vm.SelectedHex, Is.EqualTo(Convert.ToHexString(CreateGlyph((1, 1)))));
		}

		// page 1 is all blank, so selection falls back to the first (padding) glyph
		vm.SelectedPage = vm.Pages[1];

		using (Assert.EnterMultipleScope())
		{
			Assert.That(vm.SelectedGlyph?.Index, Is.EqualTo(192));
			Assert.That(vm.SelectedCharacter, Is.EqualTo("(blank padding)"));
			Assert.That(vm.SelectedCode, Is.EqualTo("A240"));
			Assert.That(vm.SelectedStatus, Is.EqualTo("Padding (blank)"));
		}

		// page 2 contains only a dot placeholder, which is padding despite having pixels
		vm.SelectedPage = vm.Pages[2];

		using (Assert.EnterMultipleScope())
		{
			Assert.That(vm.SelectedGlyph?.Index, Is.EqualTo(384));
			Assert.That(vm.SelectedGlyph!.IsPadding, Is.True);
			Assert.That(vm.SelectedGlyph.IsDotPlaceholder, Is.True);
			Assert.That(vm.SelectedCharacter, Is.EqualTo("(dot placeholder)"));
			Assert.That(vm.SelectedCode, Is.EqualTo("A340"));
			Assert.That(vm.SelectedStatus, Is.EqualTo("Padding (dot placeholder)"));
			Assert.That(vm.SelectedHex, Is.EqualTo(Convert.ToHexString(dotPlaceholder)));
		}
	}

	[AvaloniaTest]
	public void PagingCommands_NavigateAndClampAtBounds()
	{
		using var vm = new LanguageFileViewModel(LocalFile("hang.dat"), null!, CreateHangModel());

		Assert.That(vm.CanGoToPreviousPage, Is.False);
		Assert.That(vm.CanGoToNextPage, Is.True);

		vm.PreviousPageCommand.Execute().Subscribe(_ => { });
		Assert.That(vm.SelectedPage?.Index, Is.EqualTo(0));

		vm.NextPageCommand.Execute().Subscribe(_ => { });

		using (Assert.EnterMultipleScope())
		{
			Assert.That(vm.SelectedPage?.Index, Is.EqualTo(1));
			Assert.That(vm.CanGoToPreviousPage, Is.True);
			Assert.That(vm.CanGoToNextPage, Is.True);
			Assert.That(vm.PageGlyphs, Has.Count.EqualTo(192));
		}

		while (vm.CanGoToNextPage)
		{
			vm.NextPageCommand.Execute().Subscribe(_ => { });
		}

		using (Assert.EnterMultipleScope())
		{
			Assert.That(vm.SelectedPage?.Index, Is.EqualTo(94));
			Assert.That(vm.Pages[94].Label, Is.EqualTo("Lead 0xFF"));
			Assert.That(vm.CanGoToNextPage, Is.False);
			Assert.That(vm.PageSummary, Does.Contain("Page 95 of 95"));
		}

		vm.NextPageCommand.Execute().Subscribe(_ => { });
		Assert.That(vm.SelectedPage?.Index, Is.EqualTo(94));

		vm.PreviousPageCommand.Execute().Subscribe(_ => { });
		Assert.That(vm.SelectedPage?.Index, Is.EqualTo(93));
	}

	[AvaloniaTest]
	public void Search_FindsGlyphsByCharacterCodeAndIndexAndNavigates()
	{
		using var vm = new LanguageFileViewModel(LocalFile("hang.dat"), null!, CreateHangModel());

		Assert.That(vm.IsSearchActive, Is.False);
		Assert.That(vm.SearchResults, Is.Empty);

		vm.SearchText = "한";

		using (Assert.EnterMultipleScope())
		{
			Assert.That(vm.IsSearchActive, Is.True);
			Assert.That(vm.SearchResults, Has.Count.EqualTo(1));
			Assert.That(vm.SearchResults[0].Index, Is.EqualTo(HanIndex));
			Assert.That(vm.SearchSummary, Is.EqualTo("1 match for \"한\"."));
		}

		vm.SelectedSearchResult = vm.SearchResults[0];

		using (Assert.EnterMultipleScope())
		{
			Assert.That(vm.SelectedPage?.Index, Is.EqualTo(38));
			Assert.That(vm.SelectedGlyph?.Index, Is.EqualTo(HanIndex));
			Assert.That(vm.SelectedCharacter, Is.EqualTo("한"));
			Assert.That(vm.SelectedCode, Is.EqualTo("C7D1"));
		}

		vm.SearchText = "b0a1";
		Assert.That(vm.SearchResults.Select(x => x.Index), Is.EqualTo(new[] { GaIndex }));

		vm.SearchText = $"{GaIndex}";
		Assert.That(vm.SearchResults.Select(x => x.Index), Is.EqualTo(new[] { GaIndex }));

		vm.SearchText = "A";

		using (Assert.EnterMultipleScope())
		{
			Assert.That(vm.SearchResults, Has.Count.EqualTo(200));
			var expectedTotal = vm.Model.Glyphs.Count(static glyph =>
				glyph.Character?.Contains("A", StringComparison.OrdinalIgnoreCase) == true
				|| glyph.Code.Contains("A", StringComparison.OrdinalIgnoreCase));
			Assert.That(expectedTotal, Is.GreaterThan(200));
			Assert.That(vm.SearchSummary, Is.EqualTo($"Showing {200:N0} of {expectedTotal:N0} matches for \"A\"."));
		}

		vm.SearchText = "zzz";

		using (Assert.EnterMultipleScope())
		{
			Assert.That(vm.IsSearchActive, Is.True);
			Assert.That(vm.SearchResults, Is.Empty);
			Assert.That(vm.SearchSummary, Is.EqualTo("No glyphs match \"zzz\"."));
		}

		vm.ClearSearchCommand.Execute().Subscribe(_ => { });

		using (Assert.EnterMultipleScope())
		{
			Assert.That(vm.SearchText, Is.Empty);
			Assert.That(vm.IsSearchActive, Is.False);
			Assert.That(vm.SearchResults, Is.Empty);
			Assert.That(vm.SearchSummary, Is.Empty);
			Assert.That(vm.SelectedSearchResult, Is.Null);
		}
	}

	[AvaloniaTest]
	public void KanjiModel_ShowsTruncationTailAndAsciiPosition()
	{
		var bytes = BuildKanji(
			(0, CreateGlyph((0, 0)), kanjiTailA),
			(1, CreateGlyph((1, 1)), kanjiTailB),
			(2, CreateGlyph((2, 2)), null));
		var model = LanguageDatCodec.Read(bytes, "kanji.dat");
		using var vm = new LanguageFileViewModel(LocalFile("kanji.dat"), null!, model);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(vm.HasContent, Is.True);
			Assert.That(vm.HasError, Is.False);
			Assert.That(vm.FormatSummary, Does.Contain("Kanji").And.Contain("JIS"));
			Assert.That(vm.HasTruncationWarning, Is.True);
			Assert.That(vm.TruncationWarning, Is.EqualTo($"Truncated: {3:N0} of {LanguageDatLayout.KanjiExpectedRecordCount:N0} expected records present."));
			Assert.That(vm.Pages, Has.Count.EqualTo(1));
			Assert.That(vm.Pages[0].Label, Is.EqualTo("Page 1 (0–2)"));
			Assert.That(vm.Pages[0].RangeLabel, Is.EqualTo("records 0–2"));
			Assert.That(vm.PageSummary, Is.EqualTo("Page 1 of 1 · records 0–2 · 3 entries"));
			Assert.That(vm.PageGlyphs, Has.Count.EqualTo(3));

			Assert.That(vm.SelectedGlyph?.Index, Is.EqualTo(0));
			Assert.That(vm.SelectedCharacter, Is.EqualTo(" "));
			Assert.That(vm.SelectedCode, Is.EqualTo("ASCII 0x20"));
			Assert.That(vm.SelectedPosition, Is.EqualTo("ASCII 0x20"));
			Assert.That(vm.SelectedStatus, Is.EqualTo("Glyph"));
			Assert.That(vm.HasSelectedTail, Is.True);
			Assert.That(vm.SelectedTailHex, Is.EqualTo("000F123FABCFFFFF"));
		}

		vm.SelectedGlyph = vm.PageGlyphs[1];

		using (Assert.EnterMultipleScope())
		{
			Assert.That(vm.SelectedCharacter, Is.EqualTo("!"));
			Assert.That(vm.SelectedCode, Is.EqualTo("ASCII 0x21"));
			Assert.That(vm.SelectedTailHex, Is.EqualTo("012F456F789FBCDF"));
		}

		vm.SelectedGlyph = vm.PageGlyphs[2];
		Assert.That(vm.SelectedTailHex, Is.EqualTo("0000000000000000"));
	}

	[Test]
	public void ErrorState_ExposesMessageAndHidesContent()
	{
		using var vm = new LanguageFileViewModel(LocalFile("kanji.dat"), null!, null, "Failed to load language DAT: boom");

		using (Assert.EnterMultipleScope())
		{
			Assert.That(vm.HasError, Is.True);
			Assert.That(vm.HasContent, Is.False);
			Assert.That(vm.ErrorMessage, Is.EqualTo("Failed to load language DAT: boom"));
			Assert.That(vm.FormatSummary, Is.Empty);
			Assert.That(vm.RecordSummary, Is.Empty);
			Assert.That(vm.TruncationWarning, Is.Empty);
			Assert.That(vm.HasTruncationWarning, Is.False);
			Assert.That(vm.PageSummary, Is.Empty);
			Assert.That(vm.Pages, Is.Empty);
			Assert.That(vm.SelectedPage, Is.Null);
			Assert.That(vm.PageGlyphs, Is.Empty);
			Assert.That(vm.SelectedGlyph, Is.Null);
			Assert.That(vm.CanGoToPreviousPage, Is.False);
			Assert.That(vm.CanGoToNextPage, Is.False);
			Assert.That(vm.HasSelectedGlyph, Is.False);
			Assert.That(vm.HasSelectedTail, Is.False);
			Assert.That(vm.SelectedCharacter, Is.EqualTo("—"));
			Assert.That(vm.SelectedCode, Is.EqualTo("—"));
			Assert.That(vm.SelectedIndex, Is.EqualTo("—"));
			Assert.That(vm.SelectedPosition, Is.EqualTo("—"));
			Assert.That(vm.SelectedStatus, Is.EqualTo("—"));
			Assert.That(vm.SelectedHex, Is.EqualTo("—"));
			Assert.That(vm.SelectedTailHex, Is.EqualTo("—"));
			Assert.That(vm.SearchText, Is.Empty);
			Assert.That(vm.SearchResults, Is.Empty);
			Assert.That(vm.SearchSummary, Is.Empty);
			Assert.That(vm.IsSearchActive, Is.False);
		}
	}
}