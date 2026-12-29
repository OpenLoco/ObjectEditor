using Avalonia;
using Avalonia.Platform.Storage;
using Common;
using Dat.Data;
using Dat.Templates;
using Definitions.DTO;
using Definitions.ObjectModels.Graphics;
using Definitions.ObjectModels.Types;
using DynamicData;
using Gui.Models;
using Gui.ViewModels.Loco.Tutorial;
using Microsoft.Extensions.Logging;
using NuGet.Versioning;
using ReactiveUI;
using ReactiveUI.Fody.Helpers;
using SixLabors.ImageSharp;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Reactive;
using System.Reactive.Linq;
using System.Threading.Tasks;

namespace Gui.ViewModels;

[UnconditionalSuppressMessage("Trimming", "IL2026", Justification = TrimmingJustifications.ReactiveUi)]
public class MainWindowViewModel : ViewModelBase
{
	public ObjectEditorContext EditorContext { get; }

	public FolderTreeViewModel FolderTreeViewModel { get; }

	[Reactive]
	public TabViewPageViewModel CurrentTabModel { get; set; } = new();

	public ObservableCollection<MenuItemViewModel> ObjDataItems { get; init; } = [];

	public ReactiveCommand<Unit, Unit> OpenCacheFolder { get; }
	public ReactiveCommand<Unit, Unit> OpenDownloadFolder { get; }
	public ReactiveCommand<Unit, Unit> OpenSettingsFolder { get; }
	public ReactiveCommand<Unit, Task> OpenSingleObject { get; }
	public ReactiveCommand<Unit, Task> OpenG1 { get; }
	public ReactiveCommand<Unit, Task> OpenSCV5 { get; }
	public ReactiveCommand<Unit, Task> OpenMusic { get; }
	public ReactiveCommand<Unit, Task> OpenSoundEffect { get; }
	public ReactiveCommand<Unit, Task> OpenTutorial { get; }
	public ReactiveCommand<Unit, Task> OpenScores { get; }
	public ReactiveCommand<Unit, Task> OpenLanguage { get; }
	public ReactiveCommand<Unit, Task> OpenPluginDat { get; }
	public ReactiveCommand<Unit, Task> OpenPlugin2Dat { get; }
	public ReactiveCommand<Unit, Task> OpenGameCfg { get; }
	public ReactiveCommand<Unit, Unit> NewObjectCommand { get; }
	public ReactiveCommand<Unit, Task> UseDefaultPalette { get; }
	public ReactiveCommand<Unit, Task> UseCustomPalette { get; }
	public ReactiveCommand<Unit, Unit> EditSettingsCommand { get; }
	public ReactiveCommand<Unit, Unit> ShowLogsCommand { get; }
	public ReactiveCommand<Unit, Unit> OpenAccountCommand { get; }
	public ReactiveCommand<Unit, Unit> SignOutCommand { get; }
	public ReactiveCommand<Unit, Process?> OpenDownloadLink { get; }
	public ReactiveCommand<Unit, Unit> DownloadLatestUpdate { get; }

	public string WindowTitle
		=> windowTitle.Value;

	readonly ObservableAsPropertyHelper<string> windowTitle;

	[Reactive]
	public SemanticVersion ApplicationVersion { get; set; }
	SemanticVersion? LatestVersion { get; set; }

	[Reactive]
	public string LatestVersionText { get; set; } = "Development build";

	[Reactive]
	public bool IsUpdateAvailable { get; set; }

	public Interaction<EditorSettingsWindowViewModel, EditorSettingsWindowViewModel?> OpenEditorSettingsWindow { get; }

	public Interaction<LogWindowViewModel, LogWindowViewModel?> OpenLogWindow { get; }

	public Interaction<AccountViewModel, AccountViewModel?> OpenAccountWindow { get; }

	public Interaction<NewObjectWizardViewModel, NewObjectWizardViewModel?> OpenNewObjectWizard { get; }

