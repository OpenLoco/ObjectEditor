using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.NUnit;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Gui;
using Gui.ViewModels;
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

		// Switch to Dark theme in the editor and edit its Surface
		vm.SelectedTheme = vm.Themes.First(t => t.Name == "Dark");
		Dispatcher.UIThread.RunJobs();
		Assert.That(app.RequestedThemeVariant, Is.EqualTo(ThemeVariant.Dark));

		var darkEntry = vm.SelectedTheme!.Categories.SelectMany(c => c.Entries).First(e => e.DisplayName == "Surface");
		darkEntry.Color = Colors.Lime;
		Dispatcher.UIThread.RunJobs();
		Assert.That((border.Background as ISolidColorBrush)?.Color, Is.EqualTo(Colors.Lime));

		// Light variant keeps its own edited value
		app.RequestedThemeVariant = ThemeVariant.Light;
		Dispatcher.UIThread.RunJobs();
		Assert.That((border.Background as ISolidColorBrush)?.Color, Is.EqualTo(Colors.Fuchsia));

		window.Close();
	}

	[AvaloniaTest]
	public void CustomTheme_AppliesToBothVariants()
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

		var entry = vm.SelectedTheme!.Categories.SelectMany(c => c.Entries).First(e => e.DisplayName == "Surface");
		entry.Color = Colors.Orange;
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

		settings.Light.Surface = "#FF123456";
		ThemeManager.ApplyTheme(settings.Light, ThemeVariant.Light);
		Dispatcher.UIThread.RunJobs();

		Assert.That((button.Background as ISolidColorBrush)?.Color, Is.EqualTo(Color.Parse("#FF123456")));
		Assert.That((textBox.Background as ISolidColorBrush)?.Color, Is.EqualTo(Color.Parse("#FF123456")));

		window.Close();
	}
}
