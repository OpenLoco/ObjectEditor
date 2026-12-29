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

	[AvaloniaTest]
	public void DeleteImage_RemovesAllSelectedImages()
	{
		using var vm = new ImageTableViewModel(CreateImageTable(4), NullLogger.Instance);

		var group = vm.GroupedImageViewModels[0];
		group.SelectionModel.Source = group.Images;
		group.SelectionModel.Select(0);
		group.SelectionModel.Select(2);

		vm.DeleteImageAsync().GetAwaiter().GetResult();

		var remaining = vm.GroupedImageViewModels.SelectMany(x => x.Images).ToList();
		Assert.That(remaining.Select(x => x.Name), Is.EqualTo(new[] { "image-1", "image-3" }));
		Assert.That(remaining.Select(x => x.ImageTableIndex), Is.EqualTo(new[] { 0, 1 }));
	}

	[AvaloniaTest]
	public void DeleteImage_ClearsSelectionAndReleasesBitmaps()
	{
		using var vm = new ImageTableViewModel(CreateImageTable(3), NullLogger.Instance);

		var group = vm.GroupedImageViewModels[0];
		group.SelectionModel.Source = group.Images;
		group.SelectionModel.Select(0);
		group.SelectionModel.Select(1);

		var removed = vm.GroupedImageViewModels.SelectMany(x => x.Images).Take(2).ToList();
		Assert.That(removed.All(x => x.DisplayedImage != null), Is.True, "precondition: previews are rendered");

		vm.DeleteImageAsync().GetAwaiter().GetResult();

		Assert.That(vm.SelectedImage, Is.Null);
		Assert.That(vm.SelectionModel.SelectedItems, Is.Empty);
		Assert.That(removed.Select(x => x.DisplayedImage), Is.All.Null);
	}

	[AvaloniaTest]
	public void AnimationFrame_DoesNotSelectDisposedImagesAfterDelete()
	{
		using var vm = new ImageTableViewModel(CreateImageTable(4), NullLogger.Instance);

		var group = vm.GroupedImageViewModels[0];
		group.SelectionModel.Source = group.Images;
		group.SelectionModel.Select(0);
		group.SelectionModel.Select(1);
		group.SelectionModel.Select(2);

		var removed = vm.GroupedImageViewModels.SelectMany(x => x.Images).Take(3).ToList();

		vm.DeleteImageAsync().GetAwaiter().GetResult();

		// Advancing frames must not resurrect a disposed view model (the reported ObjectDisposedException).
		Assert.DoesNotThrow(() =>
		{
			for (var i = 0; i < 5; ++i)
			{
				vm.AdvanceAnimationFrame();
				Assert.That(removed, Does.Not.Contain(vm.SelectedImage));
			}
		});

		Assert.That(vm.SelectedImage, Is.Null);
	}
}
