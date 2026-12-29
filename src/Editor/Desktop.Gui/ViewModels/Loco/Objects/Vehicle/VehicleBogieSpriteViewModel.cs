using Common;
using Definitions.ObjectModels.Objects.Vehicle;
using ReactiveUI;
using System;
using System.ComponentModel;

namespace Gui.ViewModels.Loco.Objects.Vehicle;

/// <summary>
/// Edits a single bogie sprite of a vehicle: its animation frame count, size and sprite flags.
/// </summary>
public class VehicleBogieSpriteViewModel : ReactiveObject
{
	public VehicleBogieSpriteViewModel(BogieSprite model)
	{
		ArgumentNullException.ThrowIfNull(model);
		Model = model;
	}

	[Browsable(false)]
	public BogieSprite Model { get; }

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

	public uint8_t Width
	{
		get => Model.Width;
		set
		{
			if (Model.Width == value)
			{
				return;
			}

			Model.Width = value;
			this.RaisePropertyChanged();
		}
	}

	public uint8_t HeightNegative
	{
		get => Model.HeightNegative;
		set
		{
			if (Model.HeightNegative == value)
			{
				return;
			}

			Model.HeightNegative = value;
			this.RaisePropertyChanged();
		}
	}

	public uint8_t HeightPositive
	{
		get => Model.HeightPositive;
		set
		{
			if (Model.HeightPositive == value)
			{
				return;
			}

			Model.HeightPositive = value;
			this.RaisePropertyChanged();
		}
	}

	public BogieSpriteFlags Flags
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
		get => Model.Flags.HasFlag(BogieSpriteFlags.HasSprites);
		set => SetFlag(BogieSpriteFlags.HasSprites, value);
	}

	public bool RotationalSymmetry
	{
		get => Model.Flags.HasFlag(BogieSpriteFlags.RotationalSymmetry);
		set => SetFlag(BogieSpriteFlags.RotationalSymmetry, value);
	}

	public bool HasGentleSprites
	{
		get => Model.Flags.HasFlag(BogieSpriteFlags.HasGentleSprites);
		set => SetFlag(BogieSpriteFlags.HasGentleSprites, value);
	}

	public bool HasSteepSprites
	{
		get => Model.Flags.HasFlag(BogieSpriteFlags.HasSteepSprites);
		set => SetFlag(BogieSpriteFlags.HasSteepSprites, value);
	}

	public bool LargerBoundingBox
	{
		get => Model.Flags.HasFlag(BogieSpriteFlags.LargerBoundingBox);
		set => SetFlag(BogieSpriteFlags.LargerBoundingBox, value);
	}

	void SetFlag(BogieSpriteFlags flag, bool enabled)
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
		this.RaisePropertyChanged(nameof(HasGentleSprites));
		this.RaisePropertyChanged(nameof(HasSteepSprites));
		this.RaisePropertyChanged(nameof(LargerBoundingBox));
	}
}
