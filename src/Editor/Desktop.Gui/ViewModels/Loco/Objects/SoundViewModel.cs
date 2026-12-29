using Definitions.ObjectModels.Objects.Sound;
using System.ComponentModel;

namespace Gui.ViewModels;

public class SoundViewModel(SoundObject model)
	: BaseViewModel<SoundObject>(model)
{
	public bool Loop
	{
		get => Model.Loop;
		set => Model.Loop = value;
	}

	public uint32_t Volume
	{
		get => Model.Volume;
		set => Model.Volume = value;
	}

	[ReadOnly(true)]
	public SoundEffectWaveFormat Format
	{
		get => Model.Format;
		set => Model.Format = value;
	}

	[Browsable(false)]
	public byte[] PcmData
	{
		get => Model.PcmData;
		set => Model.PcmData = value;
	}
}
