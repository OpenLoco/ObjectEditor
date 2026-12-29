using System.ComponentModel.DataAnnotations;

using System.Diagnostics.CodeAnalysis;

namespace Definitions.ObjectModels.Objects.TownNames;

[UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "LengthAttribute only reflects for Count on non-ICollection types; these properties are List<T> (ICollection) and object-model metadata is preserved for trimming.")]
public class TownNamesObject : ILocoStruct
{
	[Length(6, 6)]
	public List<MorphemeCategory> MorphemeCategories { get; set; } = [];

	public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
	{
		if (MorphemeCategories?.Count != 6)
		{
			yield return new ValidationResult($"DAT requirement: {nameof(MorphemeCategories)} must have exactly 6 entries.", [nameof(MorphemeCategories)]);
		}
	}
}
