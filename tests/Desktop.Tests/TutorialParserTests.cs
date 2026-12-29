using Dat.FileParsing;
using Dat.Types.Tutorial;
using NUnit.Framework;
using System;
using System.IO;
using System.Linq;

namespace Tests;

[TestFixture]
public class TutorialParserTests
{
	static readonly ushort[] RightDragStarted = [0, 100, 200, 1, 3, 300, 400, 3, 0x0080, 5, 7];

	string? _tempDir;

	[SetUp]
	public void SetUp()
	{
		_tempDir = Path.Combine(Path.GetTempPath(), "ObjectEditorTutorialParserTests", Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(_tempDir);
	}

	[TearDown]
	public void TearDown()
	{
		if (_tempDir is not null && Directory.Exists(_tempDir))
		{
			Directory.Delete(_tempDir, recursive: true);
		}

		_tempDir = null;
	}

	static byte[] ToBytes(params ushort[] words)
	{
		var bytes = new byte[words.Length * 2];
		for (var i = 0; i < words.Length; i++)
		{
			bytes[i * 2] = (byte)words[i];
			bytes[(i * 2) + 1] = (byte)(words[i] >> 8);
		}

		return bytes;
	}

	string WriteTempFile(string name, params ushort[] words)
	{
		var path = Path.Combine(_tempDir!, name);
		File.WriteAllBytes(path, ToBytes(words));
		return path;
	}

	[Test]
	public void ParseWords_BasicFrame_DecodesKeyModifierAndCursor()
	{
		var file = TutorialFileParser.ParseWords([0, 100, 200, 0], tutorialNumber: 1, fileName: "TUT1024_1.DAT");

		using (Assert.EnterMultipleScope())
		{
			Assert.That(file.FileName, Is.EqualTo("TUT1024_1.DAT"));
			Assert.That(file.TutorialNumber, Is.EqualTo(1));
			Assert.That(file.StartStringId, Is.EqualTo(1882));
			Assert.That(file.RawByteLength, Is.EqualTo(8));
			Assert.That(file.RawWordCount, Is.EqualTo(4));
			Assert.That(file.FrameCount, Is.EqualTo(1));
			Assert.That(file.TooltipCount, Is.EqualTo(0));
			Assert.That(file.MouseEventCount, Is.EqualTo(0));
			Assert.That(file.DecodedWordCount, Is.EqualTo(4));
			Assert.That(file.UnparsedWordCount, Is.EqualTo(0));
			Assert.That(file.HasUnparsedWords, Is.False);
			Assert.That(file.HasFrames, Is.True);
			Assert.That(file.HasDiagnostics, Is.False);
			Assert.That(file.HasErrors, Is.False);
			Assert.That(file.IsTruncated, Is.False);
		}

		var frame = file.Frames[0];
		using (Assert.EnterMultipleScope())
		{
			Assert.That(frame.Index, Is.EqualTo(0));
			Assert.That(frame.StartWordIndex, Is.EqualTo(0));
			Assert.That(frame.WordCount, Is.EqualTo(4));
			Assert.That(frame.EndWordIndex, Is.EqualTo(4));
			Assert.That(frame.KeyModifierWord, Is.EqualTo(0));
			Assert.That(frame.KeyModifier, Is.EqualTo(TutorialKeyModifier.None));
			Assert.That(frame.CursorX, Is.EqualTo(100));
			Assert.That(frame.CursorY, Is.EqualTo(200));
			Assert.That(frame.HasTooltip, Is.False);
			Assert.That(frame.TooltipSequenceIndex, Is.Null);
			Assert.That(frame.TooltipStringId, Is.Null);
			Assert.That(frame.HasMouseEvents, Is.False);
			Assert.That(frame.MouseEventCount, Is.EqualTo(0));
			Assert.That(frame.MouseEvents, Is.Empty);
			Assert.That(frame.RightMouseButtonHeldAtEnd, Is.False);
		}
	}

	[Test]
	public void Parse_LittleEndianBytes_AreDecodedAsWords()
	{
		var bytes = new byte[] { 0x00, 0x00, 0x34, 0x12, 0xCD, 0xAB, 0x00, 0x00 };

		var file = TutorialFileParser.Parse(bytes);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(file.RawByteLength, Is.EqualTo(8));
			Assert.That(file.RawWordCount, Is.EqualTo(4));
			Assert.That(file.FrameCount, Is.EqualTo(1));
			Assert.That(file.Frames[0].CursorX, Is.EqualTo(0x1234));
			Assert.That(file.Frames[0].CursorY, Is.EqualTo(0xABCD));
		}
	}

