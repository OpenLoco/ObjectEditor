using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls.Selection;
using Avalonia.Threading;
using Core.Graphics;
using Definitions.ObjectModels;
using Definitions.ObjectModels.Graphics;
using Definitions.ObjectModels.Graphics.Dithering;
using Definitions.ObjectModels.Types;
using Microsoft.Extensions.Logging;
using ReactiveUI;
using ReactiveUI.Fody.Helpers;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Reactive.Disposables;
using System.Reactive.Disposables.Fluent;
using System.Reactive.Linq;
using System.Threading.Tasks;
using System.Windows.Input;
using Gui.Views;
using Gui.Models;

using System.Diagnostics.CodeAnalysis;

namespace Gui.ViewModels.Graphics;

[UnconditionalSuppressMessage("Trimming", "IL2026", Justification = TrimmingJustifications.ReactiveUi)]
public class ImageTableViewModel : ReactiveObject, IViewModel, IDisposable
{
	public string DisplayName
		=> "Image Table";

	public string ImageCount
		=> $"Image count = {GroupedImageViewModels.Sum(x => x.Images.Count)}";

	// used in the axaml to bind the combobox to the list of swatches
	public static ColourSwatch[] ColourSwatchesArr { get; } = Enum.GetValues<ColourSwatch>();

	[Reactive]
	public List<ColourRemapSwatchViewModel> ColourSwatches { get; init; }

	[Reactive]
	public ColourRemapSwatchViewModel SelectedPrimarySwatch { get; set; }

	[Reactive]
	public ColourRemapSwatchViewModel SelectedSecondarySwatch { get; set; }

	public ICommand ImportImagesCommand { get; }

	public ICommand ImportJsonOffsetsCommand { get; }

	public ICommand ExportImagesCommand { get; }

	public ICommand ReloadImageTableGroupingCommand { get; }

	public ICommand ReplaceImageCommand { get; }
	public ICommand ExportImageCommand { get; }
	public ICommand DitherImageCommand { get; }
	public ICommand DitherAllImagesCommand { get; }
	public ICommand CropImageCommand { get; }
	public ICommand DeleteImageCommand { get; }
	public ICommand InsertImageAtCommand { get; }
	public ICommand AppendImageCommand { get; }

	public ICommand CropAllImagesCommand { get; }

	public ICommand ZeroOffsetAllImagesCommand { get; }

	public ICommand TranslateXOffsetAllImagesCommand { get; }
	public ICommand TranslateYOffsetAllImagesCommand { get; }

	public ICommand CenterOffsetAllImagesCommand { get; }

	[Reactive]
	public SelectionModel<ImageViewModel> SelectionModel { get; set; }

	[Reactive]
	public ImageViewModel? SelectedImage { get; set; }

	[Reactive]
	public int AnimationSpeed { get; set; } = 40;
	readonly DispatcherTimer animationTimer;
	int currentFrameIndex;
	readonly CompositeDisposable subscriptions = [];
	bool disposed;

	public readonly ILogger Logger;

	[Reactive]
	public ObservableCollection<GroupedImageViewModel> GroupedImageViewModels { get; set; } = [];

	[Reactive]
	public ObservableCollection<ImageViewModel> LayeredImages { get; set; } = [];

	readonly ObjectType? objectType;
	readonly ILocoStruct? objectModel;
	readonly string? groupingConfigFilePath;
	readonly EditorSettings? editorSettings;

	ImageTable Model { get; init; }

