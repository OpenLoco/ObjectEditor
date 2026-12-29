using Dat.Types.Config;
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
using System.Threading.Tasks;

namespace Gui.ViewModels;

public sealed record GameCfgFieldViewModel(string Label, string Value);

public sealed class GameCfgSectionViewModel
{
	public GameCfgSectionViewModel(string title, IReadOnlyList<GameCfgFieldViewModel> fields)
	{
		Title = title;
		Fields = fields;
	}

	public string Title { get; }
	public IReadOnlyList<GameCfgFieldViewModel> Fields { get; }
}

public sealed class GameCfgViewModel : BaseFileViewModel<GameCfgFile>
{
	public GameCfgViewModel(FileSystemItem currentFile, ObjectEditorContext editorContext)
		: base(currentFile, editorContext)
	{
		Load();
	}

	/// <summary>Creates a view model around an already parsed model (used by tests).</summary>
	public GameCfgViewModel(FileSystemItem currentFile, ObjectEditorContext editorContext, GameCfgFile model)
		: base(currentFile, editorContext, model)
	{
		ApplyModel(model);
	}

	internal GameCfgViewModel(FileSystemItem currentFile, ObjectEditorContext editorContext, GameCfgFile? model, string? errorMessage)
		: base(currentFile, editorContext, model)
	{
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

	[Reactive]
	public string SummaryText { get; set; } = "No game.cfg loaded";

	[Reactive]
	public string DetailText { get; set; } = string.Empty;

	[Reactive]
	public bool HasTrailingData { get; set; }

	[Reactive]
	public string TrailingDataText { get; set; } = string.Empty;

	public bool HasError => !string.IsNullOrEmpty(ErrorMessage);
	public bool HasContent => Model is not null && !HasError;

	public ObservableCollection<GameCfgSectionViewModel> Sections { get; } = [];

	public override void Load()
	{
		ErrorMessage = null;
		if (string.IsNullOrWhiteSpace(CurrentFile?.FileName))
		{
			const string message = "The game.cfg file has no local file name to load.";
			Logger.LogError("{Message}", message);
			SetError(message);
			return;
		}

		try
		{
			Logger.LogInformation("Loading game.cfg from {FileName}", CurrentFile.FileName);
			ApplyModel(GameCfgFile.ReadFile(CurrentFile.FileName));
		}
		catch (Exception ex)
		{
			Logger.LogError(ex, "Failed to load game.cfg from {FileName}", CurrentFile.FileName);
			SetError($"Failed to load game.cfg: {ex.Message}");
		}
	}

	void SetError(string message)
	{
		ErrorMessage = message;
		Model = null!;
		Sections.Clear();
		SummaryText = "Unable to load game.cfg";
		DetailText = string.Empty;
		HasTrailingData = false;
		TrailingDataText = string.Empty;
		RaisePropertiesChanged(nameof(HasError), nameof(HasContent));
	}

	void ApplyModel(GameCfgFile? file)
	{
		ErrorMessage = null;
		Model = file!;
		Sections.Clear();

		if (file is null)
		{
			SummaryText = "No game.cfg loaded";
			DetailText = string.Empty;
			HasTrailingData = false;
			TrailingDataText = string.Empty;
			RaisePropertiesChanged(nameof(HasError), nameof(HasContent));
			return;
		}

		var config = file.Config;
		SummaryText = $"Locomotion configuration (game.cfg) · legacy format 0x{GameCfgFile.Magic:X8}";

		Sections.Add(new GameCfgSectionViewModel("General",
		[
			new("Flags", FormatFlags(config.Flags)),
			new("Measurement format", FormatMeasurementFormat(config.MeasurementFormat)),
			new("Countdown", config.Countdown.ToString(CultureInfo.InvariantCulture)),
			new("var_0D", config.Var0D ? "true (1)" : "false (0)"),
			new("Edge scrolling", config.EdgeScrolling.ToString(CultureInfo.InvariantCulture)),
			new("Construction marker", config.ConstructionMarker.ToString(CultureInfo.InvariantCulture)),
			new("Vehicles min scale", config.VehiclesMinScale.ToString(CultureInfo.InvariantCulture)),
			new("var_72", config.Var72.ToString(CultureInfo.InvariantCulture)),
			new("Height marker offset", $"0x{config.HeightMarkerOffset:X4} ({config.HeightMarkerOffset})"),
			new("Station names min scale", config.StationNamesMinScale.ToString(CultureInfo.InvariantCulture)),
			new("Scenario selected tab", config.ScenarioSelectedTab.ToString(CultureInfo.InvariantCulture)),
		]));

		Sections.Add(new GameCfgSectionViewModel("Display",
		[
			new("Resolution", $"{config.ResolutionWidth} × {config.ResolutionHeight}"),
			new("Backup resolution", $"{config.BackupResolutionWidth} × {config.BackupResolutionHeight}"),
		]));

		var enabledMusicCount = config.EnabledMusic.Count(x => x != 0);
		Sections.Add(new GameCfgSectionViewModel("Audio",
		[
			new("Audio device GUID", FormatBytes(config.AudioDeviceGuid)),
			new("var_1E", config.Var1E.ToString(CultureInfo.InvariantCulture)),
			new("Force software audio mixer", config.ForceSoftwareAudioMixer.ToString(CultureInfo.InvariantCulture)),
			new("Music playing", config.MusicPlaying.ToString(CultureInfo.InvariantCulture)),
			new("Max vehicle sounds", config.MaxVehicleSounds.ToString(CultureInfo.InvariantCulture)),
			new("Max sound instances", config.MaxSoundInstances.ToString(CultureInfo.InvariantCulture)),
			new("Sound quality", config.SoundQuality.ToString(CultureInfo.InvariantCulture)),
			new("Music playlist", FormatMusicPlaylist(config.MusicPlaylist)),
			new("Volume", config.Volume.ToString(CultureInfo.InvariantCulture)),
			new("Enabled music", $"{enabledMusicCount} of {config.EnabledMusic.Length} tracks enabled · {FormatBytes(config.EnabledMusic)}"),
		]));

		var newsFields = new List<GameCfgFieldViewModel>();
		for (var i = 0; i < config.NewsSettings.Length; i++)
		{
			newsFields.Add(new($"News setting {i + 1}", FormatNewsType(config.NewsSettings[i])));
		}
		Sections.Add(new GameCfgSectionViewModel("News settings", newsFields));

		var shortcutFields = new List<GameCfgFieldViewModel>();
		for (var i = 0; i < config.KeyboardShortcuts.Length; i++)
		{
			var shortcut = config.KeyboardShortcuts[i];
			shortcutFields.Add(new($"Shortcut 0x{LocoConfig.KeyboardShortcutsOffset + (i * LocoConfig.KeyboardShortcutLength):X2} (key {i + 1})", $"0x{shortcut.Var0:X2}, 0x{shortcut.Var1:X2}"));
		}
		Sections.Add(new GameCfgSectionViewModel("Keyboard shortcuts", shortcutFields));

		Sections.Add(new GameCfgSectionViewModel("Preferred currency",
		[
			new("Name", string.IsNullOrWhiteSpace(config.PreferredCurrency.Name) ? "(none)" : config.PreferredCurrency.Name),
			new("Flags", $"0x{config.PreferredCurrency.Flags:X8}"),
			new("Checksum", $"0x{config.PreferredCurrency.Checksum:X8}"),
		]));

		Sections.Add(new GameCfgSectionViewModel("Network",
		[
			new("Connection timeout", $"{config.ConnectionTimeout.ToString("N0", CultureInfo.InvariantCulture)} ms"),
			new("Last host", string.IsNullOrWhiteSpace(config.LastHost) ? "(none)" : config.LastHost),
		]));

		Sections.Add(new GameCfgSectionViewModel("Player",
		[
			new("Preferred name", string.IsNullOrWhiteSpace(config.PreferredName) ? "(none)" : config.PreferredName),
		]));

		Sections.Add(new GameCfgSectionViewModel("Padding",
		[
			new("pad_29", $"0x{config.Pad29:X2}"),
			new("pad_A9", FormatBytes(config.PadA9)),
		]));

		DetailText = $"{GameCfgFile.StructLength} bytes · {Sections.Count} sections"
			+ (file.TrailingData.Length > 0 ? $" · {file.TrailingData.Length:N0} trailing bytes preserved" : string.Empty);

		HasTrailingData = file.TrailingData.Length > 0;
		TrailingDataText = HasTrailingData ? FormatBytes(file.TrailingData) : string.Empty;

		RaisePropertiesChanged(nameof(HasError), nameof(HasContent));
	}

	public override void Save()
	{
		if (Model is null)
		{
			Logger.LogError("game.cfg was not loaded, unable to save");
			return;
		}

		var savePath = CurrentFile.FileLocation == FileLocation.Local && !string.IsNullOrWhiteSpace(CurrentFile.FileName)
			? CurrentFile.FileName
			: Path.Combine(EditorContext.Settings.DownloadFolder, Path.ChangeExtension(CurrentFile.DisplayName ?? string.Empty, ".cfg"));

		Logger.LogInformation("Saving game.cfg to {SavePath}", savePath);
		try
		{
			Model.WriteFile(savePath);
		}
		catch (Exception ex)
		{
			Logger.LogError(ex, "Failed to save game.cfg to {SavePath}", savePath);
		}
	}

	public override async Task<string?> SaveAsAsync(SaveParameters saveParameters)
	{
		if (Model is null)
		{
			Logger.LogError("game.cfg was not loaded, unable to save");
			return null;
		}

		var saveFile = await PlatformSpecific.SaveFilePicker(PlatformSpecific.CfgFileTypes, "GAME.CFG");
		if (saveFile == null)
		{
			return null;
		}

		var savePath = saveFile.Path.LocalPath;
		Logger.LogInformation("Saving game.cfg to {SavePath}", savePath);
		try
		{
			Model.WriteFile(savePath);
		}
		catch (Exception ex)
		{
			Logger.LogError(ex, "Failed to save game.cfg to {SavePath}", savePath);
			return null;
		}

		AdoptSavedFile(savePath);
		return savePath;
	}

	static string FormatFlags(GameCfgFlags flags)
	{
		var value = (uint)flags;
		var names = new List<string>();
		if ((flags & GameCfgFlags.GridlinesOnLandscape) != 0)
		{
			names.Add("GridlinesOnLandscape");
		}
		if ((flags & GameCfgFlags.ShowHeightAsUnits) != 0)
		{
			names.Add("ShowHeightAsUnits");
		}
		if ((flags & GameCfgFlags.LandscapeSmoothing) != 0)
		{
			names.Add("LandscapeSmoothing");
		}
		if ((flags & GameCfgFlags.ExportObjectsWithSaves) != 0)
		{
			names.Add("ExportObjectsWithSaves");
		}
		if ((flags & GameCfgFlags.PreferredCurrencyForNewGames) != 0)
		{
			names.Add("PreferredCurrencyForNewGames");
		}
		if ((flags & GameCfgFlags.PreferredCurrencyAlways) != 0)
		{
			names.Add("PreferredCurrencyAlways");
		}
		if ((flags & GameCfgFlags.UsePreferredOwnerName) != 0)
		{
			names.Add("UsePreferredOwnerName");
		}

		const uint known = (uint)(GameCfgFlags.GridlinesOnLandscape | GameCfgFlags.ShowHeightAsUnits | GameCfgFlags.LandscapeSmoothing
			| GameCfgFlags.ExportObjectsWithSaves | GameCfgFlags.PreferredCurrencyForNewGames | GameCfgFlags.PreferredCurrencyAlways | GameCfgFlags.UsePreferredOwnerName);
		var unknown = value & ~known;
		if (unknown != 0)
		{
			names.Add($"Unknown(0x{unknown:X8})");
		}

		var label = names.Count == 0 ? "None" : string.Join(", ", names);
		return $"{label} (0x{value:X8})";
	}

	static string FormatMeasurementFormat(MeasurementFormat format)
	{
		var value = (byte)format;
		return Enum.IsDefined(typeof(MeasurementFormat), format)
			? $"{format} ({value})"
			: $"Unknown ({value})";
	}

	static string FormatNewsType(NewsType newsType)
	{
		var value = (byte)newsType;
		return Enum.IsDefined(typeof(NewsType), newsType)
			? $"{newsType} ({value})"
			: $"Unknown ({value})";
	}

	static string FormatMusicPlaylist(MusicPlaylistType playlist)
	{
		var value = (byte)playlist;
		return Enum.IsDefined(typeof(MusicPlaylistType), playlist)
			? $"{playlist} ({value})"
			: $"Unknown ({value})";
	}

	static string FormatBytes(byte[] bytes)
		=> bytes.Length == 0 ? "(none)" : string.Join(' ', bytes.Select(x => x.ToString("X2")));
}