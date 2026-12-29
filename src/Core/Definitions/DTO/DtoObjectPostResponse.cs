using Definitions.Database;
using Definitions.ObjectModels.Objects.Vehicle;
using Definitions.ObjectModels.Types;
using System.Text.Json.Serialization;

namespace Definitions.DTO;

public record DtoObjectPostResponse(
	UniqueObjectId Id,
	string Name,
	string DisplayName,
	uint? DatChecksum,
	string? Description,
	ObjectSource ObjectSource,
	ObjectType ObjectType,
	VehicleType? VehicleType,
	ObjectAvailability Availability,
	DateOnly? CreatedDate,
	DateOnly? ModifiedDate,
	DateOnly UploadedDate,
	DtoLicenceEntry? Licence,
	ICollection<DtoAuthorEntry> Authors,
	ICollection<DtoTagEntry> Tags,
	ICollection<DtoItemPackEntry> ObjectPacks,
	ICollection<DtoDatObjectEntry> DatObjects,
	DtoStringTableDescriptor StringTable,
	IDtoSubObject? SubObject,
	int LikeCount = 0,
	[property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? LikedByMe = null
	) : IHasId, IDbDates;
