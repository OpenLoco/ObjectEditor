using Definitions.ObjectModels.Objects.Sound;

namespace Definitions.Database;

public class TblObjectSound : DbSubObject, IConvertibleToTable<TblObjectSound, SoundObject>
{
	public bool Loop { get; set; }
	public uint32_t Volume { get; set; }
	public SoundEffectWaveFormat Format { get; set; } = new();
	public byte[] PcmData { get; set; } = [];

	public static TblObjectSound FromObject(TblObject tbl, SoundObject obj)
		=> new()
		{
			Parent = tbl,
			Loop = obj.Loop,
			Volume = obj.Volume,
			Format = obj.Format,
			PcmData = obj.PcmData,
		};
}
