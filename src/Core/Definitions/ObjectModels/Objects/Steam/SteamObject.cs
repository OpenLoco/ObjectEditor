using Definitions.ObjectModels.Types;
using System.ComponentModel.DataAnnotations;

using System.Diagnostics.CodeAnalysis;

namespace Definitions.ObjectModels.Objects.Steam;

[UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "LengthAttribute only reflects for Count on non-ICollection types; these properties are List<T> (ICollection) and object-model metadata is preserved for trimming.")]
public class SteamObject : ILocoStruct
{
	public uint8_t NumStationaryTicks { get; set; }
	public uint8_t SpriteWidth { get; set; }
	public uint8_t SpriteHeightNegative { get; set; }
	public uint8_t SpriteHeightPositive { get; set; }
	public SteamObjectFlags Flags { get; set; }
	public uint32_t ImageOffset { get; set; } // offset added to BaseImageId when drawing exhaust sprites
	public List<SteamImageAndHeight> FrameInfoType0 { get; set; } = [];
	public List<SteamImageAndHeight> FrameInfoType1 { get; set; } = [];

	[Length(9, 9)]
	public List<ObjectModelHeader> SoundEffects { get; set; } = [];

	public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
		=> [];
}
