namespace Dat.Types.Tutorial;

public enum TutorialDiagnosticSeverity
{
	Warning,
	Error,
}

public enum TutorialDiagnosticCode
{
	TruncatedCursor,
	TruncatedMouseInput,
	UnexpectedKeyModifierWord,
	UnexpectedMouseButton,
}

public sealed record TutorialDiagnostic(
	TutorialDiagnosticSeverity Severity,
	TutorialDiagnosticCode Code,
	string Message,
	int WordIndex,
	int FrameIndex);

public sealed record TutorialFile(
	string? FileName,
	int? TutorialNumber,
	ushort? StartStringId,
	int RawByteLength,
	int RawWordCount,
	IReadOnlyList<TutorialFrame> Frames,
	IReadOnlyList<TutorialDiagnostic> Diagnostics)
{
	public int FrameCount => Frames.Count;
	public int TooltipCount => Frames.Count(frame => frame.HasTooltip);
	public int MouseEventCount => Frames.Sum(frame => frame.MouseEvents.Count);
	public bool HasFrames => Frames.Count > 0;
	public bool HasDiagnostics => Diagnostics.Count > 0;
	public bool HasErrors => Diagnostics.Any(diagnostic => diagnostic.Severity == TutorialDiagnosticSeverity.Error);
	public bool IsTruncated => HasErrors;
	public int DecodedWordCount => Frames.Sum(frame => frame.WordCount);
	public int UnparsedWordCount => RawWordCount - DecodedWordCount;
	public bool HasUnparsedWords => UnparsedWordCount > 0;
}
