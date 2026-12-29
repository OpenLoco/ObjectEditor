using Dat.Types.Plugin;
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
public sealed class PluginDatViewModel : BaseFileViewModel<PluginDatFile>
{
	const string AllTypesLabel = "All object types";
	const string AllSourceGamesLabel = "All source games";

	readonly CompositeDisposable subscriptions = [];
	readonly List<PluginDatEntryViewModel> allEntries = [];

	public PluginDatViewModel(FileSystemItem currentFile, ObjectEditorContext editorContext)
		: base(currentFile, editorContext)
	{
		Initialise();
		Load();
	}

	/// <summary>Creates a view model around an already parsed model (used by tests).</summary>
	public PluginDatViewModel(FileSystemItem currentFile, ObjectEditorContext editorContext, PluginDatFile model)
		: base(currentFile, editorContext, model)
	{
		Initialise();
		ApplyModel();
	}

	internal PluginDatViewModel(FileSystemItem currentFile, ObjectEditorContext editorContext, PluginDatFile? model, string? errorMessage)
		: base(currentFile, editorContext, model)
	{
		Initialise();
		if (!string.IsNullOrEmpty(errorMessage))
		{
			SetLoadError(errorMessage);
		}
		else
		{
			ApplyModel();
		}
	}

	[Reactive]
	public string SearchText { get; set; } = string.Empty;

	[Reactive]
	public PluginTypeOption SelectedType { get; set; } = new(null, AllTypesLabel);

	[Reactive]
	public string SelectedSourceGame { get; set; } = AllSourceGamesLabel;

	[Reactive]
	public string SelectedSort { get; set; } = "Display name";

	[Reactive]
	public PluginDatEntryViewModel? SelectedEntry { get; set; }

	[Reactive]
	public bool HasLoadError { get; set; }

	[Reactive]
	public string? LoadError { get; set; }

	[Reactive]
	public string HeaderSummary { get; set; } = "No object index loaded";

	[Reactive]
	public string HeaderDetail { get; set; } = string.Empty;

	[Reactive]
	public string EntryCountText { get; set; } = "No objects";

	[Reactive]
	public bool HasNoEntries { get; set; } = true;

	public ObservableCollection<PluginDatEntryViewModel> Entries { get; } = [];
	public ObservableCollection<PluginTypeOption> TypeOptions { get; } = [];
	public IReadOnlyList<string> SourceGameOptions { get; } = [AllSourceGamesLabel, "Custom (0)", "Data (1)", "Vanilla (2)", "OpenLoco (3)"];
	public IReadOnlyList<string> SortOptions { get; } = ["Display name", "Filename", "Object type", "Source game"];

	void Initialise()
	{
		TypeOptions.Add(new PluginTypeOption(null, AllTypesLabel));

		_ = this.WhenAnyValue(x => x.SearchText, x => x.SelectedType, x => x.SelectedSourceGame, x => x.SelectedSort)
			.Subscribe(_ => RefreshEntries())
			.DisposeWith(subscriptions);
	}

	public override void Load()
	{
		Logger.LogInformation("Loading plugin.dat from {FileName}", CurrentFile.FileName);
		if (string.IsNullOrEmpty(CurrentFile.FileName))
		{
			SetLoadError("The plugin.dat file name is empty.");
			return;
		}

		try
		{
			var model = PluginDatFile.ReadFile(CurrentFile.FileName);
			Model = model;
			ApplyModel();
			Logger.LogInformation("Loaded {Count} object(s) from {FileName}", model.Entries.Count, CurrentFile.FileName);
		}
		catch (Exception ex)
		{
			Logger.LogError(ex, "Unable to load plugin.dat {FileName}", CurrentFile.FileName);
			SetLoadError(ex.Message);
		}
	}

	void SetLoadError(string message)
	{
		allEntries.Clear();
		Entries.Clear();
		SelectedEntry = null;
		HasLoadError = true;
		LoadError = message;
		HeaderSummary = "Unable to load plugin.dat";
		HeaderDetail = string.Empty;
		EntryCountText = "No objects loaded";
		HasNoEntries = true;
	}

