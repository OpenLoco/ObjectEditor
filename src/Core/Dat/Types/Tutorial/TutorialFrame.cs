namespace Dat.Types.Tutorial;

public sealed record TutorialFrame(
	int Index,
	int StartWordIndex,
	int WordCount,
	ushort KeyModifierWord,
	TutorialKeyModifier KeyModifier,
	ushort CursorX,
	ushort CursorY,
	int? TooltipSequenceIndex,
	ushort? TooltipStringId,
	IReadOnlyList<TutorialMouseEvent> MouseEvents,
	bool RightMouseButtonHeldAtEnd)
{
	public bool HasTooltip => TooltipSequenceIndex.HasValue;
	public bool HasMouseEvents => MouseEvents.Count > 0;
	public int MouseEventCount => MouseEvents.Count;
	public int EndWordIndex => StartWordIndex + WordCount;
}