	public MainWindowViewModel()
	{
		EditorContext = new();
		ThemeManager.ApplySavedThemes(EditorContext.Settings.ColourThemes);
		Task.Run(EditorContext.LoadAsync);
		Task.Run(LoadDefaultPalette);

		FolderTreeViewModel = new FolderTreeViewModel(EditorContext);

		_ = FolderTreeViewModel.WhenAnyValue(o => o.CurrentlySelectedObject)
			.Subscribe((x) =>
			{
				if (x != null && x.CanOpen && (x.SubNodes == null || x.SubNodes?.Count == 0))
				{
					SetObjectViewModel(x);
				}
			});

		_ = CurrentTabModel.WhenAnyValue(o => o.SelectedDocument)
			.Subscribe((x) => FolderTreeViewModel.CurrentlySelectedObject = x?.CurrentFile);

		EditorContext.Logger.LogAdded += (sender, laea) =>
		{
			if (EditorContext.Settings.ShowLogsOnError)
			{
				// announce to users that something bad happened
				var log = laea.Log;
				if (log.Level is LogLevel.Error)
				{
					// Dispatch the UI-related work to the UI thread.
					Avalonia.Threading.Dispatcher.UIThread.Post(() =>
					{
						// check if the logs window is already open
						if (App.GetOpenWindows().Any(x => x.DataContext is LogWindowViewModel))
						{
							return;
						}

						ShowLogsCommand?.Execute();
					});
				}
			}
		};

		PopulateObjDataMenu();

		OpenSingleObject = ReactiveCommand.Create(LoadSingleObject);
		OpenCacheFolder = ReactiveCommand.Create(() => PlatformSpecific.FolderOpenInDesktop(EditorContext.Settings.CacheFolder, EditorContext.Logger));
		OpenDownloadFolder = ReactiveCommand.Create(() => PlatformSpecific.FolderOpenInDesktop(EditorContext.Settings.DownloadFolder, EditorContext.Logger));
		OpenSettingsFolder = ReactiveCommand.Create(() => PlatformSpecific.FolderOpenInDesktop(ObjectEditorContext.ProgramDataPath, EditorContext.Logger));
		OpenG1 = ReactiveCommand.Create(() => Load<G1ViewModel>(PlatformSpecific.DatFileTypes));
		OpenSCV5 = ReactiveCommand.Create(() => Load<SCV5ViewModel>(PlatformSpecific.SCV5FileTypes));
		OpenMusic = ReactiveCommand.Create(() => Load<MusicViewModel>(PlatformSpecific.DatFileTypes));
		OpenSoundEffect = ReactiveCommand.Create(() => Load<SoundEffectsViewModel>(PlatformSpecific.DatFileTypes));
		OpenTutorial = ReactiveCommand.Create(() => Load<TutorialViewModel>(PlatformSpecific.DatFileTypes));
		OpenScores = ReactiveCommand.Create(() => Load<ScoresViewModel>(PlatformSpecific.DatFileTypes));
		OpenLanguage = ReactiveCommand.Create(() => Load<LanguageFileViewModel>(PlatformSpecific.DatFileTypes));
		OpenPluginDat = ReactiveCommand.Create(() => Load<PluginDatViewModel>(PlatformSpecific.DatFileTypes));
		OpenPlugin2Dat = ReactiveCommand.Create(() => Load<Plugin2DatViewModel>(PlatformSpecific.DatFileTypes));
		OpenGameCfg = ReactiveCommand.Create(() => Load<GameCfgViewModel>(PlatformSpecific.CfgFileTypes));

		OpenNewObjectWizard = new();
		NewObjectCommand = ReactiveCommand.CreateFromTask(async () =>
		{
			var result = await OpenNewObjectWizard.Handle(new NewObjectWizardViewModel());
			if (result is { Confirmed: true })
			{
				OpenNewObject(result);
			}
		});

		UseDefaultPalette = ReactiveCommand.Create(LoadDefaultPalette);
		UseCustomPalette = ReactiveCommand.Create(LoadCustomPalette);

		OpenEditorSettingsWindow = new();
		EditSettingsCommand = ReactiveCommand.CreateFromTask(async () =>
		{
			var vm = new EditorSettingsWindowViewModel(EditorContext.Settings, EditorContext.Logger);
			_ = await OpenEditorSettingsWindow.Handle(vm);
			EditorContext.Settings.Save(ObjectEditorContext.SettingsFilePathName, EditorContext.Logger);
			await EditorContext.OnSettingsChangedAsync();
			FolderTreeViewModel.RefreshDirectoryItems?.Execute();
		});

		OpenLogWindow = new();
		ShowLogsCommand = ReactiveCommand.CreateFromTask(async () =>
		{
			var vm = new LogWindowViewModel(EditorContext.LoggerObservableLogs);
			_ = await OpenLogWindow.Handle(vm);
		});

		OpenAccountWindow = new();
		OpenAccountCommand = ReactiveCommand.CreateFromTask(async () =>
		{
			var vm = new AccountViewModel(EditorContext.AccountSession, EditorContext.ObjectServiceClient, EditorContext.Logger);
			vm.OpenObjectRequested += (_, entry) => OpenCloudObject(entry);
			_ = await OpenAccountWindow.Handle(vm);
		});
		SignOutCommand = ReactiveCommand.CreateFromTask(async () => await EditorContext.AccountSession.LogoutAsync());

		#region Version

		windowTitle = this.WhenAnyValue(o => o.ApplicationVersion, o => o.LatestVersionText,
				(applicationVersion, latestVersionText) => $"{ObjectEditorContext.ApplicationName} - {applicationVersion} ({latestVersionText})")
			.ToProperty(this, o => o.WindowTitle);

		OpenDownloadLink = ReactiveCommand.Create(VersionHelpers.OpenDownloadPage);
		DownloadLatestUpdate = ReactiveCommand.Create(() =>
		{
			if (ApplicationVersion == null || ApplicationVersion == VersionHelpers.UnknownVersion)
			{
				EditorContext.Logger.LogInformation("{Nameof} is null", nameof(ApplicationVersion));
				ApplicationVersion = VersionHelpers.UnknownVersion;
			}

			if (LatestVersion == null || LatestVersion == VersionHelpers.UnknownVersion)
			{
				EditorContext.Logger.LogInformation("{Nameof} is null", nameof(LatestVersion));
				LatestVersion = VersionHelpers.UnknownVersion;
			}

			EditorContext.Logger.LogInformation("Attempting to update from {ApplicationVersion} to {LatestVersion}", ApplicationVersion, LatestVersion);
			_ = Task.Run(() => VersionHelpers.StartAutoUpdater(EditorContext.Logger, ApplicationVersion, LatestVersion));

		});

		ApplicationVersion = VersionHelpers.GetCurrentAppVersion();

#if !DEBUG
		// Fire-and-forget: the network check must not block the UI thread.
		// Failures are logged inside CheckForLatestVersionAsync.
		_ = CheckForLatestVersionAsync();
#endif

	}

#if !DEBUG
	async Task CheckForLatestVersionAsync()
	{
		try
		{
			LatestVersion = await VersionHelpers.GetLatestAppVersionAsync(VersionHelpers.ObjectEditorName);
			if (LatestVersion > ApplicationVersion)
			{
				LatestVersionText = $"newer version exists: {LatestVersion}";
				IsUpdateAvailable = true;
			}
			else
			{
				LatestVersionText = "latest version";
				IsUpdateAvailable = false;
			}
		}
		catch (Exception ex)
		{
			EditorContext.Logger.LogError(ex, "Unable to get latest version info");
		}
	}
#endif
		#endregion

