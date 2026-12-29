using Definitions.ObjectModels;
using Definitions.ObjectModels.Graphics;
using Definitions.ObjectModels.Objects.Airport;
using Definitions.ObjectModels.Objects.Bridge;
using Definitions.ObjectModels.Objects.Building;
using Definitions.ObjectModels.Objects.Cargo;
using Definitions.ObjectModels.Objects.CliffEdge;
using Definitions.ObjectModels.Objects.Climate;
using Definitions.ObjectModels.Objects.Common;
using Definitions.ObjectModels.Objects.Competitor;
using Definitions.ObjectModels.Objects.Currency;
using Definitions.ObjectModels.Objects.Dock;
using Definitions.ObjectModels.Objects.HillShape;
using Definitions.ObjectModels.Objects.Industry;
using Definitions.ObjectModels.Objects.InterfaceSkin;
using Definitions.ObjectModels.Objects.Land;
using Definitions.ObjectModels.Objects.LevelCrossing;
using Definitions.ObjectModels.Objects.Region;
using Definitions.ObjectModels.Objects.Road;
using Definitions.ObjectModels.Objects.RoadExtra;
using Definitions.ObjectModels.Objects.RoadStation;
using Definitions.ObjectModels.Objects.Scaffolding;
using Definitions.ObjectModels.Objects.ScenarioText;
using Definitions.ObjectModels.Objects.Shared;
using Definitions.ObjectModels.Objects.Snow;
using Definitions.ObjectModels.Objects.Sound;
using Definitions.ObjectModels.Objects.Steam;
using Definitions.ObjectModels.Objects.Streetlight;
using Definitions.ObjectModels.Objects.TownNames;
using Definitions.ObjectModels.Objects.Track;
using Definitions.ObjectModels.Objects.TrackExtra;
using Definitions.ObjectModels.Objects.TrackSignal;
using Definitions.ObjectModels.Objects.TrackStation;
using Definitions.ObjectModels.Objects.Tree;
using Definitions.ObjectModels.Objects.Tunnel;
using Definitions.ObjectModels.Objects.Vehicle;
using Definitions.ObjectModels.Objects.Wall;
using Definitions.ObjectModels.Objects.Water;
using Definitions.ObjectModels.Types;
using System.Text.Json.Serialization;

namespace Definitions;

/// <summary>
/// Source-generated metadata for every object model type that can be stored as a <see cref="LocoObject"/>
/// or exported as JSON. Keeping these registrations explicit makes serialization trim-safe and guarantees
/// that the object model metadata survives trimming.
/// </summary>
[JsonSourceGenerationOptions(WriteIndented = true, AllowTrailingCommas = true)]
[JsonSerializable(typeof(LocoObject))]
[JsonSerializable(typeof(AirportObject))]
[JsonSerializable(typeof(BridgeObject))]
[JsonSerializable(typeof(BuildingObject))]
[JsonSerializable(typeof(CargoObject))]
[JsonSerializable(typeof(CliffEdgeObject))]
[JsonSerializable(typeof(ClimateObject))]
[JsonSerializable(typeof(CompetitorObject))]
[JsonSerializable(typeof(CurrencyObject))]
[JsonSerializable(typeof(DockObject))]
[JsonSerializable(typeof(HillShapesObject))]
[JsonSerializable(typeof(IndustryObject))]
[JsonSerializable(typeof(InterfaceSkinObject))]
[JsonSerializable(typeof(LandObject))]
[JsonSerializable(typeof(LevelCrossingObject))]
[JsonSerializable(typeof(RegionObject))]
[JsonSerializable(typeof(RoadExtraObject))]
[JsonSerializable(typeof(RoadObject))]
[JsonSerializable(typeof(RoadStationObject))]
[JsonSerializable(typeof(ScaffoldingObject))]
[JsonSerializable(typeof(ScenarioTextObject))]
[JsonSerializable(typeof(SnowObject))]
[JsonSerializable(typeof(SoundObject))]
[JsonSerializable(typeof(SteamObject))]
[JsonSerializable(typeof(StreetLightObject))]
[JsonSerializable(typeof(TownNamesObject))]
[JsonSerializable(typeof(TrackExtraObject))]
[JsonSerializable(typeof(TrackObject))]
[JsonSerializable(typeof(TrackSignalObject))]
[JsonSerializable(typeof(TrackStationObject))]
[JsonSerializable(typeof(TreeObject))]
[JsonSerializable(typeof(TunnelObject))]
[JsonSerializable(typeof(VehicleObject))]
[JsonSerializable(typeof(WallObject))]
[JsonSerializable(typeof(WaterObject))]
[JsonSerializable(typeof(ObjectType))]
[JsonSerializable(typeof(StringTable))]
[JsonSerializable(typeof(ImageTable))]
[JsonSerializable(typeof(ImageTableGroupConfiguration))]
[JsonSerializable(typeof(List<SpriteElementJson>))]
[JsonSerializable(typeof(TownNamesMorphemesJson))]
[JsonSerializable(typeof(List<ObjectModelHeader>))]
[JsonSerializable(typeof(ObjectModelHeader))]
[JsonSerializable(typeof(Pos2))]
[JsonSerializable(typeof(Pos3))]
[JsonSerializable(typeof(BuildingComponents))]
[JsonSerializable(typeof(CargoOffset))]
[JsonSerializable(typeof(AirportBuilding))]
[JsonSerializable(typeof(MovementNode))]
[JsonSerializable(typeof(MovementEdge))]
[JsonSerializable(typeof(IndustryObjectRandomAnimation))]
[JsonSerializable(typeof(IndustryObjectProductionRateRange))]
[JsonSerializable(typeof(SteamImageAndHeight))]
[JsonSerializable(typeof(MorphemeCategory))]
[JsonSerializable(typeof(StringTableEntry))]
[JsonSerializable(typeof(SoundEffectWaveFormat))]
[JsonSerializable(typeof(VehicleObjectCar))]
[JsonSerializable(typeof(BodySprite))]
[JsonSerializable(typeof(BogieSprite))]
[JsonSerializable(typeof(EmitterAnimation))]
[JsonSerializable(typeof(FrictionSound))]
[JsonSerializable(typeof(SimpleMotorSound))]
[JsonSerializable(typeof(GearboxMotorSound))]
[JsonSerializable(typeof(List<AirportBuilding>))]
[JsonSerializable(typeof(List<MovementNode>))]
[JsonSerializable(typeof(List<MovementEdge>))]
[JsonSerializable(typeof(List<SteamImageAndHeight>))]
[JsonSerializable(typeof(List<IndustryObjectRandomAnimation>))]
[JsonSerializable(typeof(List<IndustryObjectProductionRateRange>))]
[JsonSerializable(typeof(List<MorphemeCategory>))]
[JsonSerializable(typeof(List<VehicleObjectCar>))]
[JsonSerializable(typeof(List<BodySprite>))]
[JsonSerializable(typeof(List<BogieSprite>))]
[JsonSerializable(typeof(List<EmitterAnimation>))]
[JsonSerializable(typeof(List<List<uint8_t>>))]
[JsonSerializable(typeof(List<uint8_t[]>))]
[JsonSerializable(typeof(List<CargoCategory>[]))]
[JsonSerializable(typeof(Dictionary<CargoCategory, uint8_t>))]
[JsonSerializable(typeof(CargoOffset[][][]))]
[JsonSerializable(typeof(uint8_t[][]))]
public partial class DefinitionsJsonContext : JsonSerializerContext { }