	public ImageTableViewModel(ImageTable imageTable, ILogger logger, ObjectType? objectType = null, ILocoStruct? objectModel = null, string? groupingConfigFilePath = null, EditorSettings? editorSettings = null)
	{
		ArgumentNullException.ThrowIfNull(imageTable);

		Model = imageTable;
		Logger = logger;
		this.objectType = objectType;
		this.objectModel = objectModel;
		this.groupingConfigFilePath = groupingConfigFilePath;
		this.editorSettings = editorSettings;

		// The selection model must exist before the first rebuild, because rebuilding resets it.
		SelectionModel = new SelectionModel<ImageViewModel>
		{
			SingleSelect = false
		};
		SelectionModel.SelectionChanged += SelectionChanged;

		RecreateViewModelGroupsFromImageTable(Model);

		// swatches/palettes
		ColourSwatches = [.. ColourSwatchesArr.Select(x => new ColourRemapSwatchViewModel()
		{
			Swatch = x,
			Colour = PaletteMapLoader.Current.GetRemapSwatchFromName(x)?[0].Color.ToAvaloniaColor() ?? Avalonia.Media.Colors.Red,
			GradientColours = [.. PaletteMapLoader.Current.GetRemapSwatchFromName(x)?.Select(x => x.Color.ToAvaloniaColor()) ?? [Avalonia.Media.Colors.DarkRed]],
		})];

		SelectedPrimarySwatch = ColourSwatches.Single(x => x.Swatch == ColourSwatch.PrimaryRemap);
		SelectedSecondarySwatch = ColourSwatches.Single(x => x.Swatch == ColourSwatch.SecondaryRemap);

		_ = this.WhenAnyValue(o => o.SelectedPrimarySwatch).Skip(1)
			.Subscribe(_ => RecolourImages(SelectedPrimarySwatch.Swatch, SelectedSecondarySwatch.Swatch))
			.DisposeWith(subscriptions);
		_ = this.WhenAnyValue(o => o.SelectedSecondarySwatch).Skip(1)
			.Subscribe(_ => RecolourImages(SelectedPrimarySwatch.Swatch, SelectedSecondarySwatch.Swatch))
			.DisposeWith(subscriptions);
		_ = this.WhenAnyValue(o => o.AnimationSpeed)
			.Where(_ => animationTimer != null)
			.Subscribe(_ => animationTimer!.Interval = TimeSpan.FromMilliseconds(1000 / AnimationSpeed))
			.DisposeWith(subscriptions);
		ImportImagesCommand = ReactiveCommand.CreateFromTask(ImportImagesAsync);
		ImportJsonOffsetsCommand = ReactiveCommand.CreateFromTask(ImportJsonOffsetsAsync);
		ExportImagesCommand = ReactiveCommand.CreateFromTask<bool>(ExportImagesAsync);
		ReplaceImageCommand = ReactiveCommand.CreateFromTask<ImageViewModel>(ReplaceImageAsync);
		ExportImageCommand = ReactiveCommand.CreateFromTask<ImageViewModel>(ExportImageAsync);
		CropImageCommand = ReactiveCommand.Create(CropImage);
		DeleteImageCommand = ReactiveCommand.CreateFromTask(DeleteImageAsync);
		InsertImageAtCommand = ReactiveCommand.CreateFromTask<bool>(InsertImageAtAsync);
		AppendImageCommand = ReactiveCommand.CreateFromTask<string>(AppendImageAsync);
		CropAllImagesCommand = ReactiveCommand.Create(CropAllImages);
		DitherImageCommand = ReactiveCommand.CreateFromTask<ImageViewModel>(DitherImageAsync);
		DitherAllImagesCommand = ReactiveCommand.CreateFromTask(DitherAllImagesAsync);

		ZeroOffsetAllImagesCommand = ReactiveCommand.Create(() =>
		{
			foreach (var ivm in GroupedImageViewModels.SelectMany(x => x.Images))
			{
				ivm.XOffset = 0;
				ivm.YOffset = 0;
			}
		});

		CenterOffsetAllImagesCommand = ReactiveCommand.Create(() =>
		{
			foreach (var ivm in GroupedImageViewModels.SelectMany(x => x.Images))
			{
				ivm.XOffset = (short)(-ivm.Width / 2);
				ivm.YOffset = (short)(-ivm.Height / 2);
			}
		});

		var canReloadGrouping = objectType.HasValue && !string.IsNullOrEmpty(groupingConfigFilePath);
		ReloadImageTableGroupingCommand = ReactiveCommand.CreateFromTask(ReloadImageTableGroupingAsync, Observable.Return(canReloadGrouping));

		TranslateXOffsetAllImagesCommand = ReactiveCommand.Create<string>(amount =>
		{
			if (short.TryParse(amount, out var result))
			{
				foreach (var ivm in GroupedImageViewModels.SelectMany(x => x.Images))
				{
					ivm.XOffset += result;
				}
			}
		});

		TranslateYOffsetAllImagesCommand = ReactiveCommand.Create<string>(amount =>
		{
			if (short.TryParse(amount, out var result))
			{
				foreach (var ivm in GroupedImageViewModels.SelectMany(x => x.Images))
				{
					ivm.YOffset += result;
				}
			}
		});

		SelectionModel = new SelectionModel<ImageViewModel>
		{
			SingleSelect = false
		};
		SelectionModel.SelectionChanged += SelectionChanged;

		// Set up the animation timer
		animationTimer = new DispatcherTimer
		{
			Interval = TimeSpan.FromMilliseconds(25) // Adjust animation speed as needed
		};
		animationTimer.Tick += AnimationTimer_Tick;
		animationTimer.Start();
	}

