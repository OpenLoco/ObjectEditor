using Dat.Loaders;
using Definitions.ObjectModels.Graphics;
using Definitions.ObjectModels.Objects.Common;
using Definitions.ObjectModels.Objects.Industry;
using Definitions.ObjectModels.Types;
using Gui.Attributes;
using PropertyModels.ComponentModel.DataAnnotations;
using PropertyModels.Extensions;
using ReactiveUI;
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Linq;

namespace Gui.ViewModels;

public class IndustryViewModel(IndustryObject model)
	: BaseViewModel<IndustryObject>(model)
{
	WallReferenceViewModel? buildingWall = model.BuildingWall is { } buildingWallModel ? new(buildingWallModel) : null;
	WallReferenceViewModel? buildingWallEntrance = model.BuildingWallEntrance is { } buildingWallEntranceModel ? new(buildingWallEntranceModel) : null;

	[Description("Total industries of this type that can be created in a scenario. Note: this is not directly comparable to total industries and varies based on scenario total industries cap settings. At low industries cap this value is ~3x the amount of industries in a scenario.")]
	public uint8_t TotalOfTypeInScenario
	{
		get => Model.TotalOfTypeInScenario;
		set => Model.TotalOfTypeInScenario = value;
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

	[EnumProhibitValues<IndustryObjectFlags>(IndustryObjectFlags.None)]
	public IndustryObjectFlags Flags
	{
		get => Model.Flags;
		set => Model.Flags = value;
	}

	[Description("Bitset")]
	public Colour MapColour
	{
		get => Model.MapColour;
		set => Model.MapColour = value;
	}

	[Description("Bitset")]
	public uint32_t Colours
	{
		get => Model.Colours;
		set => Model.Colours = value;
	}

	[Category("Production")]
	public BindingList<IndustryObjectProductionRateRange> InitialProductionRate { get; init; } = [with(model.InitialProductionRate)];

	[Category("Production")]
	[Length(0, IndustryObjectLoader.Constants.MaxProducedCargoType)]
	public ObjectReferenceList<CargoReferenceViewModel> ProducedCargo { get; init; } = new(model.ProducedCargo, h => new CargoReferenceViewModel(h), list => model.ProducedCargo = [.. list]);

	[Category("Production")]
	[Length(0, IndustryObjectLoader.Constants.MaxRequiredCargoType)]
	public ObjectReferenceList<CargoReferenceViewModel> RequiredCargo { get; init; } = new(model.RequiredCargo, h => new CargoReferenceViewModel(h), list => model.RequiredCargo = [.. list]);

	[Category("Production")]
	public uint8_t MonthlyClosureChance
	{
		get => Model.MonthlyClosureChance;
		set => Model.MonthlyClosureChance = value;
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

	[Category("Cost"), InflatableCurrency(3, nameof(CostIndex), nameof(DesignedYear))]
	public int16_t BuildCostFactor
	{
		get => Model.BuildCostFactor;
		set => Model.BuildCostFactor = value;
	}

	[Category("Cost"), InflatableCurrency(3, nameof(CostIndex), nameof(DesignedYear))]
	public int16_t SellCostFactor
	{
		get => Model.SellCostFactor;
		set => Model.SellCostFactor = value;
	}

	[Category("Farm")]
	public uint8_t FarmTileNumImageAngles
	{
		get => Model.FarmTileNumImageAngles;
		set => Model.FarmTileNumImageAngles = value;
	}

	[Category("Farm")]
	public uint8_t FarmGrowthStageWithNoProduction
	{
		get => Model.FarmGrowthStageWithNoProduction;
		set => Model.FarmGrowthStageWithNoProduction = value;
	}

	[Category("Farm")]
	public uint8_t FarmNumFields
	{
		get => Model.FarmNumFields;
		set => Model.FarmNumFields = value;
	}

	[Category("Farm")]
	public uint8_t FarmNumStagesOfGrowth
	{
		get => Model.FarmNumStagesOfGrowth;
		set => Model.FarmNumStagesOfGrowth = value;
	}

	[Category("Building")]
	[Length(IndustryObjectLoader.Constants.AnimationSequencesCount, IndustryObjectLoader.Constants.AnimationSequencesCount)]
	public BindingList<BindingList<uint8_t>> AnimationSequences { get; init; } = [.. model.AnimationSequences.Select(x => x.Frames.ToBindingList())];

	[Category("Building")]
	[Length(1, IndustryObjectLoader.Constants.BuildingVariationCount)]
	public BindingList<BindingList<uint8_t>> BuildingVariations { get; init; } = [.. model.BuildingComponents.BuildingVariations.Select(x => x.PartIndices.ToBindingList())];

	[Category("Building")]
	[Length(1, IndustryObjectLoader.Constants.BuildingHeightCount)]
	public BindingList<uint8_t> BuildingHeights { get; init; } = model.BuildingComponents.BuildingHeights.ToBindingList();

	[Category("Building")]
	[Length(1, IndustryObjectLoader.Constants.BuildingAnimationCount)]
	public BindingList<BuildingPartAnimation> BuildingAnimations { get; init; } = model.BuildingComponents.BuildingAnimations.ToBindingList();

	[Category("Building")]
	public uint8_t MinNumBuildings
	{
		get => Model.MinNumBuildings;
		set => Model.MinNumBuildings = value;
	}

	[Category("Building")]
	public uint8_t MaxNumBuildings
	{
		get => Model.MaxNumBuildings;
		set => Model.MaxNumBuildings = value;
	}

	[Category("Building")]
	[Description("Building variation indices used when constructing this industry.")]
	public BindingList<uint8_t> BuildingTypes { get; init; } = model.BuildingTypes.ToBindingList();

	[Category("Building")]
	public uint32_t BuildingSizeFlags
	{
		get => Model.BuildingSizeFlags;
		set => Model.BuildingSizeFlags = value;
	}

	[Category("Building")]
	public uint8_t ScaffoldingSegmentType
	{
		get => Model.ScaffoldingSegmentType;
		set => Model.ScaffoldingSegmentType = value;
	}

	[Category("Building")]
	public Colour ScaffoldingColour
	{
		get => Model.ScaffoldingColour;
		set => Model.ScaffoldingColour = value;
	}

	[Category("Building")]
	[Length(0, IndustryObjectLoader.Constants.MaxWallTypeCount)]
	public ObjectReferenceList<WallReferenceViewModel> WallTypes { get; init; } = new(model.WallTypes, h => new WallReferenceViewModel(h), list => model.WallTypes = [.. list]);

	[Category("Building")]
	public WallReferenceViewModel? BuildingWall
	{
		get => buildingWall;
		set
		{
			buildingWall = value;
			Model.BuildingWall = value?.Model;
		}
	}

	[Category("Building")]
	public WallReferenceViewModel? BuildingWallEntrance
	{
		get => buildingWallEntrance;
		set
		{
			buildingWallEntrance = value;
			Model.BuildingWallEntrance = value?.Model;
		}
	}

	[Category("Building")]
	public BindingList<IndustryObjectRandomAnimation> RandomAnimations { get; init; } = model.RandomAnimations.ToBindingList();

	[Category("Farm")]
	public uint8_t NumFarmTileImages
	{
		get => Model.NumFarmTileImages;
		set => Model.NumFarmTileImages = value;
	}

	public override void SynchronizeToModel()
	{
		ProducedCargo.Synchronize();
		RequiredCargo.Synchronize();
		WallTypes.Synchronize();
		Model.AnimationSequences = [.. AnimationSequences.Select(x => new IndustryAnimationSequence { Frames = [.. x] })];
		Model.BuildingComponents.BuildingVariations = [.. BuildingVariations.Select(x => new BuildingVariation { PartIndices = [.. x] })];
		Model.BuildingTypes = [.. BuildingTypes];
		Model.RandomAnimations = [.. RandomAnimations];
	}
}