	void PopulateObjDataMenu()
	{
		ObjDataItems.Clear();

		ObjDataItems.Add(new MenuItemViewModel("Add new folder", ReactiveCommand.Create(SelectNewFolder)));
		ObjDataItems.Add(new MenuItemViewModel("-", ReactiveCommand.Create(() => { })));

		if (Directory.Exists(EditorContext.Settings.AppDataObjDataFolder))
		{
			ObjDataItems.Add(new MenuItemViewModel($"[{nameof(GameObjDataFolder.AppData)}] {EditorContext.Settings.AppDataObjDataFolder}", ReactiveCommand.Create(() => FolderTreeViewModel.CurrentLocalDirectory = EditorContext.Settings.AppDataObjDataFolder)));
		}

		if (Directory.Exists(EditorContext.Settings.LocomotionSteamObjDataFolder))
		{
			ObjDataItems.Add(new MenuItemViewModel($"[{nameof(GameObjDataFolder.LocomotionSteam)}] {EditorContext.Settings.LocomotionSteamObjDataFolder}", ReactiveCommand.Create(() => FolderTreeViewModel.CurrentLocalDirectory = EditorContext.Settings.LocomotionSteamObjDataFolder)));
		}

		if (Directory.Exists(EditorContext.Settings.LocomotionGoGObjDataFolder))
		{
			ObjDataItems.Add(new MenuItemViewModel($"[{nameof(GameObjDataFolder.LocomotionGoG)}] {EditorContext.Settings.LocomotionGoGObjDataFolder}", ReactiveCommand.Create(() => FolderTreeViewModel.CurrentLocalDirectory = EditorContext.Settings.LocomotionGoGObjDataFolder)));
		}

		if (Directory.Exists(EditorContext.Settings.OpenLocoObjDataFolder))
		{
			ObjDataItems.Add(new MenuItemViewModel($"[{nameof(GameObjDataFolder.OpenLoco)}] {EditorContext.Settings.OpenLocoObjDataFolder}", ReactiveCommand.Create(() => FolderTreeViewModel.CurrentLocalDirectory = EditorContext.Settings.OpenLocoObjDataFolder)));
		}

		ObjDataItems.Add(new MenuItemViewModel("-", ReactiveCommand.Create(() => { })));

		// add the rest
		ObjDataItems.AddRange(
			EditorContext.Settings.ObjDataDirectories
				.Select(x => new MenuItemViewModel(
					x,
					ReactiveCommand.Create(() => FolderTreeViewModel.CurrentLocalDirectory = x))));
	}

