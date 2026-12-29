using Dat.Types.Plugin;
using Gui.Models;
using Microsoft.Extensions.Logging;
using ReactiveUI;
using ReactiveUI.Fody.Helpers;
using System;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace Gui.ViewModels;

public sealed class Plugin2DatViewModel : BaseFileViewModel<Plugin2DatFile>
{
	public Plugin2DatViewModel(FileSystemItem currentFile, ObjectEditorContext editorContext)
		: base(currentFile, editorContext)
	{
		Load();
	}

	/// <summary>Creates a view model around an already parsed model (used by tests).</summary>
	public Plugin2DatViewModel(FileSystemItem currentFile, ObjectEditorContext editorContext, Plugin2DatFile model)
		: base(currentFile, editorContext, model)
	{
		ApplyModel();
	}

	internal Plugin2DatViewModel(FileSystemItem currentFile, ObjectEditorContext editorContext, Plugin2DatFile? model, string? errorMessage)
		: base(currentFile, editorContext, model)
	{
		if (!string.IsNullOrEmpty(errorMessage))
		{
			SetLoadError(errorMessage);
		}
		else
		{
			ApplyModel();
		}
	}

	protected override bool UseSaveWizard => false;

	[Reactive]
	public bool HasLoadError { get; set; }

	[Reactive]
	public string? LoadError { get; set; }

	[Reactive]
	public string SummaryText { get; set; } = "No plugin2.dat loaded";

	[Reactive]
	public string DetailText { get; set; } = string.Empty;

	[Reactive]
	public string KindLabel { get; set; } = "Unknown";

	[Reactive]
	public string TextPreview { get; set; } = string.Empty;

	[Reactive]
	public bool HasTextPreview { get; set; }

	[Reactive]
	public string HexDump { get; set; } = string.Empty;

	[Reactive]
	public bool HasHexDump { get; set; }

	[Reactive]
	public bool IsEmpty { get; set; } = true;

	[Reactive]
	public bool HasParseError { get; set; }

	[Reactive]
	public string? ParseErrorText { get; set; }

	[Reactive]
	public bool HasIndex { get; set; }

	[Reactive]
	public string IndexSummary { get; set; } = string.Empty;

	[Reactive]
	public string IndexCountText { get; set; } = "No objects";

	[Reactive]
	public PluginDatEntryViewModel? SelectedEntry { get; set; }

	public ObservableCollection<PluginDatEntryViewModel> IndexEntries { get; } = [];

	public override void Load()
	{
		Logger.LogInformation("Loading plugin2.dat from {FileName}", CurrentFile.FileName);
		if (string.IsNullOrEmpty(CurrentFile.FileName))
		{
			SetLoadError("The plugin2.dat file name is empty.");
			return;
		}

		try
		{
			var model = Plugin2DatFile.ReadFile(CurrentFile.FileName);
			Model = model;
			ApplyModel();
			Logger.LogInformation("Loaded plugin2.dat ({Kind}) from {FileName}", model.Kind, CurrentFile.FileName);
		}
		catch (Exception ex)
		{
			Logger.LogError(ex, "Unable to load plugin2.dat {FileName}", CurrentFile.FileName);
			SetLoadError(ex.Message);
		}
	}

	void SetLoadError(string message)
	{
		IndexEntries.Clear();
		SelectedEntry = null;
		HasLoadError = true;
		LoadError = message;
		SummaryText = "Unable to load plugin2.dat";
		DetailText = string.Empty;
		KindLabel = "Unknown";
		TextPreview = string.Empty;
		HasTextPreview = false;
		HexDump = string.Empty;
		HasHexDump = false;
		IsEmpty = true;
		HasParseError = false;
		ParseErrorText = null;
		HasIndex = false;
		IndexSummary = string.Empty;
		IndexCountText = "No objects";
	}

