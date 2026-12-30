using Definitions.ObjectModels.Types;
using System.ComponentModel.DataAnnotations;

namespace Definitions.ObjectModels.Objects.Track;

public class TrackObject : ILocoStruct
{
	public TrackTraitFlags TrackPieces { get; set; }
	public TrackTraitFlags StationTrackPieces { get; set; }
	public List<ObjectModelHeader> TrackMods { get; set; } = []; // aka TrackExtraObject
	public List<ObjectModelHeader> Signals { get; set; } = [];
	public List<ObjectModelHeader> TracksAndRoads { get; set; } = [];
	public int16_t BuildCostFactor { get; set; }
	public int16_t SellCostFactor { get; set; }
	public int16_t TunnelCostFactor { get; set; }
	public uint8_t CostIndex { get; set; }
	public ObjectModelHeader Tunnel { get; set; } = null!;
	public Speed16 MaxCurveSpeed { get; set; }
	public TrackObjectFlags Flags { get; set; }
	public uint8_t VehicleDisplayListVerticalOffset { get; set; }
	public uint8_t var_06 { get; set; } // OpenLoco: var_06 (upstream unnamed)
	public List<ObjectModelHeader> Bridges { get; set; } = [];
	public List<ObjectModelHeader> Stations { get; set; } = [];

	public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
	{
		if (var_06 >= 3)
		{
			yield return new ValidationResult($"{nameof(var_06)} must be 0, 1, or 2.", [nameof(var_06)]);
		}

		if (CostIndex >= Constants.CurrencyMultiplicationFactorArraySize)
		{
			yield return new ValidationResult($"{nameof(CostIndex)} must be less than {Constants.CurrencyMultiplicationFactorArraySize}", [nameof(CostIndex)]);
		}

		if (SellCostFactor >= 0)
		{
			yield return new ValidationResult($"{nameof(SellCostFactor)} must be less than 0 {nameof(SellCostFactor)}", [nameof(SellCostFactor)]);
		}

		if (BuildCostFactor <= 0)
		{
			yield return new ValidationResult($"{nameof(BuildCostFactor)} must be greater than 0", [nameof(BuildCostFactor)]);
		}

		if (-SellCostFactor > BuildCostFactor)
		{
			yield return new ValidationResult($"-{nameof(SellCostFactor)} must be less than or equal to {nameof(BuildCostFactor)}.", [nameof(SellCostFactor), nameof(BuildCostFactor)]);
		}

		if (TunnelCostFactor <= 0)
		{
			yield return new ValidationResult($"{nameof(TunnelCostFactor)} must be positive.", [nameof(TunnelCostFactor)]);
		}

		if ((TrackPieces.HasFlag(TrackTraitFlags.Diagonal) || TrackPieces.HasFlag(TrackTraitFlags.LargeCurve)) && (TrackPieces.HasFlag(TrackTraitFlags.OneSided) || TrackPieces.HasFlag(TrackTraitFlags.VerySmallCurve)))
		{
			yield return new ValidationResult($"{nameof(TrackPieces)} cannot include {TrackTraitFlags.Diagonal} or {TrackTraitFlags.LargeCurve} if it also includes {TrackTraitFlags.OneSided} or {TrackTraitFlags.VerySmallCurve}.", [nameof(TrackPieces)]);
		}

		if (Bridges.Count > 7)
		{
			yield return new ValidationResult($"{nameof(Bridges)} can contain at most 7 entries.", [nameof(Bridges)]);
		}

		if (Stations.Count > 7)
		{
			yield return new ValidationResult($"{nameof(Stations)} can contain at most 7 entries.", [nameof(Stations)]);
		}
	}
}
