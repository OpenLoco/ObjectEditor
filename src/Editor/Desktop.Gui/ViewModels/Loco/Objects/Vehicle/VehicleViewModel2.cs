using Definitions.ObjectModels.Objects.Vehicle;
using Gui.Attributes;
using PropertyModels.ComponentModel.DataAnnotations;
using ReactiveUI;
using System;
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;

namespace Gui.ViewModels.Loco.Objects.Vehicle;

/// <summary>
/// The vehicle object editor. The vehicle object is by far the most complex object in the game, so
/// instead of showing every property in one property grid this splits it into focused sub view models -
/// <see cref="Components"/>, <see cref="Cargo"/>, <see cref="Dependencies"/> and <see cref="Sounds"/> -
/// each with its own bespoke view. Only the simple scalar properties are left here.
/// </summary>
/// <remarks>
/// This is a temporary replacement for <see cref="VehicleViewModel"/>; the original is kept so the two
/// can be compared. <see cref="PreferredObjectViewModelAttribute"/> makes the editor pick this one.
/// </remarks>
[PreferredObjectViewModel]
public class VehicleViewModel2 : BaseViewModel<VehicleObject>
{
	public VehicleViewModel2(VehicleObject model)
		: base(model)
	{
		Components = new(model);
		Cargo = new(model);
		Dependencies = new(model);
		Sounds = new(model);
	}

	[Browsable(false)]
	public VehicleComponentsViewModel Components { get; }

	[Browsable(false)]
	public VehicleCargoViewModel Cargo { get; }

	[Browsable(false)]
	public VehicleDependenciesViewModel Dependencies { get; }

	[Browsable(false)]
	public VehicleSoundsViewModel Sounds { get; }

	[Category("Stats")]
	public TransportMode Mode
	{
		get => Model.Mode;
		set => Model.Mode = value;
	}

	[Category("Stats")]
	public VehicleType Type
	{
		get => Model.Type;
		set => Model.Type = value;
	}

	[Category("Stats")]
	public uint16_t Weight
	{
		get => Model.Weight;
		set => Model.Weight = value;
	}

	[Category("Stats")]
	public uint16_t Power
	{
		get => Model.Power;
		set => Model.Power = value;
	}

	[Category("Stats")]
	public Speed16 Speed
	{
		get => Model.Speed;
		set => Model.Speed = value;
	}

	[Category("Stats")]
	public uint16_t DesignedYear
	{
		get => Model.DesignedYear;
		set => Model.DesignedYear = value;
	}

	[Category("Stats")]
	public uint16_t ObsoleteYear
	{
		get => Model.ObsoleteYear;
		set => Model.ObsoleteYear = value;
	}

	[Category("Stats")]
	public uint8_t Reliability
	{
		get => Model.Reliability;
		set => Model.Reliability = value;
	}

	[Category("Stats"), Description("Also used for Aircraft as their broken-down speed, landing speed, and approaching speed")]
	public Speed16 RackSpeed
	{
		get => Model.RackSpeed;
		set => Model.RackSpeed = value;
	}

	[EnumProhibitValues<VehicleObjectFlags>(VehicleObjectFlags.None, VehicleObjectFlags.RackRail, VehicleObjectFlags.AnyRoadType, VehicleObjectFlags.unk_10)]
	public VehicleObjectFlags Flags
	{
		get => Model.Flags;
		set
		{
			Model.Flags = value;
			this.RaisePropertyChanged();
		}
	}

	[Category("Cost")]
	[Range(0, 32)]
	public uint8_t CostIndex
	{
		get => Model.CostIndex;
		set
		{
			Model.CostIndex = value;
			this.RaisePropertyChanged(nameof(CostFactor));
		}
	}

	[Category("Cost")]
	[Range(1, int16_t.MaxValue), InflatableCurrency(6, nameof(CostIndex), nameof(DesignedYear))]
	public int16_t CostFactor
	{
		get => Model.CostFactor;
		set => Model.CostFactor = value;
	}

	[Category("Cost")]
	[Range(0, 32)]
	public uint8_t RunCostIndex
	{
		get => Model.RunCostIndex;
		set
		{
			Model.RunCostIndex = value;
			this.RaisePropertyChanged(nameof(RunCostFactor));
		}
	}

	[Category("Cost")]
	[Range(0, int16_t.MaxValue), InflatableCurrency(10, nameof(RunCostIndex), nameof(DesignedYear))]
	public int16_t RunCostFactor
	{
		get => Model.RunCostFactor;
		set => Model.RunCostFactor = value;
	}

	[Category("Sprites")]
	public CompanyColourType SpecialColourSchemeIndex
	{
		get => Model.CompanyColourSchemeIndex;
		set => Model.CompanyColourSchemeIndex = value;
	} // called "ColourType" in the loco codebase

	public override void SynchronizeToModel()
	{
		Components.SynchronizeToModel();
		Cargo.SynchronizeToModel();
		Dependencies.SynchronizeToModel();
		Sounds.SynchronizeToModel();
	}

	protected override void Dispose(bool disposing)
	{
		if (disposing)
		{
			Components.Dispose();
			Cargo.Dispose();
			Dependencies.Dispose();
			Sounds.Dispose();
		}

		base.Dispose(disposing);
	}
}
