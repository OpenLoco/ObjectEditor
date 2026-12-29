using System;
using System.Collections.ObjectModel;
using Dat.Types;
using Dat.Types.SCV5;
using ReactiveUI;

namespace Gui.ViewModels.Loco.SCV5;

public sealed class GameStateViewModel : ReactiveObject, IDisposable
{
	readonly IGameState? _state;

	public GameStateViewModel(IGameState? state)
	{
		_state = state;
		(Title, Summary) = state switch
		{
			null => ("No Game State", "No game state is present in this file."),
			GameStateScenario scenario => BuildScenario(scenario),
			GameStateSave1 save => BuildSave1(save),
			GameStateSave2 save => BuildSave2(save),
			GeneralStateSave general => BuildGeneralState(general),
			_ => ("Unsupported Game State", $"Unsupported game state type '{state.GetType().Name}'.")
		};
	}

	public IGameState? State => _state;
	public string Title { get; }
	public string Summary { get; }
	public bool HasState => _state is not null;
	public ObservableCollection<GameStateItemViewModel> Sections { get; } = [];

	public void Dispose()
	{
		foreach (var section in Sections)
		{
			if (section is IDisposable disposable)
				disposable.Dispose();
		}
		Sections.Clear();
	}

	(string, string) BuildScenario(GameStateScenario scenario)
	{
		AddScenarioASections(scenario.StateA);

		var world = new GameStateGroupViewModel("Game State B: World", "Town, industry and station records (loaded on demand)");
		AddBlobArray(world, "Towns", "Town", scenario.StateB.Towns, town => town.var_0);
		AddBlobArray(world, "Industries", "Industry", scenario.StateB.Industries, industry => industry.var_0);
		AddBlobArray(world, "Stations", "Station", scenario.StateB.Stations, station => station.var_0);
		Sections.Add(world);

		var data = new GameStateGroupViewModel("Game State C: Scenery & Data", "Animation records and large scalar tables (loaded on demand)");
		AddBlobArray(data, "Animations", "Animation", scenario.StateC.Animations, animation => animation.var_0);
		AddBlobArray(data, "Waves", "Wave", scenario.StateC.Waves, wave => wave.var_0);
		data.AddScalarArray("User Strings", scenario.StateC.UserStrings, hex: true, pageSize: GameStateArrayViewModel.LargeScalarPageSize, maxItems: GameStateArrayViewModel.LargeScalarMaxItems);
		data.AddScalarArray("Routings", scenario.StateC.Routings, pageSize: GameStateArrayViewModel.LargeScalarPageSize, maxItems: GameStateArrayViewModel.LargeScalarMaxItems);
		data.AddScalarArray("Orders", scenario.StateC.Orders, hex: true, pageSize: GameStateArrayViewModel.LargeScalarPageSize, maxItems: GameStateArrayViewModel.LargeScalarMaxItems);
		Sections.Add(data);

		return ("Scenario Game State", $"{GameStateFormat.Number(CountOf(scenario.StateB.Towns))} towns \u00b7 {GameStateFormat.Number(CountOf(scenario.StateB.Industries))} industries \u00b7 {GameStateFormat.Number(CountOf(scenario.StateB.Stations))} stations \u00b7 {GameStateFormat.Number(CountOf(scenario.StateC.Animations))} animations \u00b7 {GameStateFormat.Number(CountOf(scenario.StateC.Waves))} waves");
	}

	(string, string) BuildGeneralState(GeneralStateSave general)
	{
		AddGeneralStateSections(general, "Game State");
		return ("General Game State", $"{GameStateFormat.Number(CountOf(general.Messages))} messages \u00b7 {GameStateFormat.Number(CountOf(general.ScenarioFileName))} scenario filename bytes");
	}

	(string, string) BuildSave1(GameStateSave1 save)
	{
		AddGeneralStateSections(save.GeneralState, "General State");

		CompanyType1[] companies = save.Companies ?? [];
		var preview = companies.Length > 0
			? CompanyPreview(companies[0].Name, companies[0].CurrentLoan, companies[0].PerformanceIndex)
			: "";
		Sections.Add(new GameStateArrayViewModel(
			"Companies",
			companies.Length,
			preview,
			index => BuildCompany1($"Company {index}", companies[index]),
			GameStateArrayViewModel.CompanyPageSize,
			GameStateArrayViewModel.CompanyMaxItems));

		AddSaveWorldSections(save.Towns, save.Industries, save.Stations, save.Entities, save.Animations, save.Waves, save.UserStrings, save.Routings, save.Orders);

		return ("Save Game State v1", BuildSaveSummary(companies.Length, save.Towns, save.Industries, save.Stations, save.Entities, save.Animations, save.Waves, save.UserStrings, save.Routings, save.Orders));
	}