	void ApplyModel()
	{
		HasLoadError = false;
		LoadError = null;

		var model = Model;
		if (model is null)
		{
			SummaryText = "No plugin2.dat loaded";
			DetailText = string.Empty;
			KindLabel = "Unknown";
			TextPreview = string.Empty;
			HasTextPreview = false;
			HexDump = string.Empty;
			HasHexDump = false;
			IsEmpty = true;
			HasParseError = false;
			ParseErrorText = null;
			HasIndex = false;
			IndexSummary = string.Empty;
			IndexEntries.Clear();
			SelectedEntry = null;
			IndexCountText = "No objects";
			return;
		}

		KindLabel = model.Kind switch
		{
			Plugin2DatKind.Empty => "Empty",
			Plugin2DatKind.Text => "Text marker",
			Plugin2DatKind.ObjectIndex => "Object index",
			_ => "Unrecognised binary data",
		};
		SummaryText = $"plugin2.dat · {KindLabel}";
		DetailText = BuildDetail(model);
		IsEmpty = model.IsEmpty;
		HasTextPreview = model.Kind == Plugin2DatKind.Text;
		TextPreview = model.TextPreview;
		HasHexDump = !model.IsEmpty && model.Kind != Plugin2DatKind.Text;
		HexDump = HasHexDump ? model.BuildHexDump() : string.Empty;
		HasParseError = !string.IsNullOrEmpty(model.ParseError);
		ParseErrorText = model.ParseError;
		HasIndex = model.HasIndex;
		IndexEntries.Clear();
		if (model.Index != null)
		{
			for (var i = 0; i < model.Index.Entries.Count; i++)
			{
				IndexEntries.Add(new PluginDatEntryViewModel(model.Index.Entries[i], i));
			}

			var header = model.Index.Header;
			IndexSummary = $"Embedded object index · version {header.Version} · {header.ObjectCount} {Plural(header.ObjectCount, "object", "objects")} · date hash 0x{header.DateHash:X8}";
			IndexCountText = $"{IndexEntries.Count} {Plural((uint)IndexEntries.Count, "object", "objects")}";
		}
		else
		{
			IndexSummary = string.Empty;
			IndexCountText = "No objects";
		}

		SelectedEntry = IndexEntries.FirstOrDefault();
	}

	static string BuildDetail(Plugin2DatFile model)
	{
		var byteCount = $"{model.ByteCount.ToString("N0", CultureInfo.InvariantCulture)} {Plural((uint)model.ByteCount, "byte", "bytes")}";
		return model.Kind switch
		{
			Plugin2DatKind.Empty => $"{byteCount} · file is empty",
			Plugin2DatKind.Text => $"{byteCount} · printable text",
			Plugin2DatKind.ObjectIndex => $"{byteCount} · vanilla Locomotion object index",
			_ => $"{byteCount} · unreadable binary data",
		};
	}

	public override void Save()
	{
		if (Model is null)
		{
			Logger.LogError("Cannot save plugin2.dat because model is null");
			return;
		}

		var savePath = CurrentFile.FileLocation == FileLocation.Local
			? CurrentFile.FileName
			: Path.Combine(EditorContext.Settings.DownloadFolder, Path.ChangeExtension($"{CurrentFile.DisplayName}-{CurrentFile.Id}", ".dat"));

		if (string.IsNullOrEmpty(savePath))
		{
			Logger.LogError("Cannot save plugin2.dat because save path is empty");
			return;
		}

		SaveCore(savePath);
	}

	public override async Task<string?> SaveAsAsync(SaveParameters saveParameters)
	{
		if (Model is null)
		{
			Logger.LogError("Cannot save plugin2.dat because model is null");
			return null;
		}

		var saveFile = await PlatformSpecific.SaveFilePicker(PlatformSpecific.DatFileTypes, "plugin2.dat");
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
			Logger.LogError("Cannot save plugin2.dat because model is null");
			return false;
		}

		try
		{
			var bytes = Model.Write();
			File.WriteAllBytes(filename, bytes);
			Logger.LogInformation("Saved plugin2.dat to {Filename}", filename);
			return true;
		}
		catch (Exception ex)
		{
			Logger.LogError(ex, "Unable to save plugin2.dat to {Filename}", filename);
			return false;
		}
	}

	static string Plural(uint value, string singular, string plural)
		=> value == 1 ? singular : plural;
}