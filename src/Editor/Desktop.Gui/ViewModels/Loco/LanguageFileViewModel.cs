using Dat.FileParsing;
using Dat.Types;
using Gui.Models;
using Microsoft.Extensions.Logging;
using ReactiveUI;
using ReactiveUI.Fody.Helpers;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reactive;
using System.Reactive.Disposables;
using System.Reactive.Disposables.Fluent;
using System.Threading.Tasks;

using System.Diagnostics.CodeAnalysis;

namespace Gui.ViewModels;

public sealed record LanguagePageItem(int Index, string Label, string RangeLabel);

[UnconditionalSuppressMessage("Trimming", "IL2026", Justification = TrimmingJustifications.ReactiveUi)]
public class LanguageFileViewModel : BaseFileViewModel<LanguageDat>
{
	const int MaxSearchResults = 200;

	static readonly string[] selectedGlyphProperties =
	[
		nameof(HasSelectedGlyph),
		nameof(HasSelectedTail),
		nameof(SelectedCharacter),
		nameof(SelectedCode),
		nameof(SelectedIndex),
		nameof(SelectedPosition),
		nameof(SelectedStatus),
		nameof(SelectedHex),
		nameof(SelectedTailHex),
	];

	readonly CompositeDisposable subscriptions = [];

	public LanguageFileViewModel(FileSystemItem currentFile, ObjectEditorContext editorContext)
		: base(currentFile, editorContext)
	{
		InitialiseCommands();
		InitialiseSubscriptions();
		Load();
	}

	internal LanguageFileViewModel(FileSystemItem currentFile, ObjectEditorContext editorContext, LanguageDat? model, string? errorMessage = null)
		: base(currentFile, editorContext, model)
	{
		InitialiseCommands();
		InitialiseSubscriptions();
		if (errorMessage is not null)
		{
			SetError(errorMessage);
		}
		else
		{
			ApplyModel(model);
		}
	}

	protected override bool UseSaveWizard => false;

	[Reactive]
	public string? ErrorMessage { get; set; }

	public bool HasError => !string.IsNullOrEmpty(ErrorMessage);
	public bool HasContent => Model is not null && !HasError;

	[Reactive]
	public string SearchText { get; set; } = string.Empty;

	[Reactive]
	public LanguagePageItem? SelectedPage { get; set; }

	[Reactive]
	public IReadOnlyList<LanguageGlyph> PageGlyphs { get; set; } = [];

	[Reactive]
	public LanguageGlyph? SelectedGlyph { get; set; }

	[Reactive]
	public IReadOnlyList<LanguageGlyph> SearchResults { get; set; } = [];

	[Reactive]
	public LanguageGlyph? SelectedSearchResult { get; set; }

	[Reactive]
	public string SearchSummary { get; set; } = string.Empty;

	[Reactive]
	public bool IsSearchActive { get; set; }

	public ObservableCollection<LanguagePageItem> Pages { get; } = [];

	public ReactiveCommand<Unit, Unit> PreviousPageCommand { get; private set; } = null!;
	public ReactiveCommand<Unit, Unit> NextPageCommand { get; private set; } = null!;
	public ReactiveCommand<Unit, Unit> ClearSearchCommand { get; private set; } = null!;

	public string FormatSummary
		=> Model is null ? string.Empty : $"{Model.FormatDisplayName} · {Model.EncodingDisplayName}";

	public string RecordSummary
		=> Model is null
			? string.Empty
			: $"{Model.Glyphs.Count:N0} records ({Model.FileSizeBytes:N0} bytes) · {Model.ActiveGlyphCount:N0} drawn glyphs · {Model.CharacterCount:N0} mapped characters";

	public string TruncationWarning
		=> Model is { IsTruncated: true } model
			? $"Truncated: {model.Glyphs.Count:N0} of {model.ExpectedRecordCount:N0} expected records present."
			: string.Empty;

	public bool HasTruncationWarning => Model?.IsTruncated == true;

	public string PageSummary
		=> Model is null || SelectedPage is null
			? string.Empty
			: $"Page {SelectedPage.Index + 1} of {Pages.Count} · {SelectedPage.RangeLabel} · {PageGlyphs.Count} entries";

	public bool CanGoToPreviousPage => SelectedPage is { Index: > 0 };
	public bool CanGoToNextPage => Model is { } model && SelectedPage is { } page && page.Index < model.PageCount - 1;

	public bool HasSelectedGlyph => SelectedGlyph is not null;
	public bool HasSelectedTail => SelectedGlyph?.TailHex is not null;

	public string SelectedCharacter
		=> SelectedGlyph switch
		{
			null => "—",
			{ Character: not null } glyph => glyph.Character!,
			{ IsPadding: true } glyph => glyph.IsBlank ? "(blank padding)" : "(dot placeholder)",
			_ => "(no Unicode mapping)",
		};

	public string SelectedCode => SelectedGlyph?.Code ?? "—";

