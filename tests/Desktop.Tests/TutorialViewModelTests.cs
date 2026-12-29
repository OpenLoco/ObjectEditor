using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.NUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Gui.Models;
using Gui.ViewModels.Loco.Tutorial;
using Gui.Views;
using NUnit.Framework;
using System;
using System.IO;
using System.Linq;

namespace Tests;

[TestFixture]
public class TutorialViewModelTests
{
	string _tempDir = null!;

	[SetUp]
	public void SetUp()
	{
		_tempDir = Path.Combine(Path.GetTempPath(), "ObjectEditorTutorialViewModelTests", Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(_tempDir);
	}

	[TearDown]
	public void TearDown()
	{
		try
		{
			if (Directory.Exists(_tempDir))
			{
				Directory.Delete(_tempDir, recursive: true);
			}
		}
		catch (IOException)
		{
		}
		catch (UnauthorizedAccessException)
		{
		}
	}

	static byte[] ToBytes(params ushort[] words)
	{
		var bytes = new byte[words.Length * 2];
		for (var i = 0; i < words.Length; i++)
		{
			bytes[i * 2] = (byte)(words[i] & 0xFF);
			bytes[(i * 2) + 1] = (byte)(words[i] >> 8);
		}

		return bytes;
	}

	string WriteTutorial(string name, params ushort[] words)
	{
		var path = Path.Combine(_tempDir, name);
		File.WriteAllBytes(path, ToBytes(words));
		return path;
	}

	static TutorialViewModel CreateViewModel(string name, string? path)
		=> new(new FileSystemItem(name, path, null, null, null, FileLocation.Local), null!);

	static string Stat(TutorialViewModel viewModel, string label)
		=> viewModel.Stats.Single(stat => stat.Label == label).Value;

	static string Field(TutorialFrameViewModel frame, string label)
		=> frame.Fields.Single(field => field.Label == label).Value;

	static string[] Texts(Control root)
		=> [.. root.GetVisualDescendants().OfType<TextBlock>().Select(textBlock => textBlock.Text ?? string.Empty)];

	static bool IsEffectivelyVisible(Visual visual)
	{
		for (Visual? current = visual; current is not null; current = current.GetVisualParent())
		{
			if (!current.IsVisible)
			{
				return false;
			}
		}

		return true;
	}

	static TextBlock FindText(Control root, string text)
		=> root.GetVisualDescendants().OfType<TextBlock>().First(textBlock => textBlock.Text == text);

	[Test]
	public void ViewModel_ValidFile_BuildsSummaryStatsAndFrames()
	{
		var path = WriteTutorial("TUT1024_1.DAT", 0, 100, 200, 1, 1, 300, 400, 0);

		using var vm = CreateViewModel("TUT1024_1.DAT", path);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(vm.HasLoadError, Is.False);
			Assert.That(vm.ErrorMessage, Is.Empty);
			Assert.That(vm.Title, Is.EqualTo("Tutorial 1"));
			Assert.That(vm.Summary, Is.EqualTo("TUT1024_1.DAT \u00b7 1 frame \u00b7 8 words (16 bytes) \u00b7 0 tooltips \u00b7 1 mouse event"));
			Assert.That(vm.SaveIsVisible, Is.False);
			Assert.That(vm.SaveAsIsVisible, Is.False);
			Assert.That(vm.ShowTimeline, Is.True);
			Assert.That(vm.ShowEmptyState, Is.False);
			Assert.That(vm.HasDiagnostics, Is.False);
			Assert.That(vm.HasMoreFrames, Is.False);
			Assert.That(vm.LoadedFramesStatus, Is.EqualTo("Showing all 1 frame"));
			Assert.That(vm.Stats.Select(stat => stat.Label), Is.EqualTo(new[] { "Tutorial", "Start string", "Frames", "Words", "Bytes", "Tooltips", "Mouse events", "Diagnostics" }));
			Assert.That(vm.Stats.Select(stat => stat.Value), Is.EqualTo(new[] { "1", "1882", "1", "8", "16", "0", "1", "0" }));
			Assert.That(vm.ParsedFile, Is.Not.Null);
			Assert.That(vm.ParsedFile!.FrameCount, Is.EqualTo(1));
			Assert.That(vm.Frames, Has.Count.EqualTo(1));
		}

		var frame = vm.Frames[0];
		using (Assert.EnterMultipleScope())
		{
			Assert.That(frame.Index, Is.EqualTo(0));
			Assert.That(frame.Title, Is.EqualTo("Frame 0"));
			Assert.That(frame.WordRange, Is.EqualTo("words 0\u20137 (8 words)"));
			Assert.That(frame.Summary, Is.EqualTo("Key: None (0x0000) \u00b7 Cursor: (100, 200) \u00b7 1 mouse event"));
			Assert.That(frame.HasMouseEvents, Is.True);
			Assert.That(frame.IsExpanded, Is.True);
			Assert.That(Field(frame, "Key modifier"), Is.EqualTo("None (0x0000)"));
			Assert.That(Field(frame, "Cursor"), Is.EqualTo("X = 100, Y = 200"));
			Assert.That(Field(frame, "Tooltip"), Is.EqualTo("None"));
			Assert.That(Field(frame, "Right button held at end"), Is.EqualTo("No"));
			Assert.That(frame.MouseEvents, Has.Count.EqualTo(1));
		}

		var mouseEvent = frame.MouseEvents[0];
		using (Assert.EnterMultipleScope())
		{
			Assert.That(mouseEvent.Title, Is.EqualTo("Left button pressed"));
			Assert.That(mouseEvent.Details, Is.EqualTo("X = 300, Y = 400"));
			Assert.That(mouseEvent.RawWords, Is.EqualTo("4 words: [0001 0001 012C 0190]"));
		}
	}

