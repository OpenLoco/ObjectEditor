using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using Dat.Converters;
using Dat.Data;
using Definitions;
using Definitions.DTO;
using Definitions.ObjectModels;
using Definitions.ObjectModels.Objects.Building;
using Definitions.ObjectModels.Objects.Common;
using Definitions.ObjectModels.Objects.Sound;
using Definitions.ObjectModels.Types;
using Gui.Models;
using Gui.Models.Audio;
using Gui.Services;
using Gui.ViewModels.Graphics;
using Gui.ViewModels.Loco.Objects.Building;
using Gui.ViewModels.Loco.Objects.TownNames;
using Gui.ViewModels.Loco.Objects.Vehicle;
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
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Reactive;
using System.Reactive.Linq;
using System.Reflection;
using System.Threading;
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

	readonly SemaphoreSlim cloudSyncLock = new(1, 1);
	CloudObjectVersionPublisher? cloudVersionPublisher;

	public override string SaveText => CurrentFile.FileLocation == FileLocation.Local
		? "Save"
		: SyncToCloudIsVisible ? "Upload new version" : "Download";

	[UnconditionalSuppressMessage("Trimming", "IL2026", Justification = TrimmingJustifications.ReactiveUi)]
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
		cloudVersionPublisher = new CloudObjectVersionPublisher(EditorContext.ObjectServiceClient, EditorContext.AccountSession, Logger);
		ExportUncompressedCommand = ReactiveCommand.CreateFromTask(SaveAsUncompressedDatAsync);
		CopyToGameObjDataCommand = ReactiveCommand.Create((GameObjDataFolder targetFolder) => CopyToGameObjDataFolder(targetFolder, CurrentFile, EditorContext));
		ValidateObjectCommand = ReactiveCommand.Create(() => ValidateObject(showPopupOnSuccess: true));
		ValidateForOGCommand = ReactiveCommand.Create(() => ValidateForOG(showPopupOnSuccess: true));
		SyncToCloudCommand = ReactiveCommand.CreateFromTask(async () =>
		{
			_ = await SyncCloudVersionAsync();
		});

		SelectObjectShowDialog = new();
		_ = SelectObjectShowDialog.RegisterHandler(DoShowDialogAsync<ObjectSelectionWindowViewModel, ObjectSelectionWindow>);
	}

	void UpdateCloudEditPermissions()
	{
		SyncToCloudIsVisible = CurrentFile.FileLocation == FileLocation.Online
			&& CurrentFile.Id.HasValue
			&& CanSyncMetadataToCloud();
		this.RaisePropertyChanged(nameof(SaveText));
		this.RaisePropertyChanged(nameof(SaveAsText));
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

	/// <summary>Finds the view model type for an object model type.</summary>
	[UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "The ObjectEditor assembly is rooted for trimming, so GetTypes returns every view model type.")]
	public static Type? FindViewModelType(Type structType)
		=> StructToViewModelTypeCache.GetOrAdd(structType, t =>
			Assembly
				.GetExecutingAssembly()
				.GetTypes()
				.SingleOrDefault(type
					=> type.IsClass
					&& !type.IsAbstract
					&& type.BaseType?.IsGenericType == true
					&& type.BaseType.GetGenericTypeDefinition() == typeof(BaseViewModel<>)
					&& type.BaseType.GenericTypeArguments.Single() == t));

	[UnconditionalSuppressMessage("Trimming", "IL2072", Justification = "View model types and their constructors are preserved by rooting the ObjectEditor assembly.")]
	public IViewModel? GetViewModelFromStruct(LocoObject locoObject)
	{
		var locoStruct = locoObject.Object;
		var vmType = FindViewModelType(locoStruct.GetType());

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
			if (CurrentFile.FileLocation == FileLocation.Online && CurrentFile.xxHash3 is null)
			{
				var loadedXxHash3 = Model.Metadata?.DatObjects.FirstOrDefault()?.xxHash3;
				if (loadedXxHash3 is { } hash)
				{
					CurrentFile = CurrentFile with { xxHash3 = hash };
				}
			}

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
			var objectViewModel = GetViewModelFromStruct(Model.LocoObject);
			AddViewModelToGroup(objectViewModel, objectGroup);
			AddViewModelToGroup(new StringTableViewModel(Model.LocoObject.StringTable), objectGroup);

			// The vehicle object is too complex for a single property grid, so its editor is split into
			// focused sub view models that each get their own tab.
			if (objectViewModel is VehicleViewModel vehicleViewModel)
			{
				AddViewModelToGroup(vehicleViewModel.Components, objectGroup);
				AddViewModelToGroup(vehicleViewModel.Cargo, objectGroup);
				AddViewModelToGroup(vehicleViewModel.Dependencies, objectGroup);
				AddViewModelToGroup(vehicleViewModel.Sounds, objectGroup);
			}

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
		var savePath = GetSavePath();
		if (string.IsNullOrEmpty(savePath))
		{
			Logger.LogError("Cannot save: savePath was null. EditorContext.Settings.DownloadsFolder=\"{DownloadsFolder}\" CurrentFile.Location=\"{FileLocation}\" CurrentFile.DisplayName=\"{DisplayName}\" CurrentFile.Id=\"{Id}\"", EditorContext.Settings.DownloadFolder, CurrentFile.FileLocation, CurrentFile.DisplayName, CurrentFile.Id);
			return;
		}

		if (!SaveCore(savePath, new SaveParameters(SaveType.DAT, GetViewModel<ObjectDatHeaderViewModel>()?.Encoding ?? SawyerEncoding.Uncompressed)))
		{
			return;
		}

		if (CurrentFile.FileLocation != FileLocation.Online || CurrentFile.Id is not { } sourceObjectId)
		{
			return;
		}

		if (!CanSyncMetadataToCloud())
		{
			Logger.LogInformation("Saved a local copy of cloud object {ObjectId} to {Path}. Sign in with permission to edit this object to upload a new version to the Object Service.", sourceObjectId, savePath);
			return;
		}

		// Uploading DAT bytes creates a new cloud object version, so it must happen only for signed-in
		// users with edit permission on the source object. The save itself remains local-first.
		_ = SyncCloudVersionCoreAsync(sourceObjectId, savePath, CancellationToken.None).ContinueWith(t =>
		{
			// Observe any exceptions to prevent unobserved task exceptions
			if (t.Exception != null)
			{
				Logger.LogError(t.Exception, "Unhandled exception in cloud version upload");
			}
		}, TaskContinuationOptions.OnlyOnFaulted);
	}

	T? GetViewModel<T>() where T : class, IViewModel
		=> ViewModelGroups.SelectMany(x => x.ViewModels).SingleOrDefault(x => x is T) as T;

	string GetSavePath()
		=> CurrentFile.FileLocation == FileLocation.Local
			? CurrentFile.FileName ?? string.Empty
			: Path.Combine(EditorContext.Settings.DownloadFolder, Path.ChangeExtension($"{CurrentFile.DisplayName}-{CurrentFile.Id}", ".dat"));

	/// <summary>
	/// Saves the current in-memory object and publishes the edited DAT as a new cloud object version
	/// (with its metadata) when the signed-in user has permission. Guest/local saves are untouched.
	/// </summary>
	public async Task<bool> SyncCloudVersionAsync(CancellationToken cancellationToken = default)
	{
		if (CurrentFile.FileLocation != FileLocation.Online || CurrentFile.Id is not { } sourceObjectId)
		{
			Logger.LogWarning("Only cloud objects can be uploaded as new versions.");
			return false;
		}

		if (!EditorContext.AccountSession.IsSignedIn)
		{
			Logger.LogInformation("Cannot upload cloud object {ObjectId}: sign in to upload edited objects.", sourceObjectId);
			return false;
		}

		if (!CanSyncMetadataToCloud())
		{
			Logger.LogWarning("Cannot upload cloud object {ObjectId}: the signed-in account does not have permission to edit it.", sourceObjectId);
			return false;
		}

		var savePath = GetSavePath();
		if (string.IsNullOrEmpty(savePath))
		{
			Logger.LogError("Cannot upload cloud object {ObjectId}: save path was null.", sourceObjectId);
			return false;
		}

		var encoding = GetViewModel<ObjectDatHeaderViewModel>()?.Encoding ?? SawyerEncoding.Uncompressed;
		if (!SaveCore(savePath, new SaveParameters(SaveType.DAT, encoding)))
		{
			return false;
		}

		return await SyncCloudVersionCoreAsync(sourceObjectId, savePath, cancellationToken);
	}

	async Task<bool> SyncCloudVersionCoreAsync(UniqueObjectId sourceObjectId, string savePath, CancellationToken cancellationToken)
	{
		if (cloudVersionPublisher is null)
		{
			Logger.LogError("Cannot upload cloud object {ObjectId}: version publisher was not initialised.", sourceObjectId);
			return false;
		}

		await cloudSyncLock.WaitAsync(cancellationToken);
		try
		{
			if (!CanSyncMetadataToCloud())
			{
				Logger.LogInformation("Skipping cloud upload for object {ObjectId}: not signed in or no edit permission.", sourceObjectId);
				return false;
			}

			var metadataTemplate = BuildCloudMetadataTemplate(sourceObjectId);
			if (metadataTemplate is null)
			{
				return false;
			}

			byte[] datBytes;
			try
			{
				datBytes = await File.ReadAllBytesAsync(savePath, cancellationToken);
			}
			catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
			{
				Logger.LogError(ex, "Unable to read saved DAT file {Path} for cloud upload of object {ObjectId}.", savePath, sourceObjectId);
				return false;
			}

			var createdDate = metadataTemplate.CreatedDate ?? DateOnly.FromDateTime(File.GetCreationTimeUtc(savePath));
			var modifiedDate = metadataTemplate.ModifiedDate ?? DateOnly.FromDateTime(File.GetLastWriteTimeUtc(savePath));
			var request = new CloudVersionRequest(
				sourceObjectId,
				datBytes,
				createdDate,
				modifiedDate,
				metadataTemplate.Availability,
				CurrentFile.xxHash3,
				(targetId, uploaded) => ApplyUploadedServerIdentity(metadataTemplate, targetId, uploaded));

			CloudVersionResult result;
			try
			{
				result = await cloudVersionPublisher.PublishAsync(request, canEditSource: true, cancellationToken);
			}
			catch (ObjectServiceApiException ex) when (ex.IsUnauthorized)
			{
				EditorContext.AccountSession.HandleUnauthorized();
				Logger.LogError("Could not upload cloud object {ObjectId}: {Message}", sourceObjectId, ex.Message);
				return false;
			}
			catch (ObjectServiceApiException ex) when (ex.IsForbidden)
			{
				Logger.LogError("You do not have permission to upload a new version of cloud object {ObjectId}: {Message}", sourceObjectId, ex.Message);
				return false;
			}
			catch (Exception ex) when (ex is ObjectServiceApiException or HttpRequestException or TaskCanceledException)
			{
				Logger.LogError(ex, "Failed to upload cloud object {ObjectId} to the Object Service.", sourceObjectId);
				return false;
			}

			switch (result.Outcome)
			{
				case CloudVersionOutcome.NotSignedIn:
					Logger.LogInformation("Cloud object {ObjectId} was not uploaded because you are not signed in.", sourceObjectId);
					return false;

				case CloudVersionOutcome.NotPermitted:
					Logger.LogWarning("Cloud object {ObjectId} was not uploaded because your account does not have permission to edit it.", sourceObjectId);
					return false;

				case CloudVersionOutcome.ContentAlreadyExists:
					Logger.LogWarning("Cloud object {ObjectId} was not uploaded because identical DAT content already exists on the server as another object.", sourceObjectId);
					return false;

				case CloudVersionOutcome.MetadataOnlyUpdated:
					if (result.Descriptor is { } metadataDescriptor)
					{
						EditorContext.OnlineCache[result.TargetObjectId] = metadataDescriptor;
					}

					Logger.LogInformation("Synced metadata for cloud object {ObjectId}; DAT content was unchanged so no new version was created.", sourceObjectId);
					return true;

				case CloudVersionOutcome.NewVersionUploaded:
					if (result.Descriptor is not { } descriptor)
					{
						Logger.LogError("Cloud object {ObjectId} upload returned no descriptor.", sourceObjectId);
						return false;
					}

					EditorContext.OnlineCache[result.TargetObjectId] = descriptor;
					await AdoptCloudVersionAsync(descriptor, savePath, result.XxHash3);
					if (!result.MetadataSynced && !string.IsNullOrWhiteSpace(result.MetadataError))
					{
						Logger.LogWarning("Uploaded new cloud object {TargetId}, but metadata sync reported: {Error}", result.TargetObjectId, result.MetadataError);
					}

					Logger.LogInformation("Uploaded edited object {SourceId} as new cloud object version {TargetId}.", sourceObjectId, result.TargetObjectId);
					return true;

				default:
					return false;
			}
		}
		finally
		{
			_ = cloudSyncLock.Release();
		}
	}

	DtoObjectPostResponse? BuildCloudMetadataTemplate(UniqueObjectId targetObjectId)
	{
		var metadataModel = GetViewModel<ObjectMetadataViewModel>()?.Model;
		if (metadataModel == null)
		{
			Logger.LogWarning("Cannot upload cloud object: metadata is null.");
			return null;
		}

		if (Model?.DatInfo == null)
		{
			Logger.LogWarning("Cannot upload cloud object: DatInfo is null.");
			return null;
		}

		var locoObject = Model.LocoObject;
		if (locoObject?.StringTable == null)
		{
			Logger.LogWarning("Cannot upload cloud object: the object has no string table.");
			return null;
		}

		return new DtoObjectPostResponse(
			Id: targetObjectId,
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
			StringTable: new DtoStringTableDescriptor(locoObject.StringTable.Table, targetObjectId),
			SubObject: metadataModel.SubObject);
	}

	static DtoObjectPostResponse ApplyUploadedServerIdentity(
		DtoObjectPostResponse template,
		UniqueObjectId targetObjectId,
		DtoObjectPostResponse? uploaded)
	{
		var datObjects = uploaded?.DatObjects is { Count: > 0 } uploadedDatObjects
			? uploadedDatObjects
			: template.DatObjects;
		return template with
		{
			Id = targetObjectId,
			Name = uploaded?.Name ?? template.Name,
			DatChecksum = uploaded?.DatChecksum ?? template.DatChecksum,
			ObjectSource = uploaded?.ObjectSource ?? template.ObjectSource,
			ObjectType = uploaded?.ObjectType ?? template.ObjectType,
			VehicleType = uploaded?.VehicleType ?? template.VehicleType,
			UploadedDate = uploaded?.UploadedDate ?? template.UploadedDate,
			DatObjects = datObjects,
			StringTable = new DtoStringTableDescriptor(template.StringTable.Table, targetObjectId),
			SubObject = uploaded?.SubObject ?? template.SubObject,
		};
	}

	async Task AdoptCloudVersionAsync(DtoObjectPostResponse descriptor, string savedPath, ulong? fallbackXxHash3)
	{
		var newObjectId = descriptor.Id;
		var newXxHash3 = descriptor.DatObjects?.FirstOrDefault()?.xxHash3 ?? fallbackXxHash3;
		var newSavePath = Path.Combine(
			EditorContext.Settings.DownloadFolder,
			Path.ChangeExtension($"{CurrentFile.DisplayName}-{newObjectId}", ".dat"));

		var adoptedFileName = CurrentFile.FileName;
		if (!string.IsNullOrEmpty(savedPath)
			&& File.Exists(savedPath)
			&& !string.Equals(savedPath, newSavePath, StringComparison.OrdinalIgnoreCase))
		{
			try
			{
				File.Move(savedPath, newSavePath, overwrite: true);
				adoptedFileName = newSavePath;
			}
			catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
			{
				Logger.LogDebug(ex, "Could not rename local cloud object copy from {OldPath} to {NewPath}", savedPath, newSavePath);
				adoptedFileName = savedPath;
			}
		}
		else if (File.Exists(newSavePath))
		{
			adoptedFileName = newSavePath;
		}

		void Apply()
		{
			CurrentFile = CurrentFile with
			{
				Id = newObjectId,
				FileName = adoptedFileName,
				DatChecksum = descriptor.DatChecksum,
				xxHash3 = newXxHash3,
				CreatedDate = descriptor.CreatedDate ?? CurrentFile.CreatedDate,
				ModifiedDate = descriptor.ModifiedDate ?? CurrentFile.ModifiedDate,
				ObjectSource = descriptor.ObjectSource,
				ObjectType = descriptor.ObjectType,
				VehicleType = descriptor.VehicleType ?? CurrentFile.VehicleType,
			};

			if (GetViewModel<ObjectMetadataViewModel>() is { } metadataViewModel)
			{
				metadataViewModel.UpdateCloudIdentity(newObjectId, descriptor.DatObjects, descriptor.UploadedDate, descriptor.Availability);
			}

			EditorContext.AccountSession.MarkObjectOwned(newObjectId);
			NotifyDocumentRetargeted();
			UpdateCloudEditPermissions();
		}

		if (Application.Current is not null && !Dispatcher.UIThread.CheckAccess())
		{
			await Dispatcher.UIThread.InvokeAsync(Apply);
		}
		else
		{
			Apply();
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
