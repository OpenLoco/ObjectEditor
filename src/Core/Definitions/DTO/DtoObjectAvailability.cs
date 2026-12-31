using Definitions.ObjectModels.Types;

namespace Definitions.DTO;

/// <summary>
/// Administrative view of an object's availability. <see cref="Availability"/> is the effective value
/// used by listings/downloads, <see cref="DiskAvailability"/> is what the disk-derived rule would say,
/// and <see cref="AvailabilityOverride"/> distinguishes an administrator's persisted override from disk
/// existence (<see langword="null"/> = no override, following disk).
/// </summary>
public record DtoObjectAvailability(
	UniqueObjectId Id,
	string InternalName,
	string DisplayName,
	ObjectType ObjectType,
	ObjectSource ObjectSource,
	ObjectAvailability Availability,
	ObjectAvailability DiskAvailability,
	bool? AvailabilityOverride,
	bool FileExistsOnDisk);

/// <summary>
/// Sets an administrator availability override for one Custom object. <see cref="AvailableOverride"/>
/// is <see langword="true"/> to force available, <see langword="false"/> to force unavailable, or
/// <see langword="null"/> to clear the override and restore disk-derived availability.
/// </summary>
public record DtoObjectAvailabilityUpdate(bool? AvailableOverride);

/// <summary>Bulk administrator availability override for a set of Custom objects.</summary>
public record DtoObjectAvailabilityBulkUpdate(
	IReadOnlyList<UniqueObjectId> ObjectIds,
	bool? AvailableOverride);

/// <summary>The objects whose availability was updated by a bulk request.</summary>
public record DtoObjectAvailabilityBulkResult(
	int Updated,
	IReadOnlyList<DtoObjectAvailability> Items);