	(string, string) BuildSave2(GameStateSave2 save)
	{
		AddGeneralStateSections(save.GeneralState, "General State");

		CompanyType2[] companies = save.Companies ?? [];
		var preview = companies.Length > 0
			? CompanyPreview(companies[0].Name, companies[0].CurrentLoan, companies[0].PerformanceIndex)
			: "";
		Sections.Add(new GameStateArrayViewModel(
			"Companies",
			companies.Length,
			preview,
			index => BuildCompany2($"Company {index}", companies[index]),
			GameStateArrayViewModel.CompanyPageSize,
			GameStateArrayViewModel.CompanyMaxItems));

		AddSaveWorldSections(save.Towns, save.Industries, save.Stations, save.Entities, save.Animations, save.Waves, save.UserStrings, save.Routings, save.Orders);

		return ("Save Game State v2", BuildSaveSummary(companies.Length, save.Towns, save.Industries, save.Stations, save.Entities, save.Animations, save.Waves, save.UserStrings, save.Routings, save.Orders));
	}

	static string BuildSaveSummary(int companies, Town[]? towns, Industry[]? industries, Station[]? stations, Entity[]? entities, Animation[]? animations, Wave[]? waves, byte[]? userStrings, ushort[]? routings, byte[]? orders)
		=> $"{GameStateFormat.Number(companies)} companies \u00b7 {GameStateFormat.Number(CountOf(towns))} towns \u00b7 {GameStateFormat.Number(CountOf(industries))} industries \u00b7 {GameStateFormat.Number(CountOf(stations))} stations \u00b7 {GameStateFormat.Number(CountOf(entities))} entities \u00b7 {GameStateFormat.Number(CountOf(animations))} animations \u00b7 {GameStateFormat.Number(CountOf(waves))} waves \u00b7 {GameStateFormat.Number(CountOf(userStrings))} user string bytes \u00b7 {GameStateFormat.Number(CountOf(routings))} routings \u00b7 {GameStateFormat.Number(CountOf(orders))} orders";

	void AddSaveWorldSections(Town[]? towns, Industry[]? industries, Station[]? stations, Entity[]? entities, Animation[]? animations, Wave[]? waves, byte[]? userStrings, ushort[]? routings, byte[]? orders)
	{
		var world = new GameStateGroupViewModel("World", "Town, industry, station and entity records (loaded on demand)");
		AddBlobArray(world, "Towns", "Town", towns, town => town.var_0);
		AddBlobArray(world, "Industries", "Industry", industries, industry => industry.var_0);
		AddBlobArray(world, "Stations", "Station", stations, station => station.var_0);
		AddBlobArray(world, "Entities", "Entity", entities, entity => entity.var_0);
		Sections.Add(world);

		var scenery = new GameStateGroupViewModel("Scenery & Animation", "Animation and wave records (loaded on demand)");
		AddBlobArray(scenery, "Animations", "Animation", animations, animation => animation.var_0);
		AddBlobArray(scenery, "Waves", "Wave", waves, wave => wave.var_0);
		Sections.Add(scenery);

		var data = new GameStateGroupViewModel("Data Tables", "Large scalar tables (loaded on demand)");
		data.AddScalarArray("User Strings", userStrings, hex: true, pageSize: GameStateArrayViewModel.LargeScalarPageSize, maxItems: GameStateArrayViewModel.LargeScalarMaxItems);
		data.AddScalarArray("Routings", routings, pageSize: GameStateArrayViewModel.LargeScalarPageSize, maxItems: GameStateArrayViewModel.LargeScalarMaxItems);
		data.AddScalarArray("Orders", orders, hex: true, pageSize: GameStateArrayViewModel.LargeScalarPageSize, maxItems: GameStateArrayViewModel.LargeScalarMaxItems);
		Sections.Add(data);
	}

