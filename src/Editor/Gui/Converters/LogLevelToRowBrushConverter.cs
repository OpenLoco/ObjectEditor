using Avalonia;
using Avalonia.Data.Converters;
using Avalonia.Media;
using Common.Logging;
using Microsoft.Extensions.Logging;
using System;
using System.Globalization;

namespace Gui.Converters;

public class LogLevelToRowBrushConverter : IValueConverter
{
	public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
	{
		var type = parameter as string;
		var isForeground = string.Equals(type, "Foreground", StringComparison.OrdinalIgnoreCase);

		var resourceKey = value switch
		{
			LogLine { Level: LogLevel.Error } => isForeground ? "DangerForegroundBrush" : "DangerBrush",
			LogLine { Level: LogLevel.Warning } => isForeground ? "WarningForegroundBrush" : "WarningBrush",
			_ => isForeground ? "ForegroundBrush" : "SurfaceBrush",
		};

		var app = Application.Current;
		if (app != null && app.TryGetResource(resourceKey, app.ActualThemeVariant, out var resource) && resource is IBrush brush)
		{
			return brush;
		}

		return Brushes.Transparent;
	}

	public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
		=> null;
}
