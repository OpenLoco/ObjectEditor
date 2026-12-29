using Definitions.Database;
using Definitions.ObjectModels.Objects.Sound;

namespace Definitions.DTO;

public class DtoObjectSound : IDtoSubObject
{
	public bool Loop { get; set; }
	public uint32_t Volume { get; set; }
	public SoundEffectWaveFormat Format { get; set; } = new();
	public byte[] PcmData { get; set; } = [];
	public UniqueObjectId Id { get; set; }
}
