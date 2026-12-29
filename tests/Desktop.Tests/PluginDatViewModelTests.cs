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
public class PluginDatViewModelTests
{
	static FileSystemItem LocalFile()
		=> new("plugin", @"C:\locomotion\plugin.dat", null, null, null, FileLocation.Local);

	static PluginDatViewModel CreateVm(PluginDatFile model)
		=> new(LocalFile(), null!, model);

	static OpenLocoObjectHeader ObjectRef(byte type, string name, uint checksum)
		=> new() { Flags = type, Name = name, Checksum = checksum };

	static PluginDatEntry Entry(byte type, byte sourceGame, string filename, string displayName, string name, uint checksum)
		=> new()
		{
			Header = new OpenLocoObjectHeader
			{
				Flags = (uint)type | ((uint)sourceGame << 6),
				Name = name,
				Checksum = checksum,
			},
			Filename = filename,
			DisplayName = displayName,
			DecodedFileSize = 0x1000,
			NumImages = 4,
		};

	static PluginDatFile SampleFile() => new()
	{
		Header = PluginDatHeader.Create(numObjects: 3, totalFileSize: 12345, dateHash: 0xAC45F7FE, fileSize: 100, storedNumObjects: 5),
		Entries =
		[
			Entry(23, 2, "M.DAT", "Bravo", "BRAVO", 0x11223344),
			Entry(44, 0, "Z.DAT", "Alpha", "ALPHA", 0xAABBCCDD),
			Entry(23, 1, "A.DAT", "Charlie", "CHARLIE", 0x55667788),
		],
	};

	static List<string?> CollectTexts(Visual root)
		=> root.GetVisualDescendants()
			.OfType<TextBlock>()
			.Select(t => t.Text)
			.Where(t => !string.IsNullOrWhiteSpace(t))
			.ToList();

	[Test]
	public void LoadsHeaderEntriesAndOptions()
	{
		using var vm = CreateVm(SampleFile());

		using (Assert.EnterMultipleScope())
		{
			Assert.That(vm.HasLoadError, Is.False);
			Assert.That(vm.LoadError, Is.Null);
			Assert.That(vm.HeaderSummary, Is.EqualTo("Locomotion object index (plugin.dat) · version 1"));
			Assert.That(vm.HeaderDetail, Is.EqualTo("3 objects (5 incl. corrupt .dat files) · 3 entries parsed · 100 entry bytes · 12,345 total object bytes · date hash 0xAC45F7FE"));
			Assert.That(vm.Entries.Select(e => e.DisplayName), Is.EqualTo(new[] { "Alpha", "Bravo", "Charlie" }));
			Assert.That(vm.SelectedEntry?.DisplayName, Is.EqualTo("Alpha"));
			Assert.That(vm.EntryCountText, Is.EqualTo("3 of 3 objects shown"));
			Assert.That(vm.HasNoEntries, Is.False);
			Assert.That(vm.TypeOptions.Select(t => t.Label), Is.EqualTo(new[] { "All object types", "Vehicle (23)", "Unknown (44)" }));
			Assert.That(vm.SourceGameOptions, Is.EqualTo(new[] { "All source games", "Custom (0)", "Data (1)", "Vanilla (2)", "OpenLoco (3)" }));
			Assert.That(vm.SortOptions, Is.EqualTo(new[] { "Display name", "Filename", "Object type", "Source game" }));
		}
	}

