using Gui;
using Microsoft.Extensions.Logging.Abstractions;
using NUnit.Framework;
using System;
using System.IO;

namespace Tests;

[TestFixture]
public class EditorSettingsTests
{
	[Test]
	public void Load_MissingFile_NormalizesThemesSoFreshEditsSurviveReload()
	{
		var path = Path.Combine(Path.GetTempPath(), $"objecteditor-settings-{Guid.NewGuid():N}.json");
		try
		{
			var settings = EditorSettings.Load(path, NullLogger.Instance);
			Assert.That(settings.ColourThemes.BuiltInVersion, Is.EqualTo(ColourThemeSettings.CurrentBuiltInVersion));

			var dark = settings.ColourThemes.FindTheme(ColourTheme.LocoDarkName)!;
			dark.Surface = "#FF123456";
			settings.Save(path, NullLogger.Instance);

			var reloaded = EditorSettings.Load(path, NullLogger.Instance);
			Assert.That(reloaded.ColourThemes.FindTheme(ColourTheme.LocoDarkName)!.Surface, Is.EqualTo("#FF123456"));
		}
		finally
		{
			if (File.Exists(path))
			{
				File.Delete(path);
			}
		}
	}
}
