using Definitions.ObjectModels.Objects.Vehicle;
using ReactiveUI;
using System;
using System.ComponentModel;

namespace Gui.ViewModels.Loco.Objects.Vehicle;

/// <summary>
/// Edits the simple motor driving sound used by diesel and electric vehicles.
/// </summary>
public class VehicleSimpleMotorSoundViewModel : VehicleSoundViewModelBase
{
	public VehicleSimpleMotorSoundViewModel(SimpleMotorSound model)
	{
		ArgumentNullException.ThrowIfNull(model);
		Model = model;
		InitializeSoundObject(model.SoundObject, header => model.SoundObject = header!);
	}

	[Browsable(false)]
	public SimpleMotorSound Model { get; }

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

	public uint16_t CoastingFrequency
	{
		get => Model.CoastingFrequency;
		set
		{
			if (Model.CoastingFrequency == value)
			{
				return;
			}

			Model.CoastingFrequency = value;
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

	public uint16_t AccelerationBaseFrequency
	{
		get => Model.AccelerationBaseFrequency;
		set
		{
			if (Model.AccelerationBaseFrequency == value)
			{
				return;
			}

			Model.AccelerationBaseFrequency = value;
			this.RaisePropertyChanged();
		}
	}

	public uint8_t AccelerationVolume
	{
		get => Model.AccelerationVolume;
		set
		{
			if (Model.AccelerationVolume == value)
			{
				return;
			}

			Model.AccelerationVolume = value;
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
