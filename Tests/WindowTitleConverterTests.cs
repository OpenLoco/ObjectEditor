using Avalonia;
using Gui.Converters;
using NUnit.Framework;
using System.Collections.Generic;
using System.Globalization;

namespace Tests;

[TestFixture]
public class WindowTitleConverterTests
{
	static readonly WindowTitleConverter Converter = new();

	static object? Convert(params object?[] values)
		=> Converter.Convert(values, typeof(string), null, CultureInfo.InvariantCulture);

	[Test]
	public void AppendsFrameSize_WhenAvailable()
	{
		var result = Convert("ObjectEditor - 1.2.3 (Development build)", new Size(1920, 1080), new Size(1904, 1041));

		Assert.That(result, Is.EqualTo("ObjectEditor - 1.2.3 (Development build) - 1920 × 1080"));
	}

	[Test]
	public void FallsBackToClientSize_WhenFrameSizeUnavailable()
	{
		var result = Convert("ObjectEditor", null, new Size(800, 600));

		Assert.That(result, Is.EqualTo("ObjectEditor - 800 × 600"));
	}

	[Test]
	public void ReturnsBaseTitle_WhenNoSizeAvailable()
	{
		var result = Convert("ObjectEditor", null, null);

		Assert.That(result, Is.EqualTo("ObjectEditor"));
	}

	[Test]
	public void RoundsFractionalSizes()
	{
		var result = Convert("ObjectEditor", new Size(1920.4, 1079.6), null);

		Assert.That(result, Is.EqualTo("ObjectEditor - 1920 × 1080"));
	}

	[Test]
	public void ReturnsNull_WhenBaseTitleMissing()
	{
		var result = Convert(null, new Size(1920, 1080));

		Assert.That(result, Is.Null);
	}
}