	[Test]
	public void ViewModel_FrameWithoutMouseEvents_ExposesEmptyText()
	{
		var path = WriteTutorial("TUT1024_1.DAT", 0, 10, 20, 0);
		using var vm = CreateViewModel("TUT1024_1.DAT", path);

		Assert.That(vm.Frames, Has.Count.EqualTo(1));
		var frame = vm.Frames[0];
		using (Assert.EnterMultipleScope())
		{
			Assert.That(frame.WordRange, Is.EqualTo("words 0\u20133 (4 words)"));
			Assert.That(frame.Summary, Is.EqualTo("Key: None (0x0000) \u00b7 Cursor: (10, 20) \u00b7 0 mouse events"));
			Assert.That(frame.HasMouseEvents, Is.False);
			Assert.That(frame.MouseEvents, Is.Empty);
			Assert.That(frame.MouseEventsEmptyText, Is.EqualTo("No mouse events in this frame."));
		}
	}

	[Test]
	public void ViewModel_TooltipFrames_FormatSequenceAndStringIds()
	{
		var path = WriteTutorial("TUT1024_2.DAT", 4, 10, 20, 0, 0x05, 11, 21, 0);
		using var vm = CreateViewModel("TUT1024_2.DAT", path);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(vm.Title, Is.EqualTo("Tutorial 2"));
			Assert.That(vm.Summary, Is.EqualTo("TUT1024_2.DAT \u00b7 2 frames \u00b7 8 words (16 bytes) \u00b7 2 tooltips \u00b7 0 mouse events"));
			Assert.That(Stat(vm, "Start string"), Is.EqualTo("1899"));
			Assert.That(vm.Frames, Has.Count.EqualTo(2));
		}

