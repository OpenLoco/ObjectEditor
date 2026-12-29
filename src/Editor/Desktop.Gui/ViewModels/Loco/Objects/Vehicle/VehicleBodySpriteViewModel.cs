using Common;
using Definitions.ObjectModels.Objects.Vehicle;
using ReactiveUI;
using System;
using System.ComponentModel;

namespace Gui.ViewModels.Loco.Objects.Vehicle;

/// <summary>
/// Edits a single body sprite of a vehicle: its rotation, animation and cargo frame counts, its half
/// length and its sprite flags.
/// </summary>
public class VehicleBodySpriteViewModel : ReactiveObject
{
	public VehicleBodySpriteViewModel(BodySprite model)
	{
		ArgumentNullException.ThrowIfNull(model);
		Model = model;
	}

	[Browsable(false)]
	public BodySprite Model { get; }

	public uint8_t NumFlatRotationFrames
	{
		get => Model.NumFlatRotationFrames;
		set
		{
			if (Model.NumFlatRotationFrames == value)
			{
				return;
			}

			Model.NumFlatRotationFrames = value;
			this.RaisePropertyChanged();
		}
	}

	public uint8_t NumSlopedRotationFrames
	{
		get => Model.NumSlopedRotationFrames;
		set
		{
			if (Model.NumSlopedRotationFrames == value)
			{
				return;
			}

			Model.NumSlopedRotationFrames = value;
			this.RaisePropertyChanged();
		}
	}

	public uint8_t NumAnimationFrames
	{
		get => Model.NumAnimationFrames;
		set
		{
			if (Model.NumAnimationFrames == value)
			{
				return;
			}

			Model.NumAnimationFrames = value;
			this.RaisePropertyChanged();
		}
	}

	public uint8_t NumCargoLoadFrames
	{
		get => Model.NumCargoLoadFrames;
		set
		{
			if (Model.NumCargoLoadFrames == value)
			{
				return;
			}

			Model.NumCargoLoadFrames = value;
			this.RaisePropertyChanged();
		}
	}

	public uint8_t NumCargoFrames
	{
		get => Model.NumCargoFrames;
		set
		{
			if (Model.NumCargoFrames == value)
			{
				return;
			}

			Model.NumCargoFrames = value;
			this.RaisePropertyChanged();
		}
	}

	public uint8_t NumRollFrames
	{
		get => Model.NumRollFrames;
		set
		{
			if (Model.NumRollFrames == value)
			{
				return;
			}

			Model.NumRollFrames = value;
			this.RaisePropertyChanged();
		}
	}

	public uint8_t HalfLength
	{
		get => Model.HalfLength;
		set
		{
			if (Model.HalfLength == value)
			{
				return;
			}

			Model.HalfLength = value;
			this.RaisePropertyChanged();
		}
	}

	public BodySpriteFlags Flags
	{
		get => Model.Flags;
		set
		{
			if (Model.Flags == value)
			{
				return;
			}

			Model.Flags = value;
			RaiseFlagsChanged();
		}
	}

	public bool HasSprites
	{
		get => Model.Flags.HasFlag(BodySpriteFlags.HasSprites);
		set => SetFlag(BodySpriteFlags.HasSprites, value);
	}

	public bool RotationalSymmetry
	{
		get => Model.Flags.HasFlag(BodySpriteFlags.RotationalSymmetry);
		set => SetFlag(BodySpriteFlags.RotationalSymmetry, value);
	}

	public bool Flag02Deprecated
	{
		get => Model.Flags.HasFlag(BodySpriteFlags.Flag02_Deprecated);
		set => SetFlag(BodySpriteFlags.Flag02_Deprecated, value);
	}

	public bool HasGentleSprites
	{
		get => Model.Flags.HasFlag(BodySpriteFlags.HasGentleSprites);
		set => SetFlag(BodySpriteFlags.HasGentleSprites, value);
	}

	public bool HasSteepSprites
	{
		get => Model.Flags.HasFlag(BodySpriteFlags.HasSteepSprites);
		set => SetFlag(BodySpriteFlags.HasSteepSprites, value);
	}

	public bool HasBrakingLights
	{
		get => Model.Flags.HasFlag(BodySpriteFlags.HasBrakingLights);
		set => SetFlag(BodySpriteFlags.HasBrakingLights, value);
	}

	public bool HasSpeedAnimation
	{
		get => Model.Flags.HasFlag(BodySpriteFlags.HasSpeedAnimation);
		set => SetFlag(BodySpriteFlags.HasSpeedAnimation, value);
	}

	void SetFlag(BodySpriteFlags flag, bool enabled)
	{
		var flags = Model.Flags.ToggleFlag(flag, enabled);
		if (flags == Model.Flags)
		{
			return;
		}

		Model.Flags = flags;
		RaiseFlagsChanged();
	}

	void RaiseFlagsChanged()
	{
		this.RaisePropertyChanged(nameof(Flags));
		this.RaisePropertyChanged(nameof(HasSprites));
		this.RaisePropertyChanged(nameof(RotationalSymmetry));
		this.RaisePropertyChanged(nameof(Flag02Deprecated));
		this.RaisePropertyChanged(nameof(HasGentleSprites));
		this.RaisePropertyChanged(nameof(HasSteepSprites));
		this.RaisePropertyChanged(nameof(HasBrakingLights));
		this.RaisePropertyChanged(nameof(HasSpeedAnimation));
	}
}