	private void RecreateViewModelGroupsFromImageTable(ImageTable imageTable)
	{
		// Drop the selection before disposing the view models: the selection and SelectedImage hold
		// references to those view models (and their bitmaps), and the animation timer would otherwise
		// render a disposed bitmap.
		ClearSelectionModel();
		SelectedImage = null;
		currentFrameIndex = 0;

		// image tables
		DisposeGroupedViewModels();
		GroupedImageViewModels.Clear();
		foreach (var group in imageTable.Groups)
		{
			var givm = new GroupedImageViewModel(group.Name, group.GraphicsElements.Select(ge => new ImageViewModel(ge, PaletteMapLoader.Current)));
			givm.SelectionModel.SelectionChanged += SelectionChanged;
			GroupedImageViewModels.Add(givm);
		}

		this.RaisePropertyChanged(nameof(GroupedImageViewModels));
		this.RaisePropertyChanged(nameof(ImageCount));

		// The rebuilt groups have brand-new selection models, so drop the stale one (it belonged to a
		// disposed group) and hand out an empty model the ListBoxes can bind to.
		SelectionModel.SelectionChanged -= SelectionChanged;
		SelectionModel = new SelectionModel<ImageViewModel>
		{
			SingleSelect = false
		};
		SelectionModel.SelectionChanged += SelectionChanged;
	}

	void AnimationTimer_Tick(object? sender, EventArgs e)
		=> AdvanceAnimationFrame();

	internal void AdvanceAnimationFrame()
	{
		var selected = SelectionModel?.SelectedItems;
		if (selected == null || selected.Count == 0)
		{
			return;
		}

		if (currentFrameIndex >= selected.Count)
		{
			currentFrameIndex = 0;
		}

		var next = selected[currentFrameIndex];

		// A rebuilt view model set disposes the previous instances and their bitmaps. Never hand a
		// disposed view model to the preview, or rendering it throws ObjectDisposedException.
		if (next == null || next.IsDisposed)
		{
			return;
		}

		// Update the displayed image viewmodel
		SelectedImage = next;

		// Move to the next frame, looping back to the beginning if necessary
		currentFrameIndex = (currentFrameIndex + 1) % selected.Count;
	}

	void SelectionChanged(object? sender, SelectionModelSelectionChangedEventArgs e)
	{
		if (sender is not SelectionModel<ImageViewModel> sm)
		{
			return;
		}

		// need to unselect the current selection
		if (SelectionModel != null && SelectionModel != sm)
		{
			SelectionModel.SelectionChanged -= SelectionChanged;
			SelectionModel.Clear();
			SelectionModel.SelectionChanged += SelectionChanged;
		}

		// set main selection to the new viewmodel selection
		SelectionModel = sm;
		SelectedImage = SelectionModel.SelectedItems.Count > 0 ? sm.SelectedItems[0] : null;
	}

	public void ClearSelectionModel()
	{
		foreach (var givm in GroupedImageViewModels)
		{
			givm.SelectionModel.Clear();
		}

		SelectionModel.Clear();
	}

	public async Task ImportImagesAsync()
	{
		animationTimer.Stop();

		string? directory = null;
		try
		{
			var folders = await PlatformSpecific.OpenFolderPicker();
			using (var dir = folders.FirstOrDefault())
			{
				if (dir == null)
				{
					return;
				}

				directory = dir.Path.LocalPath;

				var ditheringMethod = await ShowDitheringPopupAsync();
				await ImportImagesAsync(directory, ditheringMethod);
			}
		}
		catch (Exception ex)
		{
			Logger.LogError(ex, "Failed to import images from {Directory}", directory);
			await ShowImportFailureAsync("Import failed", $"The images could not be imported from \"{directory}\".", ex);
		}
		finally
		{
			animationTimer.Start();
		}
	}

