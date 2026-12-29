using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.NUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Dat.Types.Plugin;
using Dat.Types.Scores;
using Gui.Models;
using Gui.ViewModels;
using Gui.Views;
using NUnit.Framework;

namespace Tests;

[TestFixture]
public class Plugin2DatViewModelTests
{
	static FileSystemItem LocalFile()
		=> new("plugin2", @"C:\locomotion\plugin2.dat", null, null, null, FileLocation.Local);

	static Plugin2DatViewModel CreateVm(Plugin2DatFile model)
		=> new(LocalFile(), null!, model);

	static PluginDatFile EmbeddedIndex(int entryCount)
	{
		var file = new PluginDatFile
		{
			Header = PluginDatHeader.Create((uint)entryCount, totalFileSize: 12345, dateHash: 0xAC45F7FE),
		};
		for (var i = 0; i < entryCount; i++)
		{
			file.Entries.Add(new PluginDatEntry
			{
				Header = new OpenLocoObjectHeader { Flags = 23u | (2u << 6), Name = $"OBJ{i}", Checksum = 0x100 + (uint)i },
				Filename = $"OBJ{i}.DAT",
				DisplayName = $"Object {i + 1}",
				DecodedFileSize = 0x200,
				NumImages = 2,
			});
		}

		return file;
	}

	static List<string?> CollectTexts(Visual root)
		=> root.GetVisualDescendants()
			.OfType<TextBlock>()
			.Select(t => t.Text)
			.Where(t => !string.IsNullOrWhiteSpace(t))
			.ToList();

	[Test]
	public void EmptyFile_ShowsEmptyState()
	{
		using var vm = CreateVm(Plugin2DatFile.Read([]));

		using (Assert.EnterMultipleScope())
		{
			Assert.That(vm.HasLoadError, Is.False);
			Assert.That(vm.LoadError, Is.Null);
			Assert.That(vm.KindLabel, Is.EqualTo("Empty"));
			Assert.That(vm.SummaryText, Is.EqualTo("plugin2.dat · Empty"));
			Assert.That(vm.DetailText, Is.EqualTo("0 bytes · file is empty"));
			Assert.That(vm.IsEmpty, Is.True);
			Assert.That(vm.HasTextPreview, Is.False);
			Assert.That(vm.TextPreview, Is.EqualTo(string.Empty));
			Assert.That(vm.HasHexDump, Is.False);
			Assert.That(vm.HexDump, Is.EqualTo(string.Empty));
			Assert.That(vm.HasParseError, Is.False);
			Assert.That(vm.ParseErrorText, Is.Null);
			Assert.That(vm.HasIndex, Is.False);
			Assert.That(vm.IndexSummary, Is.EqualTo(string.Empty));
			Assert.That(vm.IndexCountText, Is.EqualTo("No objects"));
			Assert.That(vm.IndexEntries, Is.Empty);
			Assert.That(vm.SelectedEntry, Is.Null);
		}
	}

	[Test]
	public void TextMarker_ShowsTextPreview()
	{
		using var vm = CreateVm(Plugin2DatFile.Read([0x31, 0x20, 0x0D, 0x0A]));

		using (Assert.EnterMultipleScope())
		{
			Assert.That(vm.KindLabel, Is.EqualTo("Text marker"));
			Assert.That(vm.SummaryText, Is.EqualTo("plugin2.dat · Text marker"));
			Assert.That(vm.DetailText, Is.EqualTo("4 bytes · printable text"));
			Assert.That(vm.IsEmpty, Is.False);
			Assert.That(vm.HasTextPreview, Is.True);
			Assert.That(vm.TextPreview, Is.EqualTo("1 \r\n"));
			Assert.That(vm.HasHexDump, Is.False);
			Assert.That(vm.HexDump, Is.EqualTo(string.Empty));
			Assert.That(vm.HasParseError, Is.False);
			Assert.That(vm.HasIndex, Is.False);
		}
	}

