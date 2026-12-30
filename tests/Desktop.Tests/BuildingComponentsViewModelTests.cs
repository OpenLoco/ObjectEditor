using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Definitions.ObjectModels.Graphics;
using Definitions.ObjectModels.Objects.Building;
using Definitions.ObjectModels.Objects.Common;
using Gui.Controls;
using Gui.ViewModels.Loco.Objects.Building;
using Gui.Views;
using NUnit.Framework;

namespace Tests;

/// <summary>
/// Regression tests for #221: buildings with the HasShadows flag render a shadow image group
/// (one group of 4 rotations per variation) below the base layers.
/// </summary>
[TestFixture]
public class BuildingComponentsViewModelTests
{
	const int GroupWidth = 4;
	const int GroupSeedOffset = 100;

	static BuildingObject CreateBuildingObject(BuildingObjectFlags flags, byte[] heights, byte[][] variations, int elevatorSequenceCount = 0)
	{
		var buildingObject = new BuildingObject
		{
			Flags = flags,
			BuildingComponents = new BuildingComponents
			{
				BuildingHeights = [.. heights],
				BuildingAnimations = [.. heights.Select(_ => new BuildingPartAnimation())],
				BuildingVariations = [.. variations.Select(v => new BuildingVariation { PartIndices = [.. v] })],
			},
		};

		for (var i = 0; i < elevatorSequenceCount; ++i)
		{
			buildingObject.ElevatorHeightSequences.Add(new ElevatorHeightSequence());
		}

		return buildingObject;
	}

	static ImageTable CreateImageTable(int groupCount)
	{
		var index = 0;
		var groups = new List<ImageTableGroup>();
		for (var group = 0; group < groupCount; ++group)
		{
			var elements = new List<GraphicsElement>();
			for (var direction = 0; direction < 4; ++direction)
			{
				elements.Add(GraphicsElement.FromIndexed(
					GraphicsElementFlags.None,
					PaletteMapLoader.Current.CreateIndexedImageFrame(GroupWidth, GroupWidth),
					xOffset: (short)(group * GroupSeedOffset),
					yOffset: (short)(group * 10),
					name: $"group-{group}-direction-{direction}",
					imageTableIndex: index++));
			}

			groups.Add(new ImageTableGroup($"Part {group}", elements));
		}

		return new ImageTable { Groups = groups };
	}

	static int GroupIndex(BuildingComponentsViewModel vm, BuildingLayerViewModel layer)
		=> (int)Math.Round((layer.XBase - (vm.MaxWidth / 2.0)) / GroupSeedOffset);

	static BuildingComponentsViewModel CreateViewModel(int variationCount = 2, int verticalLayerSpacing = 0)
	{
		var heights = new byte[] { 4, 8 };
		var variations = Enumerable.Range(0, variationCount).Select(_ => new byte[] { 0, 1 }).ToArray();
		var buildingObject = CreateBuildingObject(BuildingObjectFlags.None, heights, variations);
		return new BuildingComponentsViewModel(buildingObject.BuildingComponents, CreateImageTable(4), buildingObject)
		{
			VerticalLayerSpacing = verticalLayerSpacing,
		};
	}

	static void AssertLayersInsideCanvas(BuildingComponentsViewModel vm)
	{
		foreach (var variation in vm.BuildingVariationViewModels)
		{
			foreach (var direction in variation.Directions)
			{
				foreach (var layer in direction.Layers)
				{
					using (Assert.EnterMultipleScope())
					{
						Assert.That(layer.X, Is.GreaterThanOrEqualTo(0), $"{variation.VariationName}/{direction.Direction} X");
						Assert.That(layer.Y, Is.GreaterThanOrEqualTo(0), $"{variation.VariationName}/{direction.Direction} Y");
						Assert.That(layer.X + layer.Width, Is.LessThanOrEqualTo(vm.MaxWidth), $"{variation.VariationName}/{direction.Direction} right edge");
						Assert.That(layer.Y + layer.Height, Is.LessThanOrEqualTo(vm.MaxHeight), $"{variation.VariationName}/{direction.Direction} bottom edge");
					}
				}
			}
		}
	}

	static Window ShowView(BuildingComponentsView view, double width = 1200, double height = 900)
	{
		var window = new Window
		{
			Content = view,
			Width = width,
			Height = height,
		};
		window.Show();
		window.UpdateLayout();
		Dispatcher.UIThread.RunJobs();
		return window;
	}

