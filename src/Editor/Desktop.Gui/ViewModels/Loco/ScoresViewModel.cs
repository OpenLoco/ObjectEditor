using Avalonia.Media.Imaging;
using Dat.Types.Scores;
using Definitions.ObjectModels.Graphics;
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
using System.Reactive.Disposables;
using System.Reactive.Disposables.Fluent;
using System.Reactive.Linq;
using System.Threading.Tasks;

using System.Diagnostics.CodeAnalysis;

namespace Gui.ViewModels;

[UnconditionalSuppressMessage("Trimming", "IL2026", Justification = TrimmingJustifications.ReactiveUi)]
public sealed class ScoresViewModel : BaseFileViewModel<ScoresFile>
{
	const string AllCategoriesLabel = "All categories";
	const string AllStatusesLabel = "All statuses";
	const string CompletedStatusLabel = "Completed";
	const string NotCompletedStatusLabel = "Not completed";

	readonly CompositeDisposable subscriptions = [];
	readonly List<ScoresEntryViewModel> allEntries = [];

	public ScoresViewModel(FileSystemItem currentFile, ObjectEditorContext editorContext)
		: base(currentFile, editorContext)
	{
		Initialise();
		Load();
	}

	/// <summary>Creates a view model around an already parsed model (used by tests).</summary>
	public ScoresViewModel(FileSystemItem currentFile, ObjectEditorContext editorContext, ScoresFile model)
		: base(currentFile, editorContext, model)
	{
		Initialise();
		ApplyModel();
	}

	[Reactive]
	public string SearchText { get; set; } = string.Empty;

	[Reactive]
	public ScoresCategoryOption SelectedCategory { get; set; } = new(null, AllCategoriesLabel);

	[Reactive]
	public string SelectedStatus { get; set; } = AllStatusesLabel;

	[Reactive]
	public string SelectedSort { get; set; } = "Scenario name";

	[Reactive]
	public ScoresEntryViewModel? SelectedEntry { get; set; }

	[Reactive]
	public Bitmap? PreviewBitmap { get; set; }

	[Reactive]
	public bool HasPreview { get; set; }

	[Reactive]
	public string PreviewStatus { get; set; } = "No scenario selected";

	[Reactive]
	public bool HasLoadError { get; set; }

	[Reactive]
	public string? LoadError { get; set; }

	[Reactive]
	public string HeaderSummary { get; set; } = "No scores file loaded";

	[Reactive]
	public string HeaderDetail { get; set; } = string.Empty;

	[Reactive]
	public string EntryCountText { get; set; } = "No scenarios";

	[Reactive]
	public bool HasNoEntries { get; set; } = true;

	public ObservableCollection<ScoresEntryViewModel> Entries { get; } = [];
	public ObservableCollection<ScoresCategoryOption> CategoryOptions { get; } = [];
	public IReadOnlyList<string> StatusOptions { get; } = [AllStatusesLabel, CompletedStatusLabel, NotCompletedStatusLabel];
	public IReadOnlyList<string> SortOptions { get; } = ["Scenario name", "Filename", "Start year", "Completed months", "Category"];

	void Initialise()
	{
		CategoryOptions.Add(new ScoresCategoryOption(null, AllCategoriesLabel));

		_ = this.WhenAnyValue(x => x.SearchText, x => x.SelectedCategory, x => x.SelectedStatus, x => x.SelectedSort)
			.Subscribe(_ => RefreshEntries())
			.DisposeWith(subscriptions);

		_ = this.WhenAnyValue(x => x.SelectedEntry)
			.Subscribe(UpdatePreview)
			.DisposeWith(subscriptions);
	}

