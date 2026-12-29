using Definitions.ObjectModels.Graphics;
using Definitions.ObjectModels.Objects.Building;
using Definitions.ObjectModels.Objects.Common;
using PropertyModels.ComponentModel;
using ReactiveUI;
using ReactiveUI.Fody.Helpers;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Reactive.Disposables;
using System.Reactive.Disposables.Fluent;
using System.Reactive.Linq;
using ReactiveObject = ReactiveUI.ReactiveObject;

namespace Gui.ViewModels.Loco.Objects.Building;

[TypeConverter(typeof(ExpandableObjectConverter))]
public class BuildingComponentsViewModel : ReactiveObject, IViewModel, IDisposable
{
	readonly CompositeDisposable _subscriptions = [];
	IDisposable? _modelSubscription;
	bool _disposed;
	public string DisplayName
		=> "Building Components";

	[Reactive]
	[Trackable(0, 64)]
	public int VerticalLayerSpacing { get; set; }

	[Reactive] public int MaxWidth { get; set; }
	[Reactive] public int MaxHeight { get; set; }

	[Reactive]
	public BuildingComponents BuildingComponentsModel { get; set; } = new();

	[Reactive, Browsable(false)]
	public ObservableCollection<uint8_t> BuildingHeights { get; set; } = [];

	[Reactive, Browsable(false)]
	public ObservableCollection<BuildingPartAnimation> BuildingAnimations { get; set; } = [];

	[Reactive]
	public List<List<uint8_t>> BuildingVariations { get; set; } = [];

	[Reactive]
	public ObservableCollection<BuildingVariationViewModel> BuildingVariationViewModels { get; set; } = [];

	protected ImageTable ImageTable { get; set; } = new();

	protected BuildingObject? BuildingObject { get; set; }

	public BuildingComponentsViewModel()
	{
		_ = this.WhenAnyValue(x => x.BuildingVariations)
			.Subscribe(_ => this.RaisePropertyChanged(nameof(BuildingVariationViewModels)))
			.DisposeWith(_subscriptions);

		_ = this.WhenAnyValue(x => x.VerticalLayerSpacing)
			.Subscribe(ApplyOffsetToAllLayers)
			.DisposeWith(_subscriptions);

		_ = MessageBus.Current.Listen<BuildingComponents>()
			.Subscribe(UpdateBuildingComponents)
			.DisposeWith(_subscriptions);
	}

	public BuildingComponentsViewModel(BuildingComponents buildingComponents, ImageTable imageTable, BuildingObject? buildingObject = null) : this()
	{
		ArgumentNullException.ThrowIfNull(buildingComponents);
		ArgumentNullException.ThrowIfNull(imageTable);

		ImageTable = imageTable;
		BuildingObject = buildingObject;
		UpdateBuildingComponents(buildingComponents);
	}

	void UpdateBuildingComponents(BuildingComponents buildingComponents)
	{
		// Replace any previous per-model subscription so we don't accumulate handlers
		// every time the model is swapped.
		_modelSubscription?.Dispose();
		_modelSubscription = this.WhenAnyValue(x => x.BuildingVariationViewModels)
			.Where(x => x != null && ImageTable != null)
			.Subscribe(_ => RecomputeBuildingVariationViewModels(buildingComponents.BuildingVariations, buildingComponents.BuildingHeights));

		BuildingHeights = [with(buildingComponents.BuildingHeights)];
		BuildingAnimations = [with(buildingComponents.BuildingAnimations)];
		BuildingVariations = buildingComponents.BuildingVariations;
		BuildingComponentsModel = buildingComponents;

		RecomputeBuildingVariationViewModels(buildingComponents.BuildingVariations, buildingComponents.BuildingHeights);
	}

