using Avalonia.Controls;
using Avalonia.Headless.NUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Dat.Data;
using Dat.FileParsing;
using Dat.Types;
using Dat.Types.SCV5;
using Gui.ViewModels.Loco.SCV5;
using Gui.Views;
using NUnit.Framework;

namespace Tests;

[TestFixture]
public class GameStateViewModelTests
{
	const int ScenarioASize = 0xB96C;
	const int ScenarioBSize = 0x123480;
	const int ScenarioCSize = 0x79D80;
	const int Save1Size = 0x4A0644;
	const int Save2Size = 0x49EA24;

	sealed class UnknownGameState : IGameState;

	static T Read<T>(int size, Action<byte[]>? mutate = null)
		where T : class
	{
		var raw = new byte[size];
		mutate?.Invoke(raw);
		return ByteReader.ReadLocoStruct<T>(raw);
	}

	static string Field(GameStateGroupViewModel group, string label)
		=> group.Fields.Single(f => f.Label == label).Value;

	static GameStateGroupViewModel Group(GameStateViewModel vm, string title)
		=> vm.Sections.OfType<GameStateGroupViewModel>().Single(g => g.Title == title);

	static GameStateArrayViewModel FindArray(GameStateViewModel vm, string groupTitle, string name)
		=> Group(vm, groupTitle).Arrays.Single(a => a.Name == name);

	static void LoadAll(GameStateArrayViewModel array)
	{
		while (array.HasMore)
		{
			array.LoadMoreCommand.Execute().Subscribe(_ => { });
		}
	}

	static string[] Texts(Control root)
		=> root.GetVisualDescendants()
			.OfType<TextBlock>()
			.Select(tb => tb.Text ?? "")
			.ToArray();

	[Test]
	public void NullState_ShowsEmptyPlaceholder()
	{
		using var vm = new GameStateViewModel(null);
		using (Assert.EnterMultipleScope())
		{
			Assert.That(vm.HasState, Is.False);
			Assert.That(vm.State, Is.Null);
			Assert.That(vm.Title, Is.EqualTo("No Game State"));
			Assert.That(vm.Summary, Is.Not.Empty);
			Assert.That(vm.Sections, Is.Empty);
		}
	}

	[Test]
	public void UnknownState_IsReportedAsUnsupported()
	{
		using var vm = new GameStateViewModel(new UnknownGameState());
		using (Assert.EnterMultipleScope())
		{
			Assert.That(vm.HasState, Is.True);
			Assert.That(vm.Title, Is.EqualTo("Unsupported Game State"));
			Assert.That(vm.Summary, Does.Contain(nameof(UnknownGameState)));
			Assert.That(vm.Sections, Is.Empty);
		}
	}

	[Test]
	public void GeneralState_ExposesReadableFieldsAndSummary()
	{
		var state = Read<GeneralStateSave>(ScenarioASize, raw =>
		{
			BitConverter.GetBytes((uint)GameStateFlags.TileManagerLoaded).CopyTo(raw, 0x10);
			BitConverter.GetBytes((ushort)2000).CopyTo(raw, 0x1A);
			"Test Scenario"u8.CopyTo(raw.AsSpan(0x2BC));
		});

		using var vm = new GameStateViewModel(state);
		var time = Group(vm, "Game State: Time & Simulation");
		var scenario = Group(vm, "Game State: Scenario & Objectives");

		using (Assert.EnterMultipleScope())
		{
			Assert.That(vm.Title, Is.EqualTo("General Game State"));
			Assert.That(vm.Summary, Is.EqualTo("200 messages \u00b7 256 scenario filename bytes"));
			Assert.That(Field(time, "Game State Flags"), Is.EqualTo(nameof(GameStateFlags.TileManagerLoaded)));
			Assert.That(Field(time, "Current Year"), Is.EqualTo("2000"));
			Assert.That(Field(scenario, "Scenario Name"), Is.EqualTo("Test Scenario"));
			Assert.That(Field(scenario, "Scenario File Name"), Is.EqualTo("(empty)"));
			Assert.That(vm.Sections, Has.Count.EqualTo(4));
		}

		var messages = scenario.Arrays.Single(a => a.Name == "Messages");
		using (Assert.EnterMultipleScope())
		{
			Assert.That(messages.Count, Is.EqualTo(Limits.kMaxMessages));
			Assert.That(messages.Items, Is.Empty);
		}
	}

