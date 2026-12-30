using Definitions.ObjectModels.Objects.Cargo;
using Definitions.ObjectModels.Types;
using System.ComponentModel.DataAnnotations;

namespace Definitions.ObjectModels.Objects.Vehicle;

public class VehicleObject : ILocoStruct
{
	public TransportMode Mode { get; set; }
	public VehicleType Type { get; set; }
	public ObjectModelHeader? RoadOrTrackType { get; set; }
	public object_id TrackTypeId { get; set; }
	public uint8_t CostIndex { get; set; }
	public int16_t CostFactor { get; set; }
	public uint8_t Reliability { get; set; }
	public uint8_t RunCostIndex { get; set; }
	public int16_t RunCostFactor { get; set; }
	public CompanyColourType CompanyColourSchemeIndex { get; set; }
	public List<ObjectModelHeader> CompatibleVehicles { get; set; } = [];
	public List<ObjectModelHeader> RequiredTrackExtras { get; set; } = [];
	public List<VehicleObjectCar> CarComponents { get; set; } = [];
	public List<BodySprite> BodySprites { get; set; } = [];
	public List<BogieSprite> BogieSprites { get; set; } = [];
	public uint16_t Power { get; set; }
	public Speed16 Speed { get; set; }
	public Speed16 RackSpeed { get; set; }
	public uint16_t Weight { get; set; }
	public VehicleObjectFlags Flags { get; set; }
	public List<VehicleCargoSlot> CargoSlots { get; set; } = [];
	public Dictionary<CargoCategory, uint8_t> CargoTypeSpriteOffsets { get; set; } = [];
	public List<EmitterAnimation> ParticleEmitters { get; set; } = [];
	public uint8_t ShipWakeSpacing { get; set; } // the distance between each wake of the boat. 0 will be a single wake. anything > 0 gives dual wakes
	public uint16_t DesignedYear { get; set; }
	public uint16_t ObsoleteYear { get; set; }
	public ObjectModelHeader? RackRail { get; set; }
	// the driving sound can only be one of these 3 sound types
	public DrivingSoundType DrivingSoundType { get; set; }
	public FrictionSound? FrictionSound { get; set; }
	public SimpleMotorSound? SimpleMotorSound { get; set; }
	public GearboxMotorSound? GearboxMotorSound { get; set; }
	public ObjectModelHeader? DrivingSound { get; set; }
	public List<ObjectModelHeader> StartSounds { get; set; } = [];
	public List<ObjectModelHeader> CrossingSounds { get; set; } = [];

	public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
	{
		if (CostIndex >= Constants.CurrencyMultiplicationFactorArraySize)
		{
			yield return new ValidationResult($"{nameof(CostIndex)} must be less than {Constants.CurrencyMultiplicationFactorArraySize}", [nameof(CostIndex)]);
		}

		if (RunCostIndex > 32)
		{
			yield return new ValidationResult($"{nameof(RunCostIndex)} must be between 0 and 32 inclusive.", [nameof(RunCostIndex)]);
		}

		if (CostFactor <= 0)
		{
			yield return new ValidationResult($"{nameof(CostFactor)} must be positive.", [nameof(CostFactor)]);
		}

		if (RunCostFactor < 0)
		{
			yield return new ValidationResult($"{nameof(RunCostFactor)} must be non-negative.", [nameof(RunCostFactor)]);
		}

		if (Flags.HasFlag(VehicleObjectFlags.AnyRoadType))
		{
			if (RequiredTrackExtras.Count != 0)
			{
				yield return new ValidationResult($"{nameof(RequiredTrackExtras)} must be empty if {nameof(VehicleObjectFlags.AnyRoadType)} is set.", [nameof(RequiredTrackExtras), nameof(Flags)]);
			}

			if (Flags.HasFlag(VehicleObjectFlags.RackRail))
			{
				yield return new ValidationResult($"{nameof(Flags)} cannot have both {nameof(VehicleObjectFlags.AnyRoadType)} and {nameof(VehicleObjectFlags.RackRail)} set.", [nameof(Flags)]);
			}
		}

		if (RequiredTrackExtras.Count > 4)
		{
			yield return new ValidationResult($"{nameof(RequiredTrackExtras)} must have at most 4 entries.", [nameof(RequiredTrackExtras)]);
		}

		if (CargoSlots.Count > 2)
		{
			yield return new ValidationResult($"{nameof(CargoSlots)} must have at most 2 entries.", [nameof(CargoSlots)]);
		}

		foreach (var cargoSlot in CargoSlots)
		{
			foreach (var result in cargoSlot.Validate(validationContext))
			{
				yield return result;
			}
		}

		if (CompatibleVehicles.Count > 8)
		{
			yield return new ValidationResult($"{nameof(CompatibleVehicles)} must have at most 8 entries.", [nameof(CompatibleVehicles)]);
		}

		if (RackSpeed > Speed)
		{
			yield return new ValidationResult($"{nameof(RackSpeed)} must be less than or equal to {nameof(Speed)}.", [nameof(RackSpeed), nameof(Speed)]);
		}

		if (ParticleEmitters.Count > 2)
		{
			yield return new ValidationResult($"{nameof(ParticleEmitters)} must have at most 2 entries.", [nameof(ParticleEmitters)]);
		}

		foreach (var emitter in ParticleEmitters)
		{
			foreach (var result in emitter.Validate(validationContext))
			{
				yield return result;
			}
		}

		foreach (var bodySprite in BodySprites)
		{
			foreach (var result in bodySprite.Validate(validationContext))
			{
				yield return result;
			}
		}

		foreach (var bogieSprite in BogieSprites)
		{
			foreach (var result in bogieSprite.Validate(validationContext))
			{
				yield return result;
			}
		}

		{
			if (CrossingSounds.Count > 1)
			{
				yield return new ValidationResult($"{nameof(CrossingSounds)}  must have at most 1 entry.", [nameof(CrossingSounds)]);
			}

			if (StartSounds.Count > 3)
			{
				yield return new ValidationResult($"{nameof(StartSounds)} must have at most 3 entries.", [nameof(StartSounds)]);
			}

			if (StartSounds.Count + CrossingSounds.Count > 3)
			{
				yield return new ValidationResult($"{nameof(StartSounds)} and {nameof(CrossingSounds)} combined must have at most 3 entries.", [nameof(StartSounds), nameof(CrossingSounds)]);
			}
		}
	}
}
