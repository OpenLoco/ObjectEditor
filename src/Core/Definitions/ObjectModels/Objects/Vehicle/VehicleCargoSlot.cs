using Definitions.ObjectModels.Objects.Cargo;
using System.ComponentModel.DataAnnotations;

namespace Definitions.ObjectModels.Objects.Vehicle;

public class VehicleCargoSlot : ILocoStruct
{
	public uint8_t MaxCargo { get; set; }

	public List<CargoCategory> Categories { get; set; } = [];

	public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
	{
		if (MaxCargo == 0)
		{
			yield return new ValidationResult($"{nameof(MaxCargo)} must be greater than 0.", [nameof(MaxCargo)]);
		}

		if (Categories.Count == 0)
		{
			yield return new ValidationResult($"{nameof(Categories)} must contain at least one cargo category.", [nameof(Categories)]);
		}
	}
}
