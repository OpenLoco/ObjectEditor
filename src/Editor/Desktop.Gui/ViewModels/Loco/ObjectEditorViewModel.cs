using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Dat.Converters;
using Dat.Data;
using Definitions.DTO;
using Definitions.ObjectModels;
using Definitions.ObjectModels.Objects.Building;
using Definitions.ObjectModels.Objects.Common;
using Definitions.ObjectModels.Objects.Sound;
using Definitions.ObjectModels.Types;
using Gui.Models;
using Gui.Models.Audio;
using Gui.ViewModels.Graphics;
using Gui.ViewModels.Loco.Objects.Building;
using Gui.ViewModels.Loco.Objects.TownNames;
using Gui.Views;
using Microsoft.Extensions.Logging;
using MsBox.Avalonia;
using ObjectService;
using MsBox.Avalonia.Base;
using MsBox.Avalonia.Dto;
using MsBox.Avalonia.Enums;
using ReactiveUI;
using ReactiveUI.Fody.Helpers;
using Shared.Files;
using Shared.Validation;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Reactive;
using System.Reactive.Linq;
using System.Reflection;
using System.Threading.Tasks;

namespace Gui.ViewModels;

public class ObjectEditorViewModel : BaseFileViewModel<LocoUIObjectModel>
{
	public ReactiveCommand<Unit, Unit> ExportUncompressedCommand { get; private set; } = null!;
	public ReactiveCommand<GameObjDataFolder, Unit> CopyToGameObjDataCommand { get; private set; } = null!;
	public ReactiveCommand<Unit, bool> ValidateObjectCommand { get; private set; } = null!;
	public ReactiveCommand<Unit, bool> ValidateForOGCommand { get; private set; } = null!;

	[Reactive]
	public GameObjDataFolder LastGameObjDataFolder { get; set; } = GameObjDataFolder.LocomotionSteam;

	public Interaction<ObjectSelectionWindowViewModel, ObjectSelectionWindowViewModel?> SelectObjectShowDialog { get; private set; } = null!;

	/// <summary>True when this tab holds an object that has not been written to disk yet (created by the
	/// "New Object" wizard). In-place saving and reloading-from-disk are unavailable until it is saved.</summary>
	public bool IsNewObject { get; private set; }

	public ObjectEditorViewModel(FileSystemItem currentFile, ObjectEditorContext editorContext)
		: base(currentFile, editorContext)
	{
		InitializeCommands();
		_ = EditorContext.AccountSession.WhenAnyValue(x => x.StateVersion).Subscribe(_ => UpdateCloudEditPermissions());
		Load();
	}

	/// <summary>
	/// Creates an editor tab for an object that only exists in memory (for example one produced by the
	/// "New Object" wizard). As there is no file on disk yet, in-place saving is disabled and the user
	/// must use "Save As" to write the object out.
	/// </summary>
	public ObjectEditorViewModel(FileSystemItem currentFile, ObjectEditorContext editorContext, LocoUIObjectModel model)
		: base(currentFile, editorContext)
	{
		ArgumentNullException.ThrowIfNull(model);

		IsNewObject = true;

		InitializeCommands();

		ResetViewModelGroupsForReload();
		Model = model;
		PopulateViewModelGroups();

		SaveIsVisible = false;
	}

	void InitializeCommands()
	{
		ExportUncompressedCommand = ReactiveCommand.CreateFromTask(SaveAsUncompressedDatAsync);
		CopyToGameObjDataCommand = ReactiveCommand.Create((GameObjDataFolder targetFolder) => CopyToGameObjDataFolder(targetFolder, CurrentFile, EditorContext));
		ValidateObjectCommand = ReactiveCommand.Create(() => ValidateObject(showPopupOnSuccess: true));
		ValidateForOGCommand = ReactiveCommand.Create(() => ValidateForOG(showPopupOnSuccess: true));
		SyncToCloudCommand = ReactiveCommand.CreateFromTask(async () =>
		{
			if (CurrentFile.FileLocation == FileLocation.Online && CurrentFile.Id is { } id)
			{
				await UploadMetadataAsync(id);
			}
		});

		SelectObjectShowDialog = new();
		_ = SelectObjectShowDialog.RegisterHandler(DoShowDialogAsync<ObjectSelectionWindowViewModel, ObjectSelectionWindow>);
	}