		var first = vm.Frames[0];
		var second = vm.Frames[1];
		using (Assert.EnterMultipleScope())
		{
			Assert.That(Field(first, "Key modifier"), Is.EqualTo("Tooltip (0x0004)"));
			Assert.That(Field(first, "Tooltip"), Is.EqualTo("#1 (string 1899)"));
			Assert.That(first.Summary, Is.EqualTo("Key: Tooltip (0x0004) \u00b7 Cursor: (10, 20) \u00b7 Tooltip #1 (string 1899) \u00b7 0 mouse events"));
			Assert.That(Field(second, "Key modifier"), Is.EqualTo("Shift, Tooltip (0x0005)"));
			Assert.That(Field(second, "Tooltip"), Is.EqualTo("#2 (string 1900)"));
			Assert.That(second.Summary, Is.EqualTo("Key: Shift, Tooltip (0x0005) \u00b7 Cursor: (11, 21) \u00b7 Tooltip #2 (string 1900) \u00b7 0 mouse events"));
		}
	}

	[Test]
	public void ViewModel_RightDrag_FormatsDragContinueAndClearFlagRelease()
	{
		var path = WriteTutorial(
			"TUT1024_1.DAT",
			0, 100, 200, 1, 3, 300, 400, 3, 0x0080, 65534, 3,
			0, 110, 220, 3, 0x0042, 500, 600, 0);
		using var vm = CreateViewModel("TUT1024_1.DAT", path);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(vm.Summary, Is.EqualTo("TUT1024_1.DAT \u00b7 2 frames \u00b7 19 words (38 bytes) \u00b7 0 tooltips \u00b7 3 mouse events"));
			Assert.That(vm.Frames, Has.Count.EqualTo(2));
			Assert.That(vm.LoadedFramesStatus, Is.EqualTo("Showing all 2 frames"));
		}

		var dragFrame = vm.Frames[0];
		using (Assert.EnterMultipleScope())
		{
			Assert.That(dragFrame.WordRange, Is.EqualTo("words 0\u201310 (11 words)"));
			Assert.That(dragFrame.Summary, Is.EqualTo("Key: None (0x0000) \u00b7 Cursor: (100, 200) \u00b7 2 mouse events \u00b7 right button held"));
			Assert.That(Field(dragFrame, "Right button held at end"), Is.EqualTo("Yes"));
			Assert.That(dragFrame.MouseEvents, Has.Count.EqualTo(2));
			Assert.That(dragFrame.MouseEvents[0].Title, Is.EqualTo("Right button pressed"));
			Assert.That(dragFrame.MouseEvents[0].Details, Is.EqualTo("X = 300, Y = 400"));
			Assert.That(dragFrame.MouseEvents[0].RawWords, Is.EqualTo("4 words: [0001 0003 012C 0190]"));
			Assert.That(dragFrame.MouseEvents[1].Title, Is.EqualTo("Right drag continues"));
			Assert.That(dragFrame.MouseEvents[1].Details, Is.EqualTo("Drag offset: X = -2, Y = 3 (raw 65534, 3)"));
			Assert.That(dragFrame.MouseEvents[1].RawWords, Is.EqualTo("4 words: [0003 0080 FFFE 0003]"));
		}

		var releaseFrame = vm.Frames[1];
		using (Assert.EnterMultipleScope())
		{
			Assert.That(releaseFrame.WordRange, Is.EqualTo("words 11\u201318 (8 words)"));
			Assert.That(releaseFrame.Summary, Is.EqualTo("Key: None (0x0000) \u00b7 Cursor: (110, 220) \u00b7 1 mouse event"));
			Assert.That(Field(releaseFrame, "Right button held at end"), Is.EqualTo("No"));
			Assert.That(releaseFrame.MouseEvents, Has.Count.EqualTo(1));
			Assert.That(releaseFrame.MouseEvents[0].Title, Is.EqualTo("Right drag released (flag clear)"));
			Assert.That(releaseFrame.MouseEvents[0].Details, Is.EqualTo("X = 500, Y = 600 \u00b7 flag word 0x0042"));
			Assert.That(releaseFrame.MouseEvents[0].RawWords, Is.EqualTo("4 words: [0003 0042 01F4 0258]"));
		}
	}

	[Test]
	public void ViewModel_RightDragZeroButtonRelease_FormatsReleaseWord()
	{
		var path = WriteTutorial(
			"TUT1024_1.DAT",
			0, 100, 200, 1, 3, 300, 400, 3, 0x0080, 5, 7,
			0, 110, 220, 0, 500, 600, 0);
		using var vm = CreateViewModel("TUT1024_1.DAT", path);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(vm.Summary, Is.EqualTo("TUT1024_1.DAT \u00b7 2 frames \u00b7 18 words (36 bytes) \u00b7 0 tooltips \u00b7 3 mouse events"));
			Assert.That(vm.Frames, Has.Count.EqualTo(2));
		}

		var release = vm.Frames[1].MouseEvents[0];
		using (Assert.EnterMultipleScope())
		{
			Assert.That(vm.Frames[0].MouseEvents[1].Details, Is.EqualTo("Drag offset: X = 5, Y = 7 (raw 5, 7)"));
			Assert.That(vm.Frames[0].MouseEvents[1].RawWords, Is.EqualTo("4 words: [0003 0080 0005 0007]"));
			Assert.That(release.Title, Is.EqualTo("Right drag released (zero button)"));
			Assert.That(release.Details, Is.EqualTo("X = 500, Y = 600 \u00b7 release word 0x0000"));
			Assert.That(release.RawWords, Is.EqualTo("3 words: [0000 01F4 0258]"));
		}
	}

	[Test]
	public void ViewModel_Paging_LoadsFramesInPages()
	{
		var words = Enumerable.Range(0, 30).SelectMany(_ => new ushort[] { 0, 0, 0, 0 }).ToArray();
		var path = WriteTutorial("TUT1024_1.DAT", words);
		using var vm = CreateViewModel("TUT1024_1.DAT", path);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(Stat(vm, "Frames"), Is.EqualTo("30"));
			Assert.That(vm.Frames, Has.Count.EqualTo(TutorialViewModel.FramePageSize));
			Assert.That(vm.HasMoreFrames, Is.True);
			Assert.That(vm.LoadedFramesStatus, Is.EqualTo("Showing 25 of 30 frames"));
		}

		vm.LoadMoreFramesCommand.Execute().Subscribe(_ => { });

		using (Assert.EnterMultipleScope())
		{
			Assert.That(vm.Frames, Has.Count.EqualTo(30));
			Assert.That(vm.Frames[29].Title, Is.EqualTo("Frame 29"));
			Assert.That(vm.HasMoreFrames, Is.False);
			Assert.That(vm.LoadedFramesStatus, Is.EqualTo("Showing all 30 frames"));
		}
	}

	[Test]
	public void ViewModel_Paging_AppliesViewerLimit()
	{
		var words = Enumerable.Range(0, 105).SelectMany(_ => new ushort[] { 0, 0, 0, 0 }).ToArray();
		var path = WriteTutorial("TUT1024_1.DAT", words);
		using var vm = CreateViewModel("TUT1024_1.DAT", path);

		Assert.That(vm.LoadedFramesStatus, Is.EqualTo("Showing 25 of 105 frames"));
		for (var i = 0; i < 10; i++)
		{
			vm.LoadMoreFramesCommand.Execute().Subscribe(_ => { });
		}

		using (Assert.EnterMultipleScope())
		{
			Assert.That(Stat(vm, "Frames"), Is.EqualTo("105"));
			Assert.That(vm.Frames, Has.Count.EqualTo(TutorialViewModel.FrameMaxItems));
			Assert.That(vm.HasMoreFrames, Is.False);
			Assert.That(vm.LoadedFramesStatus, Is.EqualTo("Showing 100 of 105 frames (viewer limit)"));
		}
	}

	[Test]
	public void ViewModel_OddByteLength_SetsLoadError()
	{
		var path = Path.Combine(_tempDir, "TUT1024_1.DAT");
		File.WriteAllBytes(path, new byte[7]);
		using var vm = CreateViewModel("TUT1024_1.DAT", path);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(vm.HasLoadError, Is.True);
			Assert.That(vm.ErrorMessage, Does.Contain("odd byte length"));
			Assert.That(vm.ErrorMessage, Does.Contain("7"));
			Assert.That(vm.Title, Is.EqualTo("Tutorial File"));
			Assert.That(vm.Summary, Is.EqualTo("Could not parse this tutorial file."));
			Assert.That(vm.ParsedFile, Is.Null);
			Assert.That(vm.ShowEmptyState, Is.False);
			Assert.That(vm.ShowTimeline, Is.False);
			Assert.That(vm.HasDiagnostics, Is.False);
			Assert.That(vm.HasMoreFrames, Is.False);
			Assert.That(vm.LoadedFramesStatus, Is.Empty);
			Assert.That(vm.Stats, Is.Empty);
			Assert.That(vm.Diagnostics, Is.Empty);
			Assert.That(vm.Frames, Is.Empty);
		}

		Assert.DoesNotThrow(() => vm.LoadMoreFramesCommand.Execute().Subscribe(_ => { }));
	}

	[Test]
	public void ViewModel_EmptyFile_ShowsEmptyState()
	{
		var path = WriteTutorial("TUT1024_1.DAT");
		using var vm = CreateViewModel("TUT1024_1.DAT", path);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(vm.HasLoadError, Is.False);
			Assert.That(vm.ParsedFile, Is.Not.Null);
			Assert.That(vm.Title, Is.EqualTo("Tutorial 1"));
			Assert.That(vm.Summary, Is.EqualTo("TUT1024_1.DAT \u00b7 0 frames \u00b7 0 words (0 bytes) \u00b7 0 tooltips \u00b7 0 mouse events"));
			Assert.That(vm.ShowEmptyState, Is.True);
			Assert.That(vm.ShowTimeline, Is.False);
			Assert.That(vm.EmptyTitle, Is.EqualTo("No tutorial frames"));
			Assert.That(vm.EmptyMessage, Is.EqualTo("This tutorial file does not contain any recorded input frames."));
			Assert.That(vm.LoadedFramesStatus, Is.EqualTo("No frames"));
			Assert.That(vm.HasMoreFrames, Is.False);
			Assert.That(vm.Frames, Is.Empty);
			Assert.That(vm.Diagnostics, Is.Empty);
			Assert.That(Stat(vm, "Tutorial"), Is.EqualTo("1"));
			Assert.That(Stat(vm, "Start string"), Is.EqualTo("1882"));
			Assert.That(Stat(vm, "Frames"), Is.EqualTo("0"));
			Assert.That(Stat(vm, "Words"), Is.EqualTo("0"));
			Assert.That(Stat(vm, "Bytes"), Is.EqualTo("0"));
			Assert.That(Stat(vm, "Tooltips"), Is.EqualTo("0"));
			Assert.That(Stat(vm, "Mouse events"), Is.EqualTo("0"));
			Assert.That(Stat(vm, "Diagnostics"), Is.EqualTo("0"));
		}
	}

	[Test]
	public void ViewModel_TruncatedFile_ReportsDiagnosticsAndEmptyState()
	{
		var path = WriteTutorial("TUT1024_1.DAT", 0, 100);
		using var vm = CreateViewModel("TUT1024_1.DAT", path);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(vm.HasLoadError, Is.False);
			Assert.That(vm.HasDiagnostics, Is.True);
			Assert.That(vm.Diagnostics, Has.Count.EqualTo(1));
			Assert.That(vm.ShowEmptyState, Is.True);
			Assert.That(vm.ShowTimeline, Is.False);
			Assert.That(vm.EmptyTitle, Is.EqualTo("No complete frames"));
			Assert.That(vm.EmptyMessage, Is.EqualTo("No complete tutorial frames could be decoded. See the diagnostics above for details."));
			Assert.That(vm.Frames, Is.Empty);
			Assert.That(vm.LoadedFramesStatus, Is.EqualTo("No frames"));
			Assert.That(vm.HasMoreFrames, Is.False);
			Assert.That(vm.Summary, Is.EqualTo("TUT1024_1.DAT \u00b7 0 frames \u00b7 2 words (4 bytes) \u00b7 0 tooltips \u00b7 0 mouse events \u00b7 1 diagnostic \u00b7 2 unparsed words"));
			Assert.That(Stat(vm, "Words"), Is.EqualTo("2"));
			Assert.That(Stat(vm, "Frames"), Is.EqualTo("0"));
			Assert.That(Stat(vm, "Diagnostics"), Is.EqualTo("1"));
			Assert.That(Stat(vm, "Unparsed words"), Is.EqualTo("2"));
		}

		var diagnostic = vm.Diagnostics[0];
		using (Assert.EnterMultipleScope())
		{
			Assert.That(diagnostic.IsError, Is.True);
			Assert.That(diagnostic.IsWarning, Is.False);
			Assert.That(diagnostic.SeverityText, Is.EqualTo("Error"));
			Assert.That(diagnostic.CodeText, Is.EqualTo("TruncatedCursor"));
			Assert.That(diagnostic.Message, Does.Contain("cursor X/Y coordinates"));
			Assert.That(diagnostic.Location, Is.EqualTo("Frame 0 \u00b7 word index 1"));
		}
	}

	[Test]
	public void ViewModel_TruncatedAfterCompletedFrame_ShowsTimelineAndDiagnostics()
	{
		var path = WriteTutorial("TUT1024_1.DAT", 0, 100, 200, 0, 0, 50);
		using var vm = CreateViewModel("TUT1024_1.DAT", path);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(vm.HasLoadError, Is.False);
			Assert.That(vm.ShowEmptyState, Is.False);
			Assert.That(vm.ShowTimeline, Is.True);
			Assert.That(vm.Frames, Has.Count.EqualTo(1));
			Assert.That(vm.LoadedFramesStatus, Is.EqualTo("Showing all 1 frame"));
			Assert.That(vm.Diagnostics, Has.Count.EqualTo(1));
			Assert.That(vm.Diagnostics[0].Location, Is.EqualTo("Frame 1 \u00b7 word index 5"));
			Assert.That(vm.Summary, Is.EqualTo("TUT1024_1.DAT \u00b7 1 frame \u00b7 6 words (12 bytes) \u00b7 0 tooltips \u00b7 0 mouse events \u00b7 1 diagnostic \u00b7 2 unparsed words"));
			Assert.That(Stat(vm, "Unparsed words"), Is.EqualTo("2"));
		}
	}

	[Test]
	public void ViewModel_WarningDiagnostic_IsReportedAsWarning()
	{
		var path = WriteTutorial("TUT1024_1.DAT", 0, 100, 200, 1, 99, 300, 400, 0);
		using var vm = CreateViewModel("TUT1024_1.DAT", path);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(vm.HasLoadError, Is.False);
			Assert.That(vm.HasDiagnostics, Is.True);
			Assert.That(vm.ShowTimeline, Is.True);
			Assert.That(vm.ShowEmptyState, Is.False);
			Assert.That(vm.Frames, Has.Count.EqualTo(1));
			Assert.That(vm.Frames[0].MouseEvents[0].Title, Is.EqualTo("Unknown mouse button (0x0063)"));
		}

		var diagnostic = vm.Diagnostics[0];
		using (Assert.EnterMultipleScope())
		{
			Assert.That(diagnostic.IsError, Is.False);
			Assert.That(diagnostic.IsWarning, Is.True);
			Assert.That(diagnostic.SeverityText, Is.EqualTo("Warning"));
			Assert.That(diagnostic.CodeText, Is.EqualTo("UnexpectedMouseButton"));
			Assert.That(diagnostic.Message, Does.Contain("0x0063"));
			Assert.That(diagnostic.Location, Is.EqualTo("Frame 0 \u00b7 word index 4"));
		}
	}

	[Test]
	public void ViewModel_MissingFileName_SetsLoadError()
	{
		using var vm = CreateViewModel("X", null);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(vm.HasLoadError, Is.True);
			Assert.That(vm.ErrorMessage, Is.EqualTo("No file name is available for this tutorial file."));
			Assert.That(vm.Title, Is.EqualTo("Tutorial File"));
			Assert.That(vm.ParsedFile, Is.Null);
			Assert.That(vm.Summary, Is.EqualTo("Could not parse this tutorial file."));
			Assert.That(vm.ShowTimeline, Is.False);
			Assert.That(vm.ShowEmptyState, Is.False);
		}
	}

	[Test]
	public void ViewModel_MissingFile_SetsLoadError()
	{
		var path = Path.Combine(_tempDir, "missing.dat");
		using var vm = CreateViewModel("missing.dat", path);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(vm.HasLoadError, Is.True);
			Assert.That(vm.ErrorMessage, Is.Not.Empty);
			Assert.That(vm.ParsedFile, Is.Null);
			Assert.That(vm.ShowTimeline, Is.False);
			Assert.That(vm.ShowEmptyState, Is.False);
		}
	}

	[Test]
	public void ViewModel_UnknownTutorialNumber_LeavesStringsUnknown()
	{
		var path = WriteTutorial("custom.dat", 4, 10, 20, 0);
		using var vm = CreateViewModel("custom.dat", path);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(vm.Title, Is.EqualTo("Tutorial File"));
			Assert.That(vm.Summary, Is.EqualTo("custom.dat \u00b7 1 frame \u00b7 4 words (8 bytes) \u00b7 1 tooltip \u00b7 0 mouse events"));
			Assert.That(Stat(vm, "Tutorial"), Is.EqualTo("Unknown"));
			Assert.That(Stat(vm, "Start string"), Is.EqualTo("Unknown"));
			Assert.That(Field(vm.Frames[0], "Tooltip"), Is.EqualTo("#1 (start string id unknown)"));
			Assert.That(vm.Frames[0].Summary, Is.EqualTo("Key: Tooltip (0x0004) \u00b7 Cursor: (10, 20) \u00b7 Tooltip #1 \u00b7 0 mouse events"));
		}
	}

	[Test]
	public void ViewModel_KeyModifierNames_AreFormatted()
	{
		var path = WriteTutorial(
			"TUT1024_1.DAT",
			0x002F, 1, 2, 0,
			0x0010, 3, 4, 0,
			0x0080, 5, 6, 0,
			0x00FF, 7, 8, 0);
		using var vm = CreateViewModel("TUT1024_1.DAT", path);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(vm.Frames, Has.Count.EqualTo(4));
			Assert.That(Field(vm.Frames[0], "Key modifier"), Is.EqualTo("Shift, Left Ctrl, Left Alt, Right Alt, Tooltip (0x002F)"));
			Assert.That(Field(vm.Frames[0], "Tooltip"), Is.EqualTo("#1 (string 1882)"));
			Assert.That(Field(vm.Frames[1], "Key modifier"), Is.EqualTo("Right Ctrl (0x0010)"));
			Assert.That(Field(vm.Frames[1], "Tooltip"), Is.EqualTo("None"));
			Assert.That(Field(vm.Frames[2], "Key modifier"), Is.EqualTo("Cheat (0x0080)"));
			Assert.That(Field(vm.Frames[3], "Key modifier"), Is.EqualTo("Shift, Left Ctrl, Right Ctrl, Left Alt, Right Alt, Cheat, Tooltip (0x00FF)"));
			Assert.That(Field(vm.Frames[3], "Tooltip"), Is.EqualTo("#2 (string 1883)"));
		}
	}

	[AvaloniaTest]
	public void View_ValidTutorial_DisplaysTimelineAndFrames()
	{
		var path = WriteTutorial("TUT1024_1.DAT", 0, 100, 200, 1, 1, 300, 400, 0);
		using var vm = CreateViewModel("TUT1024_1.DAT", path);
		var view = new TutorialView { DataContext = vm };
		var window = new Window { Content = view, Width = 1000, Height = 800 };
		try
		{
			window.Show();
			window.UpdateLayout();
			Dispatcher.UIThread.RunJobs();

			var texts = Texts(view);
			using (Assert.EnterMultipleScope())
			{
				Assert.That(texts, Does.Contain("Tutorial 1"));
				Assert.That(texts, Does.Contain("Timeline"));
				Assert.That(texts, Does.Contain("Showing all 1 frame"));
				Assert.That(texts, Does.Contain("Frame 0"));
				Assert.That(texts, Does.Contain("words 0\u20137 (8 words)"));
				Assert.That(texts, Does.Contain("None (0x0000)"));
				Assert.That(texts, Does.Contain("X = 100, Y = 200"));
				Assert.That(texts, Does.Contain("Left button pressed"));
				Assert.That(texts, Does.Contain("X = 300, Y = 400"));
				Assert.That(texts, Does.Contain("4 words: [0001 0001 012C 0190]"));
			}

			using (Assert.EnterMultipleScope())
			{
				Assert.That(IsEffectivelyVisible(FindText(view, "Timeline")), Is.True);
				Assert.That(IsEffectivelyVisible(FindText(view, "Unable to load tutorial")), Is.False);
			}
		}
		finally
		{
			window.Close();
			Dispatcher.UIThread.RunJobs();
		}
	}

	[AvaloniaTest]
	public void View_LoadError_DisplaysErrorCardAndHidesTimeline()
	{
		var path = Path.Combine(_tempDir, "TUT1024_1.DAT");
		File.WriteAllBytes(path, new byte[7]);
		using var vm = CreateViewModel("TUT1024_1.DAT", path);
		var view = new TutorialView { DataContext = vm };
		var window = new Window { Content = view, Width = 1000, Height = 800 };
		try
		{
			window.Show();
			window.UpdateLayout();
			Dispatcher.UIThread.RunJobs();

			var texts = Texts(view);
			using (Assert.EnterMultipleScope())
			{
				Assert.That(texts, Does.Contain("Tutorial File"));
				Assert.That(texts, Does.Contain("Unable to load tutorial"));
				Assert.That(texts, Does.Contain(vm.ErrorMessage));
				Assert.That(IsEffectivelyVisible(FindText(view, "Unable to load tutorial")), Is.True);
				Assert.That(IsEffectivelyVisible(FindText(view, "Timeline")), Is.False);
			}
		}
		finally
		{
			window.Close();
			Dispatcher.UIThread.RunJobs();
		}
	}

	[AvaloniaTest]
	public void View_EmptyTutorial_DisplaysEmptyState()
	{
		var path = WriteTutorial("TUT1024_1.DAT");
		using var vm = CreateViewModel("TUT1024_1.DAT", path);
		var view = new TutorialView { DataContext = vm };
		var window = new Window { Content = view, Width = 1000, Height = 800 };
		try
		{
			window.Show();
			window.UpdateLayout();
			Dispatcher.UIThread.RunJobs();

			var texts = Texts(view);
			using (Assert.EnterMultipleScope())
			{
				Assert.That(texts, Does.Contain("Tutorial 1"));
				Assert.That(texts, Does.Contain("No tutorial frames"));
				Assert.That(texts, Does.Contain("This tutorial file does not contain any recorded input frames."));
				Assert.That(IsEffectivelyVisible(FindText(view, "No tutorial frames")), Is.True);
				Assert.That(IsEffectivelyVisible(FindText(view, "Timeline")), Is.False);
			}
		}
		finally
		{
			window.Close();
			Dispatcher.UIThread.RunJobs();
		}
	}

	[AvaloniaTest]
	public void View_TruncatedTutorial_DisplaysDiagnosticsAndEmptyState()
	{
		var path = WriteTutorial("TUT1024_1.DAT", 0, 100);
		using var vm = CreateViewModel("TUT1024_1.DAT", path);
		var view = new TutorialView { DataContext = vm };
		var window = new Window { Content = view, Width = 1000, Height = 800 };
		try
		{
			window.Show();
			window.UpdateLayout();
			Dispatcher.UIThread.RunJobs();

			var texts = Texts(view);
			using (Assert.EnterMultipleScope())
			{
				Assert.That(texts, Does.Contain("Diagnostics"));
				Assert.That(texts, Does.Contain("Error"));
				Assert.That(texts, Does.Contain(vm.Diagnostics[0].Message));
				Assert.That(texts, Does.Contain("Frame 0 \u00b7 word index 1"));
				Assert.That(texts, Does.Contain("No complete frames"));
				Assert.That(texts, Does.Contain("No complete tutorial frames could be decoded. See the diagnostics above for details."));
				Assert.That(IsEffectivelyVisible(FindText(view, "Diagnostics")), Is.True);
				Assert.That(IsEffectivelyVisible(FindText(view, "No complete frames")), Is.True);
				Assert.That(IsEffectivelyVisible(FindText(view, "Timeline")), Is.False);
			}
		}
		finally
		{
			window.Close();
			Dispatcher.UIThread.RunJobs();
		}
	}
}