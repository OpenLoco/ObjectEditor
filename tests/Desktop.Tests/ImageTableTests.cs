using Definitions.ObjectModels.Graphics;
using NUnit.Framework;

namespace Tests;

/// <summary>
/// Model-level tests for deleting images from an <see cref="ImageTable"/>, including the multi-image
/// delete used by the image table's right-click Delete command.
/// </summary>
[TestFixture]
public class ImageTableTests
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

	[Test]
	public void DeleteAt_SingleIndex_RemovesAndReindexes()
	{
		var table = CreateImageTable(4);

		table.DeleteAt(1);

		Assert.That(table.GraphicsElements.Select(x => x.Name), Is.EqualTo(new[] { "image-0", "image-2", "image-3" }));
		Assert.That(table.GraphicsElements.Select(x => x.ImageTableIndex), Is.EqualTo(new[] { 0, 1, 2 }));
	}

	[Test]
	public void DeleteAt_MultipleIndexes_RemovesAndReindexes()
	{
		var table = CreateImageTable(5);

		table.DeleteAt([0, 2, 4]);

		Assert.That(table.GraphicsElements.Select(x => x.Name), Is.EqualTo(new[] { "image-1", "image-3" }));
		Assert.That(table.GraphicsElements.Select(x => x.ImageTableIndex), Is.EqualTo(new[] { 0, 1 }));
	}

	[Test]
	public void DeleteAt_MultipleIndexesAcrossGroups_RemovesAndReindexes()
	{
		var table = new ImageTable
		{
			Groups =
			[
				new ImageTableGroup("first", [CreateImage(0), CreateImage(1)]),
				new ImageTableGroup("second", [CreateImage(2), CreateImage(3)]),
			],
		};

		table.DeleteAt([1, 3]);

		Assert.That(table.GraphicsElements.Select(x => x.Name), Is.EqualTo(new[] { "image-0", "image-2" }));
		Assert.That(table.GraphicsElements.Select(x => x.ImageTableIndex), Is.EqualTo(new[] { 0, 1 }));
		Assert.That(table.Groups[0].GraphicsElements.Select(x => x.Name), Is.EqualTo(new[] { "image-0" }));
		Assert.That(table.Groups[1].GraphicsElements.Select(x => x.Name), Is.EqualTo(new[] { "image-2" }));
	}

	[Test]
	public void DeleteAt_NoIndexes_LeavesTableUnchanged()
	{
		var table = CreateImageTable(3);

		table.DeleteAt([]);

		Assert.That(table.GraphicsElements.Select(x => x.ImageTableIndex), Is.EqualTo(new[] { 0, 1, 2 }));
	}
}
