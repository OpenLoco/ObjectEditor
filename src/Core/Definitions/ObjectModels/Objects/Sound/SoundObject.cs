using System.ComponentModel;
using System.ComponentModel.DataAnnotations;

namespace Definitions.ObjectModels.Objects.Sound;

public class SoundObject : ILocoStruct, ISoundData
{
	public bool Loop { get; set; }
	public uint32_t Volume { get; set; }
	public SoundEffectWaveFormat Format { get; set; } = new();
	[Browsable(false)] public byte[] PcmData { get; set; } = [];

	public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
	{
		if (Format.SampleRate < 0)
		{
			yield return new ValidationResult($"{nameof(Format)}.{nameof(SoundEffectWaveFormat.SampleRate)} must not be negative.", [nameof(Format), nameof(SoundEffectWaveFormat.SampleRate)]);
		}
	}
}
