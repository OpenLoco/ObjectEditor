using Definitions;
using Definitions.Database;
using Definitions.DTO;
using Definitions.ObjectModels.Types;
using Microsoft.AspNetCore.OutputCaching;
using Microsoft.EntityFrameworkCore;
using ObjectService.RouteHandlers;

namespace ObjectService.Services;

/// <summary>The outcome of changing one object's availability override.</summary>
public record ObjectAvailabilityOperationResult(bool Success, DtoObjectAvailability? Value, string? ErrorMessage, int StatusCode)
{
	public static ObjectAvailabilityOperationResult Ok(DtoObjectAvailability value) => new(true, value, null, 200);
	public static ObjectAvailabilityOperationResult NotFound() => new(false, null, null, 404);
	public static ObjectAvailabilityOperationResult Problem(string errorMessage, int statusCode = 400) => new(false, null, errorMessage, statusCode);
}

/// <summary>The outcome of a bulk availability override request.</summary>
public record ObjectAvailabilityBulkOperationResult(bool Success, DtoObjectAvailabilityBulkResult? Value, string? ErrorMessage, int StatusCode)
{
	public static ObjectAvailabilityBulkOperationResult Ok(DtoObjectAvailabilityBulkResult value) => new(true, value, null, 200);
	public static ObjectAvailabilityBulkOperationResult NotFound() => new(false, null, null, 404);
	public static ObjectAvailabilityBulkOperationResult Problem(string errorMessage, int statusCode = 400) => new(false, null, errorMessage, statusCode);
}

/// <summary>
/// Admin-only management of object availability overrides. Disk existence remains server-derived and
/// separate from an administrator's persisted override, which survives folder reconciliation.
/// </summary>
public interface IObjectAvailabilityService
{
	Task<IReadOnlyList<DtoObjectAvailability>> ListAsync(CancellationToken ct);
	Task<DtoObjectAvailability?> GetAsync(UniqueObjectId id, CancellationToken ct);
	Task<ObjectAvailabilityOperationResult> SetOverrideAsync(UniqueObjectId id, bool? availableOverride, CancellationToken ct);
	Task<ObjectAvailabilityBulkOperationResult> BulkSetOverrideAsync(IReadOnlyList<UniqueObjectId> ids, bool? availableOverride, CancellationToken ct);
}

public sealed class ObjectAvailabilityService(
	LocoDbContext db,
	ServerFolderManager sfm,
	IOutputCacheStore? outputCache = null) : IObjectAvailabilityService
{
	public async Task<IReadOnlyList<DtoObjectAvailability>> ListAsync(CancellationToken ct)
	{
		var objects = await db.Objects
			.AsNoTracking()
			.Include(x => x.DatObjects)
			.OrderBy(x => x.Name)
			.ToListAsync(ct);

		return [.. objects.Select(Map)];
	}

	public async Task<DtoObjectAvailability?> GetAsync(UniqueObjectId id, CancellationToken ct)
	{
		var obj = await db.Objects
			.AsNoTracking()
			.Include(x => x.DatObjects)
			.FirstOrDefaultAsync(x => x.Id == id, ct);

		return obj is null ? null : Map(obj);
	}

	public async Task<ObjectAvailabilityOperationResult> SetOverrideAsync(UniqueObjectId id, bool? availableOverride, CancellationToken ct)
	{
		var obj = await db.Objects
			.Include(x => x.DatObjects)
			.FirstOrDefaultAsync(x => x.Id == id, ct);

		if (obj is null)
		{
			return ObjectAvailabilityOperationResult.NotFound();
		}

		if (availableOverride is not null && obj.ObjectSource != ObjectSource.Custom)
		{
			return ObjectAvailabilityOperationResult.Problem("Only custom objects can have availability overridden.");
		}

		ApplyOverride(obj, availableOverride);
		_ = await db.SaveChangesAsync(ct);
		await ObjectImageOutputCache.InvalidateAsync(outputCache, ct);
		return ObjectAvailabilityOperationResult.Ok(Map(obj));
	}

	public async Task<ObjectAvailabilityBulkOperationResult> BulkSetOverrideAsync(
		IReadOnlyList<UniqueObjectId> ids,
		bool? availableOverride,
		CancellationToken ct)
	{
		if (ids is null)
		{
			return ObjectAvailabilityBulkOperationResult.Problem("Select at least one object.");
		}

		var distinctIds = ids.Distinct().ToList();
		if (distinctIds.Count == 0)
		{
			return ObjectAvailabilityBulkOperationResult.Problem("Select at least one object.");
		}

		var objects = await db.Objects
			.Include(x => x.DatObjects)
			.Where(x => distinctIds.Contains(x.Id))
			.ToListAsync(ct);

		if (objects.Count != distinctIds.Count)
		{
			return ObjectAvailabilityBulkOperationResult.NotFound();
		}

		if (availableOverride is not null && objects.Any(o => o.ObjectSource != ObjectSource.Custom))
		{
			return ObjectAvailabilityBulkOperationResult.Problem("Only custom objects can have availability overridden.");
		}

		foreach (var obj in objects)
		{
			ApplyOverride(obj, availableOverride);
		}

		_ = await db.SaveChangesAsync(ct);
		await ObjectImageOutputCache.InvalidateAsync(outputCache, ct);

		var byId = objects.ToDictionary(x => x.Id);
		var updated = distinctIds.Select(id => Map(byId[id])).ToList();
		return ObjectAvailabilityBulkOperationResult.Ok(new DtoObjectAvailabilityBulkResult(updated.Count, updated));
	}

	void ApplyOverride(TblObject obj, bool? availableOverride)
	{
		if (availableOverride is null)
		{
			obj.AvailabilityOverride = null;
			obj.Availability = ObjectAvailabilityRules.ForFile(obj.ObjectSource, HasFileOnDisk(obj));
		}
		else
		{
			obj.AvailabilityOverride = availableOverride;
			obj.Availability = availableOverride.Value
				? ObjectAvailability.Available
				: ObjectAvailability.Unavailable;
		}
	}

	DtoObjectAvailability Map(TblObject obj)
	{
		var fileExists = HasFileOnDisk(obj);
		var diskAvailability = ObjectAvailabilityRules.ForFile(obj.ObjectSource, fileExists);
		var displayName = obj.DatObjects.FirstOrDefault()?.DatName ?? obj.Name;
		return new DtoObjectAvailability(
			obj.Id,
			obj.Name,
			displayName,
			obj.ObjectType,
			obj.ObjectSource,
			obj.Availability,
			diskAvailability,
			obj.AvailabilityOverride,
			fileExists);
	}

	bool HasFileOnDisk(TblObject obj)
	{
		foreach (var dat in obj.DatObjects)
		{
			if (sfm.ObjectIndex.TryFind(dat.xxHash3, out var entry)
				&& entry?.FileName is not null
				&& RouteHelpers.TryGetSafePathUnderRoot(sfm.ObjectsFolder, entry.FileName, out var fullPath, out _)
				&& File.Exists(fullPath))
			{
				return true;
			}
		}

		return false;
	}
}