	static List<Border> GetDirectionViewports(Control view)
		=> [.. view.GetVisualDescendants().OfType<Border>().Where(border => border.Classes.Contains("direction-viewport"))];

	[AvaloniaTest]
	public void Directions_AreDisplayedClockwiseFromNorth()
	{
		using var vm = CreateViewModel(1);

		Assert.That(
			vm.BuildingVariationViewModels.Single().Directions.Select(direction => direction.Direction),
			Is.EqualTo(new[]
			{
				CardinalDirection.North,
				CardinalDirection.East,
				CardinalDirection.South,
				CardinalDirection.West,
			}));
	}

	[AvaloniaTest]
	public void ZoomBy_KeepsAnchorPointFixedAndClampsZoomRange()
	{
		using var vm = CreateViewModel(1);

		vm.ZoomBy(2.0, 100, -50);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(vm.Zoom, Is.EqualTo(2.0).Within(1e-6));
			Assert.That(vm.PanX, Is.EqualTo(-100.0).Within(1e-6));
			Assert.That(vm.PanY, Is.EqualTo(50.0).Within(1e-6));
		}

		vm.ZoomBy(0.5, 100, -50);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(vm.Zoom, Is.EqualTo(1.0).Within(1e-6));
			Assert.That(vm.PanX, Is.EqualTo(0.0).Within(1e-6));
			Assert.That(vm.PanY, Is.EqualTo(0.0).Within(1e-6));
		}

		vm.ZoomBy(1000);
		Assert.That(vm.Zoom, Is.EqualTo(BuildingComponentsViewModel.MaxZoom));
		vm.ZoomBy(1e-9);
		Assert.That(vm.Zoom, Is.EqualTo(BuildingComponentsViewModel.MinZoom));
	}

	[AvaloniaTest]
	public void ResetView_RestoresDefaultZoomAndPan()
	{
		using var vm = CreateViewModel(1);
		vm.ZoomBy(2.0, 10, 20);
		vm.PanBy(5, -7);

		vm.ResetView();

		using (Assert.EnterMultipleScope())
		{
			Assert.That(vm.Zoom, Is.EqualTo(1.0));
			Assert.That(vm.PanX, Is.EqualTo(0.0));
			Assert.That(vm.PanY, Is.EqualTo(0.0));
		}
	}

	[AvaloniaTest]
	public void ApplyLayout_ExpandsCanvasForVerticalSpacingAndKeepsLayersInside()
	{
		using var vm = CreateViewModel(2);
		AssertLayersInsideCanvas(vm);
		var initialHeight = vm.MaxHeight;

		vm.VerticalLayerSpacing = 40;

		AssertLayersInsideCanvas(vm);
		var direction = vm.BuildingVariationViewModels[0].Directions[0];
		using (Assert.EnterMultipleScope())
		{
			Assert.That(vm.MaxHeight, Is.GreaterThan(initialHeight));
			Assert.That(direction.Layers[0].YOffset, Is.EqualTo(0));
			Assert.That(direction.Layers[1].YOffset, Is.EqualTo(-40));
		}
	}

	[AvaloniaTest]
	public void View_ArrangesEachVariationsDirectionsInTwoByTwoGrid()
	{
		using var vm = CreateViewModel(2);
		var view = new BuildingComponentsView { DataContext = vm };
		var window = ShowView(view);
		try
		{
			var directionGrids = view.GetVisualDescendants().OfType<UniformGrid>().ToList();
			var texts = view.GetVisualDescendants().OfType<TextBlock>().Select(textBlock => textBlock.Text).ToList();

			Assert.That(directionGrids, Has.Count.EqualTo(2));
			foreach (var grid in directionGrids)
			{
				using (Assert.EnterMultipleScope())
				{
					Assert.That(grid.Columns, Is.EqualTo(2));
					Assert.That(grid.Rows, Is.EqualTo(2));
					Assert.That(grid.Children, Has.Count.EqualTo(4));
				}
			}

			using (Assert.EnterMultipleScope())
			{
				Assert.That(texts, Does.Contain("Variation 0"));
				Assert.That(texts, Does.Contain("Variation 1"));
				Assert.That(texts, Does.Contain("North"));
				Assert.That(texts, Does.Contain("East"));
				Assert.That(texts, Does.Contain("South"));
				Assert.That(texts, Does.Contain("West"));
			}
		}
		finally
		{
			window.Close();
			Dispatcher.UIThread.RunJobs();
		}
	}

	[AvaloniaTest]
	public void View_PanAndZoomMoveContentButLeaveFixedBackgroundUnchanged()
	{
		using var vm = CreateViewModel(2);
		var view = new BuildingComponentsView { DataContext = vm };
		var window = ShowView(view);
		try
		{
			var viewports = GetDirectionViewports(view);
			Assert.That(viewports, Has.Count.EqualTo(8));

			var backgrounds = viewports
				.Select(viewport => (viewport.Background as ISolidColorBrush)?.Color)
				.ToList();
			Assert.That(backgrounds, Is.All.Not.Null);

			vm.ZoomBy(2.0);
			vm.PanBy(25, -15);
			Dispatcher.UIThread.RunJobs();

			foreach (var viewport in viewports)
			{
				var translatedLayer = viewport
					.GetVisualDescendants()
					.OfType<Grid>()
					.First(grid => grid.RenderTransform is TranslateTransform);
				var translate = (TranslateTransform)translatedLayer.RenderTransform!;
				var content = viewport
					.GetVisualDescendants()
					.OfType<ItemsControl>()
					.First();
				var scale = (ScaleTransform)content.RenderTransform!;

				using (Assert.EnterMultipleScope())
				{
					Assert.That(translate.X, Is.EqualTo(25.0));
					Assert.That(translate.Y, Is.EqualTo(-15.0));
					Assert.That(scale.ScaleX, Is.EqualTo(2.0));
					Assert.That(scale.ScaleY, Is.EqualTo(2.0));
					Assert.That(translatedLayer.Background, Is.Null);
					Assert.That(content.Background, Is.Null);
					Assert.That(viewport.ClipToBounds, Is.True);
				}
			}

			using (Assert.EnterMultipleScope())
			{
				for (var i = 0; i < viewports.Count; ++i)
				{
					Assert.That((viewports[i].Background as ISolidColorBrush)?.Color, Is.EqualTo(backgrounds[i]));
				}
			}
		}
		finally
		{
			window.Close();
			Dispatcher.UIThread.RunJobs();
		}
	}

	[AvaloniaTest]
	public void View_PointerDragPansAndWheelZoomsSharedViewAcrossDirectionViewports()
	{
		using var vm = CreateViewModel(2);
		var view = new BuildingComponentsView { DataContext = vm };
		var window = ShowView(view);
		try
		{
			var viewport = GetDirectionViewports(view)[0];
			var center = viewport.TranslatePoint(
				new Point(viewport.Bounds.Width / 2.0, viewport.Bounds.Height / 2.0),
				window);
			Assert.That(center, Is.Not.Null);

			window.MouseDown(center.Value, MouseButton.Left);
			window.MouseMove(center.Value + new Point(25, -15));
			window.MouseUp(center.Value + new Point(25, -15), MouseButton.Left);
			Dispatcher.UIThread.RunJobs();

			using (Assert.EnterMultipleScope())
			{
				Assert.That(vm.PanX, Is.EqualTo(25.0).Within(0.01));
				Assert.That(vm.PanY, Is.EqualTo(-15.0).Within(0.01));
			}

			window.MouseWheel(center.Value, new Vector(0, 1));
			Dispatcher.UIThread.RunJobs();

			Assert.That(vm.Zoom, Is.EqualTo(BuildingComponentsViewModel.ZoomStep).Within(1e-6));
		}
		finally
		{
			window.Close();
			Dispatcher.UIThread.RunJobs();
		}
	}

	[AvaloniaTest]
	public void ResponsiveGrid_ReflowsAndStretchesItemsToFillWidth()
	{
		var grid = new ResponsiveGrid { MinItemWidth = 300, Spacing = 10 };
		var children = Enumerable.Range(0, 4).Select(_ => new Border { Height = 50 }).ToList();
		foreach (var child in children)
		{
			grid.Children.Add(child);
		}

		grid.Measure(new Size(650, double.PositiveInfinity));
		grid.Arrange(new Rect(0, 0, 650, grid.DesiredSize.Height));

		using (Assert.EnterMultipleScope())
		{
			Assert.That(grid.DesiredSize.Width, Is.EqualTo(650));
			Assert.That(children[0].Bounds, Is.EqualTo(new Rect(0, 0, 320, 50)));
			Assert.That(children[1].Bounds, Is.EqualTo(new Rect(330, 0, 320, 50)));
			Assert.That(children[2].Bounds, Is.EqualTo(new Rect(0, 60, 320, 50)));
			Assert.That(children[3].Bounds, Is.EqualTo(new Rect(330, 60, 320, 50)));
		}

		grid.Measure(new Size(400, double.PositiveInfinity));
		grid.Arrange(new Rect(0, 0, 400, grid.DesiredSize.Height));

		using (Assert.EnterMultipleScope())
		{
			Assert.That(children[0].Bounds, Is.EqualTo(new Rect(0, 0, 400, 50)));
			Assert.That(children[1].Bounds, Is.EqualTo(new Rect(0, 60, 400, 50)));
			Assert.That(children[2].Bounds, Is.EqualTo(new Rect(0, 120, 400, 50)));
			Assert.That(children[3].Bounds, Is.EqualTo(new Rect(0, 180, 400, 50)));
		}
	}

	[AvaloniaTest]
	public void View_UsesResponsiveGridForVariationCards()
	{
		using var vm = CreateViewModel(4);
		var view = new BuildingComponentsView { DataContext = vm };
		var window = ShowView(view, 1300, 1200);
		try
		{
			var grid = view.GetVisualDescendants().OfType<ResponsiveGrid>().Single();
			var cards = grid.Children.ToList();

			Assert.That(cards, Has.Count.EqualTo(4));
			Assert.That(cards.Select(card => card.Bounds.Top).Distinct().Count(), Is.GreaterThan(1), "cards should wrap into multiple rows");
			Assert.That(cards.Select(card => card.Bounds.Left).Distinct().Count(), Is.GreaterThan(1), "cards should be laid out in multiple columns");
		}
		finally
		{
			window.Close();
			Dispatcher.UIThread.RunJobs();
		}
	}

	[AvaloniaTest]
	public void HasShadows_RendersShadowBelowBaseForEveryDirection()
	{
		var buildingObject = CreateBuildingObject(BuildingObjectFlags.HasShadows, [0], [[0]]);
		using var vm = new BuildingComponentsViewModel(buildingObject.BuildingComponents, CreateImageTable(2), buildingObject);

		var directions = vm.BuildingVariationViewModels.Single().Directions;
		foreach (var direction in directions)
		{
			Assert.That(
				direction.Layers.Select(layer => GroupIndex(vm, layer)),
				Is.EqualTo(new[] { 1, 0 }),
				$"Direction {direction.Direction} should render the shadow group (1) below the base group (0)");
		}
	}

	[AvaloniaTest]
	public void WithoutHasShadows_DoesNotRenderShadowGroup()
	{
		var buildingObject = CreateBuildingObject(BuildingObjectFlags.None, [0], [[0]]);
		using var vm = new BuildingComponentsViewModel(buildingObject.BuildingComponents, CreateImageTable(2), buildingObject);

		var direction = vm.BuildingVariationViewModels.Single().Directions[0];
		Assert.That(direction.Layers.Select(layer => GroupIndex(vm, layer)), Is.EqualTo(new[] { 0 }));
	}

	[AvaloniaTest]
	public void HasShadows_UsesGroupAfterAllBasePartsAndElevators()
	{
		var buildingObject = CreateBuildingObject(BuildingObjectFlags.HasShadows, [0, 10], [[0, 1]], elevatorSequenceCount: 1);
		using var vm = new BuildingComponentsViewModel(buildingObject.BuildingComponents, CreateImageTable(4), buildingObject);

		var direction = vm.BuildingVariationViewModels.Single().Directions[0];
		Assert.That(direction.Layers.Select(layer => GroupIndex(vm, layer)), Is.EqualTo(new[] { 3, 0, 1 }));
	}

	[AvaloniaTest]
	public void HasShadows_UsesPerVariationShadowGroup()
	{
		var buildingObject = CreateBuildingObject(BuildingObjectFlags.HasShadows, [0, 10], [[0], [1]]);
		using var vm = new BuildingComponentsViewModel(buildingObject.BuildingComponents, CreateImageTable(4), buildingObject);

		Assert.Multiple(() =>
		{
			Assert.That(GroupIndex(vm, vm.BuildingVariationViewModels[0].Directions[0].Layers[0]), Is.EqualTo(2));
			Assert.That(GroupIndex(vm, vm.BuildingVariationViewModels[1].Directions[0].Layers[0]), Is.EqualTo(3));
		});
	}
}
