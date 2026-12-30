namespace Definitions.ObjectModels.Objects.Wall;

// OpenLoco: var_09 (flags2) - none of these flags are used in Locomotion; Animated_Unused used to be animation.
[Flags]
public enum WallObjectFlags2 : uint8_t
{
	None = 0,
	Unused0 = 1 << 0,
	Unused1 = 1 << 1,
	Unused2 = 1 << 2,
	Unused3 = 1 << 3,
	Animated_Unused = 1 << 4,
}
