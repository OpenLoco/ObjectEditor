using System;

namespace Dat.Types.Tutorial;

[Flags]
public enum TutorialKeyModifier : uint8_t
{
	None = 0,
	Shift = 1 << 0,
	LeftControl = 1 << 1,
	Unknown = 1 << 2,
	LeftAlt = 1 << 3,
	RightControl = 1 << 4,
	RightAlt = 1 << 5,
	Cheat = 1 << 7,
	Invalid = 0xFF,
}

public static class TutorialKeyModifierExtensions
{
	public const TutorialKeyModifier Tooltip = TutorialKeyModifier.Unknown;
	public const TutorialKeyModifier Control = TutorialKeyModifier.LeftControl | TutorialKeyModifier.RightControl;
	public const TutorialKeyModifier Alt = TutorialKeyModifier.LeftAlt | TutorialKeyModifier.RightAlt;

	public static bool HasModifier(this TutorialKeyModifier value, TutorialKeyModifier modifier)
		=> (value & modifier) == modifier;

	public static bool TriggersTooltip(this TutorialKeyModifier value)
		=> (value & TutorialKeyModifier.Unknown) != 0;
}