	public async Task ImportJsonOffsetsAsync()
	{
		animationTimer.Stop();

		string? filename = null;
		try
		{
			var files = await PlatformSpecific.OpenFilePicker(PlatformSpecific.JsonFileTypes);
			using (var file = files.FirstOrDefault())
			{
				if (file == null)
				{
					return;
				}

				filename = file.Path.LocalPath;
				await ImportSpritesJsonAsync(filename);
			}
		}
		catch (Exception ex)
		{
			Logger.LogError(ex, "Failed to import sprite offsets from {Filename}", filename);
			await ShowImportFailureAsync("Import failed", $"The sprite offsets could not be imported from \"{filename}\".", ex);
		}
		finally
		{
			animationTimer.Start();
		}
	}

	public async Task ExportImagesAsync(bool prependGroupAndImageNameInFilename)
	{
		var folders = await PlatformSpecific.OpenFolderPicker();
		var dir = folders.FirstOrDefault();
		if (dir == null)
		{
			return;
		}

		var dirPath = dir.Path.LocalPath;
		await ExportImages(dirPath, prependGroupAndImageNameInFilename);
	}

	public async Task ReplaceImageAsync(ImageViewModel image)
	{
		if (image == null)
		{
			return;
		}

		var openFile = await PlatformSpecific.OpenFilePicker(PlatformSpecific.PngFileTypes);
		if (openFile == null)
		{
			return;
		}

		var filename = openFile.SingleOrDefault()?.Path.LocalPath;
		if (filename == null)
		{
			return;
		}

		// Show dithering popup if needed
		var ditheringMethod = await ShowDitheringPopupAsync();

		// Operate on the image that was right-clicked (passed as the command parameter), not the
		// animation-timer-driven SelectedImage. Load the image first so the preview/width/height update,
		// then apply the chosen dithering method so the palette data and dithered preview reflect it.
		image.UnderlyingImage = CreateReplacement(image, ditheringMethod, filename);
		image.DitheringMethod = ditheringMethod;
	}

	/// <summary>Builds a replacement <see cref="GraphicsElement"/> for the target image from a PNG file. A
	/// palette-format target is converted straight to an indexed frame (optionally dithered) so company
	/// colours are preserved and its source of truth stays an <c>IndexedImageFrame</c>; a <c>Bgr24</c> target
	/// keeps an RGBA source.</summary>
	static GraphicsElement CreateReplacement(ImageViewModel image, DitheringMethod? ditheringMethod, string filename)
	{
		var flags = image.Flags;
		var xOffset = image.XOffset;
		var yOffset = image.YOffset;
		var zoomOffset = image.ZoomOffset;
		var name = image.Name;
		var index = image.ImageTableIndex;

		var img = Image.Load<Rgba32>(filename);
		if (flags.HasFlag(GraphicsElementFlags.IsBgr24))
		{
			return GraphicsElement.FromRgba(flags, img, xOffset, yOffset, zoomOffset, name, index); // element owns img
		}

		var dither = ditheringMethod.HasValue && ditheringMethod.Value != DitheringMethod.None ? ditheringMethod.Value : (DitheringMethod?)null;
		var frame = dither.HasValue
			? PaletteMapLoader.Current.ConvertRgba32ImageToIndexedImageDithering(img, flags, dither.Value)
			: PaletteMapLoader.Current.ConvertRgba32ImageToIndexedImage(img, flags);
		img.Dispose();

		return GraphicsElement.FromIndexed(flags, frame, xOffset, yOffset, zoomOffset, name, index);
	}

	public async Task ExportImageAsync(ImageViewModel image)
	{
		if (image == null)
		{
			return;
		}

		var suggestedFileName = ImageTableIo.BuildSingleImageFileName(image.ImageTableIndex, image.Name);
		var saveFile = await PlatformSpecific.SaveFilePicker(PlatformSpecific.PngFileTypes, suggestedFileName);
		if (saveFile?.Path == null)
		{
			return; // user cancelled
		}

		try
		{
			await image.SaveAsPngAsync(saveFile.Path.LocalPath);
			Logger.LogInformation("Exported image {ImageTableIndex} to {Filename}", image.ImageTableIndex, saveFile.Path.LocalPath);
		}
		catch (Exception ex)
		{
			Logger.LogError(ex, "Failed to export image {ImageTableIndex} to {Filename}", image.ImageTableIndex, saveFile.Path.LocalPath);
		}
	}

	public async Task DitherImageAsync(ImageViewModel image)
	{
		if (image == null)
		{
			return;
		}

		var ditheringMethod = await ShowDitheringPopupAsync();
		if (ditheringMethod == null)
		{
			return; // user cancelled - leave the image's existing dithering (if any) untouched
		}

		image.DitheringMethod = ditheringMethod;
	}

