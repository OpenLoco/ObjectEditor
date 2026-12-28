using Dat.FileParsing;
using Definitions.ObjectModels;
using System.ComponentModel.DataAnnotations;

namespace Dat.Types.SCV5;

[LocoStructSize(0x06)]
public record Animation(
	[property: LocoStructOffset(0x00), LocoArrayLength(0x06)] uint8_t[] var_0
	) : ILocoStruct
{
	public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
		=> [];
}
