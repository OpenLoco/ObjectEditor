namespace Definitions.ObjectModels.Objects.Road;

[Flags]
public enum RoadTraitFlags : uint16_t
{
	None = 0,
	SmallCurve = 1 << 0,
	VerySmallCurve = 1 << 1,
	Slope = 1 << 2,
	SteepSlope = 1 << 3,
	unk_04 = 1 << 4, // OpenLoco: unk4; required by company AI pathfinding
	Turnaround = 1 << 5,
	Junction = 1 << 6, // OpenLoco: unk6; overtake?
	unk_07 = 1 << 7, // OpenLoco: unk7
	unk_08 = 1 << 8, // OpenLoco: unk8; streetlight?
}
