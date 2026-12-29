using Definitions.ObjectModels.Objects.Vehicle;
using ReactiveUI;
using System;
using System.ComponentModel;

namespace Gui.ViewModels.Loco.Objects.Vehicle;

/// <summary>
/// Edits the friction driving sound used by rail vehicles.
/// </summary>
public class VehicleFrictionSoundViewModel : VehicleSoundViewModelBase
{
	public VehicleFrictionSoundViewModel(FrictionSound model)
	{
		ArgumentNullException.ThrowIfNull(model);
		Model = model;
		InitializeSoundObject(model.SoundObject, header => model.SoundObject = header!);
	}

	[Browsable(false)]
	public FrictionSound Model { get; }

	public int32_t MinSpeed
	{
		get => Model.MinSpeed;
		set
		{
			if (Model.MinSpeed == value)
			{
				return;
			}

			Model.MinSpeed = value;
			this.RaisePropertyChanged();
		}
	}

	public uint8_t SpeedFreqFactor
	{
		get => Model.SpeedFreqFactor;
		set
		{
			if (Model.SpeedFreqFactor == value)
			{
				return;
			}

			Model.SpeedFreqFactor = value;
			this.RaisePropertyChanged();
		}
	}

	public uint16_t BaseFrequency
	{
		get => Model.BaseFrequency;
		set
		{
			if (Model.BaseFrequency == value)
			{
				return;
			}

			Model.BaseFrequency = value;
			this.RaisePropertyChanged();
		}
	}

	public uint8_t SpeedVolumeFactor
	{
		get => Model.SpeedVolumeFactor;
		set
		{
			if (Model.SpeedVolumeFactor == value)
			{
				return;
			}

			Model.SpeedVolumeFactor = value;
			this.RaisePropertyChanged();
		}
	}

	public uint8_t BaseVolume
	{
		get => Model.BaseVolume;
		set
		{
			if (Model.BaseVolume == value)
			{
				return;
			}

			Model.BaseVolume = value;
			this.RaisePropertyChanged();
		}
	}

	public uint8_t MaxVolume
	{
		get => Model.MaxVolume;
		set
		{
			if (Model.MaxVolume == value)
			{
				return;
			}

			Model.MaxVolume = value;
			this.RaisePropertyChanged();
		}
	}
}
