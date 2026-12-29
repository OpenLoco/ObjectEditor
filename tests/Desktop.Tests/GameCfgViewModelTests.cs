using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.NUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Dat.Types.Config;
using Dat.Types.Scores;
using Gui.Models;
using Gui.ViewModels;
using Gui.Views;
using NUnit.Framework;

namespace Tests;

[TestFixture]
public class GameCfgViewModelTests
{
	static FileSystemItem LocalFile()
		=> new("gamecfg", @"C:\locomotion\GAME.CFG", null, null, null, FileLocation.Local);

	static GameCfgViewModel CreateVm(GameCfgFile model)
		=> new(LocalFile(), null!, model);

	static GameCfgViewModel CreateDefaultVm(Action<LocoConfig> configure)
	{
		var file = GameCfgFile.CreateDefault();
		configure(file.Config);
		return CreateVm(file);
	}

	static GameCfgSectionViewModel Section(GameCfgViewModel vm, string title)
		=> vm.Sections.Single(s => s.Title == title);

	static string Field(GameCfgViewModel vm, string section, string label)
		=> Section(vm, section).Fields.Single(f => f.Label == label).Value;

	static string HexBytes(int count, string value = "01")
		=> string.Join(' ', Enumerable.Repeat(value, count));

	static List<string?> CollectTexts(Visual root)
		=> root.GetVisualDescendants()
			.OfType<TextBlock>()
			.Select(t => t.Text)
			.Where(t => !string.IsNullOrWhiteSpace(t))
			.ToList();

	[Test]
	public void DefaultModel_ShowsAllSectionsAndDefaults()
	{
		using var vm = CreateVm(GameCfgFile.CreateDefault());

		using (Assert.EnterMultipleScope())
		{
			Assert.That(vm.HasError, Is.False);
			Assert.That(vm.ErrorMessage, Is.Null);
			Assert.That(vm.HasContent, Is.True);
			Assert.That(vm.SummaryText, Is.EqualTo("Locomotion configuration (game.cfg) · legacy format 0x00062272"));
			Assert.That(vm.DetailText, Is.EqualTo("538 bytes · 9 sections"));
			Assert.That(vm.Sections.Select(s => s.Title), Is.EqualTo(new[]
			{
				"General",
				"Display",
				"Audio",
				"News settings",
				"Keyboard shortcuts",
				"Preferred currency",
				"Network",
				"Player",
				"Padding",
			}));
			Assert.That(vm.HasTrailingData, Is.False);
			Assert.That(vm.TrailingDataText, Is.EqualTo(string.Empty));
		}

		using (Assert.EnterMultipleScope())
		{
			Assert.That(Field(vm, "General", "Flags"), Is.EqualTo("ExportObjectsWithSaves (0x00000008)"));
			Assert.That(Field(vm, "General", "Measurement format"), Is.EqualTo("Imperial (0)"));
			Assert.That(Field(vm, "General", "Countdown"), Is.EqualTo("0"));
			Assert.That(Field(vm, "General", "var_0D"), Is.EqualTo("false (0)"));
			Assert.That(Field(vm, "General", "Edge scrolling"), Is.EqualTo("1"));
			Assert.That(Field(vm, "General", "Construction marker"), Is.EqualTo("0"));
			Assert.That(Field(vm, "General", "Vehicles min scale"), Is.EqualTo("2"));
			Assert.That(Field(vm, "General", "var_72"), Is.EqualTo("0"));
			Assert.That(Field(vm, "General", "Height marker offset"), Is.EqualTo("0x0100 (256)"));
			Assert.That(Field(vm, "General", "Station names min scale"), Is.EqualTo("2"));
			Assert.That(Field(vm, "General", "Scenario selected tab"), Is.EqualTo("0"));
		}

		using (Assert.EnterMultipleScope())
		{
			Assert.That(Field(vm, "Display", "Resolution"), Is.EqualTo("-1 × -1"));
			Assert.That(Field(vm, "Display", "Backup resolution"), Is.EqualTo("65535 × 65535"));
		}

		using (Assert.EnterMultipleScope())
		{
			Assert.That(Field(vm, "Audio", "Audio device GUID"), Is.EqualTo(HexBytes(16, "00")));
			Assert.That(Field(vm, "Audio", "var_1E"), Is.EqualTo("1"));
			Assert.That(Field(vm, "Audio", "Force software audio mixer"), Is.EqualTo("0"));
			Assert.That(Field(vm, "Audio", "Music playing"), Is.EqualTo("1"));
			Assert.That(Field(vm, "Audio", "Max vehicle sounds"), Is.EqualTo("16"));
			Assert.That(Field(vm, "Audio", "Max sound instances"), Is.EqualTo("10"));
			Assert.That(Field(vm, "Audio", "Sound quality"), Is.EqualTo("2"));
			Assert.That(Field(vm, "Audio", "Music playlist"), Is.EqualTo("CurrentEra (0)"));
			Assert.That(Field(vm, "Audio", "Volume"), Is.EqualTo("-1100"));
			Assert.That(Field(vm, "Audio", "Enabled music"), Is.EqualTo($"29 of 29 tracks enabled · {HexBytes(LocoConfig.EnabledMusicCount)}"));
		}

		var news = Section(vm, "News settings");
		using (Assert.EnterMultipleScope())
		{
			Assert.That(news.Fields.Select(f => f.Label), Is.EqualTo(Enumerable.Range(1, 6).Select(i => $"News setting {i}")));
			Assert.That(news.Fields.Select(f => f.Value), Is.EqualTo(new[]
			{
				"NewsWindow (2)",
				"NewsWindow (2)",
				"Ticker (1)",
				"NewsWindow (2)",
				"NewsWindow (2)",
				"None (0)",
			}));
		}

		var shortcuts = Section(vm, "Keyboard shortcuts");
		using (Assert.EnterMultipleScope())
		{
			Assert.That(shortcuts.Fields, Has.Count.EqualTo(LocoConfig.KeyboardShortcutCount));
			Assert.That(shortcuts.Fields[0].Label, Is.EqualTo("Shortcut 0x2A (key 1)"));
			Assert.That(shortcuts.Fields[0].Value, Is.EqualTo("0xFF, 0xFF"));
			Assert.That(shortcuts.Fields[^1].Label, Is.EqualTo("Shortcut 0x6E (key 35)"));
			Assert.That(shortcuts.Fields[^1].Value, Is.EqualTo("0xFF, 0xFF"));
		}

		using (Assert.EnterMultipleScope())
		{
			Assert.That(Field(vm, "Preferred currency", "Name"), Is.EqualTo("CURRDOLL"));
			Assert.That(Field(vm, "Preferred currency", "Flags"), Is.EqualTo("0x00000082"));
			Assert.That(Field(vm, "Preferred currency", "Checksum"), Is.EqualTo("0x00000000"));
			Assert.That(Field(vm, "Network", "Connection timeout"), Is.EqualTo("25,000 ms"));
			Assert.That(Field(vm, "Network", "Last host"), Is.EqualTo("(none)"));
			Assert.That(Field(vm, "Player", "Preferred name"), Is.EqualTo("(none)"));
			Assert.That(Field(vm, "Padding", "pad_29"), Is.EqualTo("0x01"));
			Assert.That(Field(vm, "Padding", "pad_A9"), Is.EqualTo(HexBytes(LocoConfig.PadA9Length)));
		}
	}

