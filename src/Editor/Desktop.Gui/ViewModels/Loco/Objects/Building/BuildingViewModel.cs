using Definitions.ObjectModels.Graphics;
using Definitions.ObjectModels.Objects.Building;
using Definitions.ObjectModels.Objects.Common;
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

namespace Gui.ViewModels.Loco.Objects.Building;

[UnconditionalSuppressMessage("Trimming", "IL2026", Justification = TrimmingJustifications.BindingList)]
public class BuildingViewModel : BaseViewModel<BuildingObject>
{
	public BuildingViewModel(BuildingObject model) : base(model)
	{
		ProducedQuantity = [with(model.ProducedQuantity)];
		ProducedCargoType = new(model.ProducedCargoType, h => new CargoReferenceViewModel(h), list => model.ProducedCargoType = [.. list]);
		ConsumedCargoType = new(model.ConsumedCargoType, h => new CargoReferenceViewModel(h), list => model.ConsumedCargoType = [.. list]);
		ProducedCargoQuantity = [with(model.ProducedCargoQuantity)];
		ConsumedCargoQuantity = [with(model.ConsumedCargoQuantity)];

		BuildingVariations = [with(model.BuildingComponents.BuildingVariations.Select(x => x.ToBindingListSafe()).ToBindingListSafe())];
		BuildingHeights = model.BuildingComponents.BuildingHeights.ToBindingListSafe();
		BuildingAnimations = model.BuildingComponents.BuildingAnimations.ToBindingListSafe();

		ElevatorSequence1 = model.ElevatorHeightSequences.Count > 0 ? new(model.ElevatorHeightSequences[0]) : null;
		ElevatorSequence2 = model.ElevatorHeightSequences.Count > 1 ? new(model.ElevatorHeightSequences[1]) : null;
		ElevatorSequence3 = model.ElevatorHeightSequences.Count > 2 ? new(model.ElevatorHeightSequences[2]) : null;
		ElevatorSequence4 = model.ElevatorHeightSequences.Count > 3 ? new(model.ElevatorHeightSequences[3]) : null;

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
		ProducedCargoType.Synchronize();
		ConsumedCargoType.Synchronize();
	}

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
		Model.BuildingComponents.BuildingVariations = [.. BuildingVariations.Select(x => x.ToList())];
		Model.BuildingComponents.BuildingHeights = [.. BuildingHeights];
		Model.BuildingComponents.BuildingAnimations = [.. BuildingAnimations];
	}

	void NotifyBuildingChanged()
	{
		MessageBus.Current.SendMessage(new BuildingComponents()
		{
			BuildingAnimations = [.. BuildingAnimations],
			BuildingHeights = [.. BuildingHeights],
			BuildingVariations = [.. BuildingVariations.Select(x => x.ToList())]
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

	[Category("Production"), Length(1, BuildingObject.Constants.MaxProducedCargoType)] public BindingList<uint8_t> ProducedQuantity { get; set; }
	[Category("Production"), Length(0, BuildingObject.Constants.MaxProducedCargoType)] public ObjectReferenceList<CargoReferenceViewModel> ProducedCargoType { get; set; }
	[Category("Production"), Length(0, BuildingObject.Constants.MaxProducedCargoType)] public ObjectReferenceList<CargoReferenceViewModel> ConsumedCargoType { get; set; }
	[Category("Production"), Length(1, BuildingObject.Constants.MaxProducedCargoType)] public BindingList<uint8_t> ProducedCargoQuantity { get; set; }
	[Category("Production"), Length(1, BuildingObject.Constants.MaxProducedCargoType)] public BindingList<uint8_t> ConsumedCargoQuantity { get; set; }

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