	[Test]
	public void ParseWords_MultipleFrames_AreSequential()
	{
		var file = TutorialFileParser.ParseWords([0, 10, 20, 0, 1, 30, 40, 0]);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(file.FrameCount, Is.EqualTo(2));
			Assert.That(file.DecodedWordCount, Is.EqualTo(8));
			Assert.That(file.Frames[0].StartWordIndex, Is.EqualTo(0));
			Assert.That(file.Frames[0].WordCount, Is.EqualTo(4));
			Assert.That(file.Frames[1].Index, Is.EqualTo(1));
			Assert.That(file.Frames[1].StartWordIndex, Is.EqualTo(4));
			Assert.That(file.Frames[1].WordCount, Is.EqualTo(4));
			Assert.That(file.Frames[1].KeyModifier, Is.EqualTo(TutorialKeyModifier.Shift));
			Assert.That(file.Frames[1].CursorX, Is.EqualTo(30));
			Assert.That(file.Frames[1].CursorY, Is.EqualTo(40));
		}
	}

	[Test]
	public void ParseWords_TooltipBit_ConsumesNoExtraWordAndAssignsSequentialStringIds()
	{
		var file = TutorialFileParser.ParseWords([4, 10, 20, 0, 0, 11, 21, 0, 0x05, 12, 22, 0], tutorialNumber: 1);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(file.FrameCount, Is.EqualTo(3));
			Assert.That(file.TooltipCount, Is.EqualTo(2));
			Assert.That(file.DecodedWordCount, Is.EqualTo(12));
			Assert.That(file.UnparsedWordCount, Is.EqualTo(0));
			Assert.That(file.Frames[0].WordCount, Is.EqualTo(4));
			Assert.That(file.Frames[1].WordCount, Is.EqualTo(4));
			Assert.That(file.Frames[2].WordCount, Is.EqualTo(4));
		}

		var first = file.Frames[0];
		using (Assert.EnterMultipleScope())
		{
			Assert.That(first.KeyModifier, Is.EqualTo(TutorialKeyModifier.Unknown));
			Assert.That(first.KeyModifierWord, Is.EqualTo(4));
			Assert.That(first.HasTooltip, Is.True);
			Assert.That(first.TooltipSequenceIndex, Is.EqualTo(0));
			Assert.That(first.TooltipStringId, Is.EqualTo(1882));
			Assert.That(first.CursorX, Is.EqualTo(10));
			Assert.That(first.CursorY, Is.EqualTo(20));
		}

		using (Assert.EnterMultipleScope())
		{
			Assert.That(file.Frames[1].HasTooltip, Is.False);
			Assert.That(file.Frames[1].TooltipSequenceIndex, Is.Null);
			Assert.That(file.Frames[1].TooltipStringId, Is.Null);
		}

		var second = file.Frames[2];
		using (Assert.EnterMultipleScope())
		{
			Assert.That(second.KeyModifier, Is.EqualTo(TutorialKeyModifier.Shift | TutorialKeyModifier.Unknown));
			Assert.That(second.HasTooltip, Is.True);
			Assert.That(second.TooltipSequenceIndex, Is.EqualTo(1));
			Assert.That(second.TooltipStringId, Is.EqualTo(1883));
			Assert.That(second.CursorX, Is.EqualTo(12));
			Assert.That(second.CursorY, Is.EqualTo(22));
		}
	}

	[TestCase(1, 1882)]
	[TestCase(2, 1899)]
	[TestCase(3, 1910)]
	public void ParseWords_TooltipStringIds_DependOnTutorialNumber(int tutorialNumber, int expectedStringId)
	{
		var file = TutorialFileParser.ParseWords([4, 10, 20, 0], tutorialNumber: tutorialNumber);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(file.TutorialNumber, Is.EqualTo(tutorialNumber));
			Assert.That(file.StartStringId, Is.EqualTo(expectedStringId));
			Assert.That(file.Frames[0].TooltipStringId, Is.EqualTo(expectedStringId));
		}
	}

	[Test]
	public void ParseWords_TooltipWithoutKnownTutorialNumber_LeavesStringIdUnknown()
	{
		var file = TutorialFileParser.ParseWords([4, 10, 20, 0]);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(file.TutorialNumber, Is.Null);
			Assert.That(file.StartStringId, Is.Null);
			Assert.That(file.Frames[0].HasTooltip, Is.True);
			Assert.That(file.Frames[0].TooltipSequenceIndex, Is.EqualTo(0));
			Assert.That(file.Frames[0].TooltipStringId, Is.Null);
		}
	}

	[Test]
	public void ParseWords_OutOfRangeTutorialNumber_IsNormalizedToNull()
	{
		var zero = TutorialFileParser.ParseWords([4, 10, 20, 0], tutorialNumber: 0);
		var four = TutorialFileParser.ParseWords([4, 10, 20, 0], tutorialNumber: 4);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(zero.TutorialNumber, Is.Null);
			Assert.That(zero.StartStringId, Is.Null);
			Assert.That(zero.Frames[0].TooltipStringId, Is.Null);
			Assert.That(four.TutorialNumber, Is.Null);
			Assert.That(four.StartStringId, Is.Null);
			Assert.That(four.Frames[0].TooltipStringId, Is.Null);
		}
	}

	[Test]
	public void ParseWords_ExplicitTutorialNumber_OverridesInferredFileName()
	{
		var file = TutorialFileParser.ParseWords([4, 10, 20, 0], tutorialNumber: 2, fileName: "TUT1024_1.DAT");

		using (Assert.EnterMultipleScope())
		{
			Assert.That(file.TutorialNumber, Is.EqualTo(2));
			Assert.That(file.StartStringId, Is.EqualTo(1899));
			Assert.That(file.Frames[0].TooltipStringId, Is.EqualTo(1899));
		}
	}

	[Test]
	public void ParseWords_LeftButtonEvents_AreDecodedInOrder()
	{
		var file = TutorialFileParser.ParseWords([0, 100, 200, 1, 1, 300, 400, 0, 0, 110, 210, 1, 2, 310, 410, 0]);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(file.FrameCount, Is.EqualTo(2));
			Assert.That(file.MouseEventCount, Is.EqualTo(2));
			Assert.That(file.Frames[0].WordCount, Is.EqualTo(8));
			Assert.That(file.Frames[1].WordCount, Is.EqualTo(8));
		}

		var pressed = file.Frames[0].MouseEvents[0];
		using (Assert.EnterMultipleScope())
		{
			Assert.That(pressed.Kind, Is.EqualTo(TutorialMouseEventKind.Button));
			Assert.That(pressed.Button, Is.EqualTo(TutorialMouseButton.LeftPressed));
			Assert.That(pressed.IsButton, Is.True);
			Assert.That(pressed.IsRightDragContinue, Is.False);
			Assert.That(pressed.IsRightRelease, Is.False);
			Assert.That(pressed.X, Is.EqualTo(300));
			Assert.That(pressed.Y, Is.EqualTo(400));
			Assert.That(pressed.RawWords, Is.EqualTo(new ushort[] { 1, 1, 300, 400 }));
			Assert.That(pressed.WordCount, Is.EqualTo(4));
			Assert.That(pressed.ReleaseEncoding, Is.EqualTo(TutorialRightReleaseEncoding.None));
			Assert.That(pressed.FlagWord, Is.Null);
		}

		var released = file.Frames[1].MouseEvents[0];
		using (Assert.EnterMultipleScope())
		{
			Assert.That(released.Kind, Is.EqualTo(TutorialMouseEventKind.Button));
			Assert.That(released.Button, Is.EqualTo(TutorialMouseButton.LeftReleased));
			Assert.That(released.X, Is.EqualTo(310));
			Assert.That(released.Y, Is.EqualTo(410));
			Assert.That(released.RawWords, Is.EqualTo(new ushort[] { 1, 2, 310, 410 }));
		}
	}

	[Test]
	public void ParseWords_MultipleMouseEventsInSingleFrame_AreAllDecoded()
	{
		var file = TutorialFileParser.ParseWords([0, 5, 6, 1, 1, 10, 20, 1, 2, 30, 40, 1, 2, 50, 60, 0]);

		var frame = file.Frames[0];
		using (Assert.EnterMultipleScope())
		{
			Assert.That(file.FrameCount, Is.EqualTo(1));
			Assert.That(frame.WordCount, Is.EqualTo(16));
			Assert.That(frame.MouseEventCount, Is.EqualTo(3));
			Assert.That(frame.MouseEvents.Select(e => e.Button), Is.EqualTo(new[]
			{
				TutorialMouseButton.LeftPressed,
				TutorialMouseButton.LeftReleased,
				TutorialMouseButton.LeftReleased,
			}));
			Assert.That(frame.MouseEvents.Select(e => ((int)e.X, (int)e.Y)), Is.EqualTo(new[] { (10, 20), (30, 40), (50, 60) }));
		}
	}

	[Test]
	public void ParseWords_RightDrag_StartAndContinueAcrossFrames_TracksHeldButton()
	{
		var file = TutorialFileParser.ParseWords([
			0, 100, 200, 1, 3, 300, 400, 3, 0x0080, 5, 7,
			0, 110, 220, 3, 0x0081, 65531, 65527,
		]);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(file.FrameCount, Is.EqualTo(2));
			Assert.That(file.MouseEventCount, Is.EqualTo(3));
			Assert.That(file.HasDiagnostics, Is.False);
			Assert.That(file.Frames[0].WordCount, Is.EqualTo(11));
			Assert.That(file.Frames[0].MouseEventCount, Is.EqualTo(2));
			Assert.That(file.Frames[0].RightMouseButtonHeldAtEnd, Is.True);
			Assert.That(file.Frames[1].StartWordIndex, Is.EqualTo(11));
			Assert.That(file.Frames[1].WordCount, Is.EqualTo(7));
			Assert.That(file.Frames[1].MouseEventCount, Is.EqualTo(1));
			Assert.That(file.Frames[1].RightMouseButtonHeldAtEnd, Is.True);
		}

		var press = file.Frames[0].MouseEvents[0];
		using (Assert.EnterMultipleScope())
		{
			Assert.That(press.Kind, Is.EqualTo(TutorialMouseEventKind.Button));
			Assert.That(press.Button, Is.EqualTo(TutorialMouseButton.RightPressed));
			Assert.That(press.X, Is.EqualTo(300));
			Assert.That(press.Y, Is.EqualTo(400));
			Assert.That(press.RawWords, Is.EqualTo(new ushort[] { 1, 3, 300, 400 }));
		}

		var continueFirst = file.Frames[0].MouseEvents[1];
		using (Assert.EnterMultipleScope())
		{
			Assert.That(continueFirst.Kind, Is.EqualTo(TutorialMouseEventKind.RightDragContinue));
			Assert.That(continueFirst.IsRightDragContinue, Is.True);
			Assert.That(continueFirst.IsButton, Is.False);
			Assert.That(continueFirst.IsRightRelease, Is.False);
			Assert.That(continueFirst.Button, Is.EqualTo(TutorialMouseButton.RightPressed));
			Assert.That(continueFirst.X, Is.EqualTo(5));
			Assert.That(continueFirst.Y, Is.EqualTo(7));
			Assert.That(continueFirst.DragOffsetX, Is.EqualTo(5));
			Assert.That(continueFirst.DragOffsetY, Is.EqualTo(7));
			Assert.That(continueFirst.FlagWord, Is.EqualTo(0x0080));
			Assert.That(continueFirst.ReleaseEncoding, Is.EqualTo(TutorialRightReleaseEncoding.None));
			Assert.That(continueFirst.RawWords, Is.EqualTo(new ushort[] { 3, 0x0080, 5, 7 }));
			Assert.That(continueFirst.WordCount, Is.EqualTo(4));
		}

		var continueSecond = file.Frames[1].MouseEvents[0];
		using (Assert.EnterMultipleScope())
		{
			Assert.That(continueSecond.Kind, Is.EqualTo(TutorialMouseEventKind.RightDragContinue));
			Assert.That(continueSecond.X, Is.EqualTo(65531));
			Assert.That(continueSecond.Y, Is.EqualTo(65527));
			Assert.That(continueSecond.DragOffsetX, Is.EqualTo(-5));
			Assert.That(continueSecond.DragOffsetY, Is.EqualTo(-9));
			Assert.That(continueSecond.FlagWord, Is.EqualTo(0x0081));
			Assert.That(continueSecond.RawWords, Is.EqualTo(new ushort[] { 3, 0x0081, 65531, 65527 }));
		}
	}

	[Test]
	public void ParseWords_RightDragRelease_ZeroButtonEncoding_ClearsHeldStateAndResumesNormalMode()
	{
		var file = TutorialFileParser.ParseWords([
			0, 100, 200, 1, 3, 300, 400, 3, 0x0080, 5, 7,
			0, 110, 220, 0, 500, 600, 0,
			0, 120, 230, 1, 1, 310, 410, 0,
		]);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(file.FrameCount, Is.EqualTo(3));
			Assert.That(file.MouseEventCount, Is.EqualTo(4));
			Assert.That(file.HasDiagnostics, Is.False);
			Assert.That(file.Frames[1].StartWordIndex, Is.EqualTo(11));
			Assert.That(file.Frames[1].WordCount, Is.EqualTo(7));
			Assert.That(file.Frames[1].RightMouseButtonHeldAtEnd, Is.False);
			Assert.That(file.Frames[2].StartWordIndex, Is.EqualTo(18));
			Assert.That(file.Frames[2].WordCount, Is.EqualTo(8));
			Assert.That(file.Frames[2].MouseEvents[0].Button, Is.EqualTo(TutorialMouseButton.LeftPressed));
		}

		var release = file.Frames[1].MouseEvents[0];
		using (Assert.EnterMultipleScope())
		{
			Assert.That(release.Kind, Is.EqualTo(TutorialMouseEventKind.RightRelease));
			Assert.That(release.IsRightRelease, Is.True);
			Assert.That(release.Button, Is.EqualTo(TutorialMouseButton.Released));
			Assert.That(release.X, Is.EqualTo(500));
			Assert.That(release.Y, Is.EqualTo(600));
			Assert.That(release.ReleaseEncoding, Is.EqualTo(TutorialRightReleaseEncoding.ZeroButton));
			Assert.That(release.FlagWord, Is.Null);
			Assert.That(release.RawWords, Is.EqualTo(new ushort[] { 0, 500, 600 }));
			Assert.That(release.WordCount, Is.EqualTo(3));
		}
	}

	[Test]
	public void ParseWords_RightDragRelease_ClearFlagEncoding_ClearsHeldStateAndResumesNormalMode()
	{
		var file = TutorialFileParser.ParseWords([
			0, 100, 200, 1, 3, 300, 400, 3, 0x0080, 5, 7,
			0, 110, 220, 3, 0x0042, 500, 600, 1, 1, 310, 410, 0,
		]);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(file.FrameCount, Is.EqualTo(2));
			Assert.That(file.MouseEventCount, Is.EqualTo(4));
			Assert.That(file.HasDiagnostics, Is.False);
			Assert.That(file.Frames[1].StartWordIndex, Is.EqualTo(11));
			Assert.That(file.Frames[1].WordCount, Is.EqualTo(12));
			Assert.That(file.Frames[1].MouseEventCount, Is.EqualTo(2));
			Assert.That(file.Frames[1].RightMouseButtonHeldAtEnd, Is.False);
		}

		var release = file.Frames[1].MouseEvents[0];
		using (Assert.EnterMultipleScope())
		{
			Assert.That(release.Kind, Is.EqualTo(TutorialMouseEventKind.RightRelease));
			Assert.That(release.IsRightRelease, Is.True);
			Assert.That(release.Button, Is.EqualTo(TutorialMouseButton.RightPressed));
			Assert.That(release.X, Is.EqualTo(500));
			Assert.That(release.Y, Is.EqualTo(600));
			Assert.That(release.ReleaseEncoding, Is.EqualTo(TutorialRightReleaseEncoding.ClearFlag));
			Assert.That(release.FlagWord, Is.EqualTo(0x0042));
			Assert.That(release.RawWords, Is.EqualTo(new ushort[] { 3, 0x0042, 500, 600 }));
			Assert.That(release.WordCount, Is.EqualTo(4));
		}

		var leftPressed = file.Frames[1].MouseEvents[1];
		using (Assert.EnterMultipleScope())
		{
			Assert.That(leftPressed.Kind, Is.EqualTo(TutorialMouseEventKind.Button));
			Assert.That(leftPressed.Button, Is.EqualTo(TutorialMouseButton.LeftPressed));
			Assert.That(leftPressed.X, Is.EqualTo(310));
			Assert.That(leftPressed.Y, Is.EqualTo(410));
		}
	}

	[Test]
	public void Parse_OddByteLength_ThrowsInvalidDataException()
	{
		var ex = Assert.Throws<InvalidDataException>(() => TutorialFileParser.Parse(new byte[] { 0, 1, 2, 3, 4, 5, 6 }));

		using (Assert.EnterMultipleScope())
		{
			Assert.That(ex!.Message, Does.Contain("odd byte length"));
			Assert.That(ex.Message, Does.Contain("7"));
		}
	}

	[Test]
	public void ParseFile_OddByteLength_ThrowsInvalidDataException()
	{
		var path = Path.Combine(_tempDir!, "TUT1024_1.DAT");
		File.WriteAllBytes(path, new byte[] { 0, 1, 2, 3, 4, 5, 6 });

		var ex = Assert.Throws<InvalidDataException>(() => TutorialFileParser.ParseFile(path));

		Assert.That(ex!.Message, Does.Contain("odd byte length"));
	}

	[Test]
	public void ParseWords_EmptyStream_ReturnsEmptyFileWithNoDiagnostics()
	{
		var file = TutorialFileParser.ParseWords([]);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(file.FrameCount, Is.EqualTo(0));
			Assert.That(file.RawWordCount, Is.EqualTo(0));
			Assert.That(file.RawByteLength, Is.EqualTo(0));
			Assert.That(file.DecodedWordCount, Is.EqualTo(0));
			Assert.That(file.UnparsedWordCount, Is.EqualTo(0));
			Assert.That(file.HasUnparsedWords, Is.False);
			Assert.That(file.HasFrames, Is.False);
			Assert.That(file.HasDiagnostics, Is.False);
			Assert.That(file.HasErrors, Is.False);
			Assert.That(file.IsTruncated, Is.False);
		}
	}

	[Test]
	public void ParseWords_TruncatedFrame_ReportsDiagnosticAndDropsPartialFrame()
	{
		AssertTruncatedCursor([0, 100]);
		AssertTruncatedMouse([0, 100, 200], expectedWordIndex: 3, expectedDescription: "mouse marker word");
		AssertTruncatedMouse([0, 100, 200, 1], expectedWordIndex: 3, expectedDescription: "mouse event (marker, button, X, Y)");
		AssertTruncatedMouse([0, 100, 200, 1, 1, 50], expectedWordIndex: 3, expectedDescription: "mouse event (marker, button, X, Y)");
	}

	static void AssertTruncatedCursor(ushort[] words)
	{
		var file = TutorialFileParser.ParseWords(words);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(file.FrameCount, Is.EqualTo(0));
			Assert.That(file.HasFrames, Is.False);
			Assert.That(file.HasErrors, Is.True);
			Assert.That(file.IsTruncated, Is.True);
			Assert.That(file.HasUnparsedWords, Is.True);
			Assert.That(file.DecodedWordCount, Is.EqualTo(0));
			Assert.That(file.UnparsedWordCount, Is.EqualTo(words.Length));
			Assert.That(file.Diagnostics, Has.Count.EqualTo(1));
		}

		var diagnostic = file.Diagnostics[0];
		using (Assert.EnterMultipleScope())
		{
			Assert.That(diagnostic.Severity, Is.EqualTo(TutorialDiagnosticSeverity.Error));
			Assert.That(diagnostic.Code, Is.EqualTo(TutorialDiagnosticCode.TruncatedCursor));
			Assert.That(diagnostic.FrameIndex, Is.EqualTo(0));
			Assert.That(diagnostic.WordIndex, Is.EqualTo(1));
			Assert.That(diagnostic.Message, Does.Contain("Frame 0 is truncated"));
			Assert.That(diagnostic.Message, Does.Contain("word index 1"));
			Assert.That(diagnostic.Message, Does.Contain("cursor X/Y coordinates"));
		}
	}

	static void AssertTruncatedMouse(ushort[] words, int expectedWordIndex, string expectedDescription)
	{
		var file = TutorialFileParser.ParseWords(words);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(file.FrameCount, Is.EqualTo(0));
			Assert.That(file.HasFrames, Is.False);
			Assert.That(file.HasErrors, Is.True);
			Assert.That(file.IsTruncated, Is.True);
			Assert.That(file.DecodedWordCount, Is.EqualTo(0));
			Assert.That(file.UnparsedWordCount, Is.EqualTo(words.Length));
			Assert.That(file.Diagnostics, Has.Count.EqualTo(1));
		}

		var diagnostic = file.Diagnostics[0];
		using (Assert.EnterMultipleScope())
		{
			Assert.That(diagnostic.Severity, Is.EqualTo(TutorialDiagnosticSeverity.Error));
			Assert.That(diagnostic.Code, Is.EqualTo(TutorialDiagnosticCode.TruncatedMouseInput));
			Assert.That(diagnostic.FrameIndex, Is.EqualTo(0));
			Assert.That(diagnostic.WordIndex, Is.EqualTo(expectedWordIndex));
			Assert.That(diagnostic.Message, Does.Contain("Frame 0 is truncated"));
			Assert.That(diagnostic.Message, Does.Contain($"word index {expectedWordIndex}"));
			Assert.That(diagnostic.Message, Does.Contain(expectedDescription));
		}
	}

	[Test]
	public void ParseWords_TruncationAfterCompleteFrame_PreservesCompletedFrames()
	{
		var cursorTruncated = TutorialFileParser.ParseWords([0, 100, 200, 0, 0, 50]);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(cursorTruncated.FrameCount, Is.EqualTo(1));
			Assert.That(cursorTruncated.Frames[0].WordCount, Is.EqualTo(4));
			Assert.That(cursorTruncated.Frames[0].CursorX, Is.EqualTo(100));
			Assert.That(cursorTruncated.Frames[0].CursorY, Is.EqualTo(200));
			Assert.That(cursorTruncated.DecodedWordCount, Is.EqualTo(4));
			Assert.That(cursorTruncated.UnparsedWordCount, Is.EqualTo(2));
			Assert.That(cursorTruncated.HasErrors, Is.True);
			Assert.That(cursorTruncated.IsTruncated, Is.True);
			Assert.That(cursorTruncated.Diagnostics, Has.Count.EqualTo(1));
		}

		var cursorDiagnostic = cursorTruncated.Diagnostics[0];
		using (Assert.EnterMultipleScope())
		{
			Assert.That(cursorDiagnostic.Code, Is.EqualTo(TutorialDiagnosticCode.TruncatedCursor));
			Assert.That(cursorDiagnostic.FrameIndex, Is.EqualTo(1));
			Assert.That(cursorDiagnostic.WordIndex, Is.EqualTo(5));
			Assert.That(cursorDiagnostic.Message, Does.Contain("Frame 1 is truncated"));
		}

		var mouseTruncated = TutorialFileParser.ParseWords([0, 100, 200, 0, 1, 30, 40, 1, 1, 50]);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(mouseTruncated.FrameCount, Is.EqualTo(1));
			Assert.That(mouseTruncated.Frames[0].WordCount, Is.EqualTo(4));
			Assert.That(mouseTruncated.DecodedWordCount, Is.EqualTo(4));
			Assert.That(mouseTruncated.UnparsedWordCount, Is.EqualTo(6));
			Assert.That(mouseTruncated.HasErrors, Is.True);
			Assert.That(mouseTruncated.Diagnostics, Has.Count.EqualTo(1));
		}

		var mouseDiagnostic = mouseTruncated.Diagnostics[0];
		using (Assert.EnterMultipleScope())
		{
			Assert.That(mouseDiagnostic.Code, Is.EqualTo(TutorialDiagnosticCode.TruncatedMouseInput));
			Assert.That(mouseDiagnostic.FrameIndex, Is.EqualTo(1));
			Assert.That(mouseDiagnostic.WordIndex, Is.EqualTo(7));
			Assert.That(mouseDiagnostic.Message, Does.Contain("mouse event (marker, button, X, Y)"));
		}
	}

	[Test]
	public void ParseWords_TruncatedRightDragStreams_ReportDiagnosticsAndPreserveCompletedFrames()
	{
		AssertTruncatedAfterRightDrag([0, 110, 220], expectedWordIndex: 14, expectedDescription: "right-drag button word");
		AssertTruncatedAfterRightDrag([0, 110, 220, 3], expectedWordIndex: 15, expectedDescription: "right-drag flag word");
		AssertTruncatedAfterRightDrag([0, 110, 220, 3, 0x0080, 5], expectedWordIndex: 16, expectedDescription: "right-drag offset X/Y coordinates");
		AssertTruncatedAfterRightDrag([0, 110, 220, 0, 500], expectedWordIndex: 15, expectedDescription: "right mouse release X/Y coordinates");
		AssertTruncatedAfterRightDrag([0, 110, 220, 3, 0x0042, 500], expectedWordIndex: 16, expectedDescription: "right mouse release X/Y coordinates");
	}

	static void AssertTruncatedAfterRightDrag(ushort[] tail, int expectedWordIndex, string expectedDescription)
	{
		var words = new ushort[RightDragStarted.Length + tail.Length];
		RightDragStarted.CopyTo(words, 0);
		tail.CopyTo(words, RightDragStarted.Length);

		var file = TutorialFileParser.ParseWords(words);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(file.FrameCount, Is.EqualTo(1));
			Assert.That(file.Frames[0].RightMouseButtonHeldAtEnd, Is.True);
			Assert.That(file.Frames[0].MouseEventCount, Is.EqualTo(2));
			Assert.That(file.DecodedWordCount, Is.EqualTo(RightDragStarted.Length));
			Assert.That(file.UnparsedWordCount, Is.EqualTo(tail.Length));
			Assert.That(file.HasErrors, Is.True);
			Assert.That(file.IsTruncated, Is.True);
			Assert.That(file.Diagnostics, Has.Count.EqualTo(1));
		}

		var diagnostic = file.Diagnostics[0];
		using (Assert.EnterMultipleScope())
		{
			Assert.That(diagnostic.Severity, Is.EqualTo(TutorialDiagnosticSeverity.Error));
			Assert.That(diagnostic.Code, Is.EqualTo(TutorialDiagnosticCode.TruncatedMouseInput));
			Assert.That(diagnostic.FrameIndex, Is.EqualTo(1));
			Assert.That(diagnostic.WordIndex, Is.EqualTo(expectedWordIndex));
			Assert.That(diagnostic.Message, Does.Contain("Frame 1 is truncated"));
			Assert.That(diagnostic.Message, Does.Contain($"word index {expectedWordIndex}"));
			Assert.That(diagnostic.Message, Does.Contain(expectedDescription));
		}
	}

	[Test]
	public void ParseWords_UnknownMouseButton_AddsWarningButKeepsEvent()
	{
		var file = TutorialFileParser.ParseWords([0, 100, 200, 1, 99, 300, 400, 0]);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(file.FrameCount, Is.EqualTo(1));
			Assert.That(file.MouseEventCount, Is.EqualTo(1));
			Assert.That(file.HasDiagnostics, Is.True);
			Assert.That(file.HasErrors, Is.False);
			Assert.That(file.IsTruncated, Is.False);
			Assert.That(file.Diagnostics, Has.Count.EqualTo(1));
		}

		var diagnostic = file.Diagnostics[0];
		using (Assert.EnterMultipleScope())
		{
			Assert.That(diagnostic.Severity, Is.EqualTo(TutorialDiagnosticSeverity.Warning));
			Assert.That(diagnostic.Code, Is.EqualTo(TutorialDiagnosticCode.UnexpectedMouseButton));
			Assert.That(diagnostic.FrameIndex, Is.EqualTo(0));
			Assert.That(diagnostic.WordIndex, Is.EqualTo(4));
			Assert.That(diagnostic.Message, Does.Contain("0x0063"));
		}

		var mouseEvent = file.Frames[0].MouseEvents[0];
		using (Assert.EnterMultipleScope())
		{
			Assert.That(mouseEvent.Kind, Is.EqualTo(TutorialMouseEventKind.Button));
			Assert.That(mouseEvent.Button, Is.EqualTo((TutorialMouseButton)99));
			Assert.That(mouseEvent.X, Is.EqualTo(300));
			Assert.That(mouseEvent.Y, Is.EqualTo(400));
			Assert.That(mouseEvent.RawWords, Is.EqualTo(new ushort[] { 1, 99, 300, 400 }));
		}
	}

	[Test]
	public void ParseWords_KeyModifierWordAboveByteRange_WarnsAndUsesLowByte()
	{
		var file = TutorialFileParser.ParseWords([0x0104, 100, 200, 0]);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(file.FrameCount, Is.EqualTo(1));
			Assert.That(file.HasDiagnostics, Is.True);
			Assert.That(file.HasErrors, Is.False);
			Assert.That(file.Diagnostics, Has.Count.EqualTo(1));
		}

		var diagnostic = file.Diagnostics[0];
		using (Assert.EnterMultipleScope())
		{
			Assert.That(diagnostic.Severity, Is.EqualTo(TutorialDiagnosticSeverity.Warning));
			Assert.That(diagnostic.Code, Is.EqualTo(TutorialDiagnosticCode.UnexpectedKeyModifierWord));
			Assert.That(diagnostic.FrameIndex, Is.EqualTo(0));
			Assert.That(diagnostic.WordIndex, Is.EqualTo(0));
			Assert.That(diagnostic.Message, Does.Contain("0x0104"));
			Assert.That(diagnostic.Message, Does.Contain("0x04"));
		}

		var frame = file.Frames[0];
		using (Assert.EnterMultipleScope())
		{
			Assert.That(frame.KeyModifierWord, Is.EqualTo(0x0104));
			Assert.That(frame.KeyModifier, Is.EqualTo(TutorialKeyModifier.Unknown));
			Assert.That(frame.HasTooltip, Is.True);
			Assert.That(frame.TooltipStringId, Is.Null);
		}

		var noTooltip = TutorialFileParser.ParseWords([0x0100, 10, 20, 0]);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(noTooltip.Diagnostics, Has.Count.EqualTo(1));
			Assert.That(noTooltip.Frames[0].KeyModifierWord, Is.EqualTo(0x0100));
			Assert.That(noTooltip.Frames[0].KeyModifier, Is.EqualTo(TutorialKeyModifier.None));
			Assert.That(noTooltip.Frames[0].HasTooltip, Is.False);
		}
	}

	[Test]
	public void ParseFile_InfersMetadataFromFileNameAndSupportsOverride()
	{
		var path = WriteTempFile("TUT1024_2.DAT", 0, 100, 200, 0);

		var inferred = TutorialFileParser.ParseFile(path);
		using (Assert.EnterMultipleScope())
		{
			Assert.That(inferred.FileName, Is.EqualTo("TUT1024_2.DAT"));
			Assert.That(inferred.TutorialNumber, Is.EqualTo(2));
			Assert.That(inferred.StartStringId, Is.EqualTo(1899));
			Assert.That(inferred.RawByteLength, Is.EqualTo(8));
			Assert.That(inferred.RawWordCount, Is.EqualTo(4));
			Assert.That(inferred.FrameCount, Is.EqualTo(1));
		}

		var overridden = TutorialFileParser.ParseFile(path, tutorialNumber: 3);
		using (Assert.EnterMultipleScope())
		{
			Assert.That(overridden.TutorialNumber, Is.EqualTo(3));
			Assert.That(overridden.StartStringId, Is.EqualTo(1910));
		}

		var customPath = Path.Combine(_tempDir!, "custom.dat");
		File.WriteAllBytes(customPath, []);

		var custom = TutorialFileParser.ParseFile(customPath);
		using (Assert.EnterMultipleScope())
		{
			Assert.That(custom.FileName, Is.EqualTo("custom.dat"));
			Assert.That(custom.TutorialNumber, Is.Null);
			Assert.That(custom.StartStringId, Is.Null);
			Assert.That(custom.FrameCount, Is.EqualTo(0));
			Assert.That(custom.HasDiagnostics, Is.False);
		}
	}

	[TestCase("TUT1024_1.DAT", 1)]
	[TestCase("tut1024_2.dat", 2)]
	[TestCase(@"C:\data\TUT1024_3.DAT", 3)]
	[TestCase("TUT800_1.DAT", 1)]
	[TestCase("TUT800_3.DAT", 3)]
	[TestCase("TUT1024_4.DAT", null)]
	[TestCase("TUT1024_10.DAT", null)]
	[TestCase("TUT1024_0.DAT", null)]
	[TestCase("TUT1024_1something.DAT", null)]
	[TestCase("other.dat", null)]
	public void InferTutorialNumber_ParsesKnownFileNames(string fileName, int? expected)
	{
		Assert.That(TutorialFileParser.InferTutorialNumber(fileName), Is.EqualTo(expected));
	}

	[Test]
	public void InferTutorialNumber_ReturnsNullForMissingNames()
	{
		using (Assert.EnterMultipleScope())
		{
			Assert.That(TutorialFileParser.InferTutorialNumber(null), Is.Null);
			Assert.That(TutorialFileParser.InferTutorialNumber(""), Is.Null);
			Assert.That(TutorialFileParser.InferTutorialNumber("   "), Is.Null);
		}
	}

	[TestCase(1, 1882)]
	[TestCase(2, 1899)]
	[TestCase(3, 1910)]
	[TestCase(0, null)]
	[TestCase(4, null)]
	[TestCase(null, null)]
	public void GetStartStringId_MapsTutorialNumbers(int? tutorialNumber, int? expected)
	{
		Assert.That((int?)TutorialFileParser.GetStartStringId(tutorialNumber), Is.EqualTo(expected));
	}

	[Test]
	public void KeyModifierExtensions_DetectTooltipAndModifierFlags()
	{
		using (Assert.EnterMultipleScope())
		{
			Assert.That(TutorialKeyModifier.None.TriggersTooltip(), Is.False);
			Assert.That(TutorialKeyModifier.Unknown.TriggersTooltip(), Is.True);
			Assert.That((TutorialKeyModifier.Shift | TutorialKeyModifier.Unknown).TriggersTooltip(), Is.True);
			Assert.That(TutorialKeyModifier.Shift.HasModifier(TutorialKeyModifier.Shift), Is.True);
			Assert.That(TutorialKeyModifier.Shift.HasModifier(TutorialKeyModifier.LeftControl), Is.False);
			Assert.That((TutorialKeyModifier.LeftControl | TutorialKeyModifier.RightControl).HasModifier(TutorialKeyModifierExtensions.Control), Is.True);
			Assert.That(TutorialKeyModifier.LeftAlt.HasModifier(TutorialKeyModifier.LeftAlt), Is.True);
			Assert.That(TutorialKeyModifier.LeftAlt.HasModifier(TutorialKeyModifierExtensions.Alt), Is.False);
			Assert.That((TutorialKeyModifier.LeftAlt | TutorialKeyModifier.RightAlt).HasModifier(TutorialKeyModifierExtensions.Alt), Is.True);
		}
	}
}