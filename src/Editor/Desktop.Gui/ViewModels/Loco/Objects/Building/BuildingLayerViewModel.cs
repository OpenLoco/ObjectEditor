using Avalonia.Media.Imaging;
using ReactiveUI;
using ReactiveUI.Fody.Helpers;
using System.ComponentModel;
using System.Reactive.Linq;

using System.Diagnostics.CodeAnalysis;

namespace Gui.ViewModels.Loco.Objects.Building;

[TypeConverter(typeof(ExpandableObjectConverter))]
[UnconditionalSuppressMessage("Trimming", "IL2026", Justification = TrimmingJustifications.ReactiveUi)]
public class BuildingLayerViewModel : ReactiveObject
{
	readonly ObservableAsPropertyHelper<double> x;
	readonly ObservableAsPropertyHelper<double> y;

	[Reactive] public Bitmap? DisplayedImage { get; set; }

	public double Width => DisplayedImage?.Size.Width ?? 0;
	public double Height => DisplayedImage?.Size.Height ?? 0;

	/// <summary>Sprite offset relative to the building origin, before the content canvas origin is applied.</summary>
	public double SourceX { get; init; }

	/// <summary>Sprite offset relative to the building origin, before the content canvas origin is applied.</summary>
	public double SourceY { get; init; }

	/// <summary>Position of this layer in its direction stack, used to apply the vertical layer spacing.</summary>
	public int StackIndex { get; init; }

	public double X => x.Value;
	public double Y => y.Value;

	[Reactive] public double XBase { get; set; }
	[Reactive] public double YBase { get; set; }

	[Reactive] public double XOffset { get; set; }
	[Reactive] public double YOffset { get; set; }

	public BuildingLayerViewModel()
	{
		x = this.WhenAnyValue(o => o.XBase, o => o.XOffset, (xBase, xOffset) => xBase + xOffset)
			.ToProperty(this, o => o.X);
		y = this.WhenAnyValue(o => o.YBase, o => o.YOffset, (yBase, yOffset) => yBase + yOffset)
			.ToProperty(this, o => o.Y);
	}
}

