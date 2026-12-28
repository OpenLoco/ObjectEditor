using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.PanAndZoom;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Styling;
using System;

namespace Gui.Views;

public partial class ImageTableView : UserControl
{
	public ImageTableView()
	{
		InitializeComponent();
		ZoomBorder = this.Find<ZoomBorder>("ZoomBorder");
		if (ZoomBorder != null)
		{
			ZoomBorder.KeyDown += ZoomBorder_KeyDown;
		}

		InitializePreviewColours();
		ActualThemeVariantChanged += (_, _) => InitializePreviewColours();
		AttachedToVisualTree += (_, _) =>
		{
			ThemeManager.ThemeApplied += OnThemeApplied;
			InitializePreviewColours();
		};
		DetachedFromVisualTree += (_, _) => ThemeManager.ThemeApplied -= OnThemeApplied;
	}

	void OnThemeApplied(object? sender, EventArgs e) => InitializePreviewColours();

	// The preview colour pickers live inside flyouts, so their DynamicResource bindings never
	// resolve until the flyout is opened. Seed them from the active theme instead.
	void InitializePreviewColours()
	{
		SetColourFromResource("ImageBackgroundColorView", "ImagePreviewBackgroundColor");
		SetColourFromResource("ImageColorViewPreviewBackground", "ImagePreviewBackgroundColor");
		SetColourFromResource("ImageColorViewBorder", "ImagePreviewBorderColor");
		SetColourFromResource("ImageColorViewOriginPoint", "ImagePreviewOriginColor");
	}

	void SetColourFromResource(string controlName, string resourceKey)
	{
		if (this.FindControl<ColorView>(controlName) is not { } view)
		{
			return;
		}

		var variant = ActualThemeVariant;
		if (Application.Current?.TryGetResource(resourceKey, variant, out var value) == true && value is Color color)
		{
			view.Color = color;
		}
	}

	void ZoomBorder_KeyDown(object? sender, KeyEventArgs e)
	{
		ZoomBorder = this.Find<ZoomBorder>("ZoomBorder");
#pragma warning disable IDE0010 // Add missing cases
		switch (e.Key)
		{
			case Key.R:
				ZoomBorder?.ResetMatrix();
				break;
			default:
				break;
		}
#pragma warning restore IDE0010 // Add missing cases
	}
}
