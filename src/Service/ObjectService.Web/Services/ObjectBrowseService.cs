using Definitions;
using Definitions.DTO;
using Definitions.ObjectModels.Objects.Vehicle;
using Definitions.ObjectModels.Types;

namespace ObjectService.Web.Services;

public sealed record ObjectBrowseQuery
{
	public string? Search { get; init; }
	public ObjectType? ObjectType { get; init; }
	public ObjectSource? ObjectSource { get; init; }
	public bool CanDownloadOnly { get; init; }
	public VehicleType? VehicleType { get; init; }
	public int Page { get; init; } = 1;
	public int PageSize { get; init; } = ObjectBrowseService.DefaultPageSize;
}

public sealed record ObjectBrowseResult(
	IReadOnlyList<DtoObjectEntry> Items,
	int FilteredCount,
	int TotalCount,
	int Page,
	int PageSize,
	int TotalPages);

/// <summary>Pure filtering, sorting and paging rules for the object explorer.</summary>
public static class ObjectBrowseService
{
	public const int DefaultPageSize = 48;
	public const int MinPageSize = 12;
	public const int MaxPageSize = 100;

	public static int ClampPageSize(int pageSize) => Math.Clamp(pageSize, MinPageSize, MaxPageSize);

	public static ObjectBrowseResult Browse(IReadOnlyList<DtoObjectEntry> objects, ObjectBrowseQuery query)
	{
		var pageSize = ClampPageSize(query.PageSize);
		IEnumerable<DtoObjectEntry> filtered = objects;

		if (query.ObjectType is { } objectType)
		{
			filtered = filtered.Where(o => o.ObjectType == objectType);
		}

		if (query.ObjectSource is { } objectSource)
		{
			filtered = filtered.Where(o => o.ObjectSource == objectSource);
		}

		if (query.CanDownloadOnly)
		{
			filtered = filtered.Where(IsDownloadable);
		}

		if (query.VehicleType is { } vehicleType)
		{
			filtered = filtered.Where(o => o.VehicleType == vehicleType);
		}

		if (!string.IsNullOrWhiteSpace(query.Search))
		{
			var term = query.Search.Trim();
			filtered = filtered.Where(o =>
				Contains(o.InternalName, term) || Contains(o.DisplayName, term) || Contains(o.Description, term));
		}

		var matches = filtered
			.OrderByDescending(IsDownloadable)
			.ThenByDescending(o => o.UploadedDate)
			.ThenBy(o => o.InternalName, StringComparer.OrdinalIgnoreCase)
			.ToList();

		var totalPages = Math.Max(1, (int)Math.Ceiling(matches.Count / (double)pageSize));
		var page = Math.Clamp(query.Page, 1, totalPages);
		var items = matches.Skip((page - 1) * pageSize).Take(pageSize).ToList();

		return new ObjectBrowseResult(items, matches.Count, objects.Count, page, pageSize, totalPages);
	}

	public static bool IsDownloadable(DtoObjectEntry entry)
		=> entry.DatChecksum.HasValue && ObjectAvailabilityRules.IsDownloadable(entry.ObjectSource, entry.Availability);

	public static bool IsDownloadable(DtoObjectPostResponse entry)
		=> entry.DatChecksum.HasValue && ObjectAvailabilityRules.IsDownloadable(entry.ObjectSource, entry.Availability);

	public static string ResolveTitle(DtoObjectEntry entry)
		=> string.IsNullOrWhiteSpace(entry.DisplayName) ? entry.InternalName : entry.DisplayName;

	public static string ResolveTitle(DtoObjectPostResponse entry)
		=> string.IsNullOrWhiteSpace(entry.DisplayName) ? entry.Name : entry.DisplayName;

	public static IReadOnlyDictionary<ObjectType, int> CountByType(IReadOnlyList<DtoObjectEntry> objects)
		=> objects.GroupBy(o => o.ObjectType).ToDictionary(g => g.Key, g => g.Count());

	public static IReadOnlyDictionary<VehicleType, int> CountByVehicleType(IReadOnlyList<DtoObjectEntry> objects)
		=> objects
			.Where(o => o.VehicleType.HasValue)
			.GroupBy(o => o.VehicleType!.Value)
			.ToDictionary(g => g.Key, g => g.Count());

	private static bool Contains(string? value, string term)
		=> value?.Contains(term, StringComparison.OrdinalIgnoreCase) == true;
}