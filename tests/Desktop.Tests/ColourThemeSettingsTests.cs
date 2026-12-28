using Gui;
using NUnit.Framework;
using System.Linq;

namespace Tests;

[TestFixture]
public class ColourThemeSettingsTests
{
	[Test]
	public void Normalize_ResetsBuiltIns_WhenSavedDefaultsAreStale()
	{
		var settings = new ColourThemeSettings { BuiltInVersion = 0 };
		var dark = settings.BuiltInThemes.First(t => t.Name == ColourTheme.LocoDarkName);
		dark.Surface = "#FF123456";

		settings.Normalize();

		Assert.That(settings.BuiltInVersion, Is.EqualTo(ColourThemeSettings.CurrentBuiltInVersion));
		Assert.That(dark.Surface, Is.EqualTo(ColourTheme.CreateLocoDark().Surface));
	}

	[Test]
	public void Normalize_KeepsBuiltInEdits_WhenSavedDefaultsAreCurrent()
	{
		var settings = new ColourThemeSettings();
		settings.Normalize();
		var dark = settings.BuiltInThemes.First(t => t.Name == ColourTheme.LocoDarkName);
		dark.Surface = "#FF123456";

		settings.Normalize();

		Assert.That(dark.Surface, Is.EqualTo("#FF123456"));
	}
}