	[Test]
	public void Flags_FormatKnownAndUnknownBits()
	{
		using var gridlines = CreateDefaultVm(c => c.Flags = GameCfgFlags.GridlinesOnLandscape | GameCfgFlags.ShowHeightAsUnits);
		using var unknown = CreateDefaultVm(c => c.Flags = (GameCfgFlags)0x407);
		using var extra = CreateDefaultVm(c => c.Flags = GameCfgFlags.ExportObjectsWithSaves | (GameCfgFlags)0x10);
		using var none = CreateDefaultVm(c => c.Flags = GameCfgFlags.None);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(Field(gridlines, "General", "Flags"), Is.EqualTo("GridlinesOnLandscape, ShowHeightAsUnits (0x00000003)"));
			Assert.That(Field(unknown, "General", "Flags"), Is.EqualTo("GridlinesOnLandscape, ShowHeightAsUnits, LandscapeSmoothing, Unknown(0x00000400) (0x00000407)"));
			Assert.That(Field(extra, "General", "Flags"), Is.EqualTo("ExportObjectsWithSaves, Unknown(0x00000010) (0x00000018)"));
			Assert.That(Field(none, "General", "Flags"), Is.EqualTo("None (0x00000000)"));
		}
	}

	[Test]
	public void CustomValues_AreFormattedForDisplay()
	{
		using var vm = CreateDefaultVm(c =>
		{
			c.Flags = GameCfgFlags.PreferredCurrencyForNewGames
				| GameCfgFlags.PreferredCurrencyAlways
				| GameCfgFlags.LandscapeSmoothing
				| GameCfgFlags.UsePreferredOwnerName;
			c.ResolutionWidth = 800;
			c.ResolutionHeight = 600;
			c.BackupResolutionWidth = 1024;
			c.BackupResolutionHeight = 768;
			c.MeasurementFormat = (MeasurementFormat)7;
			c.Countdown = 12;
			c.Var0D = true;
			c.EdgeScrolling = 0;
			c.ConstructionMarker = 3;
			c.VehiclesMinScale = 4;
			c.Var72 = 5;
			c.HeightMarkerOffset = 0x200;
			c.StationNamesMinScale = 6;
			c.ScenarioSelectedTab = 2;
			c.MusicPlaylist = MusicPlaylistType.All;
			c.NewsSettings[0] = (NewsType)9;
			c.EnabledMusic = Enumerable.Repeat((byte)1, LocoConfig.EnabledMusicCount).ToArray();
			c.EnabledMusic[0] = 0;
			c.EnabledMusic[1] = 0;
			c.LastHost = "host.example";
			c.PreferredName = "Player One";
			c.PreferredCurrency = new OpenLocoObjectHeader { Flags = 0x82, Name = "", Checksum = 0x1234 };
			c.KeyboardShortcuts[0] = new KeyboardShortcut(0x08, 0x01);
		});

		using (Assert.EnterMultipleScope())
		{
			Assert.That(Field(vm, "General", "Flags"), Is.EqualTo("LandscapeSmoothing, PreferredCurrencyForNewGames, PreferredCurrencyAlways, UsePreferredOwnerName (0x000002C4)"));
			Assert.That(Field(vm, "General", "Measurement format"), Is.EqualTo("Unknown (7)"));
			Assert.That(Field(vm, "General", "Countdown"), Is.EqualTo("12"));
			Assert.That(Field(vm, "General", "var_0D"), Is.EqualTo("true (1)"));
			Assert.That(Field(vm, "General", "Edge scrolling"), Is.EqualTo("0"));
			Assert.That(Field(vm, "General", "Construction marker"), Is.EqualTo("3"));
			Assert.That(Field(vm, "General", "Vehicles min scale"), Is.EqualTo("4"));
			Assert.That(Field(vm, "General", "var_72"), Is.EqualTo("5"));
			Assert.That(Field(vm, "General", "Height marker offset"), Is.EqualTo("0x0200 (512)"));
			Assert.That(Field(vm, "General", "Station names min scale"), Is.EqualTo("6"));
			Assert.That(Field(vm, "General", "Scenario selected tab"), Is.EqualTo("2"));
			Assert.That(Field(vm, "Display", "Resolution"), Is.EqualTo("800 × 600"));
			Assert.That(Field(vm, "Display", "Backup resolution"), Is.EqualTo("1024 × 768"));
			Assert.That(Field(vm, "Audio", "Music playlist"), Is.EqualTo("All (1)"));
			Assert.That(Field(vm, "Audio", "Enabled music"), Is.EqualTo($"27 of 29 tracks enabled · 00 00 {HexBytes(27)}"));
			Assert.That(Field(vm, "News settings", "News setting 1"), Is.EqualTo("Unknown (9)"));
			Assert.That(Field(vm, "Keyboard shortcuts", "Shortcut 0x2A (key 1)"), Is.EqualTo("0x08, 0x01"));
			Assert.That(Field(vm, "Preferred currency", "Name"), Is.EqualTo("(none)"));
			Assert.That(Field(vm, "Preferred currency", "Checksum"), Is.EqualTo("0x00001234"));
			Assert.That(Field(vm, "Network", "Last host"), Is.EqualTo("host.example"));
			Assert.That(Field(vm, "Player", "Preferred name"), Is.EqualTo("Player One"));
		}
	}

	[Test]
	public void EnumFallbacks_AndWhitespaceStrings_AreHandled()
	{
		using var vm = CreateDefaultVm(c =>
		{
			c.MusicPlaylist = (MusicPlaylistType)9;
			c.LastHost = "   ";
			c.PreferredName = "  ";
			c.PreferredCurrency = new OpenLocoObjectHeader { Name = " " };
		});

		using (Assert.EnterMultipleScope())
		{
			Assert.That(Field(vm, "Audio", "Music playlist"), Is.EqualTo("Unknown (9)"));
			Assert.That(Field(vm, "Network", "Last host"), Is.EqualTo("(none)"));
			Assert.That(Field(vm, "Player", "Preferred name"), Is.EqualTo("(none)"));
			Assert.That(Field(vm, "Preferred currency", "Name"), Is.EqualTo("(none)"));
		}

		using var custom = CreateDefaultVm(c => c.MusicPlaylist = MusicPlaylistType.Custom);
		Assert.That(Field(custom, "Audio", "Music playlist"), Is.EqualTo("Custom (2)"));
	}

	[Test]
	public void TrailingData_IsReportedAndPreserved()
	{
		var file = GameCfgFile.CreateDefault();
		file.TrailingData = [0xAA, 0xBB, 0xCC];
		using var vm = CreateVm(file);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(vm.DetailText, Is.EqualTo("538 bytes · 9 sections · 3 trailing bytes preserved"));
			Assert.That(vm.HasTrailingData, Is.True);
			Assert.That(vm.TrailingDataText, Is.EqualTo("AA BB CC"));
		}
	}

	[Test]
	public void LoadError_ShowsErrorMessage()
	{
		using var vm = new GameCfgViewModel(LocalFile(), null!, null, "boom");

		using (Assert.EnterMultipleScope())
		{
			Assert.That(vm.HasError, Is.True);
			Assert.That(vm.ErrorMessage, Is.EqualTo("boom"));
			Assert.That(vm.HasContent, Is.False);
			Assert.That(vm.SummaryText, Is.EqualTo("Unable to load game.cfg"));
			Assert.That(vm.DetailText, Is.EqualTo(string.Empty));
			Assert.That(vm.Sections, Is.Empty);
			Assert.That(vm.HasTrailingData, Is.False);
			Assert.That(vm.TrailingDataText, Is.EqualTo(string.Empty));
		}
	}

	[Test]
	public void NullModel_WithoutError_ResetsToDefaults()
	{
		using var vm = new GameCfgViewModel(LocalFile(), null!, null, null);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(vm.HasError, Is.False);
			Assert.That(vm.ErrorMessage, Is.Null);
			Assert.That(vm.HasContent, Is.False);
			Assert.That(vm.SummaryText, Is.EqualTo("No game.cfg loaded"));
			Assert.That(vm.DetailText, Is.EqualTo(string.Empty));
			Assert.That(vm.Sections, Is.Empty);
			Assert.That(vm.HasTrailingData, Is.False);
			Assert.That(vm.TrailingDataText, Is.EqualTo(string.Empty));
		}
	}

	[AvaloniaTest]
	public void View_RendersSectionsValuesAndTrailingData()
	{
		var file = GameCfgFile.CreateDefault();
		file.TrailingData = [0xAA, 0xBB, 0xCC];
		using var vm = CreateVm(file);
		var view = new GameCfgView { DataContext = vm };
		var window = new Window { Content = view, Width = 1200, Height = 900 };
		try
		{
			window.Show();
			window.UpdateLayout();
			Dispatcher.UIThread.RunJobs();

			var texts = CollectTexts(view);
			using (Assert.EnterMultipleScope())
			{
				Assert.That(texts, Does.Contain("Locomotion configuration (game.cfg) · legacy format 0x00062272"));
				Assert.That(texts, Does.Contain("538 bytes · 9 sections · 3 trailing bytes preserved"));
				Assert.That(texts, Does.Contain("General"));
				Assert.That(texts, Does.Contain("ExportObjectsWithSaves (0x00000008)"));
				Assert.That(texts, Does.Contain("Display"));
				Assert.That(texts, Does.Contain("-1 × -1"));
				Assert.That(texts, Does.Contain("Audio"));
				Assert.That(texts, Does.Contain("Music playlist"));
				Assert.That(texts, Does.Contain("News settings"));
				Assert.That(texts, Does.Contain("Keyboard shortcuts"));
				Assert.That(texts, Does.Contain("Shortcut 0x2A (key 1)"));
				Assert.That(texts, Does.Contain("Preferred currency"));
				Assert.That(texts, Does.Contain("CURRDOLL"));
				Assert.That(texts, Does.Contain("Network"));
				Assert.That(texts, Does.Contain("25,000 ms"));
				Assert.That(texts, Does.Contain("Player"));
				Assert.That(texts, Does.Contain("Padding"));
				Assert.That(texts, Does.Contain("Trailing data"));
				Assert.That(texts, Does.Contain("AA BB CC"));
			}
		}
		finally
		{
			window.Close();
		}
	}

	[AvaloniaTest]
	public void View_RendersLoadErrorState()
	{
		using var vm = new GameCfgViewModel(LocalFile(), null!, null, "boom");
		var view = new GameCfgView { DataContext = vm };
		var window = new Window { Content = view, Width = 1200, Height = 800 };
		try
		{
			window.Show();
			window.UpdateLayout();
			Dispatcher.UIThread.RunJobs();

			var texts = CollectTexts(view);
			using (Assert.EnterMultipleScope())
			{
				Assert.That(texts, Does.Contain("Unable to load game.cfg"));
				Assert.That(texts, Does.Contain("boom"));
			}
		}
		finally
		{
			window.Close();
		}
	}
}