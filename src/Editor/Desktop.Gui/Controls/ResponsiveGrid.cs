using Avalonia;
using Avalonia.Controls;
using System;

namespace Gui.Controls;

/// <summary>
/// A uniform grid that picks as many equal-width columns as fit for <see cref="MinItemWidth"/>
/// and stretches its children to fill the available width. Rows are sized to the tallest child
/// so variation cards stay aligned while the panel is resized.
/// </summary>
public sealed class ResponsiveGrid : Panel
{
	public static readonly StyledProperty<double> MinItemWidthProperty =
		AvaloniaProperty.Register<ResponsiveGrid, double>(nameof(MinItemWidth), defaultValue: 360);

	public static readonly StyledProperty<double> SpacingProperty =
		AvaloniaProperty.Register<ResponsiveGrid, double>(nameof(Spacing), defaultValue: 12);

	static ResponsiveGrid()
	{
		AffectsMeasure<ResponsiveGrid>(MinItemWidthProperty, SpacingProperty);
	}

	public double MinItemWidth
	{
		get => GetValue(MinItemWidthProperty);
		set => SetValue(MinItemWidthProperty, value);
	}

	public double Spacing
	{
		get => GetValue(SpacingProperty);
		set => SetValue(SpacingProperty, value);
	}

	protected override Size MeasureOverride(Size availableSize)
	{
		var count = Children.Count;
		if (count == 0)
		{
			return default;
		}

		var spacing = Math.Max(0, Spacing);
		var minItemWidth = Math.Max(1, MinItemWidth);
		var widthConstrained = !double.IsInfinity(availableSize.Width);
		var width = widthConstrained ? Math.Max(0, availableSize.Width) : minItemWidth;
		var columns = CalculateColumns(width, count, minItemWidth, spacing);
		var cellWidth = CalculateCellWidth(width, columns, spacing);

		var maxHeight = 0.0;
		foreach (var child in Children)
		{
			child.Measure(new Size(cellWidth, double.PositiveInfinity));
			maxHeight = Math.Max(maxHeight, child.DesiredSize.Height);
		}

		var rows = CalculateRows(count, columns);
		var totalHeight = (rows * maxHeight) + ((rows - 1) * spacing);
		var desiredWidth = widthConstrained
			? width
			: (columns * cellWidth) + ((columns - 1) * spacing);

		return new Size(desiredWidth, totalHeight);
	}

	protected override Size ArrangeOverride(Size finalSize)
	{
		var count = Children.Count;
		if (count == 0)
		{
			return finalSize;
		}

		var spacing = Math.Max(0, Spacing);
		var minItemWidth = Math.Max(1, MinItemWidth);
		var width = double.IsInfinity(finalSize.Width) ? minItemWidth : Math.Max(0, finalSize.Width);
		var columns = CalculateColumns(width, count, minItemWidth, spacing);
		var cellWidth = CalculateCellWidth(width, columns, spacing);

		var maxHeight = 0.0;
		foreach (var child in Children)
		{
			maxHeight = Math.Max(maxHeight, child.DesiredSize.Height);
		}

		for (var i = 0; i < count; ++i)
		{
			var row = i / columns;
			var column = i % columns;
			var x = column * (cellWidth + spacing);
			var y = row * (maxHeight + spacing);
			Children[i].Arrange(new Rect(x, y, cellWidth, maxHeight));
		}

		return finalSize;
	}

	static int CalculateColumns(double width, int itemCount, double minItemWidth, double spacing)
		=> Math.Clamp((int)Math.Floor((width + spacing) / (minItemWidth + spacing)), 1, itemCount);

	static int CalculateRows(int itemCount, int columns)
		=> (int)Math.Ceiling(itemCount / (double)columns);

	static double CalculateCellWidth(double width, int columns, double spacing)
		=> Math.Max(0, (width - ((columns - 1) * spacing)) / columns);
}
