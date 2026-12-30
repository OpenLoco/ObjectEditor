namespace Definitions.ObjectModels.Objects.TownNames;

public class MorphemeCategory
{
	public uint8_t Bias { get; set; }

	public List<StringTableEntry> TownNames { get; set; } = [];
}