	public string SelectedIndex
		=> SelectedGlyph is null ? "—" : $"{SelectedGlyph.Index:N0} (0x{SelectedGlyph.Index:X})";

	public string SelectedPosition
		=> SelectedGlyph switch
		{
			null => "—",
			{ Lead: int lead, Trail: int trail } => $"Lead 0x{lead:X2}, trail 0x{trail:X2}",
			{ JisRow: int row, JisColumn: int column } => $"JIS X 0208 row {row}, column {column}",
			{ Index: <= 94 } glyph => $"ASCII 0x{0x20 + glyph.Index:X2}",
			_ => "—",
		};

	public string SelectedStatus
		=> SelectedGlyph switch
		{
			null => "—",
			{ IsPadding: true } glyph => glyph.IsBlank ? "Padding (blank)" : "Padding (dot placeholder)",
			{ Character: null } => "Mapped slot without a Unicode glyph",
			_ => "Glyph",
		};

	public string SelectedHex => SelectedGlyph?.Hex ?? "—";
	public string SelectedTailHex => SelectedGlyph?.TailHex ?? "—";

	void InitialiseCommands()
	{
		PreviousPageCommand = ReactiveCommand.Create(GoToPreviousPage);
		NextPageCommand = ReactiveCommand.Create(GoToNextPage);
		ClearSearchCommand = ReactiveCommand.Create(() => { SearchText = string.Empty; });
	}

	void InitialiseSubscriptions()
	{
		this.WhenAnyValue(x => x.SelectedPage)
			.Subscribe(UpdateSelectedPage)
			.DisposeWith(subscriptions);

		this.WhenAnyValue(x => x.SelectedGlyph)
			.Subscribe(_ => RaisePropertiesChanged(selectedGlyphProperties))
			.DisposeWith(subscriptions);

		this.WhenAnyValue(x => x.SearchText)
			.Subscribe(UpdateSearch)
			.DisposeWith(subscriptions);

		this.WhenAnyValue(x => x.SelectedSearchResult)
			.Subscribe(NavigateToSearchResult)
			.DisposeWith(subscriptions);
	}

	public override void Load()
	{
		ErrorMessage = null;
		if (string.IsNullOrWhiteSpace(CurrentFile?.FileName))
		{
			const string message = "The language file has no local file name to load.";
			Logger.LogError("{Message}", message);
			SetError(message);
			return;
		}

		try
		{
			Logger.LogInformation("Loading language DAT from {FileName}", CurrentFile.FileName);
			ApplyModel(SawyerStreamReader.LoadLanguageDat(CurrentFile.FileName, Logger));
		}
		catch (Exception ex)
		{
			Logger.LogError(ex, "Failed to load language DAT from {FileName}", CurrentFile.FileName);
			SetError($"Failed to load language DAT: {ex.Message}");
		}
	}

	void ApplyModel(LanguageDat? model)
	{
		ErrorMessage = null;
		Model = model!;

		SelectedPage = null;
		Pages.Clear();

		if (model is not null)
		{
			for (var i = 0; i < model.PageCount; i++)
			{
				Pages.Add(CreatePageItem(model, i));
			}
		}

		SelectedPage = Pages.Count > 0 ? Pages[0] : null;
		RaisePropertiesChanged(
			nameof(HasError),
			nameof(HasContent),
			nameof(FormatSummary),
			nameof(RecordSummary),
			nameof(TruncationWarning),
			nameof(HasTruncationWarning),
			nameof(PageSummary),
			nameof(CanGoToPreviousPage),
			nameof(CanGoToNextPage));
	}

	void SetError(string message)
	{
		ErrorMessage = message;
		Model = null!;
		SelectedPage = null;
		Pages.Clear();
		PageGlyphs = [];
		SelectedGlyph = null;
		SearchText = string.Empty;
		SearchResults = [];
		SelectedSearchResult = null;
		SearchSummary = string.Empty;
		IsSearchActive = false;
		RaisePropertiesChanged(
			nameof(HasError),
			nameof(HasContent),
			nameof(FormatSummary),
			nameof(RecordSummary),
			nameof(TruncationWarning),
			nameof(HasTruncationWarning),
			nameof(PageSummary),
			nameof(CanGoToPreviousPage),
			nameof(CanGoToNextPage));
	}

	static LanguagePageItem CreatePageItem(LanguageDat model, int pageIndex)
	{
		var start = pageIndex * model.PageSize;
		var end = Math.Min(model.Glyphs.Count, start + model.PageSize) - 1;
		if (model.Format == LanguageDatFormat.DoubleByte && model.GetPageLead(pageIndex) is int lead)
		{
			var slots = Math.Min(model.PageSize, model.Glyphs.Count - start);
			return new LanguagePageItem(pageIndex, $"Lead 0x{lead:X2}", $"Lead 0x{lead:X2} · {slots} slots");
		}

		return new LanguagePageItem(pageIndex, $"Page {pageIndex + 1} ({start}–{end})", $"records {start}–{end}");
	}

