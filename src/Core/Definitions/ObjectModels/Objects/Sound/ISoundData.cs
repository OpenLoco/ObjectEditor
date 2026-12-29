namespace Definitions.ObjectModels.Objects.Sound;

public interface ISoundData : ILocoStruct
{
	SoundEffectWaveFormat Format { get; set; }
	byte[] PcmData { get; set; }
}