	public async Task DitherAllImagesAsync()
	{
		var ditheringMethod = await ShowDitheringPopupAsync();
		if (ditheringMethod == null)
		{
			return; // user cancelled
		}

		foreach (var ivm in GroupedImageViewModels.SelectMany(x => x.Images))
		{
			ivm.DitheringMethod = ditheringMethod;
		}
	}

	public async Task DeleteImageAsync()
	{
		// Delete every selected image; fall back to SelectedImage for callers that set it directly.
		List<ImageViewModel> toDelete = [];
		if (SelectionModel?.SelectedItems is { Count: > 0 } selected)
		{
			foreach (var image in selected)
			{
				if (image != null)
				{
					toDelete.Add(image);
				}
			}
		}
		else if (SelectedImage != null)
		{
			toDelete.Add(SelectedImage);
		}

		if (toDelete.Count == 0)
		{
			return;
		}

		Model.DeleteAt(toDelete.Select(x => x.ImageTableIndex));

		RecreateViewModelGroupsFromImageTable(Model);
		await Task.CompletedTask;
	}

	private async Task AppendImageAsync(string groupName)
	{
		var group = Model.Groups.FirstOrDefault(x => x.Name == groupName);

		if (group == null)
		{
			Logger.LogError("Couldn't find group named {GroupName}", groupName);
			return;
		}

		// this doesn't work, because the groups don't store which indices they own, then
		// if a group is ever empty we can't ever add something into it with the correct index
		group.GraphicsElements.Add(ImageTableHelpers.GetErrorGraphicsElement(Model.Groups.Sum(x => x.GraphicsElements.Count)));
		RecreateViewModelGroupsFromImageTable(Model);
		await Task.CompletedTask;
	}

	private async Task InsertImageAtAsync(bool insertBefore)
	{
		if (SelectedImage == null)
		{
			return;
		}

		var index = SelectedImage.ImageTableIndex;
		Model.InsertAt(index, insertBefore);

		RecreateViewModelGroupsFromImageTable(Model);
		await Task.CompletedTask;
	}

	// model stuff
	bool CanRegroupImageTable
		=> objectType.HasValue
			&& objectModel != null
			&& !string.IsNullOrEmpty(groupingConfigFilePath)
			&& File.Exists(groupingConfigFilePath);

	Task ReloadImageTableGroupingAsync()
	{
		if (!objectType.HasValue || objectModel == null)
		{
			Logger.LogWarning("Cannot reload image table grouping because object context is unavailable.");
			return Task.CompletedTask;
		}

		if (string.IsNullOrEmpty(groupingConfigFilePath))
		{
			Logger.LogWarning("Cannot reload image table grouping because the grouping configuration file path is not configured.");
			return Task.CompletedTask;
		}

		if (File.Exists(groupingConfigFilePath))
		{
			Logger.LogInformation("Reloading image table grouping from {ConfigFilePath}", groupingConfigFilePath);
			var json = File.ReadAllText(groupingConfigFilePath);
			var groupConfigurations = ImageTableGroupLoader.LoadGroupConfigurationJson(Logger, json);
			if (groupConfigurations != null)
			{
				ImageTableGrouper.GroupConfigurations = groupConfigurations;
			}
		}
		else
		{
			Logger.LogWarning("Cannot reload image table grouping because the grouping configuration file does not exist at {ConfigFilePath}", groupingConfigFilePath);
			return Task.CompletedTask;
		}

		var imageList = Model.GraphicsElements.OrderBy(x => x.ImageTableIndex).ToList();

		try
		{
			List<ImageTableGroup> groups = [.. ImageTableGrouper.CreateGroupsForExistingImages(objectModel, objectType.Value, imageList)];
			Model.Groups = groups;
			RecreateViewModelGroupsFromImageTable(Model);
			Logger.LogInformation("Reloaded image table grouping from {ConfigFilePath}", groupingConfigFilePath);
		}
		catch (Exception ex)
		{
			Logger.LogError(ex, "Failed to reload image table grouping from {ConfigFilePath}", groupingConfigFilePath);
		}

		return Task.CompletedTask;
	}

	public void RecolourImages(ColourSwatch primary, ColourSwatch secondary)
	{
		foreach (var ivm in GroupedImageViewModels.SelectMany(x => x.Images))
		{
			ivm.RecolourImage(primary, secondary, PaletteMapLoader.Current);
		}
	}