	void ApplyModel()
	{
		HasLoadError = false;
		LoadError = null;

		allEntries.Clear();
		if (Model?.Entries != null)
		{
			for (var i = 0; i < Model.Entries.Count; i++)
			{
				allEntries.Add(new PluginDatEntryViewModel(Model.Entries[i], i));
			}
		}

		var header = Model?.Header ?? PluginDatHeader.Create(0, 0, 0);
		HeaderSummary = $"Locomotion object index (plugin.dat) · version {header.Version}";

		var objectCountText = $"{FormatNumber(header.ObjectCount)} {Plural(header.ObjectCount, "object", "objects")}";
		var headerCountText = header.NumObjects == header.ObjectCount
			? objectCountText
			: $"{objectCountText} ({FormatNumber(header.NumObjects)} incl. corrupt .dat files)";
		var trailing = Model?.TrailingData.Length ?? 0;
		HeaderDetail = $"{headerCountText} · "
			+ $"{FormatNumber((uint)allEntries.Count)} {Plural((uint)allEntries.Count, "entry", "entries")} parsed · "
			+ $"{FormatNumber(header.FileSize)} entry bytes · "
			+ $"{FormatNumber(header.TotalFileSize)} total object bytes · "
			+ $"date hash 0x{header.DateHash:X8}"
			+ (trailing > 0 ? $" · {FormatNumber((ulong)trailing)} trailing {Plural((uint)trailing, "byte", "bytes")} preserved" : string.Empty);

		var selectedType = SelectedType ?? new PluginTypeOption(null, AllTypesLabel);
		TypeOptions.Clear();
		TypeOptions.Add(new PluginTypeOption(null, AllTypesLabel));
		foreach (var type in allEntries.Select(x => x.Model.RawObjectType).Distinct().OrderBy(x => x))
		{
			TypeOptions.Add(new PluginTypeOption(type, PluginDatEntryViewModel.FormatObjectType(type)));
		}

		SelectedType = TypeOptions.FirstOrDefault(x => x.Type == selectedType.Type) ?? TypeOptions[0];
		SelectedSourceGame = SourceGameOptions.Contains(SelectedSourceGame) ? SelectedSourceGame : AllSourceGamesLabel;
		SelectedSort = SortOptions.Contains(SelectedSort) ? SelectedSort : SortOptions[0];

		RefreshEntries();
	}

	void RefreshEntries()
	{
		IEnumerable<PluginDatEntryViewModel> query = allEntries;

		var term = SearchText?.Trim();
		if (!string.IsNullOrEmpty(term))
		{
			query = query.Where(x => x.Matches(term));
		}

		if (SelectedType?.Type is byte type)
		{
			query = query.Where(x => x.Model.RawObjectType == type);
		}

		if (SelectedSourceGame != AllSourceGamesLabel)
		{
			query = query.Where(x => x.SourceGameText == SelectedSourceGame);
		}

		query = SelectedSort switch
		{
			"Filename" => query.OrderBy(x => x.Filename, StringComparer.OrdinalIgnoreCase).ThenBy(x => x.DisplayName, StringComparer.OrdinalIgnoreCase),
			"Object type" => query.OrderBy(x => x.Model.RawObjectType).ThenBy(x => x.DisplayName, StringComparer.OrdinalIgnoreCase),
			"Source game" => query.OrderBy(x => x.Model.SourceGame).ThenBy(x => x.DisplayName, StringComparer.OrdinalIgnoreCase),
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
			? "No objects in this plugin.dat file"
			: $"{Entries.Count} of {allEntries.Count} {Plural((uint)allEntries.Count, "object", "objects")} shown";

		SelectedEntry = previousSelection != null && Entries.Contains(previousSelection)
			? previousSelection
			: Entries.FirstOrDefault();
	}

	public override void Save()
	{
		var savePath = CurrentFile.FileLocation == FileLocation.Local
			? CurrentFile.FileName
			: Path.Combine(EditorContext.Settings.DownloadFolder, Path.ChangeExtension($"{CurrentFile.DisplayName}-{CurrentFile.Id}", ".dat"));

		if (string.IsNullOrEmpty(savePath))
		{
			Logger.LogError("Cannot save plugin.dat because save path is empty");
			return;
		}

		SaveCore(savePath);
	}

	public override async Task<string?> SaveAsAsync(SaveParameters saveParameters)
	{
		var saveFile = await PlatformSpecific.SaveFilePicker(PlatformSpecific.DatFileTypes, "plugin.dat");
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
			Logger.LogError("Cannot save plugin.dat because model is null");
			return false;
		}

		try
		{
			var bytes = Model.Write();
			File.WriteAllBytes(filename, bytes);
			Logger.LogInformation("Saved plugin.dat to {Filename}", filename);
			return true;
		}
		catch (Exception ex)
		{
			Logger.LogError(ex, "Unable to save plugin.dat to {Filename}", filename);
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
			subscriptions.Dispose();
		}

		base.Dispose(disposing);
	}
}