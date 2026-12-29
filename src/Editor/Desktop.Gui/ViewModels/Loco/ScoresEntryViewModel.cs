using Dat.Types.SCV5;
using Dat.Types.Scores;
using System;
using System.Collections.Generic;
using System.Globalization;

namespace Gui.ViewModels;

public sealed class ScoresEntryViewModel
{
	readonly string searchHaystack;

	public ScoresEntryViewModel(ScenarioIndexEntry model, int index)
	{
		Model = model;
		Index = index;

		DisplayName = !string.IsNullOrWhiteSpace(model.ScenarioName)
			? model.ScenarioName
			: !string.IsNullOrWhiteSpace(model.Filename)
				? model.Filename
				: $"Scenario {index + 1}";

		searchHaystack = string.Join('\n',
		[
			DisplayName,
			model.Filename,
			model.ScenarioName,
			model.Description,
			model.HighscoreName,
			model.Objective,
			CategoryText,
			FlagsText,
			CurrencyName,
		]);
	}

	public ScenarioIndexEntry Model { get; }
	public int Index { get; }

	public string DisplayName { get; }
	public string Filename => Model.Filename;
	public string ScenarioName => Model.ScenarioName;
	public string Description => Model.Description;
	public string HighscoreName => Model.HighscoreName;
	public string Objective => Model.Objective;
	public bool IsCompleted => Model.IsCompleted;
	public bool HasPreviewImage => Model.HasPreviewImage;

	public string CategoryText => FormatCategory(Model.Category);

	public string StartYearText => Model.StartYear.ToString(CultureInfo.InvariantCulture);

	public string CompetitorsText
		=> $"{Model.NumCompetingCompanies} competing {Plural(Model.NumCompetingCompanies, "company", "companies")}, {Model.CompetingCompanyDelay} {Plural(Model.CompetingCompanyDelay, "month", "months")} delay";

	public string CompletedStatusText
		=> Model.IsCompleted ? "Completed" : "Not completed";

	public string CompletedMonthsText
		=> $"{Model.CompletedMonths} {Plural(Model.CompletedMonths, "month", "months")}";

	public string FlagsText
	{
		get
		{
			var flags = (uint)Model.Flags;
			var names = new List<string>();
			if ((Model.Flags & ScenarioIndexFlags.Flag0) != 0)
			{
				names.Add("Flag0");
			}
			if ((Model.Flags & ScenarioIndexFlags.Completed) != 0)
			{
				names.Add("Completed");
			}
			if ((Model.Flags & ScenarioIndexFlags.HasPreviewImage) != 0)
			{
				names.Add("HasPreviewImage");
			}

			const uint known = (uint)(ScenarioIndexFlags.Flag0 | ScenarioIndexFlags.Completed | ScenarioIndexFlags.HasPreviewImage);
			var unknown = flags & ~known;
			if (unknown != 0)
			{
				names.Add($"Unknown(0x{unknown:X8})");
			}

			var label = names.Count == 0 ? "None" : string.Join(", ", names);
			return $"{label} (0x{flags:X8})";
		}
	}

	public string CurrencyName => string.IsNullOrWhiteSpace(Model.Currency.Name) ? "(none)" : Model.Currency.Name;
	public string CurrencyFlagsText => $"0x{Model.Currency.Flags:X8}";
	public string CurrencyChecksumText => $"0x{Model.Currency.Checksum:X8}";
	public string PreviewStatus => HasPreviewImage ? "Preview stored in scores.dat (128 × 128, 8-bit palette indices)" : "No preview image stored for this scenario";

	public bool Matches(string term)
		=> searchHaystack.Contains(term, StringComparison.OrdinalIgnoreCase);

	public static string FormatCategory(byte category)
		=> Enum.IsDefined(typeof(ScenarioDifficulty), category)
			? $"{((ScenarioDifficulty)category)} ({category})"
			: $"Unknown ({category})";

	static string Plural(int value, string singular, string plural)
		=> value == 1 ? singular : plural;
}

public sealed record ScoresCategoryOption(byte? Category, string Label)
{
	public override string ToString() => Label;
}
