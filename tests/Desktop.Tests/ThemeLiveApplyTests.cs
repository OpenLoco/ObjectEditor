using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.NUnit;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Gui;
using Gui.ViewModels;
using Gui.Views;
using NUnit.Framework;
using System.Linq;

namespace Tests;

[TestFixture]
public class ThemeLiveApplyTests
{
	[AvaloniaTest]
	public void EditingColour_UpdatesLive()
	{
		var app = Application.Current!;
		app.RequestedThemeVariant = ThemeVariant.Light;

		var settings = new ColourThemeSettings();
		settings.Normalize();
		ThemeManager.ApplySavedThemes(settings);

		var border = new Border();
		border.Bind(Border.BackgroundProperty, new Avalonia.Markup.Xaml.MarkupExtensions.DynamicResourceExtension("SurfaceBrush"));
		var button = new Button { Content = "b" };
		var window = new Window { Content = new StackPanel { Children = { border, button } } };
		window.Show();
		window.UpdateLayout();
		Dispatcher.UIThread.RunJobs();

		var vm = new ColourThemeEditorViewModel(settings);

		// Edit the Light theme's Surface colour
		var entry = vm.SelectedTheme!.Categories.SelectMany(c => c.Entries).First(e => e.DisplayName == "Surface");
		entry.Color = Colors.Fuchsia;
		Dispatcher.UIThread.RunJobs();
		Assert.That((border.Background as ISolidColorBrush)?.Color, Is.EqualTo(Colors.Fuchsia));
		Assert.That((button.Background as ISolidColorBrush)?.Color, Is.EqualTo(Colors.Fuchsia));

		// Selecting a theme in the editor must not change the active app variant.
		vm.SelectedTheme = vm.Themes.First(t => t.Name == ColourTheme.LocoDarkName);
		Dispatcher.UIThread.RunJobs();
		Assert.That(app.RequestedThemeVariant, Is.EqualTo(ThemeVariant.Light));

		// Selecting a theme previews it on the active variant.
		Assert.That((border.Background as ISolidColorBrush)?.Color, Is.EqualTo(Color.Parse(ColourTheme.CreateLocoDark().Surface)));

		// Editing the selected theme updates the active preview live and the variant it is assigned to.
		var darkEntry = vm.SelectedTheme!.Categories.SelectMany(c => c.Entries).First(e => e.DisplayName == "Surface");
		darkEntry.Color = Colors.Lime;
		Dispatcher.UIThread.RunJobs();
		Assert.That((border.Background as ISolidColorBrush)?.Color, Is.EqualTo(Colors.Lime));

		app.RequestedThemeVariant = ThemeVariant.Dark;
		Dispatcher.UIThread.RunJobs();
		Assert.That((border.Background as ISolidColorBrush)?.Color, Is.EqualTo(Colors.Lime));

		window.Close();
	}

	[AvaloniaTest]
	public void OpeningEditorInDarkMode_KeepsDarkModeAndSelectsActiveTheme()
	{
		var app = Application.Current!;
		app.RequestedThemeVariant = ThemeVariant.Dark;

		var settings = new ColourThemeSettings();
		settings.Normalize();
		ThemeManager.ApplySavedThemes(settings);

		var vm = new ColourThemeEditorViewModel(settings);
		Dispatcher.UIThread.RunJobs();

		Assert.That(app.RequestedThemeVariant, Is.EqualTo(ThemeVariant.Dark));
		Assert.That(vm.SelectedTheme?.Name, Is.EqualTo(ColourTheme.LocoDarkName));
		Assert.That(vm.LightModeTheme?.Name, Is.EqualTo(ColourTheme.LocoLightName));
		Assert.That(vm.DarkModeTheme?.Name, Is.EqualTo(ColourTheme.LocoDarkName));
	}

	[AvaloniaTest]
	public void LightAndDarkModePointers_SelectTheme()
	{
		var app = Application.Current!;
		app.RequestedThemeVariant = ThemeVariant.Light;

		var settings = new ColourThemeSettings();
		settings.Normalize();
		ThemeManager.ApplySavedThemes(settings);

		var border = new Border();
		border.Bind(Border.BackgroundProperty, new Avalonia.Markup.Xaml.MarkupExtensions.DynamicResourceExtension("SurfaceBrush"));
		var window = new Window { Content = border };
		window.Show();
		window.UpdateLayout();
		Dispatcher.UIThread.RunJobs();

		var vm = new ColourThemeEditorViewModel(settings);
		vm.LightModeTheme = vm.Themes.First(t => t.Name == ColourTheme.SolarizedLightName);
		vm.DarkModeTheme = vm.Themes.First(t => t.Name == ColourTheme.SolarizedDarkName);
		Dispatcher.UIThread.RunJobs();

		Assert.That(settings.LightThemeName, Is.EqualTo(ColourTheme.SolarizedLightName));
		Assert.That(settings.DarkThemeName, Is.EqualTo(ColourTheme.SolarizedDarkName));
		Assert.That((border.Background as ISolidColorBrush)?.Color, Is.EqualTo(Color.Parse(settings.ResolveLightTheme().Surface)));

		app.RequestedThemeVariant = ThemeVariant.Dark;
		Dispatcher.UIThread.RunJobs();
		Assert.That((border.Background as ISolidColorBrush)?.Color, Is.EqualTo(Color.Parse(settings.ResolveDarkTheme().Surface)));

		window.Close();
	}

