using Avalonia;
using Avalonia.Styling;
using Common.Json;
using Microsoft.Extensions.Logging;
using ReactiveUI;
using ReactiveUI.Fody.Helpers;
using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Reactive;
using System.Reactive.Linq;
using System.Threading.Tasks;
using AvaColor = Avalonia.Media.Color;

namespace Gui.ViewModels;

public class ColourThemeEditorViewModel : ViewModelBase
{
	readonly ColourThemeSettings settings;
	readonly ILogger? logger;
	readonly ObservableAsPropertyHelper<bool> hasStatusMessage;

	public ObservableCollection<ColourThemeViewModel> Themes { get; } = [];

	[Reactive] public ColourThemeViewModel? SelectedTheme { get; set; }

	[Reactive] public string? StatusMessage { get; set; }

	public bool HasStatusMessage => hasStatusMessage.Value;

	public ReactiveCommand<Unit, Unit> NewCustomThemeCommand { get; }
	public ReactiveCommand<Unit, Unit> ImportThemeCommand { get; }
	public ReactiveCommand<Unit, Unit> ExportThemeCommand { get; }
	public ReactiveCommand<Unit, Unit> DeleteCustomThemeCommand { get; }
	public ReactiveCommand<Unit, Unit> ResetThemeCommand { get; }

	public ColourThemeEditorViewModel()
		: this(new ColourThemeSettings())
	{
	}

	public ColourThemeEditorViewModel(ColourThemeSettings settings, ILogger? logger = null)
	{
		this.settings = settings;
		this.logger = logger;

		LoadThemes();

		NewCustomThemeCommand = ReactiveCommand.Create(NewCustomTheme);
		ImportThemeCommand = ReactiveCommand.CreateFromTask(ImportThemeAsync);
		ExportThemeCommand = ReactiveCommand.CreateFromTask(ExportThemeAsync);
		DeleteCustomThemeCommand = ReactiveCommand.Create(DeleteCustomTheme, this.WhenAnyValue(x => x.SelectedTheme).Select(t => t != null && t.IsCustom));
		ResetThemeCommand = ReactiveCommand.Create(ResetTheme, this.WhenAnyValue(x => x.SelectedTheme).Select(t => t != null));

		hasStatusMessage = this.WhenAnyValue(x => x.StatusMessage)
			.Select(x => !string.IsNullOrEmpty(x))
			.ToProperty(this, x => x.HasStatusMessage);

		_ = this.WhenAnyValue(x => x.SelectedTheme)
			.Where(t => t != null)
			.Subscribe(t =>
			{
				settings.ActiveThemeName = t!.IsCustom ? t.Name : null;
				t.ApplyPreview();

				// Selecting the built-in Light/Dark theme switches the app to that variant so the
				// change is immediately visible; a custom theme applies to whichever variant is active.
				if (t.Variant != null && Application.Current != null)
				{
					Application.Current.RequestedThemeVariant = t.Variant;
				}
			});
	}

	void LoadThemes()
	{
		Themes.Clear();
		Themes.Add(new ColourThemeViewModel(settings, settings.Light, ThemeVariant.Light));
		Themes.Add(new ColourThemeViewModel(settings, settings.Dark, ThemeVariant.Dark));
		foreach (var custom in settings.CustomThemes)
		{
			Themes.Add(new ColourThemeViewModel(settings, custom, null));
		}

		SelectedTheme = Themes.FirstOrDefault();
	}

	void NewCustomTheme()
	{
		var baseTheme = SelectedTheme?.Model ?? settings.Light;
		var theme = baseTheme.Clone();
		theme.Name = GetUniqueCustomThemeName("Custom Theme");
		settings.CustomThemes.Add(theme);
		var vm = new ColourThemeViewModel(settings, theme, null);
		Themes.Add(vm);
		SelectedTheme = vm;
		StatusMessage = $"Created custom theme '{theme.Name}'.";
	}

	async Task ImportThemeAsync()
	{
		try
		{
			var files = await PlatformSpecific.OpenFilePicker(PlatformSpecific.JsonFileTypes);
			var file = files?.FirstOrDefault();
			if (file?.Path == null)
			{
				return;
			}

			var theme = await JsonFile.DeserializeFromFileAsync<ColourTheme>(file.Path.LocalPath);
			if (theme == null)
			{
				StatusMessage = "Failed to import theme: file was empty or invalid.";
				return;
			}

			theme.Normalize(ColourTheme.CreateDefaultLight());
			theme.Name = GetUniqueCustomThemeName(string.IsNullOrWhiteSpace(theme.Name) ? "Imported Theme" : theme.Name);
			settings.CustomThemes.Add(theme);
			var vm = new ColourThemeViewModel(settings, theme, null);
			Themes.Add(vm);
			SelectedTheme = vm;
			StatusMessage = $"Imported custom theme '{theme.Name}'.";
		}
		catch (Exception ex)
		{
			logger?.LogError(ex, "Failed to import colour theme");
			StatusMessage = $"Failed to import theme: {ex.Message}";
		}
	}

