using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.NUnit;
using Avalonia.Styling;
using Avalonia.Threading;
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
}
