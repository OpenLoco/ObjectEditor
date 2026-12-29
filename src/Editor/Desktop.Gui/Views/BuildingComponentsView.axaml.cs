using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using Gui.ViewModels.Loco.Objects.Building;
using System;

namespace Gui.Views;

public partial class BuildingComponentsView : UserControl
{
	const string DirectionViewportClass = "direction-viewport";

	IPointer? panPointer;
	Control? panViewport;
	Point lastPanPosition;

	public BuildingComponentsView()
	{
		InitializeComponent();
	}

	BuildingComponentsViewModel? ViewModel => DataContext as BuildingComponentsViewModel;

	protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
	{
		base.OnPointerWheelChanged(e);

		if (ViewModel is not { } vm || FindViewport(e.Source) is not { } viewport || Math.Abs(e.Delta.Y) < double.Epsilon)
		{
			return;
		}

		var factor = e.Delta.Y > 0
			? BuildingComponentsViewModel.ZoomStep
			: 1.0 / BuildingComponentsViewModel.ZoomStep;
		var position = e.GetPosition(viewport);
		vm.ZoomBy(
			factor,
			position.X - (viewport.Bounds.Width / 2.0),
			position.Y - (viewport.Bounds.Height / 2.0));
		e.Handled = true;
	}

	protected override void OnPointerPressed(PointerPressedEventArgs e)
	{
		base.OnPointerPressed(e);

		if (ViewModel is null || FindViewport(e.Source) is not { } viewport)
		{
			return;
		}

		var point = e.GetCurrentPoint(viewport);
		if (!point.Properties.IsLeftButtonPressed)
		{
			return;
		}

		panPointer = e.Pointer;
		panViewport = viewport;
		lastPanPosition = point.Position;
		e.Pointer.Capture(viewport);
		e.Handled = true;
	}

	protected override void OnPointerMoved(PointerEventArgs e)
	{
		base.OnPointerMoved(e);

		if (panPointer is null || !ReferenceEquals(e.Pointer, panPointer) || panViewport is null || ViewModel is not { } vm)
		{
			return;
		}

		var current = e.GetPosition(panViewport);
		var delta = current - lastPanPosition;
		lastPanPosition = current;
		vm.PanBy(delta.X, delta.Y);
		e.Handled = true;
	}

	protected override void OnPointerReleased(PointerReleasedEventArgs e)
	{
		base.OnPointerReleased(e);

		if (panPointer is null || !ReferenceEquals(e.Pointer, panPointer))
		{
			return;
		}

		panPointer = null;
		panViewport = null;
		e.Pointer.Capture(null);
		e.Handled = true;
	}

	protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
	{
		base.OnPointerCaptureLost(e);

		panPointer = null;
		panViewport = null;
	}

	static Control? FindViewport(object? source)
	{
		if (source is not Visual visual)
		{
			return null;
		}

		if (visual is Control sourceControl && sourceControl.Classes.Contains(DirectionViewportClass))
		{
			return sourceControl;
		}

		foreach (var ancestor in visual.GetVisualAncestors())
		{
			if (ancestor is Control control && control.Classes.Contains(DirectionViewportClass))
			{
				return control;
			}
		}

		return null;
	}
}
