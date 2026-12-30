using System.Text.Json;
using Definitions;
using Definitions.DTO;
using Definitions.ObjectModels.Types;

namespace ObjectService.Web.Services;

public sealed record ObjectDatFileView(
	string DatName,
	uint32_t DatChecksum,
	ulong XxHash3,
	bool CanDownload,
	string DownloadUrl,
	string ApiUrl);

public sealed record ObjectStringTranslationView(LanguageId Language, string LanguageLabel, string Text);

public sealed record ObjectStringGroupView(string Key, IReadOnlyList<ObjectStringTranslationView> Translations);

public sealed record ObjectImageFrameView(int Index, int Width, int Height, string ImageUrl);

public sealed record ObjectDetailView(
	string Title,
	string PrimaryDatName,
	bool IsDownloadable,
	IReadOnlyList<ObjectDatFileView> Files,
	IReadOnlyList<ObjectImageFrameView> Images,
	IReadOnlyList<ObjectStringGroupView> StringGroups,
	string SubObjectJson)
{
	public string ImagesEmptyMessage => IsDownloadable
		? "No renderable images were returned by the public API for this object."
		: "Images are not available for vanilla or unavailable objects.";
}

/// <summary>Builds the presentation model for the object detail page from API DTOs.</summary>
public static class ObjectDetailBuilder
{
	private static readonly JsonSerializerOptions IndentedJson = new() { WriteIndented = true };

	public static ObjectDetailView Build(DtoObjectPostResponse obj, DtoObjectImageMetadata? imageMetadata)
	{
		var downloadable = ObjectAvailabilityRules.IsDownloadable(obj.ObjectSource, obj.Availability);
		var files = BuildFiles(obj);
		var images = BuildImages(obj.Id, imageMetadata);
		var groups = BuildStringGroups(obj);

		return new ObjectDetailView(
			ResolveDisplayName(obj),
			files.Count > 0 ? files[0].DatName : "-",
			downloadable,
			files,
			images,
			groups,
			SerializeSubObject(obj));
	}

	public static IReadOnlyList<ObjectDatFileView> BuildFiles(DtoObjectPostResponse obj)
	{
		var downloadable = ObjectAvailabilityRules.IsDownloadable(obj.ObjectSource, obj.Availability);
		return (obj.DatObjects ?? [])
			.OrderBy(d => d.DatName, StringComparer.OrdinalIgnoreCase)
			.ThenBy(d => d.DatChecksum)
			.Select(d => new ObjectDatFileView(
				d.DatName,
				d.DatChecksum,
				d.xxHash3,
				downloadable,
				$"/files/objects/{obj.Id}/file",
				$"/v2/objects/{obj.Id}"))
			.ToList();
	}

	public static IReadOnlyList<ObjectImageFrameView> BuildImages(UniqueObjectId objectId, DtoObjectImageMetadata? metadata)
		=> (metadata?.Frames ?? [])
			.OrderBy(f => f.Index)
			.Select(f => new ObjectImageFrameView(f.Index, f.Width, f.Height, $"/files/objects/{objectId}/images/{f.Index}"))
			.ToList();

	public static IReadOnlyList<ObjectStringGroupView> BuildStringGroups(DtoObjectPostResponse obj)
	{
		var table = obj.StringTable?.Table;
		if (table is null || table.Count == 0)
		{
			return [];
		}

		return table
			.OrderBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase)
			.Select(pair => new ObjectStringGroupView(
				pair.Key,
				pair.Value
					.OrderBy(t => LanguagePriority(t.Key))
					.ThenBy(t => (int)t.Key)
					.Select(t => new ObjectStringTranslationView(t.Key, DisplayFormat.LanguageLabel(t.Key), t.Value))
					.ToList()))
			.ToList();
	}

	public static string ResolveDisplayName(DtoObjectPostResponse obj)
	{
		var table = obj.StringTable?.Table;
		if (table is not null)
		{
			foreach (var key in new[] { "Name", "name" })
			{
				if (table.TryGetValue(key, out var translations))
				{
					var text = translations
						.OrderBy(t => LanguagePriority(t.Key))
						.ThenBy(t => (int)t.Key)
						.Select(t => t.Value)
						.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v));
					if (!string.IsNullOrWhiteSpace(text))
					{
						return text;
					}
				}
			}
		}

		return !string.IsNullOrWhiteSpace(obj.DisplayName) ? obj.DisplayName : obj.Name;
	}

	public static string SerializeSubObject(DtoObjectPostResponse obj)
		=> obj.SubObject is null ? "null" : JsonSerializer.Serialize(obj.SubObject, IndentedJson);

	private static int LanguagePriority(LanguageId language) => language switch
	{
		LanguageId.English_UK => 0,
		LanguageId.English_US => 1,
		_ => 2,
	};
}