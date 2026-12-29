using Definitions.ObjectModels.Graphics.Dithering;
using Microsoft.Extensions.Logging;
using PropertyModels.ComponentModel.DataAnnotations;
using System.Collections.ObjectModel;
using System.ComponentModel;

namespace Gui.ViewModels;

public class EditorSettingsWindowViewModel : ViewModelBase
{
	EditorSettings Model { get; } = new();

	[Browsable(false)]
	public ColourThemeEditorViewModel ColourThemeEditor { get; }

	public EditorSettingsWindowViewModel()
	{
		ObjDataDirectories = [];
		ColourThemeEditor = new ColourThemeEditorViewModel(Model.ColourThemes);
	}

	public EditorSettingsWindowViewModel(EditorSettings settings, ILogger? logger = null)
	{
		Model = settings;
		ObjDataDirectories = [with(settings.ObjDataDirectories)];
		ColourThemeEditor = new ColourThemeEditorViewModel(settings.ColourThemes, logger);
	}

	public void Commit()
	{
		Model.ObjDataDirectories = [.. ObjDataDirectories];
		ColourThemeEditor.Commit();
	}

	[Category("Misc"), DisplayName("Default Dithering Method"), Description("When set to a value other than None, the dithering popup is skipped and this algorithm is always used when importing palette-indexed images. Set to 'None' to always see the popup.")]
	public DitheringMethod DefaultDitheringMethod
	{
		get => Model.DefaultDitheringMethod;
		set => Model.DefaultDitheringMethod = value;
	}

	[Category("Misc"), DisplayName("Allow saving with vanilla object source"), Description("If enabled, the editor will allow saving objects with \"Vanilla\" object source flag set. If disabled, the object will be forcefully saved as \"Custom\" instead.")]
	public bool AllowSavingAsVanillaObject
	{
		get => Model.AllowSavingAsVanillaObject;
		set => Model.AllowSavingAsVanillaObject = value;
	}

	[Category("Misc"), DisplayName("Enable OG Validation"), Description("If enabled, a button is displayed for objects to run validation checks to ensure the object meets OpenGraphics requirements.")]
	public bool EnableOGValidation
	{
		get => Model.EnableOGValidation;
		set => Model.EnableOGValidation = value;
	}

	[Category("Misc"), DisplayName("Show Logs window on Error"), Description("When an error occurs, display the Logs window automatically")]
	public bool ShowLogsOnError
	{
		get => Model.ShowLogsOnError;
		set => Model.ShowLogsOnError = value;
	}

	#region Object Folders

	const string GameObjectFolderCategory = "Locomotion/OpenLoco ObjData Folders";
	const string UserObjectFolderCategory = "Custom Object Folders";
	const string ConfigFolderCategory = "Configuration Folders";

	[PathBrowsable(PathBrowsableType.Directory), Category(GameObjectFolderCategory), DisplayName("Locomotion (Steam) ObjData Folder"), Description("The ObjData folder in your Steam Locomotion installation.")]
	public string LocomotionSteamObjDataFolder
	{
		get => Model.LocomotionSteamObjDataFolder;
		set => Model.LocomotionSteamObjDataFolder = value;
	}

	[PathBrowsable(PathBrowsableType.Directory), Category(GameObjectFolderCategory), DisplayName("Locomotion (GoG) ObjData Folder"), Description("The ObjData folder in your GoG Locomotion installation.")]
	public string LocomotionGoGObjDataFolder
	{
		get => Model.LocomotionGoGObjDataFolder;
		set => Model.LocomotionGoGObjDataFolder = value;
	}

	[PathBrowsable(PathBrowsableType.Directory), Category(GameObjectFolderCategory), DisplayName("AppData ObjData Folder"), Description("The ObjData folder in %AppData%\\OpenLoco\\objects.")]
	public string AppDataObjDataFolder
	{
		get => Model.AppDataObjDataFolder;
		set => Model.AppDataObjDataFolder = value;
	}

	[PathBrowsable(PathBrowsableType.Directory), Category(GameObjectFolderCategory), DisplayName("OpenLoco ObjData Folder"), Description("The ObjData folder in the OpenLoco\\Objects directory.")]
	public string OpenLocoObjDataFolder
	{
		get => Model.OpenLocoObjDataFolder;
		set => Model.OpenLocoObjDataFolder = value;
	}

	[PathBrowsable(PathBrowsableType.Directory), Category(UserObjectFolderCategory), DisplayName("Cache"), Description("The folder to store cached downloaded objects.")]
	public string CacheFolder
	{
		get => Model.CacheFolder;
		set => Model.CacheFolder = value;
	}

	[PathBrowsable(PathBrowsableType.Directory), Category(UserObjectFolderCategory), DisplayName("Downloads"), Description("The folder to store user-downloaded objects.")]
	public string DownloadFolder
	{
		get => Model.DownloadFolder;
		set => Model.DownloadFolder = value;
	}

	[PathBrowsable(PathBrowsableType.Directory), Category(ConfigFolderCategory), DisplayName("Config"), Description("The folder to dynamic editor config.")]
	public string ConfigFolder
	{
		get => Model.ConfigFolder;
		set => Model.ConfigFolder = value;
	}

	[PathBrowsable(PathBrowsableType.Directory), Category(ConfigFolderCategory), DisplayName("Object Indices"), Description("The folder to store object index files (which are created one for each directory you ask the editor to index).")]
	public string ObjectIndicesFolder
	{
		get => Model.ObjectIndicesFolder;
		set => Model.ObjectIndicesFolder = value;
	}

	[ReadOnly(true), Category(UserObjectFolderCategory), DisplayName("Current ObjectData folder"), Description("The currently-selected ObjectData folder. This is readonly and only used to remember the previous location when you start up the editor.")]
	public string CurrentObjDataFolder
	{
		get => Model.ObjDataDirectory;
		set => Model.ObjDataDirectory = value;
	}

	[Category(UserObjectFolderCategory), DisplayName("ObjectData folders"), Description("The list of all ObjectData folders that have been indexed.")]
	public ObservableCollection<string> ObjDataDirectories { get; set; }

	#endregion

	#region Object Service

	[Category("Object Service"), DisplayName("Automatic object discovery and upload"), Description("If enabled, the editor will scan the current object directory for objects and check if there are any that are not known to the object service. If any new objects are discovered they will be automatically uploaded to the service.")]
	public bool AutoObjectDiscoveryAndUpload
	{
		get => Model.AutoObjectDiscoveryAndUpload;
		set => Model.AutoObjectDiscoveryAndUpload = value;
	}

	[ConditionTarget, Category("Object Service"), DisplayName("Use HTTPS"), Description("Will use the HTTPS address instead of the HTTP address for Object Service connections.")]
	public bool UseHttps
	{
		get => Model.UseHttps;
		set => Model.UseHttps = value;
	}

	[Category("Object Service"), DisplayName("HTTP"), PropertyVisibilityCondition(nameof(UseHttps), false)]
	public string ServerAddressHttp
	{
		get => Model.ServerAddressHttp;
		set => Model.ServerAddressHttp = value;
	}

	[Category("Object Service"), DisplayName("HTTPS"), PropertyVisibilityCondition(nameof(UseHttps), true)]
	public string ServerAddressHttps
	{
		get => Model.ServerAddressHttps;
		set => Model.ServerAddressHttps = value;
	}

	#endregion
}
