using System.ComponentModel;

namespace Definitions.ObjectModels.Objects.Building;

[TypeConverter(typeof(ExpandableObjectConverter))]
public class ElevatorHeightSequence
{
	/// <summary>
	/// Height sequence used when animating the elevator.
	/// </summary>
	public List<uint8_t> Heights { get; set; } = [];
}