	[Test]
	public void Search_FiltersByAllFields()
	{
		using var vm = CreateVm(SampleFile());

		vm.SearchText = "bravo";
		Assert.That(vm.Entries.Select(e => e.DisplayName), Is.EqualTo(new[] { "Bravo" }));

		vm.SearchText = "a.dat";
		Assert.That(vm.Entries.Select(e => e.DisplayName), Is.EqualTo(new[] { "Charlie" }));

		vm.SearchText = "11223344";
		Assert.That(vm.Entries.Select(e => e.DisplayName), Is.EqualTo(new[] { "Bravo" }));

		vm.SearchText = "unknown (44)";
		Assert.That(vm.Entries.Select(e => e.DisplayName), Is.EqualTo(new[] { "Alpha" }));

		vm.SearchText = "data (1)";
		Assert.That(vm.Entries.Select(e => e.DisplayName), Is.EqualTo(new[] { "Charlie" }));

		vm.SearchText = "  ALPHA  ";
		Assert.That(vm.Entries.Select(e => e.DisplayName), Is.EqualTo(new[] { "Alpha" }));

		vm.SearchText = "missing";
		using (Assert.EnterMultipleScope())
		{
			Assert.That(vm.Entries, Is.Empty);
			Assert.That(vm.HasNoEntries, Is.True);
			Assert.That(vm.SelectedEntry, Is.Null);
			Assert.That(vm.EntryCountText, Is.EqualTo("0 of 3 objects shown"));
		}
	}

	[Test]
	public void Filters_ByTypeAndSourceGame()
	{
		using var vm = CreateVm(SampleFile());

		vm.SelectedType = vm.TypeOptions.Single(t => t.Type == 23);
		using (Assert.EnterMultipleScope())
		{
			Assert.That(vm.Entries.Select(e => e.DisplayName), Is.EqualTo(new[] { "Bravo", "Charlie" }));
			Assert.That(vm.EntryCountText, Is.EqualTo("2 of 3 objects shown"));
		}

		vm.SelectedType = vm.TypeOptions[0];
		vm.SelectedSourceGame = "Vanilla (2)";
		Assert.That(vm.Entries.Select(e => e.DisplayName), Is.EqualTo(new[] { "Bravo" }));

		vm.SelectedSourceGame = "OpenLoco (3)";
		using (Assert.EnterMultipleScope())
		{
			Assert.That(vm.Entries, Is.Empty);
			Assert.That(vm.HasNoEntries, Is.True);
			Assert.That(vm.SelectedEntry, Is.Null);
			Assert.That(vm.EntryCountText, Is.EqualTo("0 of 3 objects shown"));
		}

		vm.SelectedSourceGame = "All source games";
		vm.SelectedType = vm.TypeOptions.Single(t => t.Type == 23);
		vm.SelectedSourceGame = "Data (1)";
		Assert.That(vm.Entries.Select(e => e.DisplayName), Is.EqualTo(new[] { "Charlie" }));
	}

	[Test]
	public void Sorts_ByFilenameObjectTypeAndSourceGame()
	{
		using var vm = CreateVm(SampleFile());

		vm.SelectedSort = "Filename";
		Assert.That(vm.Entries.Select(e => e.DisplayName), Is.EqualTo(new[] { "Charlie", "Bravo", "Alpha" }));

		vm.SelectedSort = "Object type";
		Assert.That(vm.Entries.Select(e => e.DisplayName), Is.EqualTo(new[] { "Bravo", "Charlie", "Alpha" }));

		vm.SelectedSort = "Source game";
		Assert.That(vm.Entries.Select(e => e.DisplayName), Is.EqualTo(new[] { "Alpha", "Charlie", "Bravo" }));

		vm.SelectedSort = "Display name";
		Assert.That(vm.Entries.Select(e => e.DisplayName), Is.EqualTo(new[] { "Alpha", "Bravo", "Charlie" }));
	}

	[Test]
	public void EmptyModel_ShowsEmptyState()
	{
		using var vm = CreateVm(new PluginDatFile());

		using (Assert.EnterMultipleScope())
		{
			Assert.That(vm.HeaderSummary, Is.EqualTo("Locomotion object index (plugin.dat) · version 1"));
			Assert.That(vm.HeaderDetail, Is.EqualTo("0 objects · 0 entries parsed · 0 entry bytes · 0 total object bytes · date hash 0x00000000"));
			Assert.That(vm.EntryCountText, Is.EqualTo("No objects in this plugin.dat file"));
			Assert.That(vm.HasNoEntries, Is.True);
			Assert.That(vm.SelectedEntry, Is.Null);
			Assert.That(vm.Entries, Is.Empty);
			Assert.That(vm.TypeOptions.Select(t => t.Label), Is.EqualTo(new[] { "All object types" }));
		}
	}

