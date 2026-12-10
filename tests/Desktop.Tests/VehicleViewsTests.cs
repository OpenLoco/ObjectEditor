using Avalonia.Controls;
using Avalonia.Headless.NUnit;
using Avalonia.VisualTree;
using Definitions.ObjectModels.Objects.Cargo;
using Definitions.ObjectModels.Objects.Vehicle;
using Gui.ViewModels.Loco.Objects.Vehicle;
using Gui.Views;
using NUnit.Framework;

namespace Tests;

/// <summary>
/// Instantiates each of the vehicle editor views against a real view model. This catches XAML and
/// compiled-binding errors that only surface when a view is actually built, which a plain compile of the
/// view model classes would not.
/// </summary>
[TestFixture]
public class VehicleViewsTests
{
	static VehicleObject MakeVehicle()
		=> new()
		{
			MaxCargo = [4, 0],
			CompatibleCargoCategories = [[CargoCategory.Coal], []],
			CargoTypeSpriteOffsets = new() { [CargoCategory.Coal] = 1 },
			CarComponents = [new VehicleObjectCar()],
			BodySprites = [new BodySprite()],
			BogieSprites = [new BogieSprite()],
			ParticleEmitters = [new EmitterAnimation()],
		};

	[AvaloniaTest]
	public void VehicleComponentsView_Builds()
	{
		using var viewModel = new VehicleComponentsViewModel(MakeVehicle());
		var view = new VehicleComponentsView { DataContext = viewModel };

		Assert.That(view.DataContext, Is.SameAs(viewModel));
	}

	[AvaloniaTest]
	public void VehicleCargoView_Builds()
	{
		using var viewModel = new VehicleCargoViewModel(MakeVehicle());
		var view = new VehicleCargoView { DataContext = viewModel };

		Assert.That(view.DataContext, Is.SameAs(viewModel));
	}

	[AvaloniaTest]
	public void VehicleDependenciesView_Builds()
	{
		using var viewModel = new VehicleDependenciesViewModel(MakeVehicle());
		var view = new VehicleDependenciesView { DataContext = viewModel };

		Assert.That(view.DataContext, Is.SameAs(viewModel));
	}

	[AvaloniaTest]
	public void VehicleSoundsView_Builds()
	{
		using var viewModel = new VehicleSoundsViewModel(MakeVehicle());
		var view = new VehicleSoundsView { DataContext = viewModel };

		Assert.That(view.DataContext, Is.SameAs(viewModel));
	}

	[AvaloniaTest]
	public void VehicleView2_Builds()
	{
		using var viewModel = new VehicleViewModel2(MakeVehicle());
		var view = new VehicleView2 { DataContext = viewModel };

		Assert.That(view.DataContext, Is.SameAs(viewModel));
	}

	[AvaloniaTest]
	public void VehicleViews_RenderTheirContent()
	{
		using var viewModel = new VehicleComponentsViewModel(MakeVehicle());
		var view = new VehicleComponentsView { DataContext = viewModel };

		var window = new Window { Content = view, Width = 900, Height = 600 };
		window.Show();

		Assert.That(view.GetVisualDescendants().OfType<TextBlock>().Any(), Is.True);
	}
}
