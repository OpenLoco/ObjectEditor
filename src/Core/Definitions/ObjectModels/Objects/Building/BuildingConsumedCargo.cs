using Definitions.ObjectModels.Types;
using System.ComponentModel;

namespace Definitions.ObjectModels.Objects.Building;

[TypeConverter(typeof(ExpandableObjectConverter))]
public class BuildingConsumedCargo
{
	public ObjectModelHeader Cargo { get; set; } = new();

	/// <summary>
	/// Amount of cargo consumed, in eighths of a unit.
	/// </summary>
	public uint8_t Quantity { get; set; }
}