	public static async Task<FileSystemItem?> GetFileSystemItemFromUser(IReadOnlyList<FilePickerFileType> filetypes)
	{
		var openFile = await PlatformSpecific.OpenFilePicker(filetypes);
		if (openFile == null)
		{
			return null;
		}

		var path = openFile.SingleOrDefault()?.Path.LocalPath;

		return path == null
			? null
			: new FileSystemItem(Path.GetFileName(path), path, null, DateOnly.FromDateTime(File.GetCreationTimeUtc(path)), DateOnly.FromDateTime(File.GetLastWriteTimeUtc(path)), FileLocation.Local);
	}

	async Task LoadDefaultPalette()
	{
		// The palette is a global service: (re)initialise it and reload any open tables so their
		// displayed images pick up the change. The underlying image tables are not modified.
		await Task.Run(() => PaletteMapLoader.SetCurrent(PaletteMapLoader.LoadDefault()));
		await CurrentTabModel.ReloadAllAsync();
	}

	async Task LoadCustomPalette()
	{
		// file picker
		var openFile = await PlatformSpecific.OpenFilePicker(PlatformSpecific.PngFileTypes);
		if (openFile == null)
		{
			return;
		}

		var path = openFile.SingleOrDefault()?.Path.LocalPath;
		if (path == null)
		{
			return;
		}

		await Task.Run(() => PaletteMapLoader.SetCurrent(new PaletteMap(path)));
		await CurrentTabModel.ReloadAllAsync();
	}

	public async Task LoadSingleObject()
	{
		var fsi = await GetFileSystemItemFromUser(PlatformSpecific.DatFileTypes);
		if (fsi == null || fsi.FileName == null)
		{
			return;
		}

		var createdTime = DateOnly.FromDateTime(File.GetCreationTimeUtc(fsi.FileName));
		var modifiedTime = DateOnly.FromDateTime(File.GetLastWriteTimeUtc(fsi.FileName));

		if (EditorContext.TryLoadObject(new FileSystemItem(Path.GetFileName(fsi.FileName), fsi.FileName, fsi.Id, createdTime, modifiedTime, FileLocation.Local), out var uiLocoFile) && uiLocoFile != null)
		{
			EditorContext.Logger.LogWarning("Successfully loaded {FileName}", fsi.FileName);
			var source = OriginalObjectFiles.GetFileSource(uiLocoFile.DatInfo!.S5Header.Name, uiLocoFile.DatInfo.S5Header.Checksum, uiLocoFile.DatInfo.S5Header.ObjectSource);
			var fsi2 = new FileSystemItem(uiLocoFile.DatInfo.S5Header.Name, fsi.FileName, fsi.Id, createdTime, modifiedTime, FileLocation.Local, source);
			SetObjectViewModel(fsi2);
		}
		else
		{
			EditorContext.Logger.LogWarning("Unable to load {FileName}", fsi.FileName);
		}
	}

	void SetObjectViewModel(FileSystemItem fsi)
	{
		if (fsi != null && !CurrentTabModel.DocumentExistsWithFile(fsi))
		{
			CurrentTabModel.AddDocument(new ObjectEditorViewModel(fsi, EditorContext));
		}
	}

	void OpenCloudObject(DtoObjectEntry entry)
	{
		var displayName = string.IsNullOrWhiteSpace(entry.DisplayName) ? entry.InternalName : entry.DisplayName;
		var computedFileName = Path.Combine(EditorContext.Settings.DownloadFolder, $"{displayName}-{entry.Id}.dat");
		var item = new FileSystemItem(
			displayName,
			computedFileName,
			entry.Id,
			entry.CreatedDate,
			entry.ModifiedDate,
			FileLocation.Online,
			entry.ObjectSource,
			entry.ObjectType,
			entry.VehicleType)
		{
			DatChecksum = entry.DatChecksum,
			OnlineApiEndpointGroup = OnlineApiEndpointGroup.Objects,
		};

		SetObjectViewModel(item);
	}