	[Test]
	public void BinaryData_ShowsHexDumpAndParseError()
	{
		var bytes = Enumerable.Repeat((byte)0xAA, 32).ToArray();
		using var vm = CreateVm(Plugin2DatFile.Read(bytes));

		using (Assert.EnterMultipleScope())
		{
			Assert.That(vm.KindLabel, Is.EqualTo("Unrecognised binary data"));
			Assert.That(vm.SummaryText, Is.EqualTo("plugin2.dat · Unrecognised binary data"));
			Assert.That(vm.DetailText, Is.EqualTo("32 bytes · unreadable binary data"));
			Assert.That(vm.IsEmpty, Is.False);
			Assert.That(vm.HasTextPreview, Is.False);
			Assert.That(vm.HasHexDump, Is.True);
			Assert.That(vm.HexDump, Does.StartWith("0000  AA AA"));
			Assert.That(vm.HasParseError, Is.True);
			Assert.That(vm.ParseErrorText, Does.Contain("plugin.dat"));
			Assert.That(vm.HasIndex, Is.False);
			Assert.That(vm.IndexEntries, Is.Empty);
			Assert.That(vm.SelectedEntry, Is.Null);
		}
	}

	[Test]
	public void ShortBinaryData_ShowsHexDumpWithoutParseError()
	{
		using var vm = CreateVm(Plugin2DatFile.Read([0x00, 0x01, 0x02, 0x03]));

		using (Assert.EnterMultipleScope())
		{
			Assert.That(vm.KindLabel, Is.EqualTo("Unrecognised binary data"));
			Assert.That(vm.DetailText, Is.EqualTo("4 bytes · unreadable binary data"));
			Assert.That(vm.HasHexDump, Is.True);
			Assert.That(vm.HexDump, Does.StartWith("0000  00 01 02 03"));
			Assert.That(vm.HasParseError, Is.False);
			Assert.That(vm.ParseErrorText, Is.Null);
			Assert.That(vm.HasIndex, Is.False);
		}
	}

	[Test]
	public void EmbeddedObjectIndex_ShowsIndexEntriesAndSelection()
	{
		var bytes = EmbeddedIndex(3).Write();
		using var vm = CreateVm(Plugin2DatFile.Read(bytes));

		using (Assert.EnterMultipleScope())
		{
			Assert.That(vm.HasLoadError, Is.False);
			Assert.That(vm.KindLabel, Is.EqualTo("Object index"));
			Assert.That(vm.SummaryText, Is.EqualTo("plugin2.dat · Object index"));
			Assert.That(vm.DetailText, Is.EqualTo($"{bytes.Length} bytes · vanilla Locomotion object index"));
			Assert.That(vm.IsEmpty, Is.False);
			Assert.That(vm.HasTextPreview, Is.False);
			Assert.That(vm.HasHexDump, Is.True);
			Assert.That(vm.HexDump, Does.StartWith("0000  03 00 00 01"));
			Assert.That(vm.HasParseError, Is.False);
			Assert.That(vm.ParseErrorText, Is.Null);
			Assert.That(vm.HasIndex, Is.True);
			Assert.That(vm.IndexSummary, Is.EqualTo("Embedded object index · version 1 · 3 objects · date hash 0xAC45F7FE"));
			Assert.That(vm.IndexCountText, Is.EqualTo("3 objects"));
			Assert.That(vm.IndexEntries.Select(e => e.DisplayName), Is.EqualTo(new[] { "Object 1", "Object 2", "Object 3" }));
			Assert.That(vm.SelectedEntry, Is.SameAs(vm.IndexEntries[0]));
			Assert.That(vm.SelectedEntry!.Filename, Is.EqualTo("OBJ0.DAT"));
			Assert.That(vm.SelectedEntry!.NumImagesText, Is.EqualTo("2"));
		}
	}

