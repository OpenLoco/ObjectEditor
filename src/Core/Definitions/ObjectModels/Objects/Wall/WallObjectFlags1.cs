namespace Definitions.ObjectModels.Objects.Wall;

[Flags]
public enum WallObjectFlags1 : uint8_t
{
	None = 0,
	HasPrimaryColour = 1 << 0,
	HasGlass = 1 << 1, // OpenLoco: hasGlass; unused? only for rct2?
	OnlyOnLevelLand = 1 << 2,
	DoubleSided = 1 << 3, // OpenLoco: twoSided; unused? only for rct2?
	AnimatedDoor_Unused = 1 << 4, // OpenLoco: unk4 (isAnimatedDoor, not used in Locomotion)
	Unused5 = 1 << 5, // OpenLoco: unk5; unused
	HasSecondaryColour = 1 << 6,
	HasTertiaryColour_Unsupported = 1 << 7, // OpenLoco: hasTertiaryColour; not usable in Locomotion as only 2 remaps work
}