	protected void RecomputeBuildingVariationViewModels(List<List<uint8_t>> buildingVariations, List<byte> buildingHeights)
	{
		if (!buildingVariations.Any() || !buildingHeights.Any())
		{
			// todo: log error
			return;
		}

		var layers = ImageTable.Groups.ConvertAll(x => x.GraphicsElements);

		BuildingVariationViewModels.Clear();

		var maxElementWidth = layers.SelectMany(x => x).Select(y => (int)y.Width).DefaultIfEmpty(0).Max();
		var maxElementHeight = layers.SelectMany(x => x).Select(y => (int)y.Height).DefaultIfEmpty(0).Max();
		var maxVariationCount = buildingVariations.Select(v => v.Count).DefaultIfEmpty(0).Max();

		MaxWidth = maxElementWidth + 16;
		MaxHeight = (maxElementHeight * buildingHeights.Count) + buildingHeights.Sum(x => (int)x) + (maxVariationCount * VerticalLayerSpacing * 2);

		var hasShadows = BuildingObject?.Flags.HasFlag(BuildingObjectFlags.HasShadows) ?? false;

		// OpenLoco stores one shadow image group (4 rotations) per variation, after all base part
		// groups and elevator groups. See BuildingObject::getBuildingParts and paintBuilding.
		var shadowGroupStartIndex = buildingHeights.Count + (BuildingObject?.ElevatorHeightSequences.Count ?? 0);

		var x = 0;
		for (var variationIndex = 0; variationIndex < buildingVariations.Count; ++variationIndex)
		{
			var variation = buildingVariations[variationIndex];
			var bv = new BuildingVariationViewModel()
			{
				VariationName = $"Variation {x++}",
			};

			var shadowLayer = hasShadows
				? GetGroupAt(layers, shadowGroupStartIndex + variationIndex)
				: null;

			const int numDirections = 4;
			for (var i = 0; i < numDirections; ++i)
			{
				var bs = new BuildingStackViewModel()
				{
					Direction = (CardinalDirection)i
				};

				var cumulativeOffset = 0;

				// Shadows render first (below) the base layers, at the same base position.
				if (shadowLayer != null && i < shadowLayer.Count)
				{
					bs.Layers.Add(CreateLayerViewModel(shadowLayer[i], cumulativeOffset));
				}

				foreach (var variationItem in variation)
				{
					var layer = GetGroupAt(layers, variationItem);
					if (layer == null || i >= layer.Count)
					{
						continue;
					}

					bs.Layers.Add(CreateLayerViewModel(layer[i], cumulativeOffset));

					// this shouldn't be necessary to check, but some objects are fully invalid, eg USFIFACT, so without this
					// check the editor will crash but we'd instead prefer to show the invalid object to allow fixing it
					if (variationItem < buildingHeights.Count)
					{
						cumulativeOffset += buildingHeights[variationItem];
					}
				}

				bv.Directions.Add(bs); // [i] = bs;
			}

			BuildingVariationViewModels.Add(bv);
		}

		static List<GraphicsElement>? GetGroupAt(List<List<GraphicsElement>> groups, int index)
			=> index >= 0 && index < groups.Count ? groups[index] : null;

		BuildingLayerViewModel CreateLayerViewModel(GraphicsElement element, int cumulativeOffset)
			=> new()
			{
				XBase = element.XOffset + (MaxWidth / 2),
				YBase = element.YOffset - cumulativeOffset + (MaxHeight * 0.80),
				DisplayedImage = element.ToAvaloniaBitmap(PaletteMapLoader.Current),
				XOffset = 0,
				YOffset = 0,
			};
	}

	private void ApplyOffsetToAllLayers(int offset)
	{
		foreach (var variation in BuildingVariationViewModels)
		{
			if (variation?.Directions == null)
			{
				continue;
			}

			foreach (var dir in variation.Directions)
			{
				if (dir?.Layers == null)
				{
					continue;
				}

				var cumulativeOffset = 0;
				foreach (var layer in dir.Layers)
				{
					layer.YOffset = cumulativeOffset;
					cumulativeOffset -= VerticalLayerSpacing;
				}
			}
		}
	}

	public void Dispose()
	{
		if (_disposed)
		{
			return;
		}

		_disposed = true;
		_modelSubscription?.Dispose();
		_subscriptions.Dispose();
		GC.SuppressFinalize(this);
	}
}

