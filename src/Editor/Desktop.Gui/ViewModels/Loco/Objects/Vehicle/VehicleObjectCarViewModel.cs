using Definitions.ObjectModels.Objects.Vehicle;
using ReactiveUI;
using System;
using System.ComponentModel;

namespace Gui.ViewModels.Loco.Objects.Vehicle;

/// <summary>
/// Edits a single car component: where its bogies and body sprite sit within the car and how far any
/// particle emitter is offset horizontally.
/// </summary>
public class VehicleObjectCarViewModel : ReactiveObject
{
	public VehicleObjectCarViewModel(VehicleObjectCar model)
	{
		ArgumentNullException.ThrowIfNull(model);
		Model = model;
	}

	[Browsable(false)]
	public VehicleObjectCar Model { get; }

	public uint8_t FrontBogiePosition
	{
		get => Model.FrontBogiePosition;
		set
		{
			if (Model.FrontBogiePosition == value)
			{
				return;
			}

			Model.FrontBogiePosition = value;
			this.RaisePropertyChanged();
		}
	}

	public uint8_t BackBogiePosition
	{
		get => Model.BackBogiePosition;
		set
		{
			if (Model.BackBogiePosition == value)
			{
				return;
			}

			Model.BackBogiePosition = value;
			this.RaisePropertyChanged();
		}
	}

	public uint8_t FrontBogieSpriteIndex
	{
		get => Model.FrontBogieSpriteIndex;
		set
		{
			if (Model.FrontBogieSpriteIndex == value)
			{
				return;
			}

			Model.FrontBogieSpriteIndex = value;
			this.RaisePropertyChanged();
		}
	}

	public uint8_t BackBogieSpriteIndex
	{
		get => Model.BackBogieSpriteIndex;
		set
		{
			if (Model.BackBogieSpriteIndex == value)
			{
				return;
			}

			Model.BackBogieSpriteIndex = value;
			this.RaisePropertyChanged();
		}
	}

	public uint8_t BodySpriteIndex
	{
		get => Model.BodySpriteIndex;
		set
		{
			if (Model.BodySpriteIndex == value)
			{
				return;
			}

			Model.BodySpriteIndex = value;
			this.RaisePropertyChanged();
		}
	}

	public uint8_t EmitterHorizontalOffset
	{
		get => Model.EmitterHorizontalOffset;
		set
		{
			if (Model.EmitterHorizontalOffset == value)
			{
				return;
			}

			Model.EmitterHorizontalOffset = value;
			this.RaisePropertyChanged();
		}
	}
}