	async Task ExportThemeAsync()
	{
		if (SelectedTheme == null)
		{
			return;
		}

		try
		{
			var saveFile = await PlatformSpecific.SaveFilePicker(PlatformSpecific.JsonFileTypes, $"{SelectedTheme.Name}.json");
			if (saveFile?.Path == null)
			{
				return;
			}

			await JsonFile.SerializeToFileAsync(SelectedTheme.Model, saveFile.Path.LocalPath);
			StatusMessage = $"Exported theme '{SelectedTheme.Name}'.";
		}
		catch (Exception ex)
		{
			logger?.LogError(ex, "Failed to export colour theme");
			StatusMessage = $"Failed to export theme: {ex.Message}";
		}
	}

	void DeleteCustomTheme()
	{
		if (SelectedTheme == null || !SelectedTheme.IsCustom)
		{
			return;
		}

		var theme = SelectedTheme;
		settings.CustomThemes.Remove(theme.Model);
		Themes.Remove(theme);
		SelectedTheme = Themes.FirstOrDefault();
		StatusMessage = $"Deleted custom theme '{theme.Name}'.";
	}

	void ResetTheme()
	{
		if (SelectedTheme == null)
		{
			return;
		}

		var defaults = SelectedTheme.Variant == ThemeVariant.Dark
			? ColourTheme.CreateDefaultDark()
			: ColourTheme.CreateDefaultLight();
		SelectedTheme.Model.CopyFrom(defaults);
		SelectedTheme.Refresh();
		SelectedTheme.ApplyPreview();
		StatusMessage = $"Reset theme '{SelectedTheme.Name}' to defaults.";
	}

	string GetUniqueCustomThemeName(string baseName)
	{
		var name = baseName;
		var index = 1;
		while (Themes.Any(t => string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase)))
		{
			name = $"{baseName} {index++}";
		}

		return name;
	}

	public void Commit()
	{
		settings.ActiveThemeName = SelectedTheme is { IsCustom: true } ? SelectedTheme.Name : null;
		ThemeManager.ApplySavedThemes(settings);
	}
}

public class ColourThemeViewModel : ReactiveObject
{
	readonly ColourThemeSettings settings;

	public ColourTheme Model { get; }
	public ThemeVariant? Variant { get; }
	public bool IsCustom => Variant == null;
	public bool IsBuiltIn => Variant != null;

	public string Name
	{
		get => Model.Name;
		set
		{
			if (Model.Name != value)
			{
				Model.Name = value;
				this.RaisePropertyChanged();
			}
		}
	}

	public ObservableCollection<ColourCategoryViewModel> Categories { get; } = [];

	public ColourThemeViewModel(ColourThemeSettings settings, ColourTheme model, ThemeVariant? variant)
	{
		this.settings = settings;
		Model = model;
		Variant = variant;
		BuildCategories();
	}

	void BuildCategories()
	{
		foreach (var group in ColourTheme.Properties.GroupBy(p => p.Category))
		{
			var category = new ColourCategoryViewModel(group.Key);
			foreach (var prop in group)
			{
				category.Entries.Add(new ColourEntryViewModel(Model, prop, OnEntryChanged));
			}

			Categories.Add(category);
		}
	}

	void OnEntryChanged()
	{
		ApplyPreview();
	}

	/// <summary>
	/// Pushes the edited theme into the live resource dictionaries. Editing the built-in Light or Dark
	/// theme updates both variants so the change is visible immediately regardless of the active variant.
	/// </summary>
	public void ApplyPreview()
	{
		if (Variant == ThemeVariant.Light || Variant == ThemeVariant.Dark)
		{
			ThemeManager.ApplyTheme(settings.Light, ThemeVariant.Light);
			ThemeManager.ApplyTheme(settings.Dark, ThemeVariant.Dark);
		}
		else
		{
			ThemeManager.ApplyTheme(Model, ThemeVariant.Light);
			ThemeManager.ApplyTheme(Model, ThemeVariant.Dark);
		}
	}

	public void Refresh()
	{
		foreach (var category in Categories)
		{
			foreach (var entry in category.Entries)
			{
				entry.Refresh();
			}
		}

		this.RaisePropertyChanged(nameof(Name));
	}
}

public class ColourCategoryViewModel
{
	public string Name { get; }
	public ObservableCollection<ColourEntryViewModel> Entries { get; } = [];

	public ColourCategoryViewModel(string name)
	{
		Name = name;
	}
}

public class ColourEntryViewModel : ReactiveObject
{
	readonly ColourTheme theme;
	readonly ColourThemeProperty property;
	readonly Action onChanged;

	public string DisplayName => property.DisplayName;

	public AvaColor Color
	{
		get => AvaColor.TryParse(property.Get(theme), out var color) ? color : Avalonia.Media.Colors.Transparent;
		set
		{
			var hex = ToHex(value);
			if (property.Get(theme) != hex)
			{
				property.Set(theme, hex);
				this.RaisePropertyChanged();
				onChanged();
			}
		}
	}

	public ColourEntryViewModel(ColourTheme theme, ColourThemeProperty property, Action onChanged)
	{
		this.theme = theme;
		this.property = property;
		this.onChanged = onChanged;
	}

	public void Refresh()
	{
		this.RaisePropertyChanged(nameof(Color));
	}

	static string ToHex(AvaColor color)
		=> $"#{color.A:X2}{color.R:X2}{color.G:X2}{color.B:X2}";
}
