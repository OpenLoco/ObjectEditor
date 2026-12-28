using Avalonia.Headless.NUnit;
using Definitions.ObjectModels.Graphics;
using Gui.ViewModels.Graphics;
using Microsoft.Extensions.Logging.Abstractions;
using NUnit.Framework;
using ReactiveUI;
using System.Reactive;

namespace Tests;

/// <summary>
/// Regression tests for #274: the image count label must update when images are added or removed.
/// </summary>
[TestFixture]
public class ImageTableViewModelTests
{
	static GraphicsElement CreateImage(int index)
		=> GraphicsElement.FromIndexed(
			GraphicsElementFlags.None,
			PaletteMapLoader.Current.CreateIndexedImageFrame(4, 4),
			name: $"image-{index}",
			imageTableIndex: index);

	static ImageTable CreateImageTable(int imageCount)
	{
		var elements = Enumerable.Range(0, imageCount).Select(CreateImage).ToList();
		return new ImageTable { Groups = [new ImageTableGroup("group", elements)] };
	}

	[AvaloniaTest]
	public void ImageCount_ReflectsInitialImageCount()
	{
		using var vm = new ImageTableViewModel(CreateImageTable(3), NullLogger.Instance);

		Assert.That(vm.ImageCount, Is.EqualTo("Image count = 3"));
	}

	[AvaloniaTest]
	public void ImageCount_UpdatesWhenImageDeleted()
	{
		using var vm = new ImageTableViewModel(CreateImageTable(3), NullLogger.Instance);
		vm.SelectedImage = vm.GroupedImageViewModels.SelectMany(x => x.Images).First();

		var observed = new List<string>();
		using var subscription = vm.WhenAnyValue(x => x.ImageCount).Subscribe(observed.Add);

		vm.DeleteImageAsync().GetAwaiter().GetResult();

		Assert.That(observed, Is.EqualTo(new[] { "Image count = 3", "Image count = 2" }));
	}

	[AvaloniaTest]
	public void ImageCount_UpdatesWhenImageInserted()
	{
		using var vm = new ImageTableViewModel(CreateImageTable(3), NullLogger.Instance);
		vm.SelectedImage = vm.GroupedImageViewModels.SelectMany(x => x.Images).First();

		var observed = new List<string>();
		using var subscription = vm.WhenAnyValue(x => x.ImageCount).Subscribe(observed.Add);

		((ReactiveCommand<bool, Unit>)vm.InsertImageAtCommand).Execute(true).Subscribe(_ => { });

		Assert.That(observed, Is.EqualTo(new[] { "Image count = 3", "Image count = 4" }));
	}
}
