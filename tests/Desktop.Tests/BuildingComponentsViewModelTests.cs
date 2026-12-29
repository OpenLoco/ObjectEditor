using Avalonia.Headless.NUnit;
using Definitions.ObjectModels.Graphics;
using Definitions.ObjectModels.Objects.Building;
using Definitions.ObjectModels.Objects.Common;
using Gui.ViewModels.Loco.Objects.Building;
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
				BuildingVariations = [.. variations.Select(v => v.ToList())],
			},
		};

		for (var i = 0; i < elevatorSequenceCount; ++i)
		{
			buildingObject.ElevatorHeightSequences.Add([]);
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
