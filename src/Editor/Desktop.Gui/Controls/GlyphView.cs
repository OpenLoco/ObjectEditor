using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Dat.Types;

namespace Gui.Controls;

/// <summary>
/// Renders a 12x12 1-bpp <see cref="LanguageGlyph"/> directly from its row words, avoiding bitmap allocation
/// so page grids of hundreds of glyphs stay cheap to scroll.
/// </summary>
public sealed class GlyphView : Control
{
	public static readonly StyledProperty<LanguageGlyph?> GlyphProperty =
		AvaloniaProperty.Register<GlyphView, LanguageGlyph?>(nameof(Glyph));

	public static readonly StyledProperty<IBrush?> ForegroundProperty =
		AvaloniaProperty.Register<GlyphView, IBrush?>(nameof(Foreground), defaultValue: Brushes.Black);

	static GlyphView()
	{
		AffectsRender<GlyphView>(GlyphProperty, ForegroundProperty);
	}

	public LanguageGlyph? Glyph
	{
		get => GetValue(GlyphProperty);
		set => SetValue(GlyphProperty, value);
	}

	public IBrush? Foreground
	{
		get => GetValue(ForegroundProperty);
		set => SetValue(ForegroundProperty, value);
	}

	public override void Render(DrawingContext context)
	{
		base.Render(context);

		var glyph = Glyph;
		var brush = Foreground;
		if (glyph is null || brush is null || !glyph.HasPixels)
		{
			return;
		}

		var bounds = Bounds;
		if (bounds.Width <= 0 || bounds.Height <= 0)
		{
			return;
		}

		var pixelWidth = bounds.Width / LanguageGlyph.Width;
		var pixelHeight = bounds.Height / LanguageGlyph.Height;

		for (var y = 0; y < LanguageGlyph.Height; y++)
		{
			var word = glyph.GetRowWord(y);
			if (word == 0)
			{
				continue;
			}

			var x = 0;
			while (x < LanguageGlyph.Width)
			{
				if (((word >> (15 - x)) & 1) == 0)
				{
					x++;
					continue;
				}

				var start = x;
				while (x < LanguageGlyph.Width && ((word >> (15 - x)) & 1) != 0)
				{
					x++;
				}

				context.FillRectangle(brush, new Rect(start * pixelWidth, y * pixelHeight, (x - start) * pixelWidth, pixelHeight));
			}
		}
	}
}