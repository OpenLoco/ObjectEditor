using Dat.Loaders;
using Definitions.ObjectModels.Objects.Airport;
using Definitions.ObjectModels.Objects.Common;
using Gui.Attributes;
using PropertyModels.ComponentModel.DataAnnotations;
using PropertyModels.Extensions;
using ReactiveUI;
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Linq;

using System.Diagnostics.CodeAnalysis;

using Gui;

namespace Gui.ViewModels;

[UnconditionalSuppressMessage("Trimming", "IL2026", Justification = TrimmingJustifications.DataAnnotations)]
public class AirportViewModel(AirportObject model)
	: BaseViewModel<AirportObject>(model)
{
	[EnumProhibitValues<AirportObjectFlags>(AirportObjectFlags.None)]
	public AirportObjectFlags Flags
	{
		get => Model.Flags;
		set => Model.Flags = value;
	}

	public int8_t MinX
	{
		get => Model.MinX;
		set => Model.MinX = value;
	}

	public int8_t MinY
	{
		get => Model.MinY;
		set => Model.MinY = value;
	}

	public int8_t MaxX
	{
		get => Model.MaxX;
		set => Model.MaxX = value;
	}

	public int8_t MaxY
	{
		get => Model.MaxY;
		set => Model.MaxY = value;
	}

	public uint16_t DesignedYear
	{
		get => Model.DesignedYear;
		set => Model.DesignedYear = value;
	}

	public uint16_t ObsoleteYear
	{
		get => Model.ObsoleteYear;
		set => Model.ObsoleteYear = value;
	}

	public uint32_t LargeTiles
	{
		get => Model.LargeTiles;
		set => Model.LargeTiles = value;
	}

	[Category("Cost")]
	public uint8_t CostIndex
	{
		get => Model.CostIndex;
		set
		{
			Model.CostIndex = value;
			RaisePropertiesChanged(nameof(BuildCostFactor), nameof(SellCostFactor));
		}
	}

	[Category("Cost"), InflatableCurrency(6, nameof(CostIndex), nameof(DesignedYear))]
	public int16_t BuildCostFactor
	{
		get => Model.BuildCostFactor;
		set => Model.BuildCostFactor = value;
	}

	[Category("Cost"), InflatableCurrency(6, nameof(CostIndex), nameof(DesignedYear))]
	public int16_t SellCostFactor
	{
		get => Model.SellCostFactor;
		set => Model.SellCostFactor = value;
	}

	[Category("Building")]
	[Length(1, AirportObjectLoader.Constants.BuildingVariationCount)]
	public BindingList<BindingList<uint8_t>> BuildingVariations { get; init; } = [with(model.BuildingComponents.BuildingVariations.Select(x => x.ToBindingListSafe()).ToBindingListSafe())];

	[Category("Building")]
	[Length(1, AirportObjectLoader.Constants.BuildingHeightCount)]
	public BindingList<uint8_t> BuildingHeights { get; init; } = model.BuildingComponents.BuildingHeights.ToBindingListSafe();

	[Category("Building")]
	[Length(1, AirportObjectLoader.Constants.BuildingAnimationCount)]
	public BindingList<BuildingPartAnimation> BuildingAnimations { get; init; } = model.BuildingComponents.BuildingAnimations.ToBindingListSafe();

	[Category("Building")]
	public BindingList<AirportBuilding> BuildingPositions { get; init; } = model.BuildingPositions.ToBindingListSafe();

	[Category("Movement")]
	public BindingList<MovementNode> MovementNodes { get; init; } = model.MovementNodes.ToBindingListSafe();

	[Category("Movement")]
	public BindingList<MovementEdge> MovementEdges { get; init; } = model.MovementEdges.ToBindingListSafe();

	[Category("Movement")]
	public uint32_t RequiredClearEdges
	{
		get => Model.RequiredClearEdges;
		set => Model.RequiredClearEdges = value;
	}
}
