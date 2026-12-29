namespace Dat.Types.Tutorial;

public enum TutorialMouseButton : uint16_t
{
	Released = 0,
	LeftPressed = 1,
	LeftReleased = 2,
	RightPressed = 3,
	RightReleased = 4,
}

public enum TutorialMouseEventKind
{
	Button,
	RightDragContinue,
	RightRelease,
}

public enum TutorialRightReleaseEncoding
{
	None = 0,
	ZeroButton = 1,
	ClearFlag = 2,
}

public sealed record TutorialMouseEvent(
	TutorialMouseEventKind Kind,
	TutorialMouseButton Button,
	ushort X,
	ushort Y,
	IReadOnlyList<ushort> RawWords,
	TutorialRightReleaseEncoding ReleaseEncoding = TutorialRightReleaseEncoding.None,
	ushort? FlagWord = null)
{
	public bool IsButton => Kind == TutorialMouseEventKind.Button;
	public bool IsRightDragContinue => Kind == TutorialMouseEventKind.RightDragContinue;
	public bool IsRightRelease => Kind == TutorialMouseEventKind.RightRelease;
	public int WordCount => RawWords.Count;

	// OpenLoco stores drag offsets as int16_t in the tutorial stream; cast back to
	// signed values when interpreting a continuing right-drag event.
	public short DragOffsetX => unchecked((short)X);
	public short DragOffsetY => unchecked((short)Y);
}
