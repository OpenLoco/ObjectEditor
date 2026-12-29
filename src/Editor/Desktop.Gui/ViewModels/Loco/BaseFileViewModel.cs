using Avalonia.Controls;
using Dat.Data;
using Definitions.ObjectModels.Types;
using Gui.Models;
using MsBox.Avalonia;
using MsBox.Avalonia.Dto;
using MsBox.Avalonia.Enums;
using MsBox.Avalonia.Models;
using ReactiveUI;
using ReactiveUI.Fody.Helpers;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reactive;
using System.Reactive.Linq;
using System.Threading.Tasks;

namespace Gui.ViewModels;

public abstract class BaseFileViewModel<T> : BaseViewModelWithEditorContext<T>, IFileViewModel where T : class
{
	protected BaseFileViewModel(FileSystemItem currentFile, ObjectEditorContext editorContext, T? model = default)
		: base(editorContext, model)
	{
		CurrentFile = currentFile;
		SaveIsVisible = true;
		SaveAsIsVisible = true;
		ReloadCommand = ReactiveCommand.Create(Load);
		SaveCommand = ReactiveCommand.CreateFromTask(SaveWrapper);
		SaveAsCommand = ReactiveCommand.CreateFromTask(SaveAsWrapper);
		DeleteLocalFileCommand = ReactiveCommand.CreateFromTask(DeleteWrapper);
	}

	[Reactive]
	public FileSystemItem CurrentFile { get; set; }

	public ReactiveCommand<Unit, Unit> ReloadCommand { get; init; }
	public ReactiveCommand<Unit, Unit> SaveCommand { get; init; }
	public ReactiveCommand<Unit, Unit> SaveAsCommand { get; init; }
	public ReactiveCommand<Unit, Unit> DeleteLocalFileCommand { get; init; }
	public ReactiveCommand<Unit, Unit>? SyncToCloudCommand { get; protected set; }

	[Reactive]
	public bool SyncToCloudIsVisible { get; set; }

	public string SyncToCloudText => "Upload new version";

	public abstract void Load();
	public abstract void Save();
	public abstract Task<string?> SaveAsAsync(SaveParameters saveParameters);
	public virtual void Delete() { }

	/// <summary>
	/// When false, the Save As command bypasses the DAT/JSON encoding wizard and delegates directly
	/// to <see cref="SaveAsAsync"/> (used by formats that do not use the object DAT encodings).
	/// </summary>
	protected virtual bool UseSaveWizard => true;

	public event EventHandler<IFileViewModel>? DocumentRetargeted;

	protected void NotifyDocumentRetargeted()
		=> DocumentRetargeted?.Invoke(this, this);

	protected bool AdoptSavedFile(string fileName)
	{
		if (CurrentFile.FileLocation != FileLocation.Local)
		{
			return false;
		}

		CurrentFile = CurrentFile.WithFile(fileName);
		DocumentRetargeted?.Invoke(this, this);
		return true;
	}

	protected virtual async Task SaveAsWrapper()
	{
		if (!UseSaveWizard)
		{
			_ = await SaveAsAsync(new SaveParameters(SaveType.DAT, null));
			return;
		}

		// show save wizard here, asking the user to select a save type (DAT or JSON) and if its DAT, letting them select an option for the DAT encoding

		var buttons = new HashSet<string>()
		{
			"JSON (Experimental)",
			$"DAT ({SawyerEncoding.Uncompressed})",
			$"DAT ({SawyerEncoding.RunLengthSingle})",
			$"DAT ({SawyerEncoding.RunLengthMulti})",
			$"DAT ({SawyerEncoding.Rotate})",
		};

		var box = MessageBoxManager.GetMessageBoxCustom
			(new MessageBoxCustomParams
			{
				ButtonDefinitions = buttons.Select(x => new ButtonDefinition() { Name = x }),
				ContentTitle = "Save As",
				ContentMessage = "Save as DAT object or JSON file?",
				Icon = Icon.Question,
				WindowStartupLocation = WindowStartupLocation.CenterOwner,
				CanResize = false,
				//MaxWidth = 500,
				MaxHeight = 800,
				SizeToContent = SizeToContent.WidthAndHeight,
				ShowInCenter = true,
				Topmost = false,
			});

		var result = await box.ShowAsync();
		if (!buttons.Contains(result))
		{
			return;
		}

		var type = result == "JSON (Experimental)" ? SaveType.JSON : SaveType.DAT;
		SawyerEncoding? encoding = type == SaveType.DAT
			? result switch
			{
				"DAT (Uncompressed)" => SawyerEncoding.Uncompressed,
				"DAT (RunLengthSingle)" => SawyerEncoding.RunLengthSingle,
				"DAT (RunLengthMulti)" => SawyerEncoding.RunLengthMulti,
				"DAT (Rotate)" => SawyerEncoding.Rotate,
				_ => null
			}
			: null;

		var filename = await SaveAsAsync(new SaveParameters(type, encoding));

		_ = filename;
	}

