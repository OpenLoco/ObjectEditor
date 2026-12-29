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

using System.Diagnostics.CodeAnalysis;

namespace Gui.ViewModels;

[UnconditionalSuppressMessage("Trimming", "IL2026", Justification = TrimmingJustifications.ReactiveUi)]
public class ColourThemeEditorViewModel : ViewModelBase
{
	readonly ColourThemeSettings settings;
	readonly ILogger? logger;
	readonly ObservableAsPropertyHelper<bool> hasStatusMessage;

	public ObservableCollection<ColourThemeViewModel> Themes { get; } = [];

	[Reactive] public ColourThemeViewModel? SelectedTheme { get; set; }

	/// <summary>The theme used when the app is in light mode.</summary>
	[Reactive] public ColourThemeViewModel? LightModeTheme { get; set; }

	/// <summary>The theme used when the app is in dark mode.</summary>
	[Reactive] public ColourThemeViewModel? DarkModeTheme { get; set; }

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
			.Subscribe(t => t!.ApplyPreview());

		_ = this.WhenAnyValue(x => x.LightModeTheme)
			.Where(t => t != null)
			.Subscribe(t =>
			{
				settings.LightThemeName = t!.Name;
				ApplyModeThemes();
			});

		_ = this.WhenAnyValue(x => x.DarkModeTheme)
			.Where(t => t != null)
			.Subscribe(t =>
			{
				settings.DarkThemeName = t!.Name;
				ApplyModeThemes();
			});

		LoadThemes();
		ApplyModeThemes();
	}

	void ApplyModeThemes()
	{
		ThemeManager.ApplyTheme(settings.ResolveLightTheme(), ThemeVariant.Light);
		ThemeManager.ApplyTheme(settings.ResolveDarkTheme(), ThemeVariant.Dark);
	}

	void LoadThemes()
	{
		Themes.Clear();
		foreach (var builtIn in settings.BuiltInThemes)
		{
			Themes.Add(new ColourThemeViewModel(settings, builtIn));
		}

		foreach (var custom in settings.CustomThemes)
		{
			Themes.Add(new ColourThemeViewModel(settings, custom));
		}

		LightModeTheme = Themes.FirstOrDefault(t => string.Equals(t.Name, settings.LightThemeName, StringComparison.OrdinalIgnoreCase));
		DarkModeTheme = Themes.FirstOrDefault(t => string.Equals(t.Name, settings.DarkThemeName, StringComparison.OrdinalIgnoreCase));

		// Default the edit dropdown to whichever theme is currently active, without changing the active theme.
		var activeVariant = Application.Current?.ActualThemeVariant ?? ThemeVariant.Light;
		SelectedTheme = (activeVariant == ThemeVariant.Dark ? DarkModeTheme : LightModeTheme) ?? Themes.FirstOrDefault();
	}

	void NewCustomTheme()
	{
		var baseTheme = SelectedTheme?.Model ?? settings.ResolveLightTheme();
		var theme = baseTheme.Clone();
		theme.Name = GetUniqueCustomThemeName("Custom Theme");
		settings.CustomThemes.Add(theme);
		var vm = new ColourThemeViewModel(settings, theme);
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

			var theme = await JsonFile.DeserializeFromFileAsync(file.Path.LocalPath, GuiJsonContext.Default.ColourTheme);
			if (theme == null)
			{
				StatusMessage = "Failed to import theme: file was empty or invalid.";
				return;
			}

			theme.Normalize(ColourTheme.CreateLocoLight());
			theme.Name = GetUniqueCustomThemeName(string.IsNullOrWhiteSpace(theme.Name) ? "Imported Theme" : theme.Name);
			settings.CustomThemes.Add(theme);
			var vm = new ColourThemeViewModel(settings, theme);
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

			await JsonFile.SerializeToFileAsync(SelectedTheme.Model, saveFile.Path.LocalPath, GuiJsonContext.Default.ColourTheme);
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

		// A deleted theme can't stay assigned to a mode.
		if (string.Equals(settings.LightThemeName, theme.Name, StringComparison.OrdinalIgnoreCase))
		{
			settings.LightThemeName = ColourTheme.LocoLightName;
			LightModeTheme = Themes.FirstOrDefault(t => t.Name == ColourTheme.LocoLightName);
		}

		if (string.Equals(settings.DarkThemeName, theme.Name, StringComparison.OrdinalIgnoreCase))
		{
			settings.DarkThemeName = ColourTheme.LocoDarkName;
			DarkModeTheme = Themes.FirstOrDefault(t => t.Name == ColourTheme.LocoDarkName);
		}

		SelectedTheme = Themes.FirstOrDefault();
		ApplyModeThemes();
		StatusMessage = $"Deleted custom theme '{theme.Name}'.";
	}

	void ResetTheme()
	{
		if (SelectedTheme == null)
		{
			return;
		}

		var defaults = SelectedTheme.IsBuiltIn
			? ColourTheme.CreateBuiltInThemes().FirstOrDefault(t => string.Equals(t.Name, SelectedTheme.Name, StringComparison.OrdinalIgnoreCase))
				?? ColourTheme.CreateLocoLight()
			: ColourTheme.CreateLocoLight();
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
		ThemeManager.ApplySavedThemes(settings);
	}
}

public class ColourThemeViewModel : ReactiveObject
{
	readonly ColourThemeSettings settings;

	public ColourTheme Model { get; }

	public bool IsCustom => settings.CustomThemes.Contains(Model);
	public bool IsBuiltIn => !IsCustom;

	public string Name
	{
		get => Model.Name;
		set
		{
			if (Model.Name != value)
			{
				var oldName = Model.Name;
				Model.Name = value;

				// Keep the light/dark mode pointers in sync when a theme is renamed.
				if (string.Equals(settings.LightThemeName, oldName, StringComparison.OrdinalIgnoreCase))
				{
					settings.LightThemeName = value;
				}

				if (string.Equals(settings.DarkThemeName, oldName, StringComparison.OrdinalIgnoreCase))
				{
					settings.DarkThemeName = value;
				}

				this.RaisePropertyChanged();
			}
		}
	}

	public ObservableCollection<ColourCategoryViewModel> Categories { get; } = [];

	public ColourThemeViewModel(ColourThemeSettings settings, ColourTheme model)
	{
		this.settings = settings;
		Model = model;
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
	/// Pushes the edited theme into the live resource dictionaries for the currently active mode,
	/// so selecting or editing any theme previews it immediately regardless of which mode it is assigned to.
	/// A theme assigned to a mode also updates that mode's variant so the edit is kept when switching modes.
	/// </summary>
	public void ApplyPreview()
	{
		var active = Application.Current?.ActualThemeVariant ?? ThemeVariant.Light;
		ThemeManager.ApplyTheme(Model, active);

		if (active != ThemeVariant.Light && string.Equals(settings.LightThemeName, Name, StringComparison.OrdinalIgnoreCase))
		{
			ThemeManager.ApplyTheme(Model, ThemeVariant.Light);
		}

		if (active != ThemeVariant.Dark && string.Equals(settings.DarkThemeName, Name, StringComparison.OrdinalIgnoreCase))
		{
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
