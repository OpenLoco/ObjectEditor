using Dat.Loaders;
using Definitions.ObjectModels.Objects.Common;
using Definitions.ObjectModels.Objects.Dock;
using Definitions.ObjectModels.Types;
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
public class DockViewModel(DockObject model)
	: BaseViewModel<DockObject>(model)
{
	[EnumProhibitValues<DockObjectFlags>(DockObjectFlags.None)]
	public DockObjectFlags Flags
	{
		get => Model.Flags;
		set => Model.Flags = value;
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

	public Pos2 BoatPosition
	{
		get => Model.BoatPosition;
		set => Model.BoatPosition = value;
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

	[Category("Cost"), InflatableCurrency(7, nameof(CostIndex), nameof(DesignedYear))]
	public int16_t BuildCostFactor
	{
		get => Model.BuildCostFactor;
		set => Model.BuildCostFactor = value;
	}

	[Category("Cost"), InflatableCurrency(7, nameof(CostIndex), nameof(DesignedYear))]
	public int16_t SellCostFactor
	{
		get => Model.SellCostFactor;
		set => Model.SellCostFactor = value;
	}

	[Category("Building")]
	[Length(1, DockObjectLoader.Constants.BuildingVariationCount)]
	public BindingList<BindingList<uint8_t>> BuildingVariations { get; init; } = [with(model.BuildingComponents.BuildingVariations.Select(x => x.ToBindingListSafe()).ToBindingListSafe())];

	[Category("Building")]
	[Length(1, DockObjectLoader.Constants.BuildingHeightCount)]
	public BindingList<uint8_t> BuildingHeights { get; init; } = model.BuildingComponents.BuildingHeights.ToBindingListSafe();

	[Category("Building")]
	[Length(1, DockObjectLoader.Constants.BuildingAnimationCount)]
	public BindingList<BuildingPartAnimation> BuildingAnimations { get; init; } = model.BuildingComponents.BuildingAnimations.ToBindingListSafe();
}
