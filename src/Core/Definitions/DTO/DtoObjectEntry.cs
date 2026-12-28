using Definitions.Database;
using Definitions.ObjectModels.Objects.Vehicle;
using Definitions.ObjectModels.Types;
using System.Text.Json.Serialization;

namespace Definitions.DTO;

public record DtoObjectEntry(
	UniqueObjectId Id,
	string InternalName,
	string DisplayName,
	uint32_t? DatChecksum,
	string? Description,
	ObjectSource ObjectSource,
	ObjectType ObjectType,
	VehicleType? VehicleType,
	ObjectAvailability Availability,
	DateOnly? CreatedDate,
	DateOnly? ModifiedDate,
	DateOnly UploadedDate,
	int LikeCount = 0,
	[property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? LikedByMe = null) : IHasId, IDbDates;
