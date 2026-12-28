using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.NUnit;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Gui;
using NUnit.Framework;
using System.Collections.Generic;
using System.Linq;

namespace Tests;

[TestFixture]
public class ThemeCoverageTests
{
	static readonly Color Marker = Color.Parse("#FF123456");

	[AvaloniaTest]
	public void AllAppControls_FollowTheme()
	{
		var app = Application.Current!;
		app.RequestedThemeVariant = ThemeVariant.Light;

		var settings = new ColourThemeSettings();
		settings.Normalize();
		ThemeManager.ApplySavedThemes(settings);

		var textBlock = new TextBlock { Text = "hi" };
		var button = new Button { Content = "b" };
		var textBox = new TextBox { Text = "t" };
		var combo = new ComboBox { ItemsSource = new[] { "a" } };
		var listBox = new ListBox { ItemsSource = new[] { "a" } };
		var checkBox = new CheckBox { Content = "c" };
		var toggle = new ToggleSwitch();
		var tabControl = new TabControl { Items = { new TabItem { Header = "t" } } };
		var expander = new Expander { Header = "e", Content = "c" };
		var scrollViewer = new ScrollViewer { Content = new Border() };
		var slider = new Slider();
		var numeric = new NumericUpDown();
		var menu = new Menu { Items = { new MenuItem { Header = "m" } } };
		var separator = new Separator();
		var progress = new ProgressBar();
		var splitButton = new SplitButton { Content = "s" };
		var datePicker = new DatePicker();

		var panel = new StackPanel
		{
			Children =
			{
				textBlock, button, textBox, combo, listBox, checkBox, toggle, tabControl,
				expander, scrollViewer, slider, numeric, menu, separator, progress, splitButton, datePicker,
			},
		};

		var window = new Window { Content = panel };
		window.Show();
		window.UpdateLayout();
		Dispatcher.UIThread.RunJobs();

		// Set every token to the marker colour and re-apply.
		var lightTheme = settings.ResolveLightTheme();
		foreach (var prop in ColourTheme.Properties)
		{
			prop.Set(lightTheme, "#FF123456");
		}

		ThemeManager.ApplyTheme(lightTheme, ThemeVariant.Light);
		Dispatcher.UIThread.RunJobs();

		var failures = new List<string>();

		void Check(string name, IBrush? brush)
		{
			if (brush is ISolidColorBrush solid && solid.Color == Marker)
			{
				return;
			}

			failures.Add($"{name} = {(brush as ISolidColorBrush)?.Color.ToString() ?? "null"}");
		}

		Check("Window.Background", window.Background);
		Check("Button.Background", button.Background);
		Check("TextBox.Background", textBox.Background);
		Check("ComboBox.Background", combo.Background);
		Check("ListBox.Background", listBox.Background);
		Check("TabControl.Background", tabControl.Background);
		Check("Expander.Background", expander.Background);
		Check("Slider.Background", slider.Background);
		Check("NumericUpDown.Background", numeric.Background);
		Check("ProgressBar.Background", progress.Background);
		Check("SplitButton.Background", splitButton.Background);
		Check("DatePicker.Background", datePicker.Background);

		Assert.That(failures, Is.Empty, "Controls that did not follow the theme: " + string.Join(", ", failures));

		window.Close();
	}
}