	[Test]
	public void TrailingData_IsReportedInHeaderDetail()
	{
		var file = SampleFile();
		file.TrailingData = [1, 2, 3];
		using var vm = CreateVm(file);
		Assert.That(vm.HeaderDetail, Does.EndWith(" · 3 trailing bytes preserved"));

		var single = SampleFile();
		single.TrailingData = [1];
		using var singleVm = CreateVm(single);
		Assert.That(singleVm.HeaderDetail, Does.EndWith(" · 1 trailing byte preserved"));
	}

	[Test]
	public void HeaderCounts_UseCorrectPluralisation()
	{
		var twoEntries = new PluginDatFile
		{
			Header = PluginDatHeader.Create(numObjects: 1, totalFileSize: 0, dateHash: 0),
			Entries =
			[
				Entry(23, 0, "A.DAT", "Alpha", "ALPHA", 1),
				Entry(23, 0, "B.DAT", "Bravo", "BRAVO", 2),
			],
		};
		using var twoVm = CreateVm(twoEntries);
		using (Assert.EnterMultipleScope())
		{
			Assert.That(twoVm.HeaderDetail, Is.EqualTo("1 object · 2 entries parsed · 0 entry bytes · 0 total object bytes · date hash 0x00000000"));
			Assert.That(twoVm.EntryCountText, Is.EqualTo("2 of 2 objects shown"));
		}

		var oneEntry = new PluginDatFile
		{
			Header = PluginDatHeader.Create(numObjects: 1, totalFileSize: 0, dateHash: 0),
			Entries = [Entry(23, 0, "A.DAT", "Alpha", "ALPHA", 1)],
		};
		using var oneVm = CreateVm(oneEntry);
		using (Assert.EnterMultipleScope())
		{
			Assert.That(oneVm.HeaderDetail, Is.EqualTo("1 object · 1 entry parsed · 0 entry bytes · 0 total object bytes · date hash 0x00000000"));
			Assert.That(oneVm.EntryCountText, Is.EqualTo("1 of 1 object shown"));
		}
	}

	[Test]
	public void LoadError_ShowsErrorMessage()
	{
		using var vm = new PluginDatViewModel(LocalFile(), null!, null, "boom");

		using (Assert.EnterMultipleScope())
		{
			Assert.That(vm.HasLoadError, Is.True);
			Assert.That(vm.LoadError, Is.EqualTo("boom"));
			Assert.That(vm.HeaderSummary, Is.EqualTo("Unable to load plugin.dat"));
			Assert.That(vm.HeaderDetail, Is.EqualTo(string.Empty));
			Assert.That(vm.EntryCountText, Is.EqualTo("No objects loaded"));
			Assert.That(vm.Entries, Is.Empty);
			Assert.That(vm.SelectedEntry, Is.Null);
			Assert.That(vm.HasNoEntries, Is.True);
			Assert.That(vm.TypeOptions.Select(t => t.Label), Is.EqualTo(new[] { "All object types" }));
		}
	}

