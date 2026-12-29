using Dat.Types.Tutorial;

namespace Dat.FileParsing;

public static class TutorialFileParser
{
	public const int FirstTutorialNumber = 1;
	public const int LastTutorialNumber = 3;
	public const ushort Tutorial1StartStringId = 1882;
	public const ushort Tutorial2StartStringId = 1899;
	public const ushort Tutorial3StartStringId = 1910;

	const ushort RightDragContinueFlag = 0x80;

	public static TutorialFile ParseFile(string path, int? tutorialNumber = null)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(path);
		var bytes = File.ReadAllBytes(path);
		return Parse(bytes, tutorialNumber ?? InferTutorialNumber(path), Path.GetFileName(path));
	}

	public static TutorialFile Parse(byte[] data, int? tutorialNumber = null, string? fileName = null)
	{
		ArgumentNullException.ThrowIfNull(data);
		return Parse(data.AsSpan(), tutorialNumber, fileName);
	}

	public static TutorialFile Parse(ReadOnlySpan<byte> data, int? tutorialNumber = null, string? fileName = null)
	{
		if ((data.Length & 1) != 0)
		{
			throw new InvalidDataException($"Tutorial file has an odd byte length ({data.Length}); tutorial streams are little-endian 16-bit words and must have an even length.");
		}

		var words = new ushort[data.Length / 2];
		for (var i = 0; i < words.Length; i++)
		{
			words[i] = (ushort)(data[i * 2] | (data[(i * 2) + 1] << 8));
		}

		return ParseWords(words, tutorialNumber, fileName);
	}

	public static TutorialFile ParseWords(ReadOnlySpan<ushort> words, int? tutorialNumber = null, string? fileName = null)
	{
		tutorialNumber ??= InferTutorialNumber(fileName);
		if (tutorialNumber is < FirstTutorialNumber or > LastTutorialNumber)
		{
			tutorialNumber = null;
		}

		var startStringId = GetStartStringId(tutorialNumber);
		var frames = new List<TutorialFrame>();
		var diagnostics = new List<TutorialDiagnostic>();
		var position = 0;
		var tooltipCount = 0;
		var rightMousePressed = false;

		while (position < words.Length)
		{
			var frameIndex = frames.Count;
			var frameStart = position;
			var truncated = false;

			var keyModifierWord = words[position++];

			if (keyModifierWord > byte.MaxValue)
			{
				diagnostics.Add(new TutorialDiagnostic(
					TutorialDiagnosticSeverity.Warning,
					TutorialDiagnosticCode.UnexpectedKeyModifierWord,
					$"Frame {frameIndex} key modifier word 0x{keyModifierWord:X4} at word index {frameStart} exceeds the 8-bit KeyModifier range; only its low byte 0x{(byte)keyModifierWord:X2} is used.",
					frameStart,
					frameIndex));
			}

			var keyModifier = (TutorialKeyModifier)(byte)keyModifierWord;

			int? tooltipSequenceIndex = null;
			ushort? tooltipStringId = null;
			if (keyModifier.TriggersTooltip())
			{
				tooltipSequenceIndex = tooltipCount;
				if (startStringId.HasValue)
				{
					tooltipStringId = (ushort)(startStringId.Value + tooltipCount);
				}

				tooltipCount++;
			}

			var cursorStart = position;
			if (!TryReadWord(words, ref position, out var cursorX) || !TryReadWord(words, ref position, out var cursorY))
			{
				AddTruncated(diagnostics, frameIndex, TutorialDiagnosticCode.TruncatedCursor, cursorStart, 2, words.Length, "cursor X/Y coordinates");
				break;
			}

			var mouseEvents = new List<TutorialMouseEvent>();
			while (true)
			{
				if (rightMousePressed)
				{
					var dragButtonStart = position;
					if (!TryReadWord(words, ref position, out var dragButtonWord))
					{
						AddTruncated(diagnostics, frameIndex, TutorialDiagnosticCode.TruncatedMouseInput, dragButtonStart, 1, words.Length, "right-drag button word");
						truncated = true;
						break;
					}

					if (dragButtonWord == (ushort)TutorialMouseButton.Released)
					{
						var zeroReleaseStart = position;
						if (!TryReadWord(words, ref position, out var zeroReleaseX) || !TryReadWord(words, ref position, out var zeroReleaseY))
						{
							AddTruncated(diagnostics, frameIndex, TutorialDiagnosticCode.TruncatedMouseInput, zeroReleaseStart, 2, words.Length, "right mouse release X/Y coordinates");
							truncated = true;
							break;
						}

						mouseEvents.Add(new TutorialMouseEvent(
							TutorialMouseEventKind.RightRelease,
							TutorialMouseButton.Released,
							zeroReleaseX,
							zeroReleaseY,
							[dragButtonWord, zeroReleaseX, zeroReleaseY],
							TutorialRightReleaseEncoding.ZeroButton));

						rightMousePressed = false;

						// nextMouseInput returns RightReleased (not Released), so Ui::handleInput loops
						// again; the flag is cleared now, so the next iteration uses normal mode.
						continue;
					}

					var flagStart = position;
					if (!TryReadWord(words, ref position, out var flagWord))
					{
						AddTruncated(diagnostics, frameIndex, TutorialDiagnosticCode.TruncatedMouseInput, flagStart, 1, words.Length, "right-drag flag word");
						truncated = true;
						break;
					}

					if ((flagWord & RightDragContinueFlag) == 0)
					{
						var flagReleaseStart = position;
						if (!TryReadWord(words, ref position, out var flagReleaseX) || !TryReadWord(words, ref position, out var flagReleaseY))
						{
							AddTruncated(diagnostics, frameIndex, TutorialDiagnosticCode.TruncatedMouseInput, flagReleaseStart, 2, words.Length, "right mouse release X/Y coordinates");
							truncated = true;
							break;
						}

						mouseEvents.Add(new TutorialMouseEvent(
							TutorialMouseEventKind.RightRelease,
							(TutorialMouseButton)dragButtonWord,
							flagReleaseX,
							flagReleaseY,
							[dragButtonWord, flagWord, flagReleaseX, flagReleaseY],
							TutorialRightReleaseEncoding.ClearFlag,
							flagWord));

						rightMousePressed = false;
						continue;
					}

					var dragStart = position;
					if (!TryReadWord(words, ref position, out var dragX) || !TryReadWord(words, ref position, out var dragY))
					{
						AddTruncated(diagnostics, frameIndex, TutorialDiagnosticCode.TruncatedMouseInput, dragStart, 2, words.Length, "right-drag offset X/Y coordinates");
						truncated = true;
						break;
					}

					mouseEvents.Add(new TutorialMouseEvent(
						TutorialMouseEventKind.RightDragContinue,
						(TutorialMouseButton)dragButtonWord,
						dragX,
						dragY,
						[dragButtonWord, flagWord, dragX, dragY],
						TutorialRightReleaseEncoding.None,
						flagWord));

					// MouseButton::released ends this frame's mouse loop; the right-drag flag stays set.
					break;
				}

				var eventStart = position;
				if (!TryReadWord(words, ref position, out var markerWord))
				{
					AddTruncated(diagnostics, frameIndex, TutorialDiagnosticCode.TruncatedMouseInput, eventStart, 1, words.Length, "mouse marker word");
					truncated = true;
					break;
				}

				if (markerWord == (ushort)TutorialMouseButton.Released)
				{
					break;
				}

				if (!TryReadWord(words, ref position, out var buttonWord)
					|| !TryReadWord(words, ref position, out var mouseX)
					|| !TryReadWord(words, ref position, out var mouseY))
				{
					AddTruncated(diagnostics, frameIndex, TutorialDiagnosticCode.TruncatedMouseInput, eventStart, 4, words.Length, "mouse event (marker, button, X, Y)");
					truncated = true;
					break;
				}

				var button = (TutorialMouseButton)buttonWord;
				if (buttonWord > (ushort)TutorialMouseButton.RightReleased)
				{
					diagnostics.Add(new TutorialDiagnostic(
						TutorialDiagnosticSeverity.Warning,
						TutorialDiagnosticCode.UnexpectedMouseButton,
						$"Frame {frameIndex} contains an unknown mouse button word 0x{buttonWord:X4} at word index {eventStart + 1}.",
						eventStart + 1,
						frameIndex));
				}

				mouseEvents.Add(new TutorialMouseEvent(
					TutorialMouseEventKind.Button,
					button,
					mouseX,
					mouseY,
					[markerWord, buttonWord, mouseX, mouseY]));

				if (button == TutorialMouseButton.RightPressed)
				{
					rightMousePressed = true;
				}
				else if (button == TutorialMouseButton.Released)
				{
					// nextMouseInput returns MouseButton::released here, ending the mouse loop.
					break;
				}
			}

			if (truncated)
			{
				break;
			}

			frames.Add(new TutorialFrame(
				frameIndex,
				frameStart,
				position - frameStart,
				keyModifierWord,
				keyModifier,
				cursorX,
				cursorY,
				tooltipSequenceIndex,
				tooltipStringId,
				mouseEvents,
				rightMousePressed));
		}

		return new TutorialFile(
			fileName,
			tutorialNumber,
			startStringId,
			words.Length * 2,
			words.Length,
			frames,
			diagnostics);
	}

	public static int? InferTutorialNumber(string? fileName)
	{
		if (string.IsNullOrWhiteSpace(fileName))
		{
			return null;
		}

		var name = Path.GetFileNameWithoutExtension(fileName);
		const string tut1024Prefix = "tut1024_";
		const string tut800Prefix = "tut800_";

		ReadOnlySpan<char> suffix;
		if (name.StartsWith(tut1024Prefix, StringComparison.OrdinalIgnoreCase))
		{
			suffix = name.AsSpan(tut1024Prefix.Length);
		}
		else if (name.StartsWith(tut800Prefix, StringComparison.OrdinalIgnoreCase))
		{
			suffix = name.AsSpan(tut800Prefix.Length);
		}
		else
		{
			return null;
		}

		return suffix.Length == 1 && suffix[0] is >= '1' and <= '3'
			? suffix[0] - '0'
			: null;
	}

	public static ushort? GetStartStringId(int? tutorialNumber)
		=> tutorialNumber switch
		{
			1 => Tutorial1StartStringId,
			2 => Tutorial2StartStringId,
			3 => Tutorial3StartStringId,
			_ => null,
		};

	static bool TryReadWord(ReadOnlySpan<ushort> words, ref int position, out ushort value)
	{
		if (position >= words.Length)
		{
			value = 0;
			return false;
		}

		value = words[position++];
		return true;
	}

	static void AddTruncated(List<TutorialDiagnostic> diagnostics, int frameIndex, TutorialDiagnosticCode code, int wordIndex, int expectedWords, int totalWords, string description)
	{
		var available = Math.Max(0, totalWords - wordIndex);
		diagnostics.Add(new TutorialDiagnostic(
			TutorialDiagnosticSeverity.Error,
			code,
			$"Frame {frameIndex} is truncated: expected {expectedWords} word(s) for {description} starting at word index {wordIndex}, but only {available} remain (file has {totalWords} words).",
			wordIndex,
			frameIndex));
	}
}