	/// <summary>Builds a template object from the completed wizard and opens it in a new tab.</summary>
	void OpenNewObject(NewObjectWizardViewModel wizard)
	{
		var name = wizard.ObjectName.Trim();
		var displayName = wizard.EffectiveDisplayName;

		EditorContext.Logger.LogInformation("Creating new {ObjectType} object \"{Name}\"", wizard.SelectedObjectType, name);

		var template = NewObjectTemplateFactory.Create(name, wizard.SelectedObjectType, wizard.SelectedObjectSource, wizard.SelectedEncoding);
		var model = new LocoUIObjectModel { LocoObject = template.LocoObject, DatInfo = template.DatInfo };

		// A brand-new object has no file on disk, so there is nothing to reload or overwrite yet - the
		// editor tab opens with in-place saving disabled until the user chooses "Save As".
		var fileSystemItem = new FileSystemItem(displayName, null, null, null, null, FileLocation.Local, wizard.SelectedObjectSource, wizard.SelectedObjectType);

		CurrentTabModel.AddDocument(new ObjectEditorViewModel(fileSystemItem, EditorContext, model));
	}

	public async Task Load<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] T>(IReadOnlyList<FilePickerFileType> filetypes) where T : IFileViewModel
	{
		var fsi = await GetFileSystemItemFromUser(filetypes);
		if (fsi != null && !CurrentTabModel.DocumentExistsWithFile(fsi))
		{
			try
			{
				// use reflection because C# cannot handle generic type constraints with constructors that take parameters, ie we cannot do "new T(fsi, EditorContext)" because T is not known at compile time
				var modelType = typeof(T);
				var cstrParams = new Type[] { typeof(FileSystemItem), typeof(ObjectEditorContext) };
				var cstr = modelType.GetConstructor(cstrParams);
				var cstrArgs = new object[] { fsi, EditorContext };
				if (cstr != null)
				{
					var model = (T)cstr.Invoke(cstrArgs);
					CurrentTabModel.AddDocument(model);
				}
				else
				{
					EditorContext.Logger.LogError("Unable to find constructor for {ModelType} with parameters {CstrParams}", modelType, cstrParams);
				}
			}
			catch (Exception ex)
			{
				EditorContext.Logger.LogError(ex, "Unable to load SCV5 file {FileName}", fsi.FileName);
			}
		}
	}

	public async Task SelectNewFolder()
	{
		var folders = await PlatformSpecific.OpenFolderPicker();
		var dir = folders.FirstOrDefault();
		if (dir == null)
		{
			return;
		}

		var dirPath = dir.Path.LocalPath;

		if (!Directory.Exists(dirPath))
		{
			EditorContext.Logger.LogWarning("Directory doesn't exist");
			return;
		}

		if (EditorContext.Settings.ObjDataDirectories.Contains(dirPath))
		{
			EditorContext.Logger.LogWarning("Object directory is already in the list");
			return;
		}

		if (EditorContext.Settings.LocomotionSteamObjDataFolder == dirPath)
		{
			EditorContext.Logger.LogWarning("No need to add - this is the predefined Locomotion (Steam) ObjData folder");
			return;
		}

		if (EditorContext.Settings.LocomotionGoGObjDataFolder == dirPath)
		{
			EditorContext.Logger.LogWarning("No need to add - this is the predefined Locomotion (GoG) ObjData folder");
			return;
		}

		if (EditorContext.Settings.OpenLocoObjDataFolder == dirPath)
		{
			EditorContext.Logger.LogWarning("No need to add - this is the predefined OpenLoco object folder");
			return;
		}

		if (EditorContext.Settings.AppDataObjDataFolder == dirPath)
		{
			EditorContext.Logger.LogWarning("No need to add - this is the predefined AppData folder");
			return;
		}

		FolderTreeViewModel.CurrentLocalDirectory = dirPath; // this will cause the reindexing
		var menuItem = new MenuItemViewModel(
			dirPath,
			ReactiveCommand.Create(() => FolderTreeViewModel.CurrentLocalDirectory = dirPath)
			/*ReactiveCommand.Create(() => ObjDataItems.RemoveAt(ObjDataItems.Count))*/);

		ObjDataItems.Add(menuItem);
	}

	public static bool IsDarkTheme
	{
		get => Application.Current?.ActualThemeVariant == Avalonia.Styling.ThemeVariant.Dark;
		set => Application.Current!.RequestedThemeVariant = value
			? Avalonia.Styling.ThemeVariant.Dark
			: Avalonia.Styling.ThemeVariant.Light;
	}
}
