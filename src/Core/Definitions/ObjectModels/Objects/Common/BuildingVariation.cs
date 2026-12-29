using System.ComponentModel;

namespace Definitions.ObjectModels.Objects.Common;

[TypeConverter(typeof(ExpandableObjectConverter))]
public class BuildingVariation
{
	/// <summary>
	/// Indices of the building parts (layers) that make up this variation, in draw order.
	/// </summary>
	public List<uint8_t> PartIndices { get; set; } = [];
}
