using System.ComponentModel;

namespace Definitions.ObjectModels.Objects.Industry;

[TypeConverter(typeof(ExpandableObjectConverter))]
public class IndustryAnimationSequence
{
	/// <summary>
	/// Animation frame indices for this sequence.
	/// </summary>
	public List<uint8_t> Frames { get; set; } = [];
}