	[Test]
	public void EmbeddedIndex_SingleObjectUsesSingular()
	{
		var bytes = EmbeddedIndex(1).Write();
		using var vm = CreateVm(Plugin2DatFile.Read(bytes));

		using (Assert.EnterMultipleScope())
		{
			Assert.That(vm.KindLabel, Is.EqualTo("Object index"));
			Assert.That(vm.DetailText, Is.EqualTo($"{bytes.Length} bytes · vanilla Locomotion object index"));
			Assert.That(vm.IndexSummary, Is.EqualTo("Embedded object index · version 1 · 1 object · date hash 0xAC45F7FE"));
			Assert.That(vm.IndexCountText, Is.EqualTo("1 object"));
			Assert.That(vm.IndexEntries, Has.Count.EqualTo(1));
			Assert.That(vm.SelectedEntry, Is.SameAs(vm.IndexEntries[0]));
		}
	}

	[Test]
	public void LoadError_ShowsErrorMessage()
	{
		using var vm = new Plugin2DatViewModel(LocalFile(), null!, null, "boom");

		using (Assert.EnterMultipleScope())
		{
			Assert.That(vm.HasLoadError, Is.True);
			Assert.That(vm.LoadError, Is.EqualTo("boom"));
			Assert.That(vm.SummaryText, Is.EqualTo("Unable to load plugin2.dat"));
			Assert.That(vm.DetailText, Is.EqualTo(string.Empty));
			Assert.That(vm.KindLabel, Is.EqualTo("Unknown"));
			Assert.That(vm.TextPreview, Is.EqualTo(string.Empty));
			Assert.That(vm.HasTextPreview, Is.False);
			Assert.That(vm.HexDump, Is.EqualTo(string.Empty));
			Assert.That(vm.HasHexDump, Is.False);
			Assert.That(vm.IsEmpty, Is.True);
			Assert.That(vm.HasParseError, Is.False);
			Assert.That(vm.ParseErrorText, Is.Null);
			Assert.That(vm.HasIndex, Is.False);
			Assert.That(vm.IndexSummary, Is.EqualTo(string.Empty));
			Assert.That(vm.IndexCountText, Is.EqualTo("No objects"));
			Assert.That(vm.IndexEntries, Is.Empty);
			Assert.That(vm.SelectedEntry, Is.Null);
		}
	}

