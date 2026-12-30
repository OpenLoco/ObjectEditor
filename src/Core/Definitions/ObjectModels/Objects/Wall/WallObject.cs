using System.ComponentModel.DataAnnotations;

namespace Definitions.ObjectModels.Objects.Wall;

public class WallObject : ILocoStruct
{
	public uint8_t Var06 { get; set; } // OpenLoco: var_06, tool cursor type not used in Locomotion
	public WallObjectFlags1 Flags1 { get; set; } = WallObjectFlags1.None;
	public uint8_t Height { get; set; }
	public WallObjectFlags2 Flags2 { get; set; } = WallObjectFlags2.None; // OpenLoco: var_09; none used in Locomotion

	public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
		=> [];
}
