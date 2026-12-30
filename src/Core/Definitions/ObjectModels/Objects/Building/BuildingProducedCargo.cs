using Definitions.ObjectModels.Types;
using System.ComponentModel;

namespace Definitions.ObjectModels.Objects.Building;

[TypeConverter(typeof(ExpandableObjectConverter))]
public class BuildingProducedCargo
{
	public ObjectModelHeader Cargo { get; set; } = new();

	/// <summary>
	/// Minimum random value required for this cargo to be produced.
	/// </summary>
	public uint8_t ProductionThreshold { get; set; }

	/// <summary>
	/// Amount of cargo produced. For passenger cargo this is the population of the building.
	/// </summary>
	public uint8_t Quantity { get; set; }
}
