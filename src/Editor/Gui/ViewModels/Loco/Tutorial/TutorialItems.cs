using Dat.Types.Tutorial;
using ReactiveUI;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Gui.ViewModels.Loco.Tutorial;

public static class TutorialFormat
{
	public static string Number(int value) => value.ToString("N0", CultureInfo.InvariantCulture);

	public static string Count(int value, string singular, string? plural = null)
		=> value == 1 ? $"1 {singular}" : $"{Number(value)} {plural ?? singular + "s"}";

	public static string HexWord(ushort value) => $"0x{value:X4}";
}

public sealed class TutorialStatViewModel(string label, string value)
{
	public string Label { get; } = label;
	public string Value { get; } = value;
}

public sealed class TutorialFieldViewModel(string label, string value)
{
	public string Label { get; } = label;
	public string Value { get; } = value;
}

public sealed class TutorialDiagnosticViewModel
{
	public TutorialDiagnosticViewModel(TutorialDiagnostic diagnostic)
	{
		Diagnostic = diagnostic;
		IsError = diagnostic.Severity == TutorialDiagnosticSeverity.Error;
		SeverityText = IsError ? "Error" : "Warning";
		CodeText = diagnostic.Code.ToString();
		Message = diagnostic.Message;
		Location = $"Frame {TutorialFormat.Number(diagnostic.FrameIndex)} \u00b7 word index {TutorialFormat.Number(diagnostic.WordIndex)}";
	}

	public TutorialDiagnostic Diagnostic { get; }
	public bool IsError { get; }
	public bool IsWarning => !IsError;
	public string SeverityText { get; }
	public string CodeText { get; }
	public string Message { get; }
	public string Location { get; }
}

public sealed class TutorialMouseEventViewModel
{
	public TutorialMouseEventViewModel(TutorialMouseEvent mouseEvent)
	{
		MouseEvent = mouseEvent;
		Title = FormatTitle(mouseEvent);
		Details = FormatDetails(mouseEvent);
		RawWords = FormatRawWords(mouseEvent);
	}

	public TutorialMouseEvent MouseEvent { get; }
	public string Title { get; }
	public string Details { get; }
	public string RawWords { get; }

	static string FormatTitle(TutorialMouseEvent mouseEvent) => mouseEvent.Kind switch
	{
		TutorialMouseEventKind.RightDragContinue => "Right drag continues",
		TutorialMouseEventKind.RightRelease => mouseEvent.ReleaseEncoding switch
		{
			TutorialRightReleaseEncoding.ZeroButton => "Right drag released (zero button)",
			TutorialRightReleaseEncoding.ClearFlag => "Right drag released (flag clear)",
			_ => "Right drag released",
		},
		_ => FormatButton(mouseEvent.Button),
	};

	static string FormatButton(TutorialMouseButton button) => button switch
	{
		TutorialMouseButton.Released => "Released",
		TutorialMouseButton.LeftPressed => "Left button pressed",
		TutorialMouseButton.LeftReleased => "Left button released",
		TutorialMouseButton.RightPressed => "Right button pressed",
		TutorialMouseButton.RightReleased => "Right button released",
		_ => $"Unknown mouse button ({TutorialFormat.HexWord((ushort)button)})",
	};

	static string FormatDetails(TutorialMouseEvent mouseEvent)
	{
		if (mouseEvent.IsRightDragContinue)
		{
			return $"Drag offset: X = {mouseEvent.DragOffsetX}, Y = {mouseEvent.DragOffsetY} (raw {mouseEvent.X}, {mouseEvent.Y})";
		}

		var coordinates = $"X = {mouseEvent.X}, Y = {mouseEvent.Y}";
		return mouseEvent.ReleaseEncoding switch
		{
			TutorialRightReleaseEncoding.ZeroButton => $"{coordinates} \u00b7 release word 0x0000",
			TutorialRightReleaseEncoding.ClearFlag => $"{coordinates} \u00b7 flag word {TutorialFormat.HexWord(mouseEvent.FlagWord.GetValueOrDefault())}",
			_ => coordinates,
		};
	}

	static string FormatRawWords(TutorialMouseEvent mouseEvent)
		=> $"{TutorialFormat.Count(mouseEvent.WordCount, "word")}: [{string.Join(' ', mouseEvent.RawWords.Select(word => $"{word:X4}"))}]";
}