	void UpdateCloudEditPermissions()
	{
		SyncToCloudIsVisible = CurrentFile.FileLocation == FileLocation.Online
			&& CurrentFile.Id.HasValue
			&& CanSyncMetadataToCloud();
	}

	bool CanSyncMetadataToCloud()
	{
		if (CurrentFile.FileLocation != FileLocation.Online
			|| CurrentFile.Id is not { } id
			|| Model?.Metadata is not { } metadata
			|| !EditorContext.AccountSession.IsSignedIn)
		{
			return false;
		}

		return EditorContext.AccountSession.CanEditCloudObject(id, metadata.Authors, CurrentFile.ObjectSource ?? Definitions.ObjectModels.Types.ObjectSource.Custom);
	}

	private void CopyToGameObjDataFolder(GameObjDataFolder targetFolder, FileSystemItem currentFile, ObjectEditorContext editorContext)
	{
		var folder = editorContext.Settings.GetGameObjDataFolder(targetFolder);
		if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder))
		{
			Logger.LogError("The specified [{TargetFolder}] ObjData directory is invalid: \"{Folder}\"", targetFolder, folder);
			return;
		}

		LastGameObjDataFolder = targetFolder;

		try
		{
			var srcFile = currentFile.FileName ?? string.Empty;
			File.Copy(srcFile, Path.Combine(folder, Path.GetFileName(srcFile) ?? string.Empty));
			Logger.LogInformation("Copied {Path} to [[{TargetFolder}]] {Folder}", Path.GetFileName(srcFile), targetFolder, folder);
		}
		catch (Exception ex)
		{
			Logger.LogError(ex, "Could not copy {FileName} to {Folder}:", currentFile.FileName, folder);
		}
	}

	bool ValidateObject(bool showPopupOnSuccess)
	{
		var validationErrors = ObjectValidation.Validate(Model?.LocoObject?.Object);
		ShowValidationMessageBox(validationErrors, showPopupOnSuccess);
		return validationErrors.Count == 0;
	}

	LocoObjectFile? AsObjectFile()
		=> Model?.DatInfo == null || Model.LocoObject == null
			? null
			: new LocoObjectFile(CurrentFile.FileName ?? string.Empty, Model.DatInfo, Model.LocoObject);

	static void ShowValidationMessageBox<T>(IEnumerable<T> validationErrors, bool showPopupOnSuccess)
	{
		// Show message box
		IMsBox<ButtonResult> box;
		if (validationErrors.Any())
		{
			var errorMsg = string.Join(Environment.NewLine, validationErrors);
			box = MessageBoxManager.GetMessageBoxStandard(
				new MessageBoxStandardParams
				{
					ContentTitle = "Validation failed",
					ContentHeader = "Validation failed",
					ContentMessage = errorMsg,
					ButtonDefinitions = ButtonEnum.Ok,
					Icon = Icon.Error,
					WindowStartupLocation = WindowStartupLocation.CenterOwner,
					Topmost = true,
				});

			_ = box.ShowAsync();
		}
		else
		{
			if (showPopupOnSuccess)
			{
				box = MessageBoxManager.GetMessageBoxStandard(
					new MessageBoxStandardParams
					{
						ContentTitle = "Validation succeeded",
						ContentMessage = "✔ No issues found. Object is valid.",
						ButtonDefinitions = ButtonEnum.Ok,
						Icon = Icon.Success,
						WindowStartupLocation = WindowStartupLocation.CenterOwner,
						Topmost = true,
					});

				_ = box.ShowAsync();
			}
		}
	}

	bool ValidateForOG(bool showPopupOnSuccess)
	{
		var objectFile = AsObjectFile();
		if (objectFile == null)
		{
			ShowValidationMessageBox(["Object DAT info is null"], showPopupOnSuccess);
			return false;
		}

		var validationErrors = ObjectValidation.ValidateForOG(objectFile, Logger);
		ShowValidationMessageBox(validationErrors, showPopupOnSuccess);
		return validationErrors.Count == 0;
	}

	static async Task DoShowDialogAsync<TViewModel, TWindow>(IInteractionContext<TViewModel, TViewModel?> interaction) where TWindow : Window, new()
	{
		var dialog = new TWindow
		{
			DataContext = interaction.Input
		};

		if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime app)
		{
			var parentWindow = app.MainWindow;
			if (parentWindow != null)
			{
				var result = await dialog.ShowDialog<TViewModel?>(parentWindow);
				interaction.SetOutput(result);
			}
		}
	}

	private static readonly System.Collections.Concurrent.ConcurrentDictionary<Type, Type?> StructToViewModelTypeCache = new();

	public IViewModel? GetViewModelFromStruct(LocoObject locoObject)
	{
		var locoStruct = locoObject.Object;
		var structType = locoStruct.GetType();

		var vmType = StructToViewModelTypeCache.GetOrAdd(structType, t =>
			Assembly
				.GetExecutingAssembly()
				.GetTypes()
				.SingleOrDefault(type
					=> type.IsClass
					&& !type.IsAbstract
					&& type.BaseType?.IsGenericType == true
					&& type.BaseType.GetGenericTypeDefinition() == typeof(BaseViewModel<>)
					&& type.BaseType.GenericTypeArguments.Single() == t));

		if (vmType == null)
		{
			return null;
		}

		// Try to create with (locoStruct, editorContext) for ViewModels that support context-aware features
		try
		{
			return (IViewModel?)Activator.CreateInstance(vmType, locoStruct, EditorContext);
		}
		catch (MissingMethodException)
		{
			// Fall back to single-argument constructor for ViewModels that don't need the context
			return (IViewModel?)Activator.CreateInstance(vmType, locoStruct);
		}
	}

	public override void Load()
	{
		ResetViewModelGroupsForReload();

		// A brand-new object has no file to reload from, so just rebuild the view-models from the
		// in-memory model - otherwise reloading would empty the tab.
		if (IsNewObject)
		{
			PopulateViewModelGroups();
			return;
		}

		Logger.LogInformation("Loading {DisplayName} from {FileName}", CurrentFile.DisplayName, CurrentFile.FileName);

		if (EditorContext.TryLoadObject(CurrentFile, out var newObj))
		{
			Model = newObj!;
			PopulateViewModelGroups();
			UpdateCloudEditPermissions();
		}
	}

	/// <summary>Disposes the existing preview view-models (stopping any playing sounds) and resets the groups.</summary>
	void ResetViewModelGroupsForReload()
	{
		// this stops any currently-playing sounds and disposes preview viewmodels
		foreach (var vm in ViewModelGroups.SelectMany(x => x.ViewModels))
		{
			if (vm is AudioViewModel avm)
			{
				avm.Dispose();
			}
			else if (vm is IDisposable disposable)
			{
				disposable.Dispose();
			}
		}

		ResetViewModelGroups("Object");
	}

	/// <summary>Builds the view-model groups for the current <see cref="Model"/>.</summary>
	void PopulateViewModelGroups()
	{
		var objectGroup = DefaultViewModelGroup;

		if (Model?.LocoObject != null)
		{
			AddViewModelToGroup(GetViewModelFromStruct(Model.LocoObject), objectGroup);
			AddViewModelToGroup(new StringTableViewModel(Model.LocoObject.StringTable), objectGroup);

			var mediaGroup = AddViewModelGroup("Media");

			if (Model.LocoObject.Object is SoundObject soundObject)
			{
				AddViewModelToGroup(new AudioViewModel(Logger, Model.Metadata?.InternalName ?? Model.DatInfo?.S5Header.Name ?? "unk sound name", soundObject), mediaGroup);
			}
			else
			{
				if (Model.LocoObject.ImageTable != null)
				{
					var configFilePath = Path.Combine(EditorContext.Settings.ConfigFolder, ObjectEditorContext.ImageTableGroupsFileName);
					AddViewModelToGroup(new ImageTableViewModel(Model.LocoObject.ImageTable, EditorContext.Logger, Model.LocoObject.ObjectType, Model.LocoObject.Object, configFilePath, EditorContext.Settings), mediaGroup);

					// object-specific extra viewmodels
					if (Model.LocoObject.ObjectType == ObjectType.Building)
					{
						var bc = (Model.LocoObject.Object as IHasBuildingComponents)?.BuildingComponents;
						if (bc != null)
						{
							AddViewModelToGroup(new BuildingComponentsViewModel(bc, Model.LocoObject.ImageTable, Model.LocoObject.Object as BuildingObject), mediaGroup);
						}
					}
				}

				// no image table but custom name previewer
				if (Model.LocoObject.ObjectType == ObjectType.TownNames)
				{
					var townNamesVm = GetViewModel<TownNamesViewModel>();
					if (townNamesVm != null)
					{
						AddViewModelToGroup(new TownNamesPreviewViewModel(townNamesVm), mediaGroup);
					}
				}
			}

			if (!mediaGroup.ViewModels.Any())
			{
				_ = RemoveViewModelGroup(mediaGroup);
			}
		}

		if (Model?.DatInfo != null)
		{
			var objectHeaderViewModel = new ObjectModelHeaderViewModel(Model.DatInfo.S5Header.Convert());

			// an object saved as 'Vanilla' but isn't truly Vanilla will have its source auto-set to Custom
			// but in this case, we do want to show the user this, so we'll default to Steam
			if (Model.DatInfo.S5Header.ObjectSource == DatObjectSource.Vanilla && objectHeaderViewModel.ObjectSource == ObjectSource.Custom)
			{
				objectHeaderViewModel.ObjectSource = ObjectSource.LocomotionSteam;
			}

			AddViewModelToGroup(
				objectHeaderViewModel,
				objectGroup);

			AddViewModelToGroup(new ObjectDatHeaderViewModel(
				Model.DatInfo.ObjectHeader.Encoding,
				Model.DatInfo.ObjectHeader.DataLength),
				objectGroup);
		}

		if (Model?.Metadata != null)
		{
			AddViewModelToGroup(new ObjectMetadataViewModel(EditorContext, Model.Metadata), objectGroup);
		}
	}

	public override void Delete()
	{
		if (CurrentFile.FileLocation != FileLocation.Local)
		{
			Logger.LogError("Cannot delete non-local files");
			return;
		}

		// delete file
		if (File.Exists(CurrentFile.FileName))
		{
			Logger.LogInformation("Deleting file \"{FileName}\"", CurrentFile.FileName);
			File.Delete(CurrentFile.FileName);
		}
		else
		{
			Logger.LogInformation("File already deleted \"{FileName}\"", CurrentFile.FileName);
		}

		// note: it is not really possible to delete the entry from the index since if the user
		// has changed objdata folders but still has this item tab open, then there is no way
		// to delete. user can reindex to fix, or rely on automatic reindex at startup
	}

	public override void Save()
	{
		var savePath = CurrentFile.FileLocation == FileLocation.Local
			? CurrentFile.FileName
			: Path.Combine(EditorContext.Settings.DownloadFolder, Path.ChangeExtension($"{CurrentFile.DisplayName}-{CurrentFile.Id}", ".dat"));

		if (string.IsNullOrEmpty(savePath))
		{
			Logger.LogError("Cannot save: savePath was null. EditorContext.Settings.DownloadsFolder=\"{DownloadsFolder}\" CurrentFile.Location=\"{FileLocation}\" CurrentFile.DisplayName=\"{DisplayName}\" CurrentFile.Id=\"{Id}\"", EditorContext.Settings.DownloadFolder, CurrentFile.FileLocation, CurrentFile.DisplayName, CurrentFile.Id);
			return;
		}

		SaveCore(savePath, new SaveParameters(SaveType.DAT, GetViewModel<ObjectDatHeaderViewModel>()?.Encoding ?? SawyerEncoding.Uncompressed));

		// Upload metadata to server when in online mode and the signed-in user may edit the object.
		if (CurrentFile.FileLocation == FileLocation.Online && CurrentFile.Id.HasValue && CanSyncMetadataToCloud())
		{
			_ = UploadMetadataAsync(CurrentFile.Id.Value).ContinueWith(t =>
			{
				// Observe any exceptions to prevent unobserved task exceptions
				if (t.Exception != null)
				{
					Logger.LogError(t.Exception, "Unhandled exception in metadata upload");
				}
			}, TaskContinuationOptions.OnlyOnFaulted);
		}
	}

	T? GetViewModel<T>() where T : class, IViewModel
		=> ViewModelGroups.SelectMany(x => x.ViewModels).SingleOrDefault(x => x is T) as T;

	async Task UploadMetadataAsync(UniqueObjectId objectId)
	{
		if (!EditorContext.AccountSession.IsSignedIn)
		{
			Logger.LogInformation("Skipping cloud metadata upload for object {ObjectId}: sign in to edit cloud objects.", objectId);
			return;
		}

		if (!CanSyncMetadataToCloud())
		{
			Logger.LogInformation("Skipping cloud metadata upload for object {ObjectId}: you do not have permission to edit this cloud object. Use the account window to manage your own objects.", objectId);
			return;
		}

		var metadataModel = GetViewModel<ObjectMetadataViewModel>()?.Model;

		if (metadataModel == null)
		{
			Logger.LogWarning("Cannot upload metadata - metadata is null");
			return;
		}

		if (Model?.DatInfo == null)
		{
			Logger.LogWarning("Cannot upload metadata - DatInfo is null");
			return;
		}

		var locoObject = Model.LocoObject;
		if (locoObject?.StringTable == null)
		{
			Logger.LogWarning("Cannot upload metadata - the object has no string table");
			return;
		}

		try
		{
			Logger.LogInformation("Uploading metadata for object {ObjectId}", objectId);

			// Create DTO from current metadata
			var dtoRequest = new DtoObjectPostResponse(
				Id: objectId,
				Name: metadataModel.InternalName,
				DisplayName: CurrentFile.DisplayName,
				DatChecksum: Model.DatInfo.S5Header.Checksum,
				Description: metadataModel.Description,
				ObjectSource: Model.DatInfo.S5Header.ObjectSource.Convert(
					Model.DatInfo.S5Header.Name,
					Model.DatInfo.S5Header.Checksum),
				ObjectType: Model.DatInfo.S5Header.ObjectType.Convert(),
				VehicleType: metadataModel.VehicleType,
				Availability: metadataModel.Availability,
				CreatedDate: metadataModel.CreatedDate.HasValue
					? DateOnly.FromDateTime(metadataModel.CreatedDate.Value.UtcDateTime)
					: null,
				ModifiedDate: metadataModel.ModifiedDate.HasValue
					? DateOnly.FromDateTime(metadataModel.ModifiedDate.Value.UtcDateTime)
					: null,
				UploadedDate: DateOnly.FromDateTime(metadataModel.UploadedDate.UtcDateTime),
				Licence: metadataModel.Licence,
				Authors: metadataModel.Authors,
				Tags: metadataModel.Tags,
				ObjectPacks: metadataModel.ObjectPacks,
				DatObjects: metadataModel.DatObjects,
				StringTable: new DtoStringTableDescriptor(locoObject.StringTable.Table, objectId),
				SubObject: metadataModel.SubObject
			);

			var result = await EditorContext.ObjectServiceClient.UpdateObjectAsyncDetailed(objectId, dtoRequest);

			if (result != null)
			{
				Logger.LogInformation("Successfully uploaded metadata for object {ObjectId}", objectId);
			}
			else
			{
				Logger.LogError("Failed to upload metadata for object {ObjectId}: object was not found", objectId);
			}
		}
		catch (ObjectServiceApiException ex) when (ex.IsUnauthorized)
		{
			EditorContext.AccountSession.HandleUnauthorized();
			Logger.LogError("Could not upload metadata for object {ObjectId}: {Message}", objectId, ex.Message);
		}
		catch (ObjectServiceApiException ex) when (ex.IsForbidden)
		{
			Logger.LogError("You do not have permission to edit cloud object {ObjectId}: {Message}", objectId, ex.Message);
		}
		catch (Exception ex) when (ex is ObjectServiceApiException or HttpRequestException or TaskCanceledException)
		{
			Logger.LogError(ex, "Error uploading metadata for object {ObjectId}", objectId);
		}
	}

	public override Task<string?> SaveAsAsync(SaveParameters saveParameters)
		=> SaveAsCoreAsync(saveParameters);

	Task SaveAsUncompressedDatAsync()
		=> SaveAsCoreAsync(new SaveParameters(SaveType.DAT, SawyerEncoding.Uncompressed), adoptSavedFile: false);

	async Task<string?> SaveAsCoreAsync(SaveParameters saveParameters, bool adoptSavedFile = true)
	{
		var fileTypes = saveParameters.SaveType == SaveType.JSON
			? PlatformSpecific.JsonFileTypes
			: PlatformSpecific.DatFileTypes;

		var saveFile = await PlatformSpecific.SaveFilePicker(fileTypes);
		if (saveFile == null)
		{
			return null;
		}

		var savePath = saveFile.Path.LocalPath;
		if (!SaveCore(savePath, saveParameters))
		{
			return null;
		}

		if (adoptSavedFile && saveParameters.SaveType == SaveType.DAT && AdoptSavedFile(savePath))
		{
			IsNewObject = false;
			SaveIsVisible = true;

			var datHeader = GetViewModel<ObjectDatHeaderViewModel>();
			if (datHeader != null)
			{
				datHeader.Encoding = saveParameters.SawyerEncoding ?? datHeader.Encoding;
			}
		}

		return savePath;
	}

	bool SaveCore(string filename, SaveParameters saveParameters)
	{
		if (Model?.LocoObject == null)
		{
			Logger.LogError("Cannot save - loco object was null");
			return false;
		}

		_ = ValidateObject(showPopupOnSuccess: false);

		foreach (var viewModel in ViewModelGroups.SelectMany(x => x.ViewModels).OfType<BaseViewModel>())
		{
			viewModel.SynchronizeToModel();
		}

		Logger.LogInformation("Saving {Name} to {Filename}", Model.DatInfo?.S5Header.Name, filename);

		var avm = GetViewModel<AudioViewModel>();
		if (avm != null && Model.LocoObject.Object is SoundObject soundObject)
		{
			avm.SynchronizeToModel();
			var datWav = avm.GetAsDatWav(LocoAudioType.SoundEffect);
			if (datWav == null)
			{
				Logger.LogError("AudioViewModel returned null data when trying to save as a sound object");
				return false;
			}

			soundObject.Format = datWav.Value.Header;
			soundObject.PcmData = datWav.Value.Data;
		}

		var objectFile = AsObjectFile();
		if (objectFile == null)
		{
			Logger.LogError("Cannot save - DAT info was null");
			return false;
		}

		if (saveParameters.SaveType == SaveType.DAT)
		{
			var objectModelHeader = GetViewModel<ObjectModelHeaderViewModel>();
			var objectModelDatHeader = GetViewModel<ObjectDatHeaderViewModel>();

			return ObjectFile.SaveDat(
				objectFile,
				filename,
				Logger,
				saveParameters.SawyerEncoding ?? objectModelDatHeader?.Encoding ?? SawyerEncoding.Uncompressed,
				objectModelHeader?.Name,
				objectModelHeader?.ObjectSource,
				EditorContext.Settings.AllowSavingAsVanillaObject);
		}

		return ObjectFile.SaveJson(objectFile, filename, Logger);
	}
}
