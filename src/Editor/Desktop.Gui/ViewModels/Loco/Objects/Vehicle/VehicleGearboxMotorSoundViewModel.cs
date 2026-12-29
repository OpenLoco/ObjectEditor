using Definitions.ObjectModels.Objects.Vehicle;
using ReactiveUI;
using System;
using System.ComponentModel;

namespace Gui.ViewModels.Loco.Objects.Vehicle;

/// <summary>
/// Edits the gearbox motor driving sound, where each gear has its own frequency and speed.
/// </summary>
public class VehicleGearboxMotorSoundViewModel : VehicleSoundViewModelBase
{
	public VehicleGearboxMotorSoundViewModel(GearboxMotorSound model)
	{
		ArgumentNullException.ThrowIfNull(model);
		Model = model;
		InitializeSoundObject(model.SoundObject, header => model.SoundObject = header!);
	}

	[Browsable(false)]
	public GearboxMotorSound Model { get; }

	public uint16_t IdleFrequency
	{
		get => Model.IdleFrequency;
		set
		{
			if (Model.IdleFrequency == value)
			{
				return;
			}

			Model.IdleFrequency = value;
			this.RaisePropertyChanged();
		}
	}

	public uint8_t IdleVolume
	{
		get => Model.IdleVolume;
		set
		{
			if (Model.IdleVolume == value)
			{
				return;
			}

			Model.IdleVolume = value;
			this.RaisePropertyChanged();
		}
	}

	public uint16_t FirstGearFrequency
	{
		get => Model.FirstGearFrequency;
		set
		{
			if (Model.FirstGearFrequency == value)
			{
				return;
			}

			Model.FirstGearFrequency = value;
			this.RaisePropertyChanged();
		}
	}

	public int16_t FirstGearSpeed
	{
		get => Model.FirstGearSpeed;
		set
		{
			if (Model.FirstGearSpeed == value)
			{
				return;
			}

			Model.FirstGearSpeed = value;
			this.RaisePropertyChanged();
		}
	}

	public uint16_t SecondGearFrequencyOffset
	{
		get => Model.SecondGearFrequencyOffset;
		set
		{
			if (Model.SecondGearFrequencyOffset == value)
			{
				return;
			}

			Model.SecondGearFrequencyOffset = value;
			this.RaisePropertyChanged();
		}
	}

	public int16_t SecondGearSpeed
	{
		get => Model.SecondGearSpeed;
		set
		{
			if (Model.SecondGearSpeed == value)
			{
				return;
			}

			Model.SecondGearSpeed = value;
			this.RaisePropertyChanged();
		}
	}

	public uint16_t ThirdGearFrequencyOffset
	{
		get => Model.ThirdGearFrequencyOffset;
		set
		{
			if (Model.ThirdGearFrequencyOffset == value)
			{
				return;
			}

			Model.ThirdGearFrequencyOffset = value;
			this.RaisePropertyChanged();
		}
	}

	public int16_t ThirdGearSpeed
	{
		get => Model.ThirdGearSpeed;
		set
		{
			if (Model.ThirdGearSpeed == value)
			{
				return;
			}

			Model.ThirdGearSpeed = value;
			this.RaisePropertyChanged();
		}
	}

	public uint16_t FourthGearFrequencyOffset
	{
		get => Model.FourthGearFrequencyOffset;
		set
		{
			if (Model.FourthGearFrequencyOffset == value)
			{
				return;
			}

			Model.FourthGearFrequencyOffset = value;
			this.RaisePropertyChanged();
		}
	}

	public uint8_t CoastingVolume
	{
		get => Model.CoastingVolume;
		set
		{
			if (Model.CoastingVolume == value)
			{
				return;
			}

			Model.CoastingVolume = value;
			this.RaisePropertyChanged();
		}
	}

	public uint8_t AcceleratingVolume
	{
		get => Model.AcceleratingVolume;
		set
		{
			if (Model.AcceleratingVolume == value)
			{
				return;
			}

			Model.AcceleratingVolume = value;
			this.RaisePropertyChanged();
		}
	}

	public uint16_t FreqIncreaseStep
	{
		get => Model.FreqIncreaseStep;
		set
		{
			if (Model.FreqIncreaseStep == value)
			{
				return;
			}

			Model.FreqIncreaseStep = value;
			this.RaisePropertyChanged();
		}
	}

	public uint16_t FreqDecreaseStep
	{
		get => Model.FreqDecreaseStep;
		set
		{
			if (Model.FreqDecreaseStep == value)
			{
				return;
			}

			Model.FreqDecreaseStep = value;
			this.RaisePropertyChanged();
		}
	}

	public uint8_t VolumeIncreaseStep
	{
		get => Model.VolumeIncreaseStep;
		set
		{
			if (Model.VolumeIncreaseStep == value)
			{
				return;
			}

			Model.VolumeIncreaseStep = value;
			this.RaisePropertyChanged();
		}
	}

	public uint8_t VolumeDecreaseStep
	{
		get => Model.VolumeDecreaseStep;
		set
		{
			if (Model.VolumeDecreaseStep == value)
			{
				return;
			}

			Model.VolumeDecreaseStep = value;
			this.RaisePropertyChanged();
		}
	}

	public uint8_t SpeedFrequencyFactor
	{
		get => Model.SpeedFrequencyFactor;
		set
		{
			if (Model.SpeedFrequencyFactor == value)
			{
				return;
			}

			Model.SpeedFrequencyFactor = value;
			this.RaisePropertyChanged();
		}
	}
}
