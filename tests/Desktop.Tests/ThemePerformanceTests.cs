using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.NUnit;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Gui;
using NUnit.Framework;

namespace Tests;

[TestFixture]
public class ThemePerformanceTests
{
	[AvaloniaTest]
	public void LiveEdit_DoesNotRaiseResourcesChanged()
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

		var changes = 0;
		app.ResourcesChanged += (_, _) => changes++;

		// Simulate a live colour edit (what the ColorPicker does on every drag tick).
		settings.ResolveLightTheme().Surface = "#FF123456";
		ThemeManager.ApplyTheme(settings.ResolveLightTheme(), ThemeVariant.Light);
		Dispatcher.UIThread.RunJobs();

		TestContext.Out.WriteLine($"ResourcesChanged raised: {changes}");
		Assert.That((border.Background as ISolidColorBrush)?.Color, Is.EqualTo(Color.Parse("#FF123456")));
		Assert.That(changes, Is.EqualTo(0), "Live edits should mutate brushes, not rewrite dictionary entries.");

		window.Close();
	}
}
