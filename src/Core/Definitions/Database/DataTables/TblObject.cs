using Definitions.ObjectModels.Objects.Vehicle;
using Definitions.ObjectModels.Types;

namespace Definitions.Database;

public class TblObject : DbFileObject
{
	public ObjectType ObjectType { get; set; } // don't need to set explicitly - can be inferred from T type

	public VehicleType? VehicleType { get; set; }

	/// <summary>
	/// Optional administrator override of <see cref="DbFileObject.Availability"/>. <see langword="null"/>
	/// follows the disk-derived availability; <see langword="true"/> forces the object available and
	/// <see langword="false"/> forces it unavailable, surviving folder reconciliation. Only Custom
	/// objects may have an override.
	/// </summary>
	public bool? AvailabilityOverride { get; set; }

	public ICollection<TblObjectPack> ObjectPacks { get; set; } = [];

	public ICollection<TblDatObject> DatObjects { get; set; } = []; // the DAT objects that created or reference this OpenLoco object. May be 0, may be multiple

	public ICollection<TblStringTableRow> StringTable { get; set; } = [];
}