public sealed class TutorialFrameViewModel : ReactiveObject
{
	readonly TutorialFrame _frame;
	bool _isExpanded = true;

	public TutorialFrameViewModel(TutorialFrame frame)
	{
		_frame = frame;
		Fields =
		[
			new("Key modifier", FormatKeyModifier(frame)),
			new("Cursor", $"X = {frame.CursorX}, Y = {frame.CursorY}"),
			new("Tooltip", FormatTooltip(frame)),
			new("Right button held at end", frame.RightMouseButtonHeldAtEnd ? "Yes" : "No"),
		];
		MouseEvents = [.. frame.MouseEvents.Select(mouseEvent => new TutorialMouseEventViewModel(mouseEvent))];
	}

	public TutorialFrame Frame => _frame;
	public int Index => _frame.Index;
	public string Title => $"Frame {TutorialFormat.Number(_frame.Index)}";
	public string WordRange => _frame.WordCount == 1
		? $"word {TutorialFormat.Number(_frame.StartWordIndex)}"
		: $"words {TutorialFormat.Number(_frame.StartWordIndex)}\u2013{TutorialFormat.Number(_frame.EndWordIndex - 1)} ({TutorialFormat.Count(_frame.WordCount, "word")})";
	public string Summary => BuildSummary(_frame);
	public IReadOnlyList<TutorialFieldViewModel> Fields { get; }
	public IReadOnlyList<TutorialMouseEventViewModel> MouseEvents { get; }
	public bool HasMouseEvents => MouseEvents.Count > 0;
	public string MouseEventsEmptyText => "No mouse events in this frame.";

	public bool IsExpanded
	{
		get => _isExpanded;
		set => _ = this.RaiseAndSetIfChanged(ref _isExpanded, value);
	}

	static string BuildSummary(TutorialFrame frame)
	{
		var parts = new List<string>
		{
			$"Key: {FormatKeyModifier(frame)}",
			$"Cursor: ({frame.CursorX}, {frame.CursorY})",
		};

		if (frame.HasTooltip)
		{
			var sequence = frame.TooltipSequenceIndex.GetValueOrDefault() + 1;
			parts.Add(frame.TooltipStringId.HasValue
				? $"Tooltip #{sequence} (string {frame.TooltipStringId.Value})"
				: $"Tooltip #{sequence}");
		}

		parts.Add(TutorialFormat.Count(frame.MouseEvents.Count, "mouse event"));
		if (frame.RightMouseButtonHeldAtEnd)
		{
			parts.Add("right button held");
		}

		return string.Join(" \u00b7 ", parts);
	}

	static string FormatKeyModifier(TutorialFrame frame)
	{
		var modifier = frame.KeyModifier;
		var parts = new List<string>();
		if (modifier.HasModifier(TutorialKeyModifier.Shift))
			parts.Add("Shift");
		if (modifier.HasModifier(TutorialKeyModifier.LeftControl))
			parts.Add("Left Ctrl");
		if (modifier.HasModifier(TutorialKeyModifier.RightControl))
			parts.Add("Right Ctrl");
		if (modifier.HasModifier(TutorialKeyModifier.LeftAlt))
			parts.Add("Left Alt");
		if (modifier.HasModifier(TutorialKeyModifier.RightAlt))
			parts.Add("Right Alt");
		if (modifier.HasModifier(TutorialKeyModifier.Cheat))
			parts.Add("Cheat");
		if (modifier.HasModifier(TutorialKeyModifier.Unknown))
			parts.Add("Tooltip");
		if (parts.Count == 0)
			parts.Add("None");

		return $"{string.Join(", ", parts)} ({TutorialFormat.HexWord(frame.KeyModifierWord)})";
	}

	static string FormatTooltip(TutorialFrame frame)
	{
		if (!frame.HasTooltip)
		{
			return "None";
		}

		var sequence = frame.TooltipSequenceIndex.GetValueOrDefault() + 1;
		return frame.TooltipStringId.HasValue
			? $"#{sequence} (string {frame.TooltipStringId.Value})"
			: $"#{sequence} (start string id unknown)";
	}
}
