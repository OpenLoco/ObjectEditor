using System.Collections;
using System.ComponentModel.DataAnnotations;
using System.Diagnostics.CodeAnalysis;

namespace Definitions.ObjectModels.Validation;

[AttributeUsage(AttributeTargets.Property)]
public class CountEqualToAttribute(string otherProperty) : ValidationAttribute
{
	[UnconditionalSuppressMessage("Trimming", "IL2075", Justification = "ValidationContext.ObjectType is an object-model type whose public properties are preserved by the Definitions trimmer root.")]
	protected override ValidationResult? IsValid(object? value, ValidationContext validationContext)
	{
		var otherPropertyInfo = validationContext.ObjectType.GetProperty(otherProperty);
		if (otherPropertyInfo == null)
		{
			return new ValidationResult($"Unknown property: {otherProperty}");
		}

		var otherValue = otherPropertyInfo.GetValue(validationContext.ObjectInstance);

		if (value is not ICollection currentCollection || otherValue is not ICollection otherCollection)
		{
			// This validation is only for collections. If properties are not collections, skip validation.
			return ValidationResult.Success;
		}

		if (currentCollection.Count != otherCollection.Count)
		{
			return new ValidationResult(ErrorMessage ?? $"{validationContext.DisplayName} and {otherProperty} must have the same number of items.");
		}

		return ValidationResult.Success;
	}
}
