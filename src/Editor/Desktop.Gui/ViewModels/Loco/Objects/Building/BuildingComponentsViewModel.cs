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
using System.Reactive;
using System.Reactive.Disposables;
using System.Reactive.Disposables.Fluent;
using System.Reactive.Linq;
using ReactiveObject = ReactiveUI.ReactiveObject;

using System.Diagnostics.CodeAnalysis;

namespace Gui.ViewModels.Loco.Objects.Building;

[TypeConverter(typeof(ExpandableObjectConverter))]
[UnconditionalSuppressMessage("Trimming", "IL2026", Justification = TrimmingJustifications.ReactiveUi)]
public class BuildingComponentsViewModel : ReactiveObject, IViewModel, IDisposable
{
	public const double MinZoom = 0.25;
	public const double MaxZoom = 32.0;
	public const double ZoomStep = 1.25;
	const double ContentPadding = 16;

	static readonly int[] DisplayDirectionOrder =
	[
		(int)CardinalDirection.North,
		(int)CardinalDirection.East,
		(int)CardinalDirection.South,
		(int)CardinalDirection.West,
	];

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

	[Reactive] public double Zoom { get; set; } = 1.0;
	[Reactive] public double PanX { get; set; }
	[Reactive] public double PanY { get; set; }

	public string ZoomDisplay => $"{Zoom * 100:0}%";

	public ReactiveUI.ReactiveCommand<Unit, Unit> ZoomInCommand { get; }
	public ReactiveUI.ReactiveCommand<Unit, Unit> ZoomOutCommand { get; }
	public ReactiveUI.ReactiveCommand<Unit, Unit> ResetViewCommand { get; }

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
		ZoomInCommand = ReactiveUI.ReactiveCommand.Create(
			() => ZoomBy(ZoomStep),
			this.WhenAnyValue(x => x.Zoom).Select(z => z < MaxZoom));
		ZoomOutCommand = ReactiveUI.ReactiveCommand.Create(
			() => ZoomBy(1.0 / ZoomStep),
			this.WhenAnyValue(x => x.Zoom).Select(z => z > MinZoom));
		ResetViewCommand = ReactiveUI.ReactiveCommand.Create(ResetView);

		_ = this.WhenAnyValue(x => x.BuildingVariations)
			.Subscribe(_ => this.RaisePropertyChanged(nameof(BuildingVariationViewModels)))
			.DisposeWith(_subscriptions);

		_ = this.WhenAnyValue(x => x.VerticalLayerSpacing)
			.Subscribe(_ => ApplyLayout())
			.DisposeWith(_subscriptions);

		_ = this.WhenAnyValue(x => x.Zoom)
			.Subscribe(_ => this.RaisePropertyChanged(nameof(ZoomDisplay)))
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
			var directionStacks = new BuildingStackViewModel[numDirections];
			for (var i = 0; i < numDirections; ++i)
			{
				var bs = new BuildingStackViewModel()
				{
					Direction = (CardinalDirection)i
				};

				var cumulativeOffset = 0;
				var stackIndex = 0;

				// Shadows render first (below) the base layers, at the same base position.
				if (shadowLayer != null && i < shadowLayer.Count)
				{
					bs.Layers.Add(CreateLayerViewModel(shadowLayer[i], cumulativeOffset, stackIndex++));
				}

				foreach (var variationItem in variation)
				{
					var layer = GetGroupAt(layers, variationItem);
					if (layer == null || i >= layer.Count)
					{
						continue;
					}

					bs.Layers.Add(CreateLayerViewModel(layer[i], cumulativeOffset, stackIndex++));

					// this shouldn't be necessary to check, but some objects are fully invalid, eg USFIFACT, so without this
					// check the editor will crash but we'd instead prefer to show the invalid object to allow fixing it
					if (variationItem < buildingHeights.Count)
					{
						cumulativeOffset += buildingHeights[variationItem];
					}
				}

				directionStacks[i] = bs;
			}

			// Display directions clockwise from north so the 2x2 grid reads N E / S W.
			foreach (var direction in DisplayDirectionOrder)
			{
				bv.Directions.Add(directionStacks[direction]);
			}

			BuildingVariationViewModels.Add(bv);
		}

		ApplyLayout();
		ResetView();

		static List<GraphicsElement>? GetGroupAt(List<List<GraphicsElement>> groups, int index)
			=> index >= 0 && index < groups.Count ? groups[index] : null;

		BuildingLayerViewModel CreateLayerViewModel(GraphicsElement element, int cumulativeOffset, int stackIndex)
			=> new()
			{
				SourceX = element.XOffset,
				SourceY = element.YOffset - cumulativeOffset,
				StackIndex = stackIndex,
				DisplayedImage = element.ToAvaloniaBitmap(PaletteMapLoader.Current),
				XOffset = 0,
				YOffset = 0,
			};
	}

	/// <summary>
	/// Recomputes the shared content canvas bounds and places every sprite relative to its origin.
	/// The canvas is symmetric around the building origin so the stack stays centred as layers are
	/// spaced out and the shared viewport transform has a stable centre.
	/// </summary>
	void ApplyLayout()
	{
		var allLayers = BuildingVariationViewModels
			.SelectMany(v => v.Directions)
			.SelectMany(d => d.Layers)
			.ToList();

		if (allLayers.Count == 0)
		{
			return;
		}

		var spacing = VerticalLayerSpacing;
		var maxAbsX = 0.0;
		var maxAbsY = 0.0;

		foreach (var layer in allLayers)
		{
			layer.YOffset = -layer.StackIndex * spacing;

			var left = layer.SourceX;
			var right = left + layer.Width;
			maxAbsX = Math.Max(maxAbsX, Math.Max(Math.Abs(left), Math.Abs(right)));

			var top = layer.SourceY + layer.YOffset;
			var bottom = top + layer.Height;
			maxAbsY = Math.Max(maxAbsY, Math.Max(Math.Abs(top), Math.Abs(bottom)));
		}

		MaxWidth = Math.Max(1, (int)Math.Ceiling((maxAbsX * 2) + (ContentPadding * 2)));
		MaxHeight = Math.Max(1, (int)Math.Ceiling((maxAbsY * 2) + (ContentPadding * 2)));

		var originX = MaxWidth / 2.0;
		var originY = MaxHeight / 2.0;

		foreach (var layer in allLayers)
		{
			layer.XBase = layer.SourceX + originX;
			layer.YBase = layer.SourceY + originY;
		}
	}

	public void ZoomBy(double factor, double anchorFromCenterX = 0, double anchorFromCenterY = 0)
	{
		if (factor <= 0 || double.IsNaN(factor) || double.IsInfinity(factor))
		{
			return;
		}

		var newZoom = Math.Clamp(Zoom * factor, MinZoom, MaxZoom);
		if (Math.Abs(newZoom - Zoom) < 1e-9)
		{
			return;
		}

		var ratio = newZoom / Zoom;
		PanX = anchorFromCenterX - ((anchorFromCenterX - PanX) * ratio);
		PanY = anchorFromCenterY - ((anchorFromCenterY - PanY) * ratio);
		Zoom = newZoom;
	}

	public void PanBy(double deltaX, double deltaY)
	{
		PanX += deltaX;
		PanY += deltaY;
	}

	public void ResetView()
	{
		Zoom = 1.0;
		PanX = 0;
		PanY = 0;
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