	void UpdateSelectedPage(LanguagePageItem? page)
	{
		var model = Model;
		if (model is null || page is null || page.Index < 0 || page.Index >= model.PageCount)
		{
			PageGlyphs = [];
			SelectedGlyph = null;
			RaisePropertiesChanged(nameof(PageSummary), nameof(CanGoToPreviousPage), nameof(CanGoToNextPage));
			return;
		}

		var glyphs = model.GetPageGlyphs(page.Index);
		PageGlyphs = glyphs;
		SelectedGlyph = glyphs.FirstOrDefault(static glyph => !glyph.IsPadding && glyph.HasPixels)
			?? glyphs.FirstOrDefault();
		RaisePropertiesChanged(nameof(PageSummary), nameof(CanGoToPreviousPage), nameof(CanGoToNextPage));
	}

	void GoToPreviousPage()
	{
		if (CanGoToPreviousPage && SelectedPage is { } page)
		{
			SelectedPage = Pages[page.Index - 1];
		}
	}

	void GoToNextPage()
	{
		if (CanGoToNextPage && SelectedPage is { } page)
		{
			SelectedPage = Pages[page.Index + 1];
		}
	}

	void UpdateSearch(string? searchText)
	{
		var model = Model;
		var query = searchText?.Trim();
		if (model is null || string.IsNullOrEmpty(query))
		{
			SearchResults = [];
			SelectedSearchResult = null;
			SearchSummary = string.Empty;
			IsSearchActive = false;
			return;
		}

		var matches = new List<LanguageGlyph>(MaxSearchResults);
		var total = 0;
		foreach (var glyph in model.Glyphs)
		{
			if (!MatchesSearch(glyph, query))
			{
				continue;
			}

			total++;
			if (matches.Count < MaxSearchResults)
			{
				matches.Add(glyph);
			}
		}

		SelectedSearchResult = null;
		SearchResults = matches;
		SearchSummary = total == 0
			? $"No glyphs match \"{query}\"."
			: total > matches.Count
				? $"Showing {matches.Count:N0} of {total:N0} matches for \"{query}\"."
				: $"{total:N0} {(total == 1 ? "match" : "matches")} for \"{query}\".";
		IsSearchActive = true;
	}

	static bool MatchesSearch(LanguageGlyph glyph, string query)
		=> glyph.Character?.Contains(query, StringComparison.OrdinalIgnoreCase) == true
			|| glyph.Code.Contains(query, StringComparison.OrdinalIgnoreCase)
			|| glyph.Index.ToString(CultureInfo.InvariantCulture).Equals(query, StringComparison.Ordinal);

	void NavigateToSearchResult(LanguageGlyph? glyph)
	{
		var model = Model;
		if (model is null || glyph is null)
		{
			return;
		}

		var pageIndex = glyph.Index / model.PageSize;
		if (pageIndex >= 0 && pageIndex < Pages.Count && SelectedPage?.Index != pageIndex)
		{
			SelectedPage = Pages[pageIndex];
		}

		SelectedGlyph = glyph;
	}

	public override void Save()
	{
		if (Model is null)
		{
			Logger.LogError("Language DAT was not loaded, unable to save");
			return;
		}

		var savePath = CurrentFile.FileLocation == FileLocation.Local && !string.IsNullOrWhiteSpace(CurrentFile.FileName)
			? CurrentFile.FileName
			: Path.Combine(EditorContext.Settings.DownloadFolder, Path.ChangeExtension(CurrentFile.DisplayName ?? string.Empty, ".dat"));

		Logger.LogInformation("Saving language DAT to {SavePath}", savePath);
		try
		{
			SawyerStreamWriter.SaveLanguageDat(savePath, Model);
		}
		catch (Exception ex)
		{
			Logger.LogError(ex, "Failed to save language DAT to {SavePath}", savePath);
		}
	}

	public override async Task<string?> SaveAsAsync(SaveParameters saveParameters)
	{
		if (Model is null)
		{
			Logger.LogError("Language DAT was not loaded, unable to save");
			return null;
		}

		var saveFile = await PlatformSpecific.SaveFilePicker(PlatformSpecific.DatFileTypes);
		if (saveFile == null)
		{
			return null;
		}

		var savePath = saveFile.Path.LocalPath;
		Logger.LogInformation("Saving language DAT to {SavePath}", savePath);
		try
		{
			SawyerStreamWriter.SaveLanguageDat(savePath, Model);
		}
		catch (Exception ex)
		{
			Logger.LogError(ex, "Failed to save language DAT to {SavePath}", savePath);
			return null;
		}

		AdoptSavedFile(savePath);
		return savePath;
	}

	protected override void Dispose(bool disposing)
	{
		if (disposing)
		{
			subscriptions.Dispose();
		}

		base.Dispose(disposing);
	}
}
