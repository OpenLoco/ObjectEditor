using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Headless.NUnit;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Gui;
using NUnit.Framework;
using System;
using System.Linq;

namespace Tests;

[TestFixture]
public class MenuHoverStyleTests
{
	const double MinBackgroundContrast = 1.15;
	const double MinForegroundContrast = 4.5;

	[Test]
	public void BuiltInThemes_HoverSurfaceContrastsWithElevatedSurface()
	{
		foreach (var theme in ColourTheme.CreateBuiltInThemes())
		{
			var hover = Color.Parse(theme.SurfaceHover);
			var elevated = Color.Parse(theme.SurfaceElevated);
			Assert.That(ContrastRatio(hover, elevated), Is.GreaterThanOrEqualTo(MinBackgroundContrast), $"{theme.Name} hover vs elevated surface");
		}
	}

	[AvaloniaTest]
	public void MenuFlyoutItem_HoverAndSelectedUseContrastingBackground()
	{
		var app = Application.Current!;

		foreach (var variant in new[] { ThemeVariant.Light, ThemeVariant.Dark })
		{
			app.RequestedThemeVariant = variant;

			var settings = new ColourThemeSettings();
			settings.Normalize();
			ThemeManager.ApplySavedThemes(settings);
			var theme = settings.ResolveThemeFor(variant);

			var item = new MenuItem { Header = "Open G1 (.DAT)" };
			var disabledItem = new MenuItem { Header = "Disabled item", IsEnabled = false };
			var presenter = new Border();
			presenter.Bind(Border.BackgroundProperty, new DynamicResourceExtension("MenuFlyoutPresenterBackground"));

			var window = new Window
			{
				Content = new StackPanel { Children = { presenter, item, disabledItem } },
			};
			window.Show();
			window.UpdateLayout();
			Dispatcher.UIThread.RunJobs();

			var layoutRoot = item.GetVisualDescendants().OfType<Border>().First(b => b.Name == "PART_LayoutRoot");
			var header = item.GetVisualDescendants().OfType<ContentPresenter>().First(p => p.Name == "PART_HeaderPresenter");
			var disabledRoot = disabledItem.GetVisualDescendants().OfType<Border>().First(b => b.Name == "PART_LayoutRoot");

			var normalBackground = (layoutRoot.Background as ISolidColorBrush)?.Color;
			var presenterBackground = (presenter.Background as ISolidColorBrush)?.Color;
			var expectedElevated = Color.Parse(theme.SurfaceElevated);
			var expectedHover = Color.Parse(theme.SurfaceHover);

			Assert.That(normalBackground, Is.EqualTo(expectedElevated), $"{variant}: normal item background");
			Assert.That(presenterBackground, Is.EqualTo(expectedElevated), $"{variant}: presenter background");

			// Pointer hover and keyboard navigation both set MenuItem.IsSelected.
			item.IsSelected = true;
			Dispatcher.UIThread.RunJobs();
			window.UpdateLayout();

			var hoverBackground = (layoutRoot.Background as ISolidColorBrush)?.Color;
			Assert.That(hoverBackground, Is.EqualTo(expectedHover), $"{variant}: selected/hover item background");
			Assert.That(ContrastRatio(hoverBackground!.Value, presenterBackground!.Value), Is.GreaterThanOrEqualTo(MinBackgroundContrast), $"{variant}: hover background must contrast with the flyout background");

			var hoverForeground = (header.Foreground as ISolidColorBrush)?.Color;
			Assert.That(hoverForeground, Is.Not.Null, $"{variant}: hover foreground");
			Assert.That(ContrastRatio(hoverForeground!.Value, hoverBackground!.Value), Is.GreaterThanOrEqualTo(MinForegroundContrast), $"{variant}: hover text must remain readable");

			Assert.That((disabledRoot.Background as ISolidColorBrush)?.Color, Is.EqualTo(Color.Parse(theme.SurfaceSunken)), $"{variant}: disabled item background unchanged");

			window.Close();
		}
	}

	static double ContrastRatio(Color a, Color b)
	{
		var la = RelativeLuminance(a);
		var lb = RelativeLuminance(b);
		return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
	}

	static double RelativeLuminance(Color color)
	{
		static double Channel(byte value)
		{
			var s = value / 255.0;
			return s <= 0.04045 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
		}

		return (0.2126 * Channel(color.R)) + (0.7152 * Channel(color.G)) + (0.0722 * Channel(color.B));
	}
}