	public override void Load()
	{
		Logger.LogInformation("Loading scores from {FileName}", CurrentFile.FileName);
		if (string.IsNullOrEmpty(CurrentFile.FileName))
		{
			SetLoadError("The scores file name is empty.");
			return;
		}

		try
		{
			var model = ScoresFile.ReadFile(CurrentFile.FileName);
			Model = model;
			ApplyModel();
			Logger.LogInformation("Loaded {Count} scenario(s) from {FileName}", model.Scenarios.Count, CurrentFile.FileName);
		}
		catch (Exception ex)
		{
			Logger.LogError(ex, "Unable to load scores file {FileName}", CurrentFile.FileName);
			SetLoadError(ex.Message);
		}
	}

	void SetLoadError(string message)
	{
		DisposePreview();
		allEntries.Clear();
		Entries.Clear();
		SelectedEntry = null;
		HasLoadError = true;
		LoadError = message;
		HeaderSummary = "Unable to load scores file";
		HeaderDetail = string.Empty;
		EntryCountText = "No scenarios loaded";
		HasNoEntries = true;
	}

	void ApplyModel()
	{
		HasLoadError = false;
		LoadError = null;

		allEntries.Clear();
		if (Model?.Scenarios != null)
		{
			for (var i = 0; i < Model.Scenarios.Count; i++)
			{
				allEntries.Add(new ScoresEntryViewModel(Model.Scenarios[i], i));
			}
		}

		var header = Model?.Header ?? ScoresHeader.Create(0, 0);
		HeaderSummary = $"Locomotion scores index · version {header.Version}";
		var trailing = Model?.TrailingData.Length ?? 0;
		HeaderDetail = $"{FormatNumber(header.NumScenarios)} scenario {Plural(header.NumScenarios, "entry", "entries")} · "
			+ $"{FormatNumber(header.NumFiles)} {Plural(header.NumFiles, "file", "files")} in scenario folder · "
			+ $"folder size {FormatNumber(header.TotalFileSize)} bytes"
			+ (trailing > 0 ? $" · {FormatNumber((ulong)trailing)} trailing {Plural((uint)trailing, "byte", "bytes")} preserved" : string.Empty);

		var selectedCategory = SelectedCategory ?? new ScoresCategoryOption(null, AllCategoriesLabel);
		CategoryOptions.Clear();
		CategoryOptions.Add(new ScoresCategoryOption(null, AllCategoriesLabel));
		foreach (var category in allEntries.Select(x => x.Model.Category).Distinct().OrderBy(x => x))
		{
			CategoryOptions.Add(new ScoresCategoryOption(category, ScoresEntryViewModel.FormatCategory(category)));
		}

		SelectedCategory = CategoryOptions.FirstOrDefault(x => x.Category == selectedCategory.Category) ?? CategoryOptions[0];
		SelectedStatus = StatusOptions.Contains(SelectedStatus) ? SelectedStatus : AllStatusesLabel;
		SelectedSort = SortOptions.Contains(SelectedSort) ? SelectedSort : SortOptions[0];

		RefreshEntries();
	}

	void RefreshEntries()
	{
		IEnumerable<ScoresEntryViewModel> query = allEntries;

		var term = SearchText?.Trim();
		if (!string.IsNullOrEmpty(term))
		{
			query = query.Where(x => x.Matches(term));
		}

		if (SelectedCategory?.Category is byte category)
		{
			query = query.Where(x => x.Model.Category == category);
		}

		if (SelectedStatus == CompletedStatusLabel)
		{
			query = query.Where(x => x.IsCompleted);
		}
		else if (SelectedStatus == NotCompletedStatusLabel)
		{
			query = query.Where(x => !x.IsCompleted);
		}

		query = SelectedSort switch
		{
			"Filename" => query.OrderBy(x => x.Filename, StringComparer.OrdinalIgnoreCase).ThenBy(x => x.DisplayName, StringComparer.OrdinalIgnoreCase),
			"Start year" => query.OrderBy(x => x.Model.StartYear).ThenBy(x => x.DisplayName, StringComparer.OrdinalIgnoreCase),
			"Completed months" => query.OrderByDescending(x => x.Model.CompletedMonths).ThenBy(x => x.DisplayName, StringComparer.OrdinalIgnoreCase),
			"Category" => query.OrderBy(x => x.Model.Category).ThenBy(x => x.DisplayName, StringComparer.OrdinalIgnoreCase),
			_ => query.OrderBy(x => x.DisplayName, StringComparer.OrdinalIgnoreCase).ThenBy(x => x.Filename, StringComparer.OrdinalIgnoreCase),
		};

		var previousSelection = SelectedEntry;
		Entries.Clear();
		foreach (var entry in query)
		{
			Entries.Add(entry);
		}

		HasNoEntries = Entries.Count == 0;
		EntryCountText = allEntries.Count == 0
			? "No scenarios in this scores file"
			: $"{Entries.Count} of {allEntries.Count} {Plural((uint)allEntries.Count, "scenario", "scenarios")} shown";

		SelectedEntry = previousSelection != null && Entries.Contains(previousSelection)
			? previousSelection
			: Entries.FirstOrDefault();
	}