	void AddScenarioASections(GameStateScenarioA s)
	{
		var time = new GameStateGroupViewModel("Game State A: Time & Simulation");
		time.AddField("Game State Flags", s.GameStateFlags);
		time.AddField("Current Day", s.CurrentDay);
		time.AddField("Day Counter", s.DayCounter);
		time.AddField("Current Year", s.CurrentYear);
		time.AddField("Current Month", s.CurrentMonth);
		time.AddField("Current Day Of Month", s.CurrentDayOfMonth);
		time.AddField("Saved View X", s.SavedViewX);
		time.AddField("Saved View Y", s.SavedViewY);
		time.AddField("Saved View Zoom", s.SavedViewZoom);
		time.AddField("Saved View Rotation", s.SavedViewRotation);
		time.AddField("Scenario Ticks", s.ScenarioTicks);
		time.AddField("Var 0x014A", s.var_014A);
		time.AddField("Scenario Ticks 2", s.ScenarioTicks2);
		time.AddField("Magic Number", s.MagicNumber);
		time.AddField("Num Map Animations", s.NumMapAnimations);
		time.AddField("Order Table Length", s.OrderTableLength);
		time.AddField("Traffic Handedness", s.TrafficHandedness);
		time.AddScalarArray("Rng", s.Rng);
		time.AddScalarArray("Unk Rng", s.UnkRng);
		time.AddScalarArray("Tick Start Prng State", s.TickStartPrngState);
		time.AddScalarArray("Tile Update Start Location", s.TileUpdateStartLocation);
		time.AddScalarArray("Currency Multiplication Factor", s.CurrencyMultiplicationFactor);
		time.AddScalarArray("Unused Currency Multiplication Factor", s.UnusedCurrencyMultiplicationFactor);
		time.AddScalarArray("Record Speed", s.RecordSpeed);
		time.AddScalarArray("Record Company", s.RecordCompany);
		time.AddScalarArray("Record Date", s.RecordDate);
		Sections.Add(time);

		var scenario = new GameStateGroupViewModel("Game State A: Scenario & Objectives");
		scenario.AddField("Scenario File Name", GameStateFormat.DecodeString(s.ScenarioFileName));
		scenario.AddField("Scenario Name", GameStateFormat.DecodeString(s.ScenarioName));
		scenario.AddField("Scenario Details", GameStateFormat.DecodeString(s.ScenarioDetails));
		scenario.AddField("Sea Level", s.SeaLevel);
		scenario.AddField("Current Snow Line", s.CurrentSnowLine);
		scenario.AddField("Current Season", s.CurrentSeason);
		scenario.AddField("Current Rain Level", s.CurrentRainLevel);
		scenario.AddField("Max Competing Companies", s.MaxCompetingCompanies);
		scenario.AddField("Competitor Start Delay", s.CompetitorStartDelay);
		scenario.AddField("Preferred AI Intelligence", s.PreferredAIIntelligence);
		scenario.AddField("Preferred AI Aggressiveness", s.PreferredAIAggressiveness);
		scenario.AddField("Preferred AI Competitiveness", s.PreferredAICompetitiveness);
		scenario.AddField("Starting Loan Size", s.StartingLoanSize);
		scenario.AddField("Max Loan Size", s.MaxLoanSize);
		scenario.AddField("NumberOfIndustries", s.NumberOfIndustries);
		scenario.AddField("Loan Interest Rate", s.LoanInterestRate);
		scenario.AddField("Objective Type", s.ObjectiveType);
		scenario.AddField("Objective Flags", s.ObjectiveFlags);
		scenario.AddField("Objective Company Value", s.ObjectiveCompanyValue);
		scenario.AddField("Objective Monthly Vehicle Profit", s.ObjectiveMonthlyVehicleProfit);
		scenario.AddField("Objective Performance Index", s.ObjectivePerformanceIndex);
		scenario.AddField("Objective Delivered Cargo Type", s.ObjectiveDeliveredCargoType);
		scenario.AddField("Objective Delivered Cargo Amount", s.ObjectiveDeliveredCargoAmount);
		scenario.AddField("Objective Time Limit Years", s.ObjectiveTimeLimitYears);
		scenario.AddField("Objective Time Limit Until Year", s.ObjectiveTimeLimitUntilYear);
		scenario.AddField("Objective Months In Challenge", s.ObjectiveMonthsInChallenge);
		scenario.AddField("Objective Completed Challenge In Months", s.ObjectiveCompletedChallengeInMonths);
		scenario.AddField("Industry Flags", s.IndustryFlags);
		scenario.AddField("Forbidden Vehicles Players", s.ForbiddenVehiclesPlayers);
		scenario.AddField("Forbidden Vehicles Competitors", s.ForbiddenVehiclesCompetitors);
		scenario.AddField("Fix Flags", s.FixFlags);
		scenario.AddField("Num Messages", s.NumMessages);
		scenario.AddField("Active Message Index", s.ActiveMessageIndex);
		AddBlobArray(scenario, "Messages", "Message", s.Messages, message => message.var_0);
		Sections.Add(scenario);

		var world = new GameStateGroupViewModel("Game State A: World & Options");
		world.AddField("Last Railroad Option", s.LastRailroadOption);
		world.AddField("Last Road Option", s.LastRoadOption);
		world.AddField("Last Airport", s.LastAirport);
		world.AddField("Last Ship Port", s.LastShipPort);
		world.AddField("Last Vehicle Type", s.LastVehicleType);
		world.AddField("Pickup Direction", s.PickupDirection);
		world.AddField("Last Tree Option", s.LastTreeOption);
		world.AddField("Last Land Option", s.LastLandOption);
		world.AddField("Current Default Level Crossing Type", s.CurrentDefaultLevelCrossingType);
		world.AddField("Last Track Type Option", s.LastTrackTypeOption);
		world.AddField("Last Industry Option", s.LastIndustryOption);
		world.AddField("Last Building Option", s.LastBuildingOption);
		world.AddField("Last Misc Building Option", s.LastMiscBuildingOption);
		world.AddField("Last Wall Option", s.LastWallOption);
		world.AddField("Produce AI Company Timeout", s.ProduceAICompanyTimeout);
		world.AddField("Last Build Vehicles Option", s.LastBuildVehiclesOption);
		world.AddField("Vehicle Preview Rotation Frame", s.VehiclePreviewRotationFrame);
		world.AddField("Road Object Id Is Tram", s.RoadObjectIdIsTram);
		world.AddField("Road Object Id Is Flag7", s.RoadObjectIdIsFlag7);
		world.AddField("Var 0x404", s.var_404);
		world.AddField("Var 0x408", s.var_408);
		world.AddField("Var 0x40C", s.var_40C);
		world.AddField("Var 0x410", s.var_410);
		world.AddScalarArray("Player Companies", s.PlayerCompanies);
		world.AddScalarArray("Entity List Heads", s.EntityListHeads);
		world.AddScalarArray("Entity List Counts", s.EntityListCounts);
		world.AddScalarArray("Scenario Signals", s.ScenarioSignals);
		world.AddScalarArray("Scenario Bridges", s.ScenarioBridges);
		world.AddScalarArray("Scenario Train Stations", s.ScenarioTrainStations);
		world.AddScalarArray("Scenario Track Mods", s.ScenarioTrackMods);
		world.AddScalarArray("Var 0x17A", s.Var_17A);
		world.AddScalarArray("Scenario Road Stations", s.ScenarioRoadStations);
		world.AddScalarArray("Scenario Road Mods", s.ScenarioRoadMods);
		Sections.Add(world);

		var internalState = new GameStateGroupViewModel("Game State A: Internal State");
		internalState.AddField("Var 0x44C", s.var_44C);
		internalState.AddField("Var 0x450", s.var_450);
		internalState.AddField("Var 0x454", s.var_454);
		internalState.AddField("Var 0x458", s.var_458);
		internalState.AddField("Var 0x45C", s.var_45C);
		internalState.AddField("Var 0x460", s.var_460);
		internalState.AddField("Var 0x464", s.var_464);
		internalState.AddField("Var 0x468", s.var_468);
		internalState.AddField("Last Map Window Flags", s.LastMapWindowFlags);
		internalState.AddField("Last Map Window Var 88A", s.LastMapWindowVar88A);
		internalState.AddField("Last Map Window Var 88C", s.LastMapWindowVar88C);
		internalState.AddField("Var 0x478", s.var_478);
		internalState.AddField("Var 0xB95C", s.var_B95C);
		internalState.AddField("Var 0xB960", s.var_B960);
		internalState.AddField("Var 0xB962", s.var_B962);
		internalState.AddField("Var 0xB964", s.var_B964);
		internalState.AddField("Var 0xB966", s.var_B966);
		internalState.AddScalarArray("Last Map Window Size", s.LastMapWindowSize);
		internalState.AddScalarArray("Var 0x047C", s.var_047C, hex: true, pageSize: GameStateArrayViewModel.LargeScalarPageSize, maxItems: GameStateArrayViewModel.LargeScalarMaxItems);
		Sections.Add(internalState);
	}

