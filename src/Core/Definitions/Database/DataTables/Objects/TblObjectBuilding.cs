using Definitions.ObjectModels.Graphics;
using Definitions.ObjectModels.Objects.Building;
using Definitions.ObjectModels.Objects.Common;
using Definitions.ObjectModels.Types;

namespace Definitions.Database;

public class TblObjectBuilding : DbSubObject, IConvertibleToTable<TblObjectBuilding, BuildingObject>
{
	public uint16_t DesignedYear { get; set; }
	public uint16_t ObsoleteYear { get; set; }
	public BuildingObjectFlags Flags { get; set; }
	public uint8_t CostIndex { get; set; }
	public uint16_t SellCostFactor { get; set; }
	public int16_t DemolishRatingReduction { get; set; }
	public uint8_t ScaffoldingSegmentType { get; set; }
	public Colour ScaffoldingColour { get; set; }
	public uint32_t Colours { get; set; }
	public uint8_t GeneratorFunction { get; set; }
	public uint8_t AverageNumberOnMap { get; set; }

	public BuildingComponents BuildingComponents { get; set; } = new();
	public List<BuildingProducedCargo> ProducedCargo { get; set; } = [];
	public List<BuildingConsumedCargo> ConsumedCargo { get; set; } = [];
	public TownAmenityCategory TownAmenityCategory { get; set; }
	public List<ElevatorHeightSequence> ElevatorHeightSequences { get; set; } = [];

	public static TblObjectBuilding FromObject(TblObject tbl, BuildingObject obj)
		=> new()
		{
			Parent = tbl,
			DesignedYear = obj.DesignedYear,
			ObsoleteYear = obj.ObsoleteYear,
			Flags = obj.Flags,
			CostIndex = obj.CostIndex,
			SellCostFactor = obj.SellCostFactor,
			DemolishRatingReduction = obj.DemolishRatingReduction,
			ScaffoldingSegmentType = obj.ScaffoldingSegmentType,
			ScaffoldingColour = obj.ScaffoldingColour,
			Colours = obj.Colours,
			GeneratorFunction = obj.GeneratorFunction,
			AverageNumberOnMap = obj.AverageNumberOnMap,
			BuildingComponents = obj.BuildingComponents,
			ProducedCargo = obj.ProducedCargo,
			ConsumedCargo = obj.ConsumedCargo,
			TownAmenityCategory = obj.TownAmenityCategory,
			ElevatorHeightSequences = obj.ElevatorHeightSequences,
		};
}