	[Test]
	public void NullModel_WithoutError_UsesDefaultHeader()
	{
		using var vm = new PluginDatViewModel(LocalFile(), null!, null, null);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(vm.HasLoadError, Is.False);
			Assert.That(vm.LoadError, Is.Null);
			Assert.That(vm.HeaderSummary, Is.EqualTo("Locomotion object index (plugin.dat) · version 1"));
			Assert.That(vm.HeaderDetail, Is.EqualTo("0 objects · 0 entries parsed · 0 entry bytes · 0 total object bytes · date hash 0x00000000"));
			Assert.That(vm.EntryCountText, Is.EqualTo("No objects in this plugin.dat file"));
			Assert.That(vm.HasNoEntries, Is.True);
		}
	}

	[Test]
	public void EntryViewModel_FormatsAllFields()
	{
		var entry = new PluginDatEntry
		{
			Header = new OpenLocoObjectHeader { Flags = 23u | (2u << 6), Name = "", Checksum = 0x11223344 },
			Filename = "VEH.DAT",
			DecodedFileSize = 4096,
			DisplayName = "",
			NumImages = 12,
			Intelligence = 1,
			Aggressiveness = 2,
			Competitiveness = 3,
			Header3Padding = [1, 2, 3, 4, 5],
			RequiredObjects =
			[
				ObjectRef(0x77, "REQ", 0x34),
				ObjectRef(0x77, "", 0xAB),
			],
			AlsoLoadObjects = [ObjectRef(0x88, "LOAD", 0x56)],
		};
		var vm = new PluginDatEntryViewModel(entry, 2);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(vm.Index, Is.EqualTo(2));
			Assert.That(vm.DisplayName, Is.EqualTo("VEH.DAT"));
			Assert.That(vm.Filename, Is.EqualTo("VEH.DAT"));
			Assert.That(vm.ObjectName, Is.EqualTo("(unnamed)"));
			Assert.That(vm.ObjectTypeText, Is.EqualTo("Vehicle (23)"));
			Assert.That(vm.SourceGameText, Is.EqualTo("Vanilla (2)"));
			Assert.That(vm.FlagsText, Is.EqualTo("0x00000097"));
			Assert.That(vm.ChecksumText, Is.EqualTo("0x11223344"));
			Assert.That(vm.DecodedFileSizeText, Is.EqualTo("4,096 bytes"));
			Assert.That(vm.SerializedLengthText, Is.EqualTo("91 bytes"));
			Assert.That(vm.NumImagesText, Is.EqualTo("12"));
			Assert.That(vm.IntelligenceText, Is.EqualTo("1"));
			Assert.That(vm.AggressivenessText, Is.EqualTo("2"));
			Assert.That(vm.CompetitivenessText, Is.EqualTo("3"));
			Assert.That(vm.Header3PaddingHex, Is.EqualTo("01 02 03 04 05"));
			Assert.That(vm.RequiredObjectsText, Is.EqualTo("REQ (0x00000034), (unnamed 0x000000AB)"));
			Assert.That(vm.AlsoLoadObjectsText, Is.EqualTo("LOAD (0x00000056)"));
			Assert.That(vm.RequiredObjectsCountText, Is.EqualTo("2 objects"));
			Assert.That(vm.AlsoLoadObjectsCountText, Is.EqualTo("1 object"));
			Assert.That(vm.Matches("req"), Is.True);
			Assert.That(vm.Matches("0x11223344"), Is.True);
			Assert.That(vm.Matches("veh.dat"), Is.True);
			Assert.That(vm.Matches("not-present"), Is.False);
		}
	}

	[Test]
	public void EntryViewModel_FallsBackForMissingData()
	{
		var empty = new PluginDatEntry
		{
			Header = new OpenLocoObjectHeader { Flags = 44 },
			Filename = "",
			DisplayName = "",
			Header3Padding = [],
		};
		var vm = new PluginDatEntryViewModel(empty, 4);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(vm.DisplayName, Is.EqualTo("Object 5"));
			Assert.That(vm.ObjectName, Is.EqualTo("(unnamed)"));
			Assert.That(vm.ObjectTypeText, Is.EqualTo("Unknown (44)"));
			Assert.That(vm.SourceGameText, Is.EqualTo("Custom (0)"));
			Assert.That(vm.Header3PaddingHex, Is.EqualTo("(none)"));
			Assert.That(vm.RequiredObjectsText, Is.EqualTo("None"));
			Assert.That(vm.AlsoLoadObjectsText, Is.EqualTo("None"));
			Assert.That(vm.RequiredObjectsCountText, Is.EqualTo("0 objects"));
			Assert.That(vm.AlsoLoadObjectsCountText, Is.EqualTo("0 objects"));
			Assert.That(vm.SerializedLengthText, Is.EqualTo("36 bytes"));
			Assert.That(PluginDatEntryViewModel.FormatObjectType(200), Is.EqualTo("Unknown (200)"));
			Assert.That(PluginDatEntryViewModel.FormatObjectType(23), Is.EqualTo("Vehicle (23)"));
			Assert.That(PluginDatEntryViewModel.FormatSourceGame(3), Is.EqualTo("OpenLoco (3)"));
			Assert.That(PluginDatEntryViewModel.FormatSourceGame(9), Is.EqualTo("Unknown (9)"));
		}
	}

	[Test]
	public void Dispose_UnsubscribesWithoutThrowing()
	{
		var vm = CreateVm(SampleFile());
		vm.SearchText = "alpha";

		Assert.DoesNotThrow(() => vm.Dispose());
	}

	[AvaloniaTest]
	public void View_RendersEntriesAndDetails()
	{
		using var vm = CreateVm(SampleFile());
		var view = new PluginDatView { DataContext = vm };
		var window = new Window { Content = view, Width = 1200, Height = 800 };
		try
		{
			window.Show();
			window.UpdateLayout();
			Dispatcher.UIThread.RunJobs();

			var texts = CollectTexts(view);
			using (Assert.EnterMultipleScope())
			{
				Assert.That(texts, Does.Contain("Locomotion object index (plugin.dat) · version 1"));
				Assert.That(texts, Does.Contain("Alpha"));
				Assert.That(texts, Does.Contain("Bravo"));
				Assert.That(texts, Does.Contain("Charlie"));
				Assert.That(texts, Does.Contain("M.DAT"));
				Assert.That(texts, Does.Contain("Vehicle (23)"));
				Assert.That(texts, Does.Contain("Vanilla (2)"));
				Assert.That(texts, Does.Contain("Object header"));
				Assert.That(texts, Does.Contain("ALPHA"));
				Assert.That(texts, Does.Contain("0xAABBCCDD"));
			}

			vm.SelectedEntry = vm.Entries.Single(e => e.DisplayName == "Bravo");
			window.UpdateLayout();
			Dispatcher.UIThread.RunJobs();
			var bravoTexts = CollectTexts(view);
			using (Assert.EnterMultipleScope())
			{
				Assert.That(bravoTexts, Does.Contain("BRAVO"));
				Assert.That(bravoTexts, Does.Contain("0x11223344"));
				Assert.That(bravoTexts, Does.Contain("0x00000097"));
			}
		}
		finally
		{
			window.Close();
		}
	}

	[AvaloniaTest]
	public void View_ShowsNoMatchAndLoadErrorStates()
	{
		using var vm = CreateVm(SampleFile());
		using var errorVm = new PluginDatViewModel(LocalFile(), null!, null, "boom");
		var view = new PluginDatView { DataContext = vm };
		var window = new Window { Content = view, Width = 1200, Height = 800 };
		try
		{
			window.Show();
			window.UpdateLayout();
			Dispatcher.UIThread.RunJobs();

			vm.SearchText = "does-not-exist";
			window.UpdateLayout();
			Dispatcher.UIThread.RunJobs();
			Assert.That(CollectTexts(view), Does.Contain("No objects match the current filter."));

			view.DataContext = errorVm;
			window.UpdateLayout();
			Dispatcher.UIThread.RunJobs();
			var texts = CollectTexts(view);
			using (Assert.EnterMultipleScope())
			{
				Assert.That(texts, Does.Contain("Unable to read plugin.dat"));
				Assert.That(texts, Does.Contain("boom"));
			}
		}
		finally
		{
			window.Close();
		}
	}
}