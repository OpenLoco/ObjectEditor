// DAT/S5 binary parsing — nullable analysis cannot reason about offset-based field population.
#pragma warning disable CS8618, CS8602, CS8604, CS8601, CS8625, CS8629

using Dat.Data;
using Dat.FileParsing;
using Definitions.ObjectModels;
using Definitions.ObjectModels.Graphics;
using Definitions.ObjectModels.Objects.Building;
using Definitions.ObjectModels.Types;
using static Dat.Loaders.BuildingObjectLoader;

namespace Dat.Loaders;

public abstract class BuildingObjectLoader : IDatObjectLoader
{
	public static class StructSizes
	{
		public const int BuildingPartAnimation = 0x02;
	}

	public static class ImageGroups
	{
		public const int Base = 4;
	}

	public static ObjectType ObjectType => ObjectType.Building;
	public static DatObjectType DatObjectType => DatObjectType.Building;

	public static LocoObject Load(Stream stream)
	{
		var initialStreamPosition = stream.Position;

		using (var br = new LocoBinaryReader(stream))
		{
			var model = new BuildingObject();

			// fixed
			br.SkipStringId(); // Name offset, not part of object definition
			br.SkipImageId(); // Image offset, not part of object definition
			var numBuildingParts = br.ReadByte();
			var numBuildingVariations = br.ReadByte();
			br.SkipPointer(); // BuildingHeights, not part of object definition
			br.SkipPointer(); // BuildingAnimations, not part of object definition
			br.SkipPointer(BuildingObject.Constants.MaxVariationsCount); // BuildingVariations, not part of object definition
			model.Colours = br.ReadUInt32();
			model.DesignedYear = br.ReadUInt16();
			model.ObsoleteYear = br.ReadUInt16();
			model.Flags = ((DatBuildingObjectFlags)br.ReadByte()).Convert();
			model.CostIndex = br.ReadByte();
			model.SellCostFactor = br.ReadUInt16();
			model.ScaffoldingSegmentType = br.ReadByte();
			model.ScaffoldingColour = (Colour)br.ReadByte();
			model.GeneratorFunction = br.ReadByte();
			model.AverageNumberOnMap = br.ReadByte();
			var producedThresholds = new uint8_t[] { br.ReadByte(), br.ReadByte() };
			br.SkipObjectId(BuildingObject.Constants.MaxProducedCargoCount);
			br.SkipObjectId(BuildingObject.Constants.MaxConsumedCargoCount);
			var producedQuantities = new uint8_t[] { br.ReadByte(), br.ReadByte() };
			var consumedQuantities = new uint8_t[] { br.ReadByte(), br.ReadByte() };
			model.DemolishRatingReduction = br.ReadInt16();
			model.TownAmenityCategory = ((DatTownAmenityCategory)br.ReadByte()).Convert();
			var numElevatorSequences = br.ReadByte();
			br.SkipPointer(BuildingObject.Constants.MaxElevatorHeightSequencesCount); // ElevatorHeightSequences, not part of object definition

			// sanity check
			ArgumentOutOfRangeException.ThrowIfNotEqual(stream.Position, initialStreamPosition + ObjectAttributes.StructSize(DatObjectType), nameof(stream.Position));

			// string table
			var stringTable = SawyerStreamReader.ReadStringTableStream(stream, ObjectAttributes.StringTable(DatObjectType), null);

			// variable
			LoadVariable(br, model, producedThresholds, producedQuantities, consumedQuantities, numBuildingParts, numBuildingVariations, numElevatorSequences);

			// image table
			var imageList = SawyerStreamReader.ReadImageTable(br).Table;

			// define groups
			var imageTable = ImageTableGrouper.CreateImageTable(model, ObjectType, imageList);

			return new LocoObject(ObjectType, model, stringTable, imageTable);
		}
	}

	private static void LoadVariable(LocoBinaryReader br, BuildingObject model, uint8_t[] producedThresholds, uint8_t[] producedQuantities, uint8_t[] consumedQuantities, byte numBuildingParts, byte numBuildingVariations, byte numElevatorSequences)
	{
		model.BuildingComponents.BuildingHeights = br.ReadBuildingHeights(numBuildingParts);
		model.BuildingComponents.BuildingAnimations = br.ReadBuildingAnimations(numBuildingParts);
		model.BuildingComponents.BuildingVariations = br.ReadBuildingVariations(numBuildingVariations);

		var producedHeaders = br.ReadS5HeaderList(BuildingObject.Constants.MaxProducedCargoCount).ToArray();
		for (var i = 0; i < producedHeaders.Length; ++i)
		{
			model.ProducedCargo.Add(new()
			{
				Cargo = producedHeaders[i],
				ProductionThreshold = producedThresholds[i],
				Quantity = producedQuantities[i],
			});
		}

		var consumedHeaders = br.ReadS5HeaderList(BuildingObject.Constants.MaxConsumedCargoCount).ToArray();
		for (var i = 0; i < consumedHeaders.Length; ++i)
		{
			model.ConsumedCargo.Add(new()
			{
				Cargo = consumedHeaders[i],
				Quantity = consumedQuantities[i],
			});
		}

		// elevator height sequences
		for (var i = 0; i < numElevatorSequences; ++i)
		{
			var size = br.ReadUInt16();
			var heights = br.ReadBytes(size);
			model.ElevatorHeightSequences.Add(new ElevatorHeightSequence { Heights = [.. heights] });
		}
	}