	async Task SaveWrapper()
	{
		// note - this is the DAT file source, not the true source...
		if (CurrentFile.ObjectSource is ObjectSource.LocomotionSteam or ObjectSource.LocomotionGoG)
		{
			var msbParams = BaseFileViewModel<T>.GetDefaultParams();
			msbParams.ContentTitle = "Confirm Save";
			msbParams.ContentMessage = $"{CurrentFile.FileName} is a vanilla Locomotion file - are you sure you want to overwrite it?";
			msbParams.ButtonDefinitions = ButtonEnum.YesNo;
			msbParams.Icon = Icon.Database;

			var box = MessageBoxManager.GetMessageBoxStandard(msbParams);

			var result = await box.ShowAsync();

			if (result == ButtonResult.No)
			{
				return;
			}
		}

		Save();
	}

	async Task DeleteWrapper()
	{
		var msbParams = BaseFileViewModel<T>.GetDefaultParams();
		msbParams.ContentTitle = "Confirm Delete";
		msbParams.ContentMessage = $"Are you sure you would like to delete {CurrentFile.FileName}?";
		msbParams.ButtonDefinitions = ButtonEnum.YesNo;
		msbParams.Icon = Icon.Stop;

		var box = MessageBoxManager.GetMessageBoxStandard(msbParams);

		var result = await box.ShowAsync();

		if (result == ButtonResult.Yes)
		{
			Delete();
		}
	}

	static MessageBoxStandardParams GetDefaultParams()
		=> new()
		{
			WindowStartupLocation = WindowStartupLocation.CenterOwner,
			Topmost = true,
			SizeToContent = SizeToContent.WidthAndHeight,
			ShowInCenter = true,
			MinHeight = 170,
		};

	public string ReloadText => CurrentFile.FileLocation == FileLocation.Local ? "Reload" : "Redownload";
	public virtual string SaveText => CurrentFile.FileLocation == FileLocation.Local ? "Save" : "Download";
	public string SaveAsText => $"{SaveText} As";
	public string DeleteLocalFileText => "Delete File";

	public string ReloadIcon => CurrentFile.FileLocation == FileLocation.Local ? "DatabaseRefresh" : "FileSync";
	public string SaveIcon => CurrentFile.FileLocation == FileLocation.Local ? "ContentSave" : "FileDownload";
	public string SaveAsIcon => CurrentFile.FileLocation == FileLocation.Local ? "ContentSavePlus" : "FileDownloadOutline";
	public string DeleteLocalFileIcon => "DeleteForever";

	// These must not have field initializers: ReactiveUI.Fody cannot rewrite the constructor's
	// assignment to the compiler-generated backing field of a [Reactive] property on a generic type,
	// which leaves a reference to a field the weaver has deleted and throws MissingFieldException at
	// runtime. They are initialised in the constructor instead.
	[Reactive]
	public bool SaveIsVisible { get; set; }

	[Reactive]
	public bool SaveAsIsVisible { get; set; }
}