	[Test]
	public void Scenario_BuildsGroupedSectionsAndSummary()
	{
		var scenario = new GameStateScenario(
			Read<GameStateScenarioA>(ScenarioASize),
			Read<GameStateScenarioB>(ScenarioBSize),
			Read<GameStateScenarioC>(ScenarioCSize));

		using var vm = new GameStateViewModel(scenario);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(vm.Title, Is.EqualTo("Scenario Game State"));
			Assert.That(vm.Summary, Is.EqualTo("80 towns \u00b7 128 industries \u00b7 1,024 stations \u00b7 8,192 animations \u00b7 64 waves"));
			Assert.That(
				vm.Sections.OfType<GameStateGroupViewModel>().Select(g => g.Title),
				Is.EqualTo(new[]
				{
					"Game State A: Time & Simulation",
					"Game State A: Scenario & Objectives",
					"Game State A: World & Options",
					"Game State A: Internal State",
					"Game State B: World",
					"Game State C: Scenery & Data",
				}));
		}

		var world = Group(vm, "Game State B: World");
		var scenery = Group(vm, "Game State C: Scenery & Data");
		using (Assert.EnterMultipleScope())
		{
			Assert.That(world.Arrays.Select(a => (a.Name, a.Count)), Is.EqualTo(new[]
			{
				("Towns", 80),
				("Industries", 128),
				("Stations", 1024),
			}));
			Assert.That(scenery.Arrays.Select(a => (a.Name, a.Count)), Is.EqualTo(new[]
			{
				("Animations", 8192),
				("Waves", 64),
				("User Strings", 65536),
				("Routings", 64000),
				("Orders", 256000),
			}));
			Assert.That(world.Arrays.All(a => a.Items.Count == 0), Is.True);
			Assert.That(scenery.Arrays.All(a => a.Items.Count == 0), Is.True);
		}
	}

	[Test]
	public void SaveV1_BuildsLazyCompaniesAndBoundedWorldArrays()
	{
		var save = Read<GameStateSave1>(Save1Size);
		using var vm = new GameStateViewModel(save);
		AssertSave(vm, "Save Game State v1");
	}

	[Test]
	public void SaveV2_BuildsLazyCompaniesAndBoundedWorldArrays()
	{
		var save = Read<GameStateSave2>(Save2Size);
		using var vm = new GameStateViewModel(save);
		AssertSave(vm, "Save Game State v2");
	}

	static void AssertSave(GameStateViewModel vm, string expectedTitle)
	{
		using (Assert.EnterMultipleScope())
		{
			Assert.That(vm.Title, Is.EqualTo(expectedTitle));
			Assert.That(
				vm.Summary,
				Is.EqualTo("15 companies \u00b7 80 towns \u00b7 128 industries \u00b7 1,024 stations \u00b7 20,000 entities \u00b7 8,192 animations \u00b7 64 waves \u00b7 65,536 user string bytes \u00b7 64,000 routings \u00b7 256,000 orders"));
		}

		var companies = vm.Sections.OfType<GameStateArrayViewModel>().Single(a => a.Name == "Companies");
		using (Assert.EnterMultipleScope())
		{
			Assert.That(companies.Count, Is.EqualTo(Limits.kMaxCompanies));
			Assert.That(companies.Items, Is.Empty);
			Assert.That(companies.IsExpanded, Is.False);
			Assert.That(companies.Summary, Is.EqualTo("15 items \u00b7 Name #0 \u00b7 loan 0 \u00b7 PI 0"));
			Assert.That(companies.LoadedStatus, Is.EqualTo("Expand to inspect up to 15 of 15 items"));
		}

		companies.IsExpanded = true;
		using (Assert.EnterMultipleScope())
		{
			Assert.That(companies.Items, Has.Count.EqualTo(GameStateArrayViewModel.CompanyPageSize));
			Assert.That(companies.Items[0], Is.TypeOf<GameStateGroupViewModel>());
			Assert.That(companies.LoadedStatus, Is.EqualTo("Showing 3 of 15 items"));
		}

		var company = (GameStateGroupViewModel)companies.Items[0];
		using (Assert.EnterMultipleScope())
		{
			Assert.That(company.Title, Is.EqualTo("Company 0"));
			Assert.That(company.Subtitle, Is.EqualTo("Name #0 \u00b7 loan 0 \u00b7 PI 0"));
			Assert.That(company.IsExpanded, Is.False);
			Assert.That(company.Fields, Is.Not.Empty);
			Assert.That(company.Arrays.Select(a => a.Name), Does.Contain("Cash"));
			Assert.That(company.Arrays.Single(a => a.Name == "Cash").Items, Is.Empty);
		}

		LoadAll(companies);
		using (Assert.EnterMultipleScope())
		{
			Assert.That(companies.Items, Has.Count.EqualTo(Limits.kMaxCompanies));
			Assert.That(companies.HasMore, Is.False);
			Assert.That(companies.LoadedStatus, Is.EqualTo("Showing all 15 items"));
		}

		var entities = FindArray(vm, "World", "Entities");
		using (Assert.EnterMultipleScope())
		{
			Assert.That(entities.Count, Is.EqualTo(Limits.kMaxEntities));
			Assert.That(entities.Items, Is.Empty);
			Assert.That(entities.Summary, Is.EqualTo("20,000 items \u00b7 00 00 00 00 00 00 00 00 \u2026 each"));
		}

		entities.IsExpanded = true;
		using (Assert.EnterMultipleScope())
		{
			Assert.That(entities.Items, Has.Count.EqualTo(GameStateArrayViewModel.BlobPageSize));
			Assert.That(entities.LoadedStatus, Is.EqualTo("Showing 20 of 20,000 items"));
		}

		var entity = (GameStateBlobEntryViewModel)entities.Items[0];
		using (Assert.EnterMultipleScope())
		{
			Assert.That(entity.Title, Is.EqualTo("Entity 0"));
			Assert.That(entity.LengthText, Is.EqualTo("128 bytes"));
			Assert.That(entity.HexLines, Is.Empty);
		}

		LoadAll(entities);
		using (Assert.EnterMultipleScope())
		{
			Assert.That(entities.Items, Has.Count.EqualTo(GameStateArrayViewModel.BlobMaxItems));
			Assert.That(entities.HasMore, Is.False);
			Assert.That(entities.LoadedStatus, Is.EqualTo("Showing 100 of 20,000 items (viewer limit)"));
		}

		var orders = FindArray(vm, "Data Tables", "Orders");
		using (Assert.EnterMultipleScope())
		{
			Assert.That(orders.Count, Is.EqualTo(Limits.kMaxOrders));
			Assert.That(orders.Items, Is.Empty);
		}

		orders.IsExpanded = true;
		using (Assert.EnterMultipleScope())
		{
			Assert.That(orders.Items, Has.Count.EqualTo(GameStateArrayViewModel.LargeScalarPageSize));
			Assert.That(orders.LoadedStatus, Is.EqualTo("Showing 50 of 256,000 items"));
		}

		var order = (GameStateScalarEntryViewModel)orders.Items[0];
		using (Assert.EnterMultipleScope())
		{
			Assert.That(order.Index, Is.EqualTo("[0]"));
			Assert.That(order.Value, Is.EqualTo("0x00"));
		}

		LoadAll(orders);
		using (Assert.EnterMultipleScope())
		{
			Assert.That(orders.Items, Has.Count.EqualTo(GameStateArrayViewModel.LargeScalarMaxItems));
			Assert.That(orders.LoadedStatus, Is.EqualTo("Showing 200 of 256,000 items (viewer limit)"));
		}

		var animations = FindArray(vm, "Scenery & Animation", "Animations");
		using (Assert.EnterMultipleScope())
		{
			Assert.That(animations.Count, Is.EqualTo(Limits.kMaxAnimations));
			Assert.That(animations.Summary, Is.EqualTo("8,192 items \u00b7 00 00 00 00 00 00 each"));
		}
	}

	[Test]
	public void ArrayViewModel_IsLazyAndRespectsViewerLimit()
	{
		var created = 0;
		var array = new GameStateArrayViewModel(
			"Items",
			1000,
			"preview",
			index =>
			{
				created++;
				return new GameStateScalarEntryViewModel(index, index.ToString());
			},
			pageSize: 10,
			maxItems: 25);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(array.Summary, Is.EqualTo("1,000 items \u00b7 preview"));
			Assert.That(array.LoadedStatus, Is.EqualTo("Expand to inspect up to 25 of 1,000 items"));
			Assert.That(array.Items, Is.Empty);
			Assert.That(created, Is.Zero);
			Assert.That(array.HasMore, Is.True);
		}

		array.IsExpanded = true;
		using (Assert.EnterMultipleScope())
		{
			Assert.That(array.Items, Has.Count.EqualTo(10));
			Assert.That(created, Is.EqualTo(10));
			Assert.That(array.LoadedStatus, Is.EqualTo("Showing 10 of 1,000 items"));
			Assert.That(array.HasMore, Is.True);
		}

		array.LoadNextPage();
		array.LoadNextPage();
		using (Assert.EnterMultipleScope())
		{
			Assert.That(array.Items, Has.Count.EqualTo(25));
			Assert.That(created, Is.EqualTo(25));
			Assert.That(array.LoadedStatus, Is.EqualTo("Showing 25 of 1,000 items (viewer limit)"));
			Assert.That(array.HasMore, Is.False);
		}

		array.LoadNextPage();
		Assert.That(array.Items, Has.Count.EqualTo(25));

		array.IsExpanded = false;
		array.IsExpanded = true;
		Assert.That(array.Items, Has.Count.EqualTo(25));

		array.Dispose();
		Assert.That(array.Items, Is.Empty);
	}

	[Test]
	public void ArrayViewModel_ClampsLimitToCountAndHandlesEmpty()
	{
		using var small = new GameStateArrayViewModel("Small", 5, "", index => new GameStateScalarEntryViewModel(index, index.ToString()), pageSize: 10, maxItems: 100);
		using (Assert.EnterMultipleScope())
		{
			Assert.That(small.Summary, Is.EqualTo("5 items"));
			Assert.That(small.IsEmpty, Is.False);
			Assert.That(small.LoadedStatus, Is.EqualTo("Expand to inspect up to 5 of 5 items"));
		}

		small.IsExpanded = true;
		using (Assert.EnterMultipleScope())
		{
			Assert.That(small.Items, Has.Count.EqualTo(5));
			Assert.That(small.LoadedStatus, Is.EqualTo("Showing all 5 items"));
			Assert.That(small.HasMore, Is.False);
		}

		using var empty = new GameStateArrayViewModel("Empty", 0, "", _ => null);
		using (Assert.EnterMultipleScope())
		{
			Assert.That(empty.Summary, Is.EqualTo("0 items"));
			Assert.That(empty.LoadedStatus, Is.EqualTo("No items"));
			Assert.That(empty.IsEmpty, Is.True);
			Assert.That(empty.HasMore, Is.False);
		}

		empty.IsExpanded = true;
		Assert.That(empty.Items, Is.Empty);
	}

	[Test]
	public void BlobEntry_LoadsBoundedHexDumpOnlyWhenExpanded()
	{
		var bytes = Enumerable.Range(0, 600).Select(i => (byte)(i % 256)).ToArray();
		var entry = new GameStateBlobEntryViewModel("Entity 0", bytes);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(entry.Title, Is.EqualTo("Entity 0"));
			Assert.That(entry.LengthText, Is.EqualTo("600 bytes"));
			Assert.That(entry.Preview, Is.EqualTo("00 01 02 03 04 05 06 07 08 09 0A 0B \u2026"));
			Assert.That(entry.HexLines, Is.Empty);
			Assert.That(entry.IsDumpLoaded, Is.False);
			Assert.That(entry.HasNotice, Is.False);
		}

		entry.IsExpanded = true;
		using (Assert.EnterMultipleScope())
		{
			Assert.That(entry.IsDumpLoaded, Is.True);
			Assert.That(entry.HexLines, Has.Count.EqualTo(32));
			Assert.That(entry.HexLines[0], Is.EqualTo("0000  00 01 02 03 04 05 06 07  08 09 0A 0B 0C 0D 0E 0F"));
			Assert.That(entry.LoadedNotice, Is.EqualTo("Showing first 512 of 600 bytes."));
			Assert.That(entry.HasNotice, Is.True);
		}

		entry.IsExpanded = false;
		entry.IsExpanded = true;
		Assert.That(entry.HexLines, Has.Count.EqualTo(32));
	}

	[Test]
	public void BlobEntry_HandlesEmptyAndShortData()
	{
		var empty = new GameStateBlobEntryViewModel("Empty", null);
		using (Assert.EnterMultipleScope())
		{
			Assert.That(empty.Preview, Is.EqualTo("(empty)"));
			Assert.That(empty.LengthText, Is.EqualTo("0 bytes"));
		}

		empty.IsExpanded = true;
		using (Assert.EnterMultipleScope())
		{
			Assert.That(empty.HexLines, Is.Empty);
			Assert.That(empty.LoadedNotice, Is.EqualTo("No data."));
			Assert.That(empty.HasNotice, Is.True);
		}

		var shortEntry = new GameStateBlobEntryViewModel("Short", Enumerable.Range(1, 20).Select(i => (byte)i).ToArray());
		shortEntry.IsExpanded = true;
		using (Assert.EnterMultipleScope())
		{
			Assert.That(shortEntry.HexLines, Has.Count.EqualTo(2));
			Assert.That(shortEntry.HexLines[1].TrimEnd(), Is.EqualTo("0010  11 12 13 14"));
			Assert.That(shortEntry.HexLines[1].Length, Is.EqualTo(54));
			Assert.That(shortEntry.LoadedNotice, Is.Empty);
			Assert.That(shortEntry.HasNotice, Is.False);
		}
	}

	[Test]
	public void Group_FormatsFieldsAndPreviewsReadably()
	{
		using var group = new GameStateGroupViewModel("Group", "Subtitle");
		group.AddField("Flag", true);
		group.AddField("Blank", "   ");
		group.AddField("Flags", GameStateFlags.TileManagerLoaded | GameStateFlags.PreferredOwnerName);
		group.AddField("Position", new DatPos2(3, 4));
		group.AddField("Count", 42);
		group.AddByteArray("Hex", [0x01, 0xAB]);
		group.AddScalarArray("Numbers", new[] { 1000, 2000 });
		group.AddScalarArray("EmptyNumbers", Array.Empty<ushort>());

		using (Assert.EnterMultipleScope())
		{
			Assert.That(group.HasSubtitle, Is.True);
			Assert.That(Field(group, "Flag"), Is.EqualTo("Yes"));
			Assert.That(Field(group, "Blank"), Is.EqualTo("(empty)"));
			Assert.That(Field(group, "Flags"), Is.EqualTo("TileManagerLoaded, PreferredOwnerName"));
			Assert.That(Field(group, "Position"), Is.EqualTo("X=3, Y=4"));
			Assert.That(Field(group, "Count"), Is.EqualTo("42"));
		}

		var hex = group.Arrays.Single(a => a.Name == "Hex");
		var numbers = group.Arrays.Single(a => a.Name == "Numbers");
		var empty = group.Arrays.Single(a => a.Name == "EmptyNumbers");
		using (Assert.EnterMultipleScope())
		{
			Assert.That(hex.Summary, Is.EqualTo("2 items \u00b7 0x01, 0xAB"));
			Assert.That(numbers.Summary, Is.EqualTo("2 items \u00b7 1000, 2000"));
			Assert.That(empty.Summary, Is.EqualTo("0 items"));
			Assert.That(empty.LoadedStatus, Is.EqualTo("No items"));
		}

		hex.IsExpanded = true;
		numbers.IsExpanded = true;
		using (Assert.EnterMultipleScope())
		{
			Assert.That(((GameStateScalarEntryViewModel)hex.Items[0]).Value, Is.EqualTo("0x01"));
			Assert.That(((GameStateScalarEntryViewModel)numbers.Items[1]).Value, Is.EqualTo("2000"));
		}
	}

	[AvaloniaTest]
	public void View_RendersSaveStateWithBoundedControls()
	{
		var save = Read<GameStateSave1>(Save1Size);
		using var vm = new GameStateViewModel(save);
		var view = new GameStateView { DataContext = vm };
		var window = new Window { Content = view, Width = 1000, Height = 800 };
		try
		{
			window.Show();
			window.UpdateLayout();
			Dispatcher.UIThread.RunJobs();

			var visuals = view.GetVisualDescendants().ToList();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(visuals.Select(v => v.GetType().Name), Does.Not.Contain("PropertyGrid"));
				Assert.That(visuals, Has.Count.LessThan(3000));
				Assert.That(Texts(view), Does.Contain("Save Game State v1"));
				Assert.That(Texts(view), Does.Contain("General State: Time & Simulation"));
			}

			var companies = vm.Sections.OfType<GameStateArrayViewModel>().Single(a => a.Name == "Companies");
			companies.IsExpanded = true;
			window.UpdateLayout();
			Dispatcher.UIThread.RunJobs();

			using (Assert.EnterMultipleScope())
			{
				Assert.That(companies.Items, Has.Count.EqualTo(GameStateArrayViewModel.CompanyPageSize));
				Assert.That(Texts(view), Does.Contain("Company 0"));
				Assert.That(Texts(view), Does.Contain("Company 1"));
				Assert.That(view.GetVisualDescendants().Count(), Is.LessThan(4000));
			}

			var entities = FindArray(vm, "World", "Entities");
			entities.IsExpanded = true;
			LoadAll(entities);
			window.UpdateLayout();
			Dispatcher.UIThread.RunJobs();

			using (Assert.EnterMultipleScope())
			{
				Assert.That(entities.Items, Has.Count.EqualTo(GameStateArrayViewModel.BlobMaxItems));
				Assert.That(Texts(view), Does.Contain("Entity 0"));
				Assert.That(view.GetVisualDescendants().Count(), Is.LessThan(6000));
			}
		}
		finally
		{
			window.Close();
			Dispatcher.UIThread.RunJobs();
		}
	}
}