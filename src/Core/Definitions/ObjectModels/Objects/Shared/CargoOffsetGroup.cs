using Definitions.ObjectModels.Types;
using System.ComponentModel;

namespace Definitions.ObjectModels.Objects.Shared;

/// <summary>
/// A single cargo offset group: one shared Z height plus the offsets placed at that height.
/// Kept separate from <see cref="CargoOffset"/> so an empty group still round-trips its Z value.
/// </summary>
[TypeConverter(typeof(ExpandableObjectConverter))]
public class CargoOffsetGroup
{
	public int8_t Z { get; set; }
	public CargoOffset[] Offsets { get; set; } = [];
}