	void AddGeneralStateSections(GeneralStateSave s, string prefix)
	{
		var time = new GameStateGroupViewModel($"{prefix}: Time & Simulation");
		time.AddField("Game State Flags", (GameStateFlags)s.GameStateFlags);
		time.AddField("Current Day", s.CurrentDay);
		time.AddField("Day Counter", s.DayCounter);
		time.AddField("Current Year", s.CurrentYear);
		time.AddField("Current Month", s.CurrentMonth);
		time.AddField("Current Day Of Month", s.CurrentDayOfMonth);
		time.AddField("Saved View X", s.SavedViewX);
		time.AddField("Saved View Y", s.SavedViewY);
		time.AddField("Saved View Zoom", s.SavedViewZoom);
		time.AddField("Saved View Rotation", s.SavedViewRotation);
		time.AddField("Scenario Ticks", s.ScenarioTicks);
		time.AddField("Var 0x014A", s.var_014A);
		time.AddField("Scenario Ticks 2", s.ScenarioTicks2);
		time.AddField("Magic Number", s.MagicNumber);
		time.AddField("Num Map Animations", s.NumMapAnimations);
		time.AddField("Order Table Length", s.OrderTableLength);
		time.AddField("Traffic Handedness", s.TrafficHandedness);
		time.AddScalarArray("Rng", s.Rng);
		time.AddScalarArray("Unk Rng", s.UnkRng);
		time.AddScalarArray("Tick Start Prng State", s.TickStartPrngState);
		time.AddScalarArray("Tile Update Start Location", s.TileUpdateStartLocation);
		time.AddScalarArray("Currency Multiplication Factor", s.CurrencyMultiplicationFactor);
		time.AddScalarArray("Unused Currency Multiplication Factor", s.UnusedCurrencyMultiplicationFactor);
		time.AddScalarArray("Record Speed", s.RecordSpeed);
		time.AddScalarArray("Record Company", s.RecordCompany);
		time.AddScalarArray("Record Date", s.RecordDate);
		Sections.Add(time);

		var scenario = new GameStateGroupViewModel($"{prefix}: Scenario & Objectives");
		scenario.AddField("Scenario File Name", GameStateFormat.DecodeString(s.ScenarioFileName));
		scenario.AddField("Scenario Name", GameStateFormat.DecodeString(s.ScenarioName));
		scenario.AddField("Scenario Details", GameStateFormat.DecodeString(s.ScenarioDetails));
		scenario.AddField("Sea Level", s.SeaLevel);
		scenario.AddField("Current Snow Line", s.CurrentSnowLine);
		scenario.AddField("Current Season", s.CurrentSeason);
		scenario.AddField("Current Rain Level", s.CurrentRainLevel);
		scenario.AddField("Max Competing Companies", s.MaxCompetingCompanies);
		scenario.AddField("Competitor Start Delay", s.CompetitorStartDelay);
		scenario.AddField("Preferred AI Intelligence", s.PreferredAIIntelligence);
		scenario.AddField("Preferred AI Aggressiveness", s.PreferredAIAggressiveness);
		scenario.AddField("Preferred AI Competitiveness", s.PreferredAICompetitiveness);
		scenario.AddField("Starting Loan Size", s.StartingLoanSize);
		scenario.AddField("Max Loan Size", s.MaxLoanSize);
		scenario.AddField("NumberOfIndustries", s.NumberOfIndustries);
		scenario.AddField("Loan Interest Rate", s.LoanInterestRate);
		scenario.AddField("Objective Type", s.ObjectiveType);
		scenario.AddField("Objective Flags", s.ObjectiveFlags);
		scenario.AddField("Objective Company Value", s.ObjectiveCompanyValue);
		scenario.AddField("Objective Monthly Vehicle Profit", s.ObjectiveMonthlyVehicleProfit);
		scenario.AddField("Objective Performance Index", s.ObjectivePerformanceIndex);
		scenario.AddField("Objective Delivered Cargo Type", s.ObjectiveDeliveredCargoType);
		scenario.AddField("Objective Delivered Cargo Amount", s.ObjectiveDeliveredCargoAmount);
		scenario.AddField("Objective Time Limit Years", s.ObjectiveTimeLimitYears);
		scenario.AddField("Objective Time Limit Until Year", s.ObjectiveTimeLimitUntilYear);
		scenario.AddField("Objective Months In Challenge", s.ObjectiveMonthsInChallenge);
		scenario.AddField("Objective Completed Challenge In Months", s.ObjectiveCompletedChallengeInMonths);
		scenario.AddField("Industry Flags", s.IndustryFlags);
		scenario.AddField("Forbidden Vehicles Players", s.ForbiddenVehiclesPlayers);
		scenario.AddField("Forbidden Vehicles Competitors", s.ForbiddenVehiclesCompetitors);
		scenario.AddField("Fix Flags", s.FixFlags);
		scenario.AddField("Num Messages", s.NumMessages);
		scenario.AddField("Active Message Index", s.ActiveMessageIndex);
		AddBlobArray(scenario, "Messages", "Message", s.Messages, message => message.var_0);
		Sections.Add(scenario);

		var world = new GameStateGroupViewModel($"{prefix}: World & Options");
		world.AddField("Last Railroad Option", s.LastRailroadOption);
		world.AddField("Last Road Option", s.LastRoadOption);
		world.AddField("Last Airport", s.LastAirport);
		world.AddField("Last Ship Port", s.LastShipPort);
		world.AddField("Last Vehicle Type", s.LastVehicleType);
		world.AddField("Pickup Direction", s.PickupDirection);
		world.AddField("Last Tree Option", s.LastTreeOption);
		world.AddField("Last Land Option", s.LastLandOption);
		world.AddField("Current Default Level Crossing Type", s.CurrentDefaultLevelCrossingType);
		world.AddField("Last Track Type Option", s.LastTrackTypeOption);
		world.AddField("Last Industry Option", s.LastIndustryOption);
		world.AddField("Last Building Option", s.LastBuildingOption);
		world.AddField("Last Misc Building Option", s.LastMiscBuildingOption);
		world.AddField("Last Wall Option", s.LastWallOption);
		world.AddField("Produce AI Company Timeout", s.ProduceAICompanyTimeout);
		world.AddField("Last Build Vehicles Option", s.LastBuildVehiclesOption);
		world.AddField("Vehicle Preview Rotation Frame", s.VehiclePreviewRotationFrame);
		world.AddField("Road Object Id Is Tram", s.RoadObjectIdIsTram);
		world.AddField("Road Object Id Is Flag7", s.RoadObjectIdIsFlag7);
		world.AddField("Var 0x404", s.var_404);
		world.AddField("Var 0x408", s.var_408);
		world.AddField("Var 0x40C", s.var_40C);
		world.AddField("Var 0x410", s.var_410);
		world.AddScalarArray("Player Companies", s.PlayerCompanies);
		world.AddScalarArray("Entity List Heads", s.EntityListHeads);
		world.AddScalarArray("Entity List Counts", s.EntityListCounts);
		world.AddScalarArray("Scenario Signals", s.ScenarioSignals);
		world.AddScalarArray("Scenario Bridges", s.ScenarioBridges);
		world.AddScalarArray("Scenario Train Stations", s.ScenarioTrainStations);
		world.AddScalarArray("Scenario Track Mods", s.ScenarioTrackMods);
		world.AddScalarArray("Var 0x17A", s.Var_17A);
		world.AddScalarArray("Scenario Road Stations", s.ScenarioRoadStations);
		world.AddScalarArray("Scenario Road Mods", s.ScenarioRoadMods);
		Sections.Add(world);

		var internalState = new GameStateGroupViewModel($"{prefix}: Internal State");
		internalState.AddField("Var 0x44C", s.var_44C);
		internalState.AddField("Var 0x450", s.var_450);
		internalState.AddField("Var 0x454", s.var_454);
		internalState.AddField("Var 0x458", s.var_458);
		internalState.AddField("Var 0x45C", s.var_45C);
		internalState.AddField("Var 0x460", s.var_460);
		internalState.AddField("Var 0x464", s.var_464);
		internalState.AddField("Var 0x468", s.var_468);
		internalState.AddField("Last Map Window Flags", s.LastMapWindowFlags);
		internalState.AddField("Last Map Window Var 88A", s.LastMapWindowVar88A);
		internalState.AddField("Last Map Window Var 88C", s.LastMapWindowVar88C);
		internalState.AddField("Var 0x478", s.var_478);
		internalState.AddField("Var 0xB95C", s.var_B95C);
		internalState.AddField("Var 0xB960", s.var_B960);
		internalState.AddField("Var 0xB962", s.var_B962);
		internalState.AddField("Var 0xB964", s.var_B964);
		internalState.AddField("Var 0xB966", s.var_B966);
		internalState.AddScalarArray("Last Map Window Size", s.LastMapWindowSize);
		internalState.AddScalarArray("Var 0x047C", s.pad_047C, hex: true, pageSize: GameStateArrayViewModel.LargeScalarPageSize, maxItems: GameStateArrayViewModel.LargeScalarMaxItems);
		Sections.Add(internalState);
	}