	public void CropImage()
		=> SelectedImage?.CropImage();

	public void CropAllImages()
	{
		foreach (var ivm in GroupedImageViewModels.SelectMany(x => x.Images))
		{
			ivm.CropImage();
		}
	}

	public static string TrimZeroes(string str)
	{
		var result = str.Trim().TrimStart('0');
		return result.Length == 0 ? "0" : result;
	}

	async Task<DitheringMethod?> ShowDitheringPopupAsync()
	{
		// If the user has set a default dithering method, use it without showing the popup
		if (editorSettings != null && editorSettings.DefaultDitheringMethod != DitheringMethod.None)
		{
			return editorSettings.DefaultDitheringMethod;
		}

		if (Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime app || app.MainWindow == null)
		{
			return null;
		}

		var vm = new DitheringSelectionWindowViewModel(null);
		var dialog = new DitheringSelectionWindow { DataContext = vm };
		var result = await dialog.ShowDialog<DitheringSelectionWindowViewModel?>(app.MainWindow);

		if (result != null && result.Confirmed)
		{
			if (result.SetAsDefault && editorSettings != null)
			{
				editorSettings.DefaultDitheringMethod = result.SelectedMethod;
				editorSettings.Save(ObjectEditorContext.SettingsFilePathName, Logger);
			}

			return result.SelectedMethod;
		}

		return null; // user cancelled, use no dithering
	}

	async Task ImportSpritesJsonAsync(string filename)
	{
		var applied = await ImageTableIo.ApplyOffsetsAsync(Model, filename, Logger);
		if (applied == 0)
		{
			await ShowImportFailureAsync(
				"Import failed",
				$"No sprite offsets were applied from \"{filename}\". Check that the file is valid JSON and contains offsets for the current image table.");
			return;
		}

		RecreateViewModelGroupsFromImageTable(Model);
	}

	async Task ImportImagesAsync(string directory, DitheringMethod? ditheringMethod = null)
	{
		// Step 1: Clear selection model
		ClearSelectionModel();

		// Step 2+3: Load sprites.json and all the PNG files it references
		var importedImages = await ImageTableIo.LoadImagesAsync(directory, PaletteMapLoader.Current, Logger, ditheringMethod);
		if (importedImages == null)
		{
			await ShowImportFailureAsync(
				"Import failed",
				$"No images were imported from \"{directory}\". Check that the folder contains a valid {ImageTableIo.SpritesFileName} file.");
			return;
		}

		// Step 4: Clear the existing model image table
		Model.Groups.Clear();

		// Step 5: Set the new image table as a single flat group from sprites.json and loaded PNGs
		Model.Groups.Add(new ImageTableGroup("<temp>", importedImages));

		// Step 6: Recreate the viewmodel groups, regrouping if the object context allows it
		if (CanRegroupImageTable)
		{
			await ReloadImageTableGroupingAsync();
		}
		else
		{
			RecreateViewModelGroupsFromImageTable(Model);
		}
	}

	static Task ShowImportFailureAsync(string title, string message, Exception? ex = null)
	{
		var detail = ex == null ? string.Empty : $"{Environment.NewLine}{Environment.NewLine}{ex.Message}";
		return ErrorDialog.ShowAsync(title, $"{message}{detail}{Environment.NewLine}{Environment.NewLine}See the log window for more details.");
	}

	async Task ExportImages(string directory, bool prependGroupAndImageNameInFilename)
		=> _ = await ImageTableIo.ExportAsync(Model, directory, prependGroupAndImageNameInFilename, PaletteMapLoader.Current, Logger);

	void DisposeGroupedViewModels()
	{
		foreach (var group in GroupedImageViewModels)
		{
			group.SelectionModel.SelectionChanged -= SelectionChanged;
			foreach (var image in group.Images)
			{
				image.Dispose();
			}
		}

		foreach (var image in LayeredImages)
		{
			image.Dispose();
		}

		LayeredImages.Clear();
	}

	public void Dispose()
	{
		Dispose(disposing: true);
		GC.SuppressFinalize(this);
	}

	void Dispose(bool disposing)
	{
		if (disposed)
		{
			return;
		}

		if (disposing)
		{
			SelectionModel.SelectionChanged -= SelectionChanged;
			DisposeGroupedViewModels();
			animationTimer.Stop();
			animationTimer.Tick -= AnimationTimer_Tick;
			subscriptions.Dispose();
		}

		disposed = true;
	}
}
