using Definitions.ObjectModels.Objects.Steam;
using Definitions.ObjectModels.Types;
using PropertyModels.ComponentModel.DataAnnotations;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;

namespace Gui.ViewModels;

[UnconditionalSuppressMessage("Trimming", "IL2026", Justification = TrimmingJustifications.BindingList)]
public class SteamViewModel(SteamObject model)
		: BaseViewModel<SteamObject>(model)
{
	public uint8_t NumStationaryTicks
	{
		get => Model.NumStationaryTicks;
		set => Model.NumStationaryTicks = value;
	}

	[EnumProhibitValues<SteamObjectFlags>(SteamObjectFlags.None)]
	public SteamObjectFlags Flags
	{
		get => Model.Flags;
		set => Model.Flags = value;
	}

	public uint32_t ImageOffset
	{
		get => Model.ImageOffset;
		set => Model.ImageOffset = value;
	}

	public ObjectReferenceList<SoundReferenceViewModel> SoundEffects { get; init; } = new(model.SoundEffects, h => new SoundReferenceViewModel(h), list => model.SoundEffects = [.. list]);

	public BindingList<SteamImageAndHeight> FrameInfoType0 { get; init; } = [with(model.FrameInfoType0)];

	public BindingList<SteamImageAndHeight> FrameInfoType1 { get; init; } = [with(model.FrameInfoType1)];

	public override void SynchronizeToModel()
	{
		SoundEffects.Synchronize();
	}
}