	static GameStateGroupViewModel BuildCompany1(string title, CompanyType1 c)
	{
		var group = new GameStateGroupViewModel(title, CompanyPreview(c.Name, c.CurrentLoan, c.PerformanceIndex), isExpanded: false);
		AddCompanyFields(group, c.Name, c.OwnerName, c.ChallengeFlags, c.CurrentLoan, c.UpdateCounter, c.PerformanceIndex, c.CompetitorId, c.OwnerEmotion, c.CustomVehicleColoursSet, c.AvailableVehicles, c.AiPlaystyleFlags, c.AiPlaystyleTownId, c.NumExpenditureYears, c.StartedDate, c.var_49C, c.var_4A0, c.var_4A4, c.var_4A5, c.var_4A6, c.var_4A7, c.ActiveThoughtId, c.HeadquartersZ, c.HeadquartersX, c.HeadquartersY, c.ActiveThoughtRevenueEstimate, c.var_2582, c.var_2596, c.var_259A, c.var_259B, c.var_259C, c.AiPlaceVehicleIndex, c.var_25BE, c.CurrentRating, c.var_25C0_length, c.var_85C2, c.var_85C3, c.var_85C4, c.var_85C8, c.var_85C9, c.var_85CD, c.var_85CE, c.var_85CF, c.var_85D0, c.var_85D4, c.var_85D5, c.var_85D7, c.var_85DB, c.var_85DC, c.var_85DE, c.var_85E2, c.var_85E6, c.var_85E8, c.var_85EA, c.var_85EE, c.var_85EF, c.var_85F0, c.var_85F2, c.var_85F6, c.CargoUnitsTotalDelivered, c.HistorySize, c.CargoUnitsTotalDistance, c.ChallengeProgress, c.NumMonthsInTheRed, c.JailStatus, c.ObservationStatus, c.ObservationTownId, c.ObservationEntity, c.ObservationX, c.ObservationY, c.ObservationObject, c.ObservationTimeout);
		group.AddByteArray("Cash", c.Cash);
		group.AddScalarArray("Main Colours", c.MainColours);
		group.AddScalarArray("Vehicle Colours", c.VehicleColours);
		group.AddScalarArray("Unlocked Vehicles", c.UnlockedVehicles);
		group.AddScalarArray("Expenditures", c.Expenditures, pageSize: GameStateArrayViewModel.LargeScalarPageSize, maxItems: GameStateArrayViewModel.LargeScalarMaxItems);
		group.AddByteArray("AI Thoughts", c.AiThoughts, pageSize: GameStateArrayViewModel.BlobPageSize, maxItems: GameStateArrayViewModel.BlobMaxItems);
		group.AddByteArray("Var 0x25C0", c.var_25C0, pageSize: GameStateArrayViewModel.LargeScalarPageSize, maxItems: GameStateArrayViewModel.LargeScalarMaxItems);
		group.AddScalarArray("Cargo Units Delivered History", c.CargoUnitsDeliveredHistory);
		group.AddScalarArray("Performance Index History", c.PerformanceIndexHistory);
		group.AddByteArray("Company Value History", c.CompanyValueHistory, pageSize: GameStateArrayViewModel.LargeScalarPageSize, maxItems: GameStateArrayViewModel.LargeScalarMaxItems);
		group.AddByteArray("Vehicle Profit", c.VehicleProfit);
		group.AddScalarArray("Transport Type Count", c.TransportTypeCount);
		group.AddScalarArray("Active Emotions", c.ActiveEmotions);
		group.AddScalarArray("Owner Status", c.OwnerStatus);
		group.AddScalarArray("Cargo Delivered", c.CargoDelivered);
		group.AddScalarArray("Cargo Units Distance History", c.CargoUnitsDistanceHistory);
		return group;
	}

