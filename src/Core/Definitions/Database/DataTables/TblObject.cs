using Definitions.ObjectModels.Objects.Vehicle;
using Definitions.ObjectModels.Types;

namespace Definitions.Database;

public class TblObject : DbFileObject
{
	public ObjectType ObjectType { get; set; } // don't need to set explicitly - can be inferred from T type

	public VehicleType? VehicleType { get; set; }

	public ICollection<TblObjectPack> ObjectPacks { get; set; } = [];

	public ICollection<TblDatObject> DatObjects { get; set; } = []; // the DAT objects that created or reference this OpenLoco object. May be 0, may be multiple

	public ICollection<TblStringTableRow> StringTable { get; set; } = [];

	/// <summary>A zip archive of the object's rendered image table: one PNG per image named
	/// <c>{ImageTableIndex}.png</c>. Names and groups are derived presentation metadata and are not stored.</summary>
	public byte[]? ImageTableData { get; set; }
}
