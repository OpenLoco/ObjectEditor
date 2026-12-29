using Avalonia.Controls;
using Avalonia.Headless.NUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Dat.Types.Scores;
using Gui.Models;
using Gui.ViewModels;
using Gui.Views;
using NUnit.Framework;
using System.Linq;

namespace Tests;

[TestFixture]
public class ScoresViewModelTests
{
	static FileSystemItem LocalFile()
		=> new("scores", @"C:\locomotion\scores.dat", null, null, null, FileLocation.Local);

	static ScoresViewModel CreateVm(ScoresFile file)
		=> new(LocalFile(), null!, file);

	static ScenarioIndexEntry Entry(
		string filename,
		string name,
		byte category = 0,
		ScenarioIndexFlags flags = ScenarioIndexFlags.Flag0,
		ushort startYear = 1930,
		ushort completedMonths = 0,
		string highscore = "",
		string objective = "")
		=> new()
		{
			Filename = filename,
			ScenarioName = name,
			Category = category,
			Flags = flags,
			StartYear = startYear,
			CompletedMonths = completedMonths,
			HighscoreName = highscore,
			Objective = objective,
		};

	static ScoresFile SampleFile()
		=> new()
		{
			Header = ScoresHeader.Create(numFiles: 5, totalFileSize: 12345, numScenarios: 3),
			Scenarios =
			[
				Entry("c.dat", "Charlie", category: 0, flags: ScenarioIndexFlags.Flag0 | ScenarioIndexFlags.Completed, startYear: 1930, completedMonths: 60, highscore: "Carol", objective: "Deliver coal"),
				Entry("a.dat", "Alpha", category: 0, flags: ScenarioIndexFlags.Flag0 | ScenarioIndexFlags.Completed, startYear: 1900, completedMonths: 120, highscore: "Alice", objective: "Deliver coal"),
				Entry("b.dat", "Bravo", category: 2, flags: ScenarioIndexFlags.Flag0, startYear: 1950, completedMonths: 0, highscore: "Bob", objective: "Build railway"),
			],
		};

	[Test]
	public void LoadsHeaderAndEntries_SortedByName()
	{
		using var vm = CreateVm(SampleFile());

		using (Assert.EnterMultipleScope())
		{
			Assert.That(vm.HasLoadError, Is.False);
			Assert.That(vm.HeaderSummary, Is.EqualTo("Locomotion scores index · version 1"));
			Assert.That(vm.HeaderDetail, Is.EqualTo("3 scenario entries · 5 files in scenario folder · folder size 12,345 bytes"));
			Assert.That(vm.Entries.Select(e => e.DisplayName), Is.EqualTo(new[] { "Alpha", "Bravo", "Charlie" }));
			Assert.That(vm.EntryCountText, Is.EqualTo("3 of 3 scenarios shown"));
			Assert.That(vm.HasNoEntries, Is.False);
			Assert.That(vm.SelectedEntry?.DisplayName, Is.EqualTo("Alpha"));
			Assert.That(vm.CategoryOptions.Select(c => c.Label), Is.EqualTo(new[] { "All categories", "Beginner (0)", "Medium (2)" }));
		}
	}

	[Test]
	public void EntryDetails_FormatFlagsStatusAndCurrency()
	{
		var entry = Entry("a.dat", "Alpha", category: 1, flags: ScenarioIndexFlags.Flag0 | ScenarioIndexFlags.Completed, startYear: 1925, completedMonths: 1, highscore: "Alice");
		entry.Description = "Desc";
		entry.Objective = "Objective";
		entry.NumCompetingCompanies = 1;
		entry.CompetingCompanyDelay = 1;
		entry.Currency = new OpenLocoObjectHeader { Flags = 0x12, Name = "GBP", Checksum = 0x34 };
		var file = new ScoresFile { Header = ScoresHeader.Create(1, 10, 1), Scenarios = [entry] };

		using var vm = CreateVm(file);
		var vmEntry = vm.Entries.Single();

		using (Assert.EnterMultipleScope())
		{
			Assert.That(vmEntry.CategoryText, Is.EqualTo("Easy (1)"));
			Assert.That(vmEntry.StartYearText, Is.EqualTo("1925"));
			Assert.That(vmEntry.CompetitorsText, Is.EqualTo("1 competing company, 1 month delay"));
			Assert.That(vmEntry.CompletedStatusText, Is.EqualTo("Completed"));
			Assert.That(vmEntry.CompletedMonthsText, Is.EqualTo("1 month"));
			Assert.That(vmEntry.FlagsText, Is.EqualTo("Flag0, Completed (0x00000003)"));
			Assert.That(vmEntry.CurrencyName, Is.EqualTo("GBP"));
			Assert.That(vmEntry.CurrencyFlagsText, Is.EqualTo("0x00000012"));
			Assert.That(vmEntry.CurrencyChecksumText, Is.EqualTo("0x00000034"));
			Assert.That(vmEntry.PreviewStatus, Is.EqualTo("No preview image stored for this scenario"));
			Assert.That(vm.PreviewStatus, Is.EqualTo(vmEntry.PreviewStatus));
			Assert.That(vm.HasPreview, Is.False);
		}
	}