	static GameStateGroupViewModel BuildCompany2(string title, CompanyType2 c)
	{
		var group = new GameStateGroupViewModel(title, CompanyPreview(c.Name, c.CurrentLoan, c.PerformanceIndex), isExpanded: false);
		AddCompanyFields(group, c.Name, c.OwnerName, c.ChallengeFlags, c.CurrentLoan, c.UpdateCounter, c.PerformanceIndex, c.CompetitorId, c.OwnerEmotion, c.CustomVehicleColoursSet, c.AvailableVehicles, c.AiPlaystyleFlags, c.AiPlaystyleTownId, c.NumExpenditureYears, c.StartedDate, c.var_49C, c.var_4A0, c.var_4A4, c.var_4A5, c.var_4A6, c.var_4A7, c.ActiveThoughtId, c.HeadquartersZ, c.HeadquartersX, c.HeadquartersY, c.ActiveThoughtRevenueEstimate, c.var_2582, c.var_2596, c.var_259A, c.var_259B, c.var_259C, c.AiPlaceVehicleIndex, c.var_25BE, c.CurrentRating, c.var_25C0_length, c.var_85C2, c.var_85C3, c.var_85C4, c.var_85C8, c.var_85C9, c.var_85CD, c.var_85CE, c.var_85CF, c.var_85D0, c.var_85D4, c.var_85D5, c.var_85D7, c.var_85DB, c.var_85DC, c.var_85DE, c.var_85E2, c.var_85E6, c.var_85E8, c.var_85EA, c.var_85EE, c.var_85EF, c.var_85F0, c.var_85F2, c.var_85F6, c.CargoUnitsTotalDelivered, c.HistorySize, c.CargoUnitsTotalDistance, c.ChallengeProgress, c.NumMonthsInTheRed, c.JailStatus, c.ObservationStatus, c.ObservationTownId, c.ObservationEntity, c.ObservationX, c.ObservationY, c.ObservationObject, c.ObservationTimeout);
		group.AddByteArray("Cash", c.Cash);
		group.AddScalarArray("Main Colours", c.MainColours);
		group.AddScalarArray("Vehicle Colours", c.VehicleColours);
		group.AddScalarArray("Unlocked Vehicles", c.UnlockedVehicles);
		group.AddScalarArray("Expenditures", c.Expenditures, pageSize: GameStateArrayViewModel.LargeScalarPageSize, maxItems: GameStateArrayViewModel.LargeScalarMaxItems);
		group.AddByteArray("AI Thoughts", c.AiThoughts, pageSize: GameStateArrayViewModel.BlobPageSize, maxItems: GameStateArrayViewModel.BlobMaxItems);
		group.AddByteArray("Var 0x25C0", c.var_25C0, pageSize: GameStateArrayViewModel.LargeScalarPageSize, maxItems: GameStateArrayViewModel.LargeScalarMaxItems);
		group.AddScalarArray("Cargo Units Delivered History", c.CargoUnitsDeliveredHistory);
		group.AddScalarArray("Performance Index History", c.PerformanceIndexHistory);
		group.AddByteArray("Company Value History", c.CompanyValueHistory, pageSize: GameStateArrayViewModel.LargeScalarPageSize, maxItems: GameStateArrayViewModel.LargeScalarMaxItems);
		group.AddByteArray("Vehicle Profit", c.VehicleProfit);
		group.AddScalarArray("Transport Type Count", c.TransportTypeCount);
		group.AddScalarArray("Active Emotions", c.ActiveEmotions);
		group.AddScalarArray("Owner Status", c.OwnerStatus);
		group.AddScalarArray("Cargo Delivered", c.CargoDelivered);
		return group;
	}
	static void AddCompanyFields(
		GameStateGroupViewModel group,
		ushort name,
		ushort ownerName,
		CompanyFlags challengeFlags,
		uint currentLoan,
		uint updateCounter,
		short performanceIndex,
		byte competitorId,
		byte ownerEmotion,
		uint customVehicleColoursSet,
		ushort availableVehicles,
		uint aiPlaystyleFlags,
		byte aiPlaystyleTownId,
		byte numExpenditureYears,
		uint startedDate,
		uint var49C,
		uint var4A0,
		byte var4A4,
		byte var4A5,
		byte var4A6,
		byte var4A7,
		byte activeThoughtId,
		byte headquartersZ,
		short headquartersX,
		short headquartersY,
		uint activeThoughtRevenueEstimate,
		uint var2582,
		uint var2596,
		byte var259A,
		byte var259B,
		byte var259C,
		uint aiPlaceVehicleIndex,
		byte var25BE,
		byte currentRating,
		ushort var25C0Length,
		byte var85C2,
		byte var85C3,
		DatPos2 var85C4,
		byte var85C8,
		DatPos2 var85C9,
		byte var85CD,
		byte var85CE,
		byte var85CF,
		DatPos2 var85D0,
		byte var85D4,
		ushort var85D5,
		DatPos2 var85D7,
		byte var85DB,
		ushort var85DC,
		uint var85DE,
		uint var85E2,
		ushort var85E6,
		ushort var85E8,
		uint var85EA,
		byte var85EE,
		byte var85EF,
		ushort var85F0,
		uint var85F2,
		ushort var85F6,
		uint cargoUnitsTotalDelivered,
		ushort historySize,
		uint cargoUnitsTotalDistance,
		byte challengeProgress,
		byte numMonthsInTheRed,
		ushort jailStatus,
		byte observationStatus,
		ushort observationTownId,
		ushort observationEntity,
		short observationX,
		short observationY,
		ushort observationObject,
		ushort observationTimeout)
	{
		group.AddField("Name", $"#{name}");
		group.AddField("Owner Name", $"#{ownerName}");
		group.AddField("Challenge Flags", challengeFlags);
		group.AddField("Current Loan", currentLoan);
		group.AddField("Update Counter", updateCounter);
		group.AddField("Performance Index", performanceIndex);
		group.AddField("Competitor Id", competitorId);
		group.AddField("Owner Emotion", ownerEmotion);
		group.AddField("Custom Vehicle Colours Set", customVehicleColoursSet);
		group.AddField("Available Vehicles", availableVehicles);
		group.AddField("AI Playstyle Flags", aiPlaystyleFlags);
		group.AddField("AI Playstyle Town Id", aiPlaystyleTownId);
		group.AddField("Expenditure Years", numExpenditureYears);
		group.AddField("Started Date", startedDate);
		group.AddField("Var 0x49C", var49C);
		group.AddField("Var 0x4A0", var4A0);
		group.AddField("Var 0x4A4", var4A4);
		group.AddField("Var 0x4A5", var4A5);
		group.AddField("Var 0x4A6", var4A6);
		group.AddField("Var 0x4A7", var4A7);
		group.AddField("Active Thought Id", activeThoughtId);
		group.AddField("Headquarters Z", headquartersZ);
		group.AddField("Headquarters X", headquartersX);
		group.AddField("Headquarters Y", headquartersY);
		group.AddField("Active Thought Revenue Estimate", activeThoughtRevenueEstimate);
		group.AddField("Var 0x2582", var2582);
		group.AddField("Var 0x2596", var2596);
		group.AddField("Var 0x259A", var259A);
		group.AddField("Var 0x259B", var259B);
		group.AddField("Var 0x259C", var259C);
		group.AddField("AI Place Vehicle Index", aiPlaceVehicleIndex);
		group.AddField("Var 0x25BE", var25BE);
		group.AddField("Current Rating", currentRating);
		group.AddField("Var 0x25C0 Length", var25C0Length);
		group.AddField("Var 0x85C2", var85C2);
		group.AddField("Var 0x85C3", var85C3);
		group.AddField("Var 0x85C4", var85C4);
		group.AddField("Var 0x85C8", var85C8);
		group.AddField("Var 0x85C9", var85C9);
		group.AddField("Var 0x85CD", var85CD);
		group.AddField("Var 0x85CE", var85CE);
		group.AddField("Var 0x85CF", var85CF);
		group.AddField("Var 0x85D0", var85D0);
		group.AddField("Var 0x85D4", var85D4);
		group.AddField("Var 0x85D5", var85D5);
		group.AddField("Var 0x85D7", var85D7);
		group.AddField("Var 0x85DB", var85DB);
		group.AddField("Var 0x85DC", var85DC);
		group.AddField("Var 0x85DE", var85DE);
		group.AddField("Var 0x85E2", var85E2);
		group.AddField("Var 0x85E6", var85E6);
		group.AddField("Var 0x85E8", var85E8);
		group.AddField("Var 0x85EA", var85EA);
		group.AddField("Var 0x85EE", var85EE);
		group.AddField("Var 0x85EF", var85EF);
		group.AddField("Var 0x85F0", var85F0);
		group.AddField("Var 0x85F2", var85F2);
		group.AddField("Var 0x85F6", var85F6);
		group.AddField("Cargo Units Total Delivered", cargoUnitsTotalDelivered);
		group.AddField("History Size", historySize);
		group.AddField("Cargo Units Total Distance", cargoUnitsTotalDistance);
		group.AddField("Challenge Progress", challengeProgress);
		group.AddField("Months In The Red", numMonthsInTheRed);
		group.AddField("Jail Status", jailStatus);
		group.AddField("Observation Status", observationStatus);
		group.AddField("Observation Town Id", observationTownId);
		group.AddField("Observation Entity", observationEntity);
		group.AddField("Observation X", observationX);
		group.AddField("Observation Y", observationY);
		group.AddField("Observation Object", observationObject);
		group.AddField("Observation Timeout", observationTimeout);
	}

	static void AddBlobArray<T>(
		GameStateGroupViewModel group,
		string name,
		string itemLabel,
		T[]? items,
		Func<T, byte[]?> blobSelector,
		int pageSize = GameStateArrayViewModel.BlobPageSize,
		int maxItems = GameStateArrayViewModel.BlobMaxItems)
	{
		var values = items ?? [];
		var preview = values.Length == 0
			? ""
			: $"{GameStateFormat.HexPreview(blobSelector(values[0]), 8)} each";
		group.AddObjectArray(
			name,
			values.Length,
			preview,
			index => new GameStateBlobEntryViewModel($"{itemLabel} {index}", blobSelector(values[index])),
			pageSize,
			maxItems);
	}

	static string CompanyPreview(ushort name, uint loan, short performanceIndex)
		=> $"Name #{name} \u00b7 loan {GameStateFormat.Number(loan)} \u00b7 PI {performanceIndex}";

	static int CountOf<T>(T[]? values) => values?.Length ?? 0;
}