	[AvaloniaTest]
	public void CustomTheme_AppliesWhenAssignedToMode()
	{
		var app = Application.Current!;
		app.RequestedThemeVariant = ThemeVariant.Light;

		var settings = new ColourThemeSettings();
		settings.Normalize();
		ThemeManager.ApplySavedThemes(settings);

		var border = new Border();
		border.Bind(Border.BackgroundProperty, new Avalonia.Markup.Xaml.MarkupExtensions.DynamicResourceExtension("SurfaceBrush"));
		var window = new Window { Content = border };
		window.Show();
		window.UpdateLayout();
		Dispatcher.UIThread.RunJobs();

		var vm = new ColourThemeEditorViewModel(settings);
		vm.NewCustomThemeCommand.Execute().Subscribe();
		Dispatcher.UIThread.RunJobs();
		Assert.That(vm.SelectedTheme?.IsCustom, Is.True);

		// A custom theme previews on the active variant until it is assigned to a mode.
		var entry = vm.SelectedTheme!.Categories.SelectMany(c => c.Entries).First(e => e.DisplayName == "Surface");
		entry.Color = Colors.Orange;
		Dispatcher.UIThread.RunJobs();
		Assert.That((border.Background as ISolidColorBrush)?.Color, Is.EqualTo(Colors.Orange));

		// Assign it to both modes: it now drives both variants.
		vm.LightModeTheme = vm.SelectedTheme;
		vm.DarkModeTheme = vm.SelectedTheme;
		Dispatcher.UIThread.RunJobs();
		Assert.That((border.Background as ISolidColorBrush)?.Color, Is.EqualTo(Colors.Orange));

		app.RequestedThemeVariant = ThemeVariant.Dark;
		Dispatcher.UIThread.RunJobs();
		Assert.That((border.Background as ISolidColorBrush)?.Color, Is.EqualTo(Colors.Orange));

		window.Close();
	}

	[AvaloniaTest]
	public void FluentControls_FollowTheme()
	{
		var app = Application.Current!;
		app.RequestedThemeVariant = ThemeVariant.Light;

		var settings = new ColourThemeSettings();
		settings.Normalize();
		ThemeManager.ApplySavedThemes(settings);

		var button = new Button { Content = "b" };
		var textBox = new TextBox { Text = "t" };
		var window = new Window { Content = new StackPanel { Children = { button, textBox } } };
		window.Show();
		window.UpdateLayout();
		Dispatcher.UIThread.RunJobs();

		settings.ResolveLightTheme().Surface = "#FF123456";
		ThemeManager.ApplyTheme(settings.ResolveLightTheme(), ThemeVariant.Light);
		Dispatcher.UIThread.RunJobs();

		Assert.That((button.Background as ISolidColorBrush)?.Color, Is.EqualTo(Color.Parse("#FF123456")));
		Assert.That((textBox.Background as ISolidColorBrush)?.Color, Is.EqualTo(Color.Parse("#FF123456")));

		window.Close();
	}

	[AvaloniaTest]
	public void ImageTablePreviewColours_UpdateLive()
	{
		var app = Application.Current!;
		app.RequestedThemeVariant = ThemeVariant.Light;

		var settings = new ColourThemeSettings();
		settings.Normalize();
		ThemeManager.ApplySavedThemes(settings);

		var view = new ImageTableView();
		var window = new Window { Content = view };
		window.Show();
		window.UpdateLayout();
		Dispatcher.UIThread.RunJobs();

		var backgroundView = view.FindControl<ColorView>("ImageBackgroundColorView")!;
		var borderView = view.FindControl<ColorView>("ImageColorViewBorder")!;
		var originView = view.FindControl<ColorView>("ImageColorViewOriginPoint")!;
		var theme = settings.ResolveLightTheme();
		Assert.That(backgroundView.Color, Is.EqualTo(Color.Parse(theme.ImagePreviewBackground)));
		Assert.That(borderView.Color, Is.EqualTo(Color.Parse(theme.ImagePreviewBorder)));
		Assert.That(originView.Color, Is.EqualTo(Color.Parse(theme.ImagePreviewOrigin)));

		theme.ImagePreviewBackground = "#FF102030";
		theme.ImagePreviewBorder = "#FF405060";
		theme.ImagePreviewOrigin = "#FF708090";
		ThemeManager.ApplyTheme(theme, ThemeVariant.Light);
		Dispatcher.UIThread.RunJobs();

		Assert.That(backgroundView.Color, Is.EqualTo(Color.Parse("#FF102030")));
		Assert.That(borderView.Color, Is.EqualTo(Color.Parse("#FF405060")));
		Assert.That(originView.Color, Is.EqualTo(Color.Parse("#FF708090")));

		window.Close();
	}
}
