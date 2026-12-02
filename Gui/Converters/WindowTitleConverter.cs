using Avalonia;
using Avalonia.Data.Converters;
using Avalonia.Markup.Xaml;
using System;
using System.Collections.Generic;
using System.Globalization;

namespace Gui.Converters;

public class WindowTitleConverter : MarkupExtension, IMultiValueConverter
{
	public override object ProvideValue(IServiceProvider serviceProvider)
		=> this;

	public object? Convert(IList<object?> values, Type targetType, object? parameter, CultureInfo culture)
	{
		if (values.Count < 1 || values[0] is not string baseTitle)
		{
			return null;
		}

		var size = values.Count > 1 && values[1] is Size frameSize
			? frameSize
			: values.Count > 2 && values[2] is Size clientSize
				? clientSize
				: (Size?)null;

		return size is { } s
			? $"{baseTitle} - {Math.Round(s.Width)} × {Math.Round(s.Height)}"
			: baseTitle;
	}
}