	[Test]
	public void NullModel_WithoutError_ResetsToDefaults()
	{
		using var vm = new Plugin2DatViewModel(LocalFile(), null!, null, null);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(vm.HasLoadError, Is.False);
			Assert.That(vm.LoadError, Is.Null);
			Assert.That(vm.SummaryText, Is.EqualTo("No plugin2.dat loaded"));
			Assert.That(vm.DetailText, Is.EqualTo(string.Empty));
			Assert.That(vm.KindLabel, Is.EqualTo("Unknown"));
			Assert.That(vm.IsEmpty, Is.True);
			Assert.That(vm.HasHexDump, Is.False);
			Assert.That(vm.HasTextPreview, Is.False);
			Assert.That(vm.HasIndex, Is.False);
			Assert.That(vm.HasParseError, Is.False);
			Assert.That(vm.IndexCountText, Is.EqualTo("No objects"));
			Assert.That(vm.IndexEntries, Is.Empty);
			Assert.That(vm.SelectedEntry, Is.Null);
		}
	}

	[Test]
	public void EmptyErrorMessage_IsTreatedAsNoError()
	{
		using var vm = new Plugin2DatViewModel(LocalFile(), null!, Plugin2DatFile.Read([]), string.Empty);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(vm.HasLoadError, Is.False);
			Assert.That(vm.KindLabel, Is.EqualTo("Empty"));
			Assert.That(vm.SummaryText, Is.EqualTo("plugin2.dat · Empty"));
		}
	}

	[AvaloniaTest]
	public void View_RendersTextBinaryAndEmptyStates()
	{
		using var textVm = CreateVm(Plugin2DatFile.Read([0x31, 0x20, 0x0D, 0x0A]));
		using var binaryVm = CreateVm(Plugin2DatFile.Read(Enumerable.Repeat((byte)0xAA, 32).ToArray()));
		using var emptyVm = CreateVm(Plugin2DatFile.Read([]));
		var view = new Plugin2DatView { DataContext = textVm };
		var window = new Window { Content = view, Width = 1200, Height = 800 };
		try
		{
			window.Show();
			window.UpdateLayout();
			Dispatcher.UIThread.RunJobs();

			var textTexts = CollectTexts(view);
			using (Assert.EnterMultipleScope())
			{
				Assert.That(textTexts, Does.Contain("plugin2.dat · Text marker"));
				Assert.That(textTexts, Does.Contain("4 bytes · printable text"));
				Assert.That(textTexts, Does.Contain("Text contents"));
				Assert.That(textTexts, Does.Contain("1 \r\n"));
			}

			view.DataContext = binaryVm;
			window.UpdateLayout();
			Dispatcher.UIThread.RunJobs();
			var binaryTexts = CollectTexts(view);
			using (Assert.EnterMultipleScope())
			{
				Assert.That(binaryTexts, Does.Contain("plugin2.dat · Unrecognised binary data"));
				Assert.That(binaryTexts, Does.Contain("Binary contents"));
				Assert.That(binaryTexts, Does.Contain("Object index could not be parsed"));
				Assert.That(binaryTexts.Any(t => t!.StartsWith("0000  AA AA", System.StringComparison.Ordinal)), Is.True);
			}

			view.DataContext = emptyVm;
			window.UpdateLayout();
			Dispatcher.UIThread.RunJobs();
			var emptyTexts = CollectTexts(view);
			using (Assert.EnterMultipleScope())
			{
				Assert.That(emptyTexts, Does.Contain("plugin2.dat · Empty"));
				Assert.That(emptyTexts, Does.Contain("Empty file"));
				Assert.That(emptyTexts, Does.Contain("This plugin2.dat file contains no data."));
			}
		}
		finally
		{
			window.Close();
		}
	}

	[AvaloniaTest]
	public void View_RendersIndexAndLoadErrorStates()
	{
		using var indexVm = CreateVm(Plugin2DatFile.Read(EmbeddedIndex(3).Write()));
		using var errorVm = new Plugin2DatViewModel(LocalFile(), null!, null, "boom");
		var view = new Plugin2DatView { DataContext = indexVm };
		var window = new Window { Content = view, Width = 1200, Height = 800 };
		try
		{
			window.Show();
			window.UpdateLayout();
			Dispatcher.UIThread.RunJobs();

			var indexTexts = CollectTexts(view);
			using (Assert.EnterMultipleScope())
			{
				Assert.That(indexTexts, Does.Contain("plugin2.dat · Object index"));
				Assert.That(indexTexts, Does.Contain("Embedded object index · version 1 · 3 objects · date hash 0xAC45F7FE"));
				Assert.That(indexTexts, Does.Contain("Object 1"));
				Assert.That(indexTexts, Does.Contain("Object 2"));
				Assert.That(indexTexts, Does.Contain("Object 3"));
				Assert.That(indexTexts, Does.Contain("OBJ0.DAT"));
				Assert.That(indexTexts, Does.Contain("3 objects"));
				Assert.That(indexTexts, Does.Contain("Object header"));
				Assert.That(indexTexts, Does.Contain("OBJ0"));
				Assert.That(indexTexts, Does.Contain("0x00000100"));
			}

			indexVm.SelectedEntry = indexVm.IndexEntries[1];
			window.UpdateLayout();
			Dispatcher.UIThread.RunJobs();
			var selectedTexts = CollectTexts(view);
			using (Assert.EnterMultipleScope())
			{
				Assert.That(selectedTexts, Does.Contain("OBJ1"));
				Assert.That(selectedTexts, Does.Contain("0x00000101"));
			}

			view.DataContext = errorVm;
			window.UpdateLayout();
			Dispatcher.UIThread.RunJobs();
			var errorTexts = CollectTexts(view);
			using (Assert.EnterMultipleScope())
			{
				Assert.That(errorTexts, Does.Contain("Unable to read plugin2.dat"));
				Assert.That(errorTexts, Does.Contain("boom"));
			}
		}
		finally
		{
			window.Close();
		}
	}
}