	void UpdatePreview(ScoresEntryViewModel? entry)
	{
		DisposePreview();

		if (entry == null)
		{
			PreviewStatus = "No scenario selected";
			return;
		}

		PreviewStatus = entry.PreviewStatus;
		if (!entry.HasPreviewImage)
		{
			return;
		}

		try
		{
			using var image = PaletteMapLoader.Current.ConvertImageDataToRgba32Bitmap(
				ScenarioIndexEntry.PreviewWidth,
				ScenarioIndexEntry.PreviewHeight,
				GraphicsElementFlags.None,
				entry.Model.Preview);
			PreviewBitmap = image.ToAvaloniaBitmap();
			HasPreview = true;
		}
		catch (Exception ex)
		{
			EditorContext?.Logger.LogWarning(ex, "Unable to render preview image for scenario {Scenario}", entry.DisplayName);
			PreviewStatus = "Unable to render preview image";
		}
	}

	void DisposePreview()
	{
		PreviewBitmap?.Dispose();
		PreviewBitmap = null;
		HasPreview = false;
	}

	public override void Save()
	{
		var savePath = CurrentFile.FileLocation == FileLocation.Local
			? CurrentFile.FileName
			: Path.Combine(EditorContext.Settings.DownloadFolder, Path.ChangeExtension($"{CurrentFile.DisplayName}-{CurrentFile.Id}", ".dat"));

		if (string.IsNullOrEmpty(savePath))
		{
			Logger.LogError("Cannot save scores file because save path is empty");
			return;
		}

		SaveCore(savePath);
	}

	public override async Task<string?> SaveAsAsync(SaveParameters saveParameters)
	{
		var saveFile = await PlatformSpecific.SaveFilePicker(PlatformSpecific.DatFileTypes, "scores.dat");
		if (saveFile == null)
		{
			return null;
		}

		var savePath = saveFile.Path.LocalPath;
		if (SaveCore(savePath))
		{
			AdoptSavedFile(savePath);
		}

		return savePath;
	}

	protected override async Task SaveAsWrapper()
		=> _ = await SaveAsAsync(new SaveParameters(SaveType.DAT, null));

	bool SaveCore(string filename)
	{
		if (Model == null)
		{
			Logger.LogError("Cannot save scores file because model is null");
			return false;
		}

		try
		{
			var bytes = Model.Write();
			File.WriteAllBytes(filename, bytes);
			Logger.LogInformation("Saved scores file to {Filename}", filename);
			return true;
		}
		catch (Exception ex)
		{
			Logger.LogError(ex, "Unable to save scores file to {Filename}", filename);
			return false;
		}
	}

	static string FormatNumber(ulong value)
		=> value.ToString("N0", CultureInfo.InvariantCulture);

	static string FormatNumber(uint value)
		=> value.ToString("N0", CultureInfo.InvariantCulture);

	static string Plural(uint value, string singular, string plural)
		=> value == 1 ? singular : plural;

	protected override void Dispose(bool disposing)
	{
		if (disposing)
		{
			DisposePreview();
			subscriptions.Dispose();
		}

		base.Dispose(disposing);
	}
}