	[Test]
	public void SearchFilterAndSort_UpdateVisibleEntries()
	{
		using var vm = CreateVm(SampleFile());

		vm.SearchText = "alice";
		Assert.That(vm.Entries.Select(e => e.DisplayName), Is.EqualTo(new[] { "Alpha" }));
		Assert.That(vm.EntryCountText, Is.EqualTo("1 of 3 scenarios shown"));

		vm.SearchText = "deliver coal";
		Assert.That(vm.Entries.Select(e => e.DisplayName), Is.EqualTo(new[] { "Alpha", "Charlie" }));

		vm.SearchText = "b.dat";
		Assert.That(vm.Entries.Select(e => e.DisplayName), Is.EqualTo(new[] { "Bravo" }));

		vm.SearchText = string.Empty;
		vm.SelectedCategory = vm.CategoryOptions.Single(c => c.Category == 2);
		Assert.That(vm.Entries.Select(e => e.DisplayName), Is.EqualTo(new[] { "Bravo" }));

		vm.SelectedCategory = vm.CategoryOptions[0];
		vm.SelectedStatus = "Completed";
		Assert.That(vm.Entries.Select(e => e.DisplayName), Is.EqualTo(new[] { "Alpha", "Charlie" }));

		vm.SelectedStatus = "Not completed";
		Assert.That(vm.Entries.Select(e => e.DisplayName), Is.EqualTo(new[] { "Bravo" }));

		vm.SelectedStatus = "All statuses";
		vm.SelectedSort = "Completed months";
		Assert.That(vm.Entries.Select(e => e.DisplayName), Is.EqualTo(new[] { "Alpha", "Charlie", "Bravo" }));

		vm.SelectedSort = "Start year";
		Assert.That(vm.Entries.Select(e => e.DisplayName), Is.EqualTo(new[] { "Alpha", "Charlie", "Bravo" }));

		vm.SelectedSort = "Filename";
		Assert.That(vm.Entries.Select(e => e.DisplayName), Is.EqualTo(new[] { "Alpha", "Bravo", "Charlie" }));

		vm.SelectedSort = "Category";
		Assert.That(vm.Entries.Select(e => e.DisplayName), Is.EqualTo(new[] { "Alpha", "Charlie", "Bravo" }));

		vm.SearchText = "does-not-exist";
		using (Assert.EnterMultipleScope())
		{
			Assert.That(vm.Entries, Is.Empty);
			Assert.That(vm.HasNoEntries, Is.True);
			Assert.That(vm.SelectedEntry, Is.Null);
			Assert.That(vm.EntryCountText, Is.EqualTo("0 of 3 scenarios shown"));
			Assert.That(vm.PreviewStatus, Is.EqualTo("No scenario selected"));
		}
	}

