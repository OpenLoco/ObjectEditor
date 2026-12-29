using Definitions.Database;

namespace Definitions.DTO.Mappers;

public static class DtoObjectSoundMapper
{
	public static DtoObjectSound ToDto(this TblObjectSound tblobjectsound) => new()
	{
		Loop = tblobjectsound.Loop,
		Volume = tblobjectsound.Volume,
		Format = tblobjectsound.Format,
		PcmData = tblobjectsound.PcmData,
		Id = tblobjectsound.Id,
	};

	public static TblObjectSound ToTblObjectSoundEntity(this DtoObjectSound model, TblObject parent) => new()
	{
		Parent = parent,
		Loop = model.Loop,
		Volume = model.Volume,
		Format = model.Format,
		PcmData = model.PcmData,
		Id = model.Id,
	};

}
