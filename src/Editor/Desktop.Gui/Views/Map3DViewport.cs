using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Rendering;
using Avalonia.VisualTree;
using Gui.ViewModels.Loco.SCV5;
using System;
using System.Collections.Generic;

namespace Gui.Views;

/// <summary>
/// Hosts the software-rendered 3D map image and forwards orbit/zoom input to <see cref="Map3DViewModel"/>.
/// Rendering is only active while the control is attached, effectively visible, and has a scene.
/// </summary>
public sealed class Map3DViewport : Control, ICustomHitTest
{
	static readonly IBrush EmptyBackground = new SolidColorBrush(Color.FromRgb(16, 20, 28));

	readonly List<Visual> observedAncestors = [];
	Map3DViewModel? viewModel;
	Point? lastPointerPosition;
	bool attached;

	public Map3DViewport()
	{
		ClipToBounds = true;
	}

	public bool HitTest(Point point) => new Rect(Bounds.Size).Contains(point);

	protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
	{
		base.OnPropertyChanged(change);
		if (change.Property == IsVisibleProperty)
		{
			UpdateActiveState();
		}
	}

	protected override void OnDataContextChanged(EventArgs e)
	{
		base.OnDataContextChanged(e);
		AttachViewModel(DataContext as Map3DViewModel);
	}

	protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
	{
		base.OnAttachedToVisualTree(e);
		attached = true;
		SubscribeToAncestorVisibility();
		UpdateViewportSize();
		UpdateActiveState();
	}

	protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
	{
		attached = false;
		UnsubscribeFromAncestorVisibility();
		UpdateActiveState();
		base.OnDetachedFromVisualTree(e);
	}

	protected override void OnSizeChanged(SizeChangedEventArgs e)
	{
		base.OnSizeChanged(e);
		UpdateViewportSize(e.NewSize);
	}

	public override void Render(DrawingContext context)
	{
		base.Render(context);
		var rect = new Rect(Bounds.Size);
		var image = viewModel?.Bitmap;
		if (image is null)
		{
			context.FillRectangle(EmptyBackground, rect);
			return;
		}

		context.DrawImage(image, rect);
	}

	protected override void OnPointerPressed(PointerPressedEventArgs e)
	{
		if (viewModel is null || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
		{
			return;
		}

		lastPointerPosition = e.GetPosition(this);
		e.Pointer.Capture(this);
		e.Handled = true;
	}

	protected override void OnPointerMoved(PointerEventArgs e)
	{
		if (viewModel is null || lastPointerPosition is null)
		{
			return;
		}

		var position = e.GetPosition(this);
		var delta = position - lastPointerPosition.Value;
		lastPointerPosition = position;
		viewModel.OrbitByPixels((float)delta.X, (float)delta.Y);
		e.Handled = true;
	}

	protected override void OnPointerReleased(PointerReleasedEventArgs e)
	{
		if (lastPointerPosition is null)
		{
			return;
		}

		lastPointerPosition = null;
		e.Pointer.Capture(null);
		e.Handled = true;
	}

	protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
	{
		lastPointerPosition = null;
		base.OnPointerCaptureLost(e);
	}

	protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
	{
		if (viewModel is null)
		{
			return;
		}

		viewModel.ZoomByWheelDelta((float)e.Delta.Y);
		e.Handled = true;
	}

	void AttachViewModel(Map3DViewModel? newViewModel)
	{
		if (ReferenceEquals(viewModel, newViewModel))
		{
			UpdateActiveState();
			return;
		}

		if (viewModel is not null)
		{
			viewModel.FrameRendered -= OnFrameRendered;
			viewModel.IsActive = false;
		}

		viewModel = newViewModel;
		if (viewModel is not null)
		{
			viewModel.FrameRendered += OnFrameRendered;
			UpdateViewportSize();
		}

		UpdateActiveState();
		InvalidateVisual();
	}

	void UpdateViewportSize(Size? size = null)
	{
		if (viewModel is null)
		{
			return;
		}

		var actual = size ?? Bounds.Size;
		var width = (int)Math.Round(actual.Width);
		var height = (int)Math.Round(actual.Height);
		if (width > 0 && height > 0)
		{
			viewModel.Resize(width, height);
		}
	}

	void SubscribeToAncestorVisibility()
	{
		UnsubscribeFromAncestorVisibility();
		for (var ancestor = this.GetVisualParent(); ancestor is not null; ancestor = ancestor.GetVisualParent())
		{
			ancestor.PropertyChanged += OnAncestorPropertyChanged;
			observedAncestors.Add(ancestor);
		}
	}

	void UnsubscribeFromAncestorVisibility()
	{
		foreach (var ancestor in observedAncestors)
		{
			ancestor.PropertyChanged -= OnAncestorPropertyChanged;
		}

		observedAncestors.Clear();
	}

	void OnAncestorPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
	{
		if (e.Property == IsVisibleProperty)
		{
			UpdateActiveState();
		}
	}

	void UpdateActiveState()
	{
		if (viewModel is not null)
		{
			viewModel.IsActive = attached && IsEffectivelyVisible && IsEffectivelyVisibleByAncestors();
		}
	}

	bool IsEffectivelyVisibleByAncestors()
	{
		for (var ancestor = this.GetVisualParent(); ancestor is not null; ancestor = ancestor.GetVisualParent())
		{
			if (!ancestor.IsVisible)
			{
				return false;
			}
		}

		return true;
	}

	void OnFrameRendered(object? sender, EventArgs e)
	{
		InvalidateVisual();
	}
}