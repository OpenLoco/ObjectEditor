using System.ComponentModel.DataAnnotations;

using System.Diagnostics.CodeAnalysis;

namespace Definitions.ObjectModels.Objects.Scaffolding;

[UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "LengthAttribute only reflects for Count on non-ICollection types; these properties are List<T> (ICollection) and object-model metadata is preserved for trimming.")]
public class ScaffoldingObject : ILocoStruct
{
	[Length(3, 3)]
	public List<uint16_t> SegmentHeights { get; set; } = [];

	[Length(3, 3)]
	public List<uint16_t> RoofHeights { get; set; } = [];

	public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
		=> [];
}