	public static void Save(Stream stream, LocoObject obj)
	{
		var initialStreamPosition = stream.Position;
		var model = (BuildingObject)obj.Object;

		using (var bw = new LocoBinaryWriter(stream))
		{
			bw.WriteEmptyStringId(); // Name offset, not part of object definition
			bw.WriteEmptyImageId(); // Image offset, not part of object definition
			bw.Write((uint8_t)model.BuildingComponents.BuildingAnimations.Count); // NumBuildingParts
			bw.Write((uint8_t)model.BuildingComponents.BuildingVariations.Count);
			bw.WriteEmptyPointer();
			bw.WriteEmptyPointer();
			bw.WriteEmptyPointer(BuildingObject.Constants.MaxVariationsCount);
			bw.Write(model.Colours);
			bw.Write(model.DesignedYear);
			bw.Write(model.ObsoleteYear);
			bw.Write((uint8_t)model.Flags);
			bw.Write(model.CostIndex);
			bw.Write(model.SellCostFactor);
			bw.Write(model.ScaffoldingSegmentType);
			bw.Write((uint8_t)model.ScaffoldingColour);
			bw.Write(model.GeneratorFunction);
			bw.Write(model.AverageNumberOnMap);
			for (var i = 0; i < BuildingObject.Constants.MaxProducedCargoCount; ++i)
			{
				bw.Write(i < model.ProducedCargo.Count ? model.ProducedCargo[i].ProductionThreshold : (uint8_t)0);
			}

			bw.WriteEmptyObjectId(BuildingObject.Constants.MaxProducedCargoCount);
			bw.WriteEmptyObjectId(BuildingObject.Constants.MaxConsumedCargoCount);
			for (var i = 0; i < BuildingObject.Constants.MaxProducedCargoCount; ++i)
			{
				bw.Write(i < model.ProducedCargo.Count ? model.ProducedCargo[i].Quantity : (uint8_t)0);
			}

			for (var i = 0; i < BuildingObject.Constants.MaxConsumedCargoCount; ++i)
			{
				bw.Write(i < model.ConsumedCargo.Count ? model.ConsumedCargo[i].Quantity : (uint8_t)0);
			}

			bw.Write(model.DemolishRatingReduction);
			bw.Write((uint8_t)model.TownAmenityCategory);
			bw.Write((uint8_t)model.ElevatorHeightSequences.Count);
			bw.WriteEmptyPointer(BuildingObject.Constants.MaxElevatorHeightSequencesCount); // ElevatorHeightSequences, not part of object definition

			// sanity check
			ArgumentOutOfRangeException.ThrowIfNotEqual(stream.Position, initialStreamPosition + ObjectAttributes.StructSize(DatObjectType), nameof(stream.Position));

			// string table
			SawyerStreamWriter.WriteStringTable(stream, obj.StringTable);

			// variable
			SaveVariable(model, bw);

			// image table
			SawyerStreamWriter.WriteImageTable(stream, obj.ImageTable.GraphicsElements);
		}
	}

	private static void SaveVariable(BuildingObject model, LocoBinaryWriter bw)
	{
		bw.Write(model.BuildingComponents.BuildingHeights);
		bw.Write(model.BuildingComponents.BuildingAnimations);
		bw.Write(model.BuildingComponents.BuildingVariations);
		bw.WriteS5HeaderList(model.ProducedCargo.Select(x => x.Cargo), BuildingObject.Constants.MaxProducedCargoCount);
		bw.WriteS5HeaderList(model.ConsumedCargo.Select(x => x.Cargo), BuildingObject.Constants.MaxConsumedCargoCount);

		// elevator height sequences
		foreach (var sequence in model.ElevatorHeightSequences)
		{
			bw.Write((uint16_t)sequence.Heights.Count);
			bw.Write(sequence.Heights);
		}
	}

	[Flags]
	internal enum DatBuildingObjectFlags : uint8_t
	{
		None = 0,
		LargeTile = 1 << 0, // 2x2 tile
		MiscBuilding = 1 << 1,
		Indestructible = 1 << 2,
		IsHeadquarters = 1 << 3,
		HasShadows = 1 << 4,
	}

	internal enum DatTownAmenityCategory : uint8_t
	{
		Religious = 0,
		Unk1 = 1, // No vanilla object uses this category
		Hotel = 2,
		Park = 3,
		Courthouse = 4,
		Landmark = 5, // e.g. a fountain
		Unk6 = 6,     // No vanilla object uses this category
		Unk7 = 7,     // No vanilla object uses this category
		None = 0xFF,  // Most buildings will have this category
	};
}

internal static class BuildingObjectFlagsConverter
{
	public static BuildingObjectFlags Convert(this DatBuildingObjectFlags datBuildingObjectFlags)
		=> (BuildingObjectFlags)datBuildingObjectFlags;

	public static DatBuildingObjectFlags Convert(this BuildingObjectFlags buildingObjectFlags)
		=> (DatBuildingObjectFlags)buildingObjectFlags;
}

internal static class TownAmenityCategoryConverter
{
	public static TownAmenityCategory Convert(this DatTownAmenityCategory datTownAmenityCategory)
		=> (TownAmenityCategory)datTownAmenityCategory;

	public static DatTownAmenityCategory Convert(this TownAmenityCategory townAmenityCategory)
		=> (DatTownAmenityCategory)townAmenityCategory;
}