	[Test]
	public void EmptyFile_ShowsEmptyState()
	{
		var file = new ScoresFile { Header = ScoresHeader.Create(numFiles: 2, totalFileSize: 500, numScenarios: 0) };

		using var vm = CreateVm(file);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(vm.Entries, Is.Empty);
			Assert.That(vm.HasNoEntries, Is.True);
			Assert.That(vm.SelectedEntry, Is.Null);
			Assert.That(vm.EntryCountText, Is.EqualTo("No scenarios in this scores file"));
			Assert.That(vm.PreviewStatus, Is.EqualTo("No scenario selected"));
			Assert.That(vm.HeaderDetail, Is.EqualTo("0 scenario entries · 2 files in scenario folder · folder size 500 bytes"));
		}
	}

	[Test]
	public void TrailingData_IsReportedInHeaderDetail()
	{
		var file = new ScoresFile
		{
			Header = ScoresHeader.Create(numFiles: 0, totalFileSize: 0, numScenarios: 0),
			TrailingData = [1, 2, 3],
		};

		using var vm = CreateVm(file);

		Assert.That(vm.HeaderDetail, Is.EqualTo("0 scenario entries · 0 files in scenario folder · folder size 0 bytes · 3 trailing bytes preserved"));
	}

	[Test]
	public void DisplayName_FallsBackToFilenameThenIndex()
	{
		var file = new ScoresFile
		{
			Header = ScoresHeader.Create(2, 0, 2),
			Scenarios =
			[
				Entry("z-file.dat", ""),
				Entry("", ""),
			],
		};

		using var vm = CreateVm(file);

		Assert.That(vm.Entries.Select(e => e.DisplayName), Is.EqualTo(new[] { "Scenario 2", "z-file.dat" }));
	}

	[AvaloniaTest]
	public void PreviewImage_IsRenderedLazilyOnlyWhenFlagIsSet()
	{
		var withPreview = Entry("p.dat", "With Preview", flags: ScenarioIndexFlags.Flag0 | ScenarioIndexFlags.HasPreviewImage);
		withPreview.Preview[0] = 0;
		withPreview.Preview[1] = 5;
		var withoutPreview = Entry("n.dat", "Without Preview", flags: ScenarioIndexFlags.Flag0);
		var file = new ScoresFile
		{
			Header = ScoresHeader.Create(2, 0, 2),
			Scenarios = [withPreview, withoutPreview],
		};

		using var vm = CreateVm(file);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(vm.SelectedEntry?.DisplayName, Is.EqualTo("With Preview"));
			Assert.That(vm.HasPreview, Is.True);
			Assert.That(vm.PreviewBitmap, Is.Not.Null);
			Assert.That(vm.PreviewStatus, Does.Contain("Preview stored"));
		}

		vm.SelectedEntry = vm.Entries.Single(e => e.DisplayName == "Without Preview");

		using (Assert.EnterMultipleScope())
		{
			Assert.That(vm.HasPreview, Is.False);
			Assert.That(vm.PreviewBitmap, Is.Null);
			Assert.That(vm.PreviewStatus, Is.EqualTo("No preview image stored for this scenario"));
		}
	}

	[AvaloniaTest]
	public void View_BindsSelectedEntryDetailsAndPreview()
	{
		var entry = Entry("a.dat", "Alpha", highscore: "Alice", objective: "Deliver coal", flags: ScenarioIndexFlags.Flag0 | ScenarioIndexFlags.HasPreviewImage);
		entry.Description = "A test scenario";
		var file = new ScoresFile
		{
			Header = ScoresHeader.Create(1, 0, 1),
			Scenarios = [entry],
		};

		using var vm = CreateVm(file);
		var view = new ScoresView { DataContext = vm };
		var window = new Window { Content = view, Width = 1200, Height = 800 };
		try
		{
			window.Show();
			window.UpdateLayout();
			Dispatcher.UIThread.RunJobs();

			var texts = view.GetVisualDescendants()
				.OfType<TextBlock>()
				.Select(t => t.Text)
				.Where(t => !string.IsNullOrWhiteSpace(t))
				.ToList();
			var images = view.GetVisualDescendants().OfType<Image>().ToList();

			using (Assert.EnterMultipleScope())
			{
				Assert.That(texts, Does.Contain("Alpha"));
				Assert.That(texts, Does.Contain("a.dat"));
				Assert.That(texts, Does.Contain("A test scenario"));
				Assert.That(texts, Does.Contain("Deliver coal"));
				Assert.That(texts, Does.Contain("Alice"));
				Assert.That(texts, Does.Contain("Preview stored in scores.dat (128 × 128, 8-bit palette indices)"));
				Assert.That(images.Any(i => i.Source != null), Is.True);
			}
		}
		finally
		{
			window.Close();
		}
	}
}
