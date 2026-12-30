using Definitions.ObjectModels.Serialization;
using System.Text.Json.Serialization;

namespace Definitions.ObjectModels.Graphics;

public record ImageTableGroup(string Name, List<GraphicsElement> GraphicsElements);

[JsonConverter(typeof(ImageTableJsonConverter))]
public class ImageTable : IHasGraphicsElements
{
	public void InsertAt(int index, bool insertBefore)
		=> InsertAt(ImageTableHelpers.GetErrorGraphicsElement(index), insertBefore);

	public void InsertAt(GraphicsElement newImage, bool insertBefore)
	{
		var index = newImage.ImageTableIndex;

		// find the group this image should go into
		var group = Groups.SingleOrDefault(x => x.GraphicsElements.Any(y => y.ImageTableIndex == index));

		ArgumentNullException.ThrowIfNull(group, nameof(group));

		// find the position to insert into the group
		var insertPos = group.GraphicsElements.FindIndex(x => x.ImageTableIndex == index);
		insertPos += insertBefore ? 0 : 1;

		// update the ImageTableIndex of all images at or after this index
		foreach (var g in Groups)
		{
			foreach (var image in g.GraphicsElements)
			{
				if (image.ImageTableIndex >= index)
				{
					++image.ImageTableIndex;
				}
			}
		}

		// actually insert it
		if (insertPos >= 0 && insertPos < group.GraphicsElements.Count)
		{
			group.GraphicsElements.Insert(insertPos, newImage);
		}
		else
		{
			group.GraphicsElements.Add(newImage);
		}
	}

	public void DeleteAt(int index)
		=> DeleteAt([index]);

	/// <summary>Removes every image whose index is in <paramref name="indexes"/>, then reindexes the
	/// remaining images sequentially so the table stays contiguous.</summary>
	public void DeleteAt(IEnumerable<int> indexes)
	{
		var toDelete = indexes.ToHashSet();
		if (toDelete.Count == 0)
		{
			return;
		}

		foreach (var g in Groups)
		{
			_ = g.GraphicsElements.RemoveAll(x => toDelete.Contains(x.ImageTableIndex));
		}

		// GraphicsElements is ordered by image-table index, so a sequential pass renumbers the table
		// without leaving gaps where the deleted images used to be.
		var nextIndex = 0;
		foreach (var image in GraphicsElements)
		{
			image.ImageTableIndex = nextIndex++;
		}
	}

	// public/old interface
	[JsonIgnore]
	public List<GraphicsElement> GraphicsElements
		=> [.. Groups
			.SelectMany(x => x.GraphicsElements)
			.OrderBy(x => x.ImageTableIndex)];

	public List<ImageTableGroup> Groups { get; set; } = [];
}
