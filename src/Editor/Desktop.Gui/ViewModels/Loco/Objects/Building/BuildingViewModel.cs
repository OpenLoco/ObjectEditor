using Definitions.ObjectModels.Graphics;
using Definitions.ObjectModels.Objects.Building;
using Definitions.ObjectModels.Objects.Common;
using Definitions.ObjectModels.Types;
using Gui.Attributes;
using PropertyModels.ComponentModel.DataAnnotations;
using PropertyModels.Extensions;
using ReactiveUI;
using System.Collections.Generic;
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Linq;

namespace Gui.ViewModels.Loco.Objects.Building;

public class BuildingViewModel : BaseViewModel<BuildingObject>
{
	public BuildingViewModel(BuildingObject model) : base(model)
	{
		ProducedCargo = [.. model.ProducedCargo.Select(x => new BuildingProducedCargoViewModel(x))];
		ConsumedCargo = [.. model.ConsumedCargo.Select(x => new BuildingConsumedCargoViewModel(x))];

		BuildingVariations = [.. model.BuildingComponents.BuildingVariations.Select(x => x.PartIndices.ToBindingList())];
		BuildingHeights = model.BuildingComponents.BuildingHeights.ToBindingList();
		BuildingAnimations = model.BuildingComponents.BuildingAnimations.ToBindingList();

		ElevatorSequence1 = CreateElevatorSequence(model.ElevatorHeightSequences, 0);
		ElevatorSequence2 = CreateElevatorSequence(model.ElevatorHeightSequences, 1);
		ElevatorSequence3 = CreateElevatorSequence(model.ElevatorHeightSequences, 2);
		ElevatorSequence4 = CreateElevatorSequence(model.ElevatorHeightSequences, 3);

		#region Building Components Synchronization

		// Subscribe to BuildingVariations changes (including nested lists)
		BuildingVariations.ListChanged += OnBuildingVariationsChanged;
		foreach (var variation in BuildingVariations)
		{
			variation.ListChanged += OnBuildingVariationItemChanged;
		}

		// Subscribe to BuildingHeights changes
		BuildingHeights.ListChanged += OnBuildingHeightsChanged;

		// Subscribe to BuildingAnimations changes
		BuildingAnimations.ListChanged += OnBuildingAnimationsChanged;

		#endregion
	}

	public override void SynchronizeToModel()
	{
		Model.ProducedCargo = [.. ProducedCargo.Where(x => x.HasCargo).Select(x => x.Model)];
		Model.ConsumedCargo = [.. ConsumedCargo.Where(x => x.HasCargo).Select(x => x.Model)];
	}

	static BindingList<byte>? CreateElevatorSequence(List<ElevatorHeightSequence> sequences, int index)
		=> index < sequences.Count ? sequences[index].Heights.ToBindingList() : null;

	void OnBuildingVariationsChanged(object? sender, ListChangedEventArgs e)
	{
		// Only handle when the outer list itself changes, not when inner list items change
		if (e.ListChangedType == ListChangedType.ItemAdded && e.NewIndex >= 0 && e.NewIndex < BuildingVariations.Count)
		{
			BuildingVariations[e.NewIndex].ListChanged += OnBuildingVariationItemChanged;
			SynchronizeBuildingComponentsToModel();
			NotifyBuildingChanged();
		}
		else if (e.ListChangedType == ListChangedType.ItemDeleted)
		{
			SynchronizeBuildingComponentsToModel();
			NotifyBuildingChanged();
		}
		else if (e.ListChangedType == ListChangedType.Reset)
		{
			// Re-subscribe to all items after reset
			foreach (var variation in BuildingVariations)
			{
				variation.ListChanged += OnBuildingVariationItemChanged;
			}

			SynchronizeBuildingComponentsToModel();
			NotifyBuildingChanged();
		}
		// Ignore ItemChanged events as they're handled by OnBuildingVariationItemChanged
	}

	void OnBuildingVariationItemChanged(object? sender, ListChangedEventArgs e)
	{
		SynchronizeBuildingComponentsToModel();
		NotifyBuildingChanged();
	}

	void OnBuildingHeightsChanged(object? sender, ListChangedEventArgs e)
	{
		SynchronizeBuildingComponentsToModel();
		NotifyBuildingChanged();
	}

