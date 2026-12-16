using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.NUnit;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Gui;
using Gui.ViewModels;
using Gui.Views;
using NUnit.Framework;
using System.Linq;

namespace Tests;

[TestFixture]
public class ColourThemeEditorViewTests
{
	[AvaloniaTest]
	public void View_LoadsAndListsThemes()
	{
		var app = Application.Current!;
		app.RequestedThemeVariant = ThemeVariant.Light;

		var settings = new ColourThemeSettings();
		settings.Normalize();
		ThemeManager.ApplySavedThemes(settings);

		var vm = new ColourThemeEditorViewModel(settings);
		var view = new ColourThemeEditorView { DataContext = vm };
		var window = new Window { Content = view };
		window.Show();
		window.UpdateLayout();
		Dispatcher.UIThread.RunJobs();

		Assert.That(vm.Themes.Select(t => t.Name), Is.EqualTo(new[]
		{
			ColourTheme.LocoLightName,
			ColourTheme.LocoDarkName,
			ColourTheme.SolarizedLightName,
			ColourTheme.SolarizedDarkName,
		}));
		Assert.That(vm.SelectedTheme?.Name, Is.EqualTo(ColourTheme.LocoLightName));
		Assert.That(vm.LightModeTheme?.Name, Is.EqualTo(ColourTheme.LocoLightName));
		Assert.That(vm.DarkModeTheme?.Name, Is.EqualTo(ColourTheme.LocoDarkName));
		Assert.That(vm.SelectedTheme!.Categories.Count, Is.GreaterThan(0));

		window.Close();
	}

	[AvaloniaTest]
	public void SelectingFirstThemeInEditDropdown_AppliesThatTheme()
	{
		var app = Application.Current!;
		app.RequestedThemeVariant = ThemeVariant.Light;

		var settings = new ColourThemeSettings();
		settings.Normalize();
		ThemeManager.ApplySavedThemes(settings);

		var vm = new ColourThemeEditorViewModel(settings);
		var view = new ColourThemeEditorView { DataContext = vm };
		var window = new Window { Content = view };
		window.Show();
		window.UpdateLayout();
		Dispatcher.UIThread.RunJobs();

		// Start on a non-first theme so selecting the first item is a real change.
		vm.SelectedTheme = vm.Themes.First(t => t.Name == ColourTheme.LocoDarkName);
		Dispatcher.UIThread.RunJobs();

		// The edit-theme ComboBox is the third one in the view (after light and dark mode).
		var editCombo = view.GetVisualDescendants().OfType<ComboBox>().ElementAt(2);
		editCombo.SelectedIndex = 0;
		Dispatcher.UIThread.RunJobs();

		Assert.That(vm.SelectedTheme?.Name, Is.EqualTo(ColourTheme.LocoLightName));
		Assert.That(settings.ResolveLightTheme().Name, Is.EqualTo(ColourTheme.LocoLightName));

		window.Close();
	}

	[AvaloniaTest]
	public void SelectingFirstThemeInEditDropdown_WhenInDarkMode_AppliesThatTheme()
	{
		var app = Application.Current!;
		app.RequestedThemeVariant = ThemeVariant.Dark;

		var settings = new ColourThemeSettings();
		settings.Normalize();
		ThemeManager.ApplySavedThemes(settings);

		var vm = new ColourThemeEditorViewModel(settings);
		var view = new ColourThemeEditorView { DataContext = vm };
		var window = new Window { Content = view };
		window.Show();
		window.UpdateLayout();
		Dispatcher.UIThread.RunJobs();

		Assert.That(vm.SelectedTheme?.Name, Is.EqualTo(ColourTheme.LocoDarkName));

		var editCombo = view.GetVisualDescendants().OfType<ComboBox>().ElementAt(2);
		editCombo.SelectedIndex = 0;
		Dispatcher.UIThread.RunJobs();

		Assert.That(vm.SelectedTheme?.Name, Is.EqualTo(ColourTheme.LocoLightName));

		// Selecting the first theme must preview it on the active (dark) variant, not only on the
		// variant it is assigned to.
		Assert.That(app.TryGetResource("SurfaceBrush", ThemeVariant.Dark, out var resource), Is.True);
		Assert.That((resource as ISolidColorBrush)?.Color, Is.EqualTo(Color.Parse(ColourTheme.CreateLocoLight().Surface)));

		window.Close();
	}
}