	void OnBuildingAnimationsChanged(object? sender, ListChangedEventArgs e)
	{
		SynchronizeBuildingComponentsToModel();
		NotifyBuildingChanged();
	}

	void SynchronizeBuildingComponentsToModel()
	{
		Model.BuildingComponents.BuildingVariations = ToBuildingVariations();
		Model.BuildingComponents.BuildingHeights = [.. BuildingHeights];
		Model.BuildingComponents.BuildingAnimations = [.. BuildingAnimations];
	}

	List<BuildingVariation> ToBuildingVariations()
		=> [.. BuildingVariations.Select(x => new BuildingVariation { PartIndices = [.. x] })];

	void NotifyBuildingChanged()
	{
		MessageBus.Current.SendMessage(new BuildingComponents()
		{
			BuildingAnimations = [.. BuildingAnimations],
			BuildingHeights = [.. BuildingHeights],
			BuildingVariations = ToBuildingVariations()
		});
	}

	[EnumProhibitValues<BuildingObjectFlags>(BuildingObjectFlags.None)]
	public BuildingObjectFlags Flags
	{
		get => Model.Flags;
		set => Model.Flags = value;
	}

	[Description("Bitset")]
	public uint32_t Colours
	{
		get => Model.Colours;
		set => Model.Colours = value;
	}

	public Colour ScaffoldingColour
	{
		get => Model.ScaffoldingColour;
		set => Model.ScaffoldingColour = value;
	}

	public uint8_t ScaffoldingSegmentType
	{
		get => Model.ScaffoldingSegmentType;
		set => Model.ScaffoldingSegmentType = value;
	}

	public uint8_t GeneratorFunction
	{
		get => Model.GeneratorFunction;
		set => Model.GeneratorFunction = value;
	}

	public uint8_t AverageNumberOnMap
	{
		get => Model.AverageNumberOnMap;
		set => Model.AverageNumberOnMap = value;
	}

	[Category("Stats")]
	public int16_t DemolishRatingReduction
	{
		get => Model.DemolishRatingReduction;
		set => Model.DemolishRatingReduction = value;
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

	[Category("Cost")]
	public uint8_t CostIndex
	{
		get => Model.CostIndex;
		set => Model.CostIndex = value;
	}

	[Category("Cost"), InflatableCurrency(8, nameof(CostIndex))]
	public uint16_t SellCostFactor
	{
		get => Model.SellCostFactor;
		set => Model.SellCostFactor = value;
	}

	[Category("Production"), Length(0, BuildingObject.Constants.MaxProducedCargoCount)]
	public BindingList<BuildingProducedCargoViewModel> ProducedCargo { get; set; }

	[Category("Production"), Length(0, BuildingObject.Constants.MaxConsumedCargoCount)]
	public BindingList<BuildingConsumedCargoViewModel> ConsumedCargo { get; set; }

	[Category("Building"), Length(1, BuildingObject.Constants.MaxVariationsCount)]
	public BindingList<BindingList<uint8_t>> BuildingVariations { get; init; }

	[Category("Building"), Length(1, BuildingObject.Constants.MaxHeightsCount)]
	public BindingList<uint8_t> BuildingHeights { get; init; }

	[Category("Building"), Length(1, BuildingObject.Constants.MaxAnimationsCount)]
	public BindingList<BuildingPartAnimation> BuildingAnimations { get; init; }

	// note: these height sequences are massive. BLDCTY28 has 2 sequences, 512 in length and 1024 in length. Avalonia PropertyGrid takes 30+ seconds to render this. todo: don't use property grid in future

	[Category("Elevator"), Browsable(false)]
	public BindingList<uint8_t>? ElevatorSequence1 { get; init; }

	[Category("Elevator"), Browsable(false)]
	public BindingList<uint8_t>? ElevatorSequence2 { get; init; }

	[Category("Elevator"), Browsable(false)]
	public BindingList<uint8_t>? ElevatorSequence3 { get; init; }

	[Category("Elevator"), Browsable(false)]
	public BindingList<uint8_t>? ElevatorSequence4 { get; init; }

	public TownAmenityCategory TownAmenityCategory
	{
		get => Model.TownAmenityCategory;
		set => Model.TownAmenityCategory = value;
	}
}
