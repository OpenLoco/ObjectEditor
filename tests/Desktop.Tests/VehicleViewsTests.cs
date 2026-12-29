using Avalonia.Controls;
using Avalonia.Headless.NUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Definitions.ObjectModels.Objects.Cargo;
using Definitions.ObjectModels.Objects.Vehicle;
using Definitions.ObjectModels.Types;
using Gui.ViewModels;
using Gui.ViewModels.Loco.Objects.Vehicle;
using Gui.Views;
using NUnit.Framework;

namespace Tests;

/// <summary>
/// Instantiates and renders each of the vehicle editor views against a real view model. This catches
/// XAML and compiled-binding errors that only surface when a view is actually built and bound, which a
/// plain compile of the view model classes would not.
/// </summary>
[TestFixture]
public class VehicleViewsTests
{
	static VehicleObject MakeVehicle()
		=> new()
		{
			CargoSlots = [new VehicleCargoSlot { MaxCargo = 4, Categories = [CargoCategory.Coal] }],
			CargoTypeSpriteOffsets = new() { [CargoCategory.Coal] = 1 },
			CarComponents = [new VehicleObjectCar()],
			BodySprites = [new BodySprite()],
			BogieSprites = [new BogieSprite()],
			ParticleEmitters = [new EmitterAnimation()],
		};

	static ObjectModelHeader MakeHeader(string name, ObjectType type)
		=> new(name, type, ObjectSource.Custom, 0);

	static Window ShowView(Control view, double width = 900, double height = 700)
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

	static void AssertRenders(Control view)
	{
		var window = ShowView(view);
		Assert.That(view.GetVisualDescendants().OfType<TextBlock>().Any(), Is.True);
	}

	[AvaloniaTest]
	public void VehicleComponentsView_BuildsAndRenders()
	{
		using var viewModel = new VehicleComponentsViewModel(MakeVehicle());
		var view = new VehicleComponentsView { DataContext = viewModel };

		Assert.That(view.DataContext, Is.SameAs(viewModel));
		AssertRenders(view);
	}

	[AvaloniaTest]
	public void VehicleCargoView_BuildsAndRenders()
	{
		using var viewModel = new VehicleCargoViewModel(MakeVehicle());
		var view = new VehicleCargoView { DataContext = viewModel };

		Assert.That(view.DataContext, Is.SameAs(viewModel));
		AssertRenders(view);
	}

	[AvaloniaTest]
	public void VehicleCargoView_BindsMaxCargo()
	{
		var model = MakeVehicle();
		using var viewModel = new VehicleCargoViewModel(model);
		var view = new VehicleCargoView { DataContext = viewModel };

		var window = ShowView(view);
		var input = view.GetVisualDescendants().OfType<NumericUpDown>().First();
		input.Value = 9;
		Dispatcher.UIThread.RunJobs();

		Assert.That(model.CargoSlots[0].MaxCargo, Is.EqualTo(9));
	}

	[AvaloniaTest]
	public void VehicleDependenciesView_BuildsAndRenders()
	{
		using var viewModel = new VehicleDependenciesViewModel(MakeVehicle());
		var view = new VehicleDependenciesView { DataContext = viewModel };

		Assert.That(view.DataContext, Is.SameAs(viewModel));
		AssertRenders(view);
	}

	[AvaloniaTest]
	public void VehicleDependenciesView_ProvidesManualReferenceEditing()
	{
		var model = MakeVehicle();
		using var viewModel = new VehicleDependenciesViewModel(model);
		viewModel.CompatibleVehicles.Add(new VehicleReferenceViewModel(MakeHeader("TRAIN1", ObjectType.Vehicle)));
		var view = new VehicleDependenciesView { DataContext = viewModel };

		var window = ShowView(view);
		Assert.That(view.GetVisualDescendants().OfType<ObjectReferenceView>().Count(), Is.GreaterThanOrEqualTo(2));

		viewModel.RoadOrTrackTypeEditor.IsManualEditorVisible = true;
		viewModel.CompatibleVehicles[0].Editor.IsManualEditorVisible = true;
		Dispatcher.UIThread.RunJobs();

		Assert.That(view.GetVisualDescendants().OfType<ObjectModelHeaderView>().Count(), Is.GreaterThanOrEqualTo(2));
	}

	[AvaloniaTest]
	public void VehicleDependenciesView_BindsAnyRoadCheckBox()
	{
		var model = MakeVehicle();
		using var viewModel = new VehicleDependenciesViewModel(model);
		var view = new VehicleDependenciesView { DataContext = viewModel };

		var window = ShowView(view);
		var check = view.GetVisualDescendants().OfType<CheckBox>().First();
		check.IsChecked = true;
		Dispatcher.UIThread.RunJobs();

		using (Assert.EnterMultipleScope())
		{
			Assert.That(model.Flags.HasFlag(VehicleObjectFlags.AnyRoadType), Is.True);
			Assert.That(viewModel.RoadOrTrackType, Is.Not.Null);
		}
	}

	[AvaloniaTest]
	public void VehicleSoundsView_BuildsAndRenders()
	{
		using var viewModel = new VehicleSoundsViewModel(MakeVehicle());
		var view = new VehicleSoundsView { DataContext = viewModel };

		Assert.That(view.DataContext, Is.SameAs(viewModel));
		AssertRenders(view);
	}

	[AvaloniaTest]
	public void VehicleSoundsView_ReferencesSupportManualEditing()
	{
		var model = MakeVehicle();
		model.DrivingSoundType = DrivingSoundType.Friction;
		model.DrivingSound = MakeHeader("DRIVE1", ObjectType.Sound);
		model.StartSounds = [MakeHeader("HORN1", ObjectType.Sound)];
		using var viewModel = new VehicleSoundsViewModel(model);
		var view = new VehicleSoundsView { DataContext = viewModel };

		var window = ShowView(view);
		Assert.That(view.GetVisualDescendants().OfType<ObjectReferenceView>().Any(), Is.True);

		viewModel.DrivingSoundEditor.IsManualEditorVisible = true;
		viewModel.StartSounds[0].Editor.IsManualEditorVisible = true;
		Dispatcher.UIThread.RunJobs();

		Assert.That(view.GetVisualDescendants().OfType<ObjectModelHeaderView>().Count(), Is.GreaterThanOrEqualTo(2));
	}

	[AvaloniaTest]
	public void VehicleSoundsView_BindsDrivingSoundType()
	{
		var model = MakeVehicle();
		using var viewModel = new VehicleSoundsViewModel(model);
		var view = new VehicleSoundsView { DataContext = viewModel };

		var window = ShowView(view);
		var combo = view.GetVisualDescendants().OfType<ComboBox>().First();
		combo.SelectedItem = DrivingSoundType.SimpleMotor;
		Dispatcher.UIThread.RunJobs();

		using (Assert.EnterMultipleScope())
		{
			Assert.That(model.DrivingSoundType, Is.EqualTo(DrivingSoundType.SimpleMotor));
			Assert.That(viewModel.IsSimpleMotorSound, Is.True);
		}
	}

	[AvaloniaTest]
	public void VehicleView_BuildsAndRenders()
	{
		using var viewModel = new VehicleViewModel(MakeVehicle());
		var view = new VehicleView { DataContext = viewModel };

		Assert.That(view.DataContext, Is.SameAs(viewModel));
		AssertRenders(view);
	}

	[AvaloniaTest]
	public void VehicleComponentsView_AddCarComponentCommand_UpdatesRenderedRows()
	{
		var model = MakeVehicle();
		using var viewModel = new VehicleComponentsViewModel(model);
		var view = new VehicleComponentsView { DataContext = viewModel };

		var window = ShowView(view);
		Assert.That(view.GetVisualDescendants().OfType<VehicleObjectCarView>().Count(), Is.EqualTo(1));

		viewModel.AddCarComponentCommand.Execute().Subscribe();
		Dispatcher.UIThread.RunJobs();

		Assert.That(view.GetVisualDescendants().OfType<VehicleObjectCarView>().Count(), Is.EqualTo(2));
	}

	[AvaloniaTest]
	public void VehicleDependenciesView_AddingCompatibleVehicle_UpdatesRenderedRows()
	{
		var model = MakeVehicle();
		using var viewModel = new VehicleDependenciesViewModel(model);
		var view = new VehicleDependenciesView { DataContext = viewModel };

		var window = ShowView(view);

		viewModel.CompatibleVehicles.Add(new VehicleReferenceViewModel(MakeHeader("TRAIN1", ObjectType.Vehicle)));
		Dispatcher.UIThread.RunJobs();

		Assert.That(view.GetVisualDescendants().OfType<TextBlock>().Any(x => x.Text == "TRAIN1"), Is.True);
	}

	[AvaloniaTest]
	public void VehicleSoundsView_AddParticleEmitterCommand_UpdatesRenderedRows()
	{
		var model = MakeVehicle();
		using var viewModel = new VehicleSoundsViewModel(model);
		var view = new VehicleSoundsView { DataContext = viewModel };

		var window = ShowView(view);
		Assert.That(view.GetVisualDescendants().OfType<VehicleEmitterAnimationView>().Count(), Is.EqualTo(1));

		viewModel.AddParticleEmitterCommand.Execute().Subscribe();
		Dispatcher.UIThread.RunJobs();

		Assert.That(view.GetVisualDescendants().OfType<VehicleEmitterAnimationView>().Count(), Is.EqualTo(2));
	}

	[AvaloniaTest]
	public void VehicleObjectCarView_BuildsAndBinds()
	{
		var model = new VehicleObjectCar();
		var viewModel = new VehicleObjectCarViewModel(model);
		var view = new VehicleObjectCarView { DataContext = viewModel };

		var window = ShowView(view, 700, 200);
		var inputs = view.GetVisualDescendants().OfType<NumericUpDown>().ToList();
		Assert.That(inputs, Has.Count.EqualTo(6));

		inputs[0].Value = 12;
		inputs[1].Value = 34;
		Dispatcher.UIThread.RunJobs();

		using (Assert.EnterMultipleScope())
		{
			Assert.That(model.FrontBogiePosition, Is.EqualTo(12));
			Assert.That(model.BackBogiePosition, Is.EqualTo(34));
		}
	}

	[AvaloniaTest]
	public void VehicleBodySpriteView_BuildsAndBinds()
	{
		var model = new BodySprite();
		var viewModel = new VehicleBodySpriteViewModel(model);
		var view = new VehicleBodySpriteView { DataContext = viewModel };

		var window = ShowView(view, 700, 400);
		var inputs = view.GetVisualDescendants().OfType<NumericUpDown>().ToList();
		var checks = view.GetVisualDescendants().OfType<CheckBox>().ToList();
		Assert.That(inputs, Has.Count.EqualTo(7));
		Assert.That(checks, Has.Count.EqualTo(7));

		inputs[0].Value = 16;
		checks[0].IsChecked = true;
		checks[1].IsChecked = true;
		Dispatcher.UIThread.RunJobs();

		using (Assert.EnterMultipleScope())
		{
			Assert.That(model.NumFlatRotationFrames, Is.EqualTo(16));
			Assert.That(model.Flags.HasFlag(BodySpriteFlags.HasSprites), Is.True);
			Assert.That(model.Flags.HasFlag(BodySpriteFlags.RotationalSymmetry), Is.True);
		}
	}

	[AvaloniaTest]
	public void VehicleBogieSpriteView_BuildsAndBinds()
	{
		var model = new BogieSprite();
		var viewModel = new VehicleBogieSpriteViewModel(model);
		var view = new VehicleBogieSpriteView { DataContext = viewModel };

		var window = ShowView(view, 700, 300);
		var inputs = view.GetVisualDescendants().OfType<NumericUpDown>().ToList();
		var checks = view.GetVisualDescendants().OfType<CheckBox>().ToList();
		Assert.That(inputs, Has.Count.EqualTo(4));
		Assert.That(checks, Has.Count.EqualTo(5));

		inputs[0].Value = 2;
		checks[0].IsChecked = true;
		Dispatcher.UIThread.RunJobs();

		using (Assert.EnterMultipleScope())
		{
			Assert.That(model.NumAnimationFrames, Is.EqualTo(2));
			Assert.That(model.Flags.HasFlag(BogieSpriteFlags.HasSprites), Is.True);
		}
	}

	[AvaloniaTest]
	public void VehicleEmitterAnimationView_BuildsAndBinds()
	{
		var model = new EmitterAnimation();
		var viewModel = new VehicleEmitterAnimationViewModel(model);
		var view = new VehicleEmitterAnimationView { DataContext = viewModel };

		var window = ShowView(view, 700, 250);
		var combo = view.GetVisualDescendants().OfType<ComboBox>().Single();
		var input = view.GetVisualDescendants().OfType<NumericUpDown>().Single();

		combo.SelectedItem = EmitterAnimationType.SteamPuff1;
		input.Value = 3;
		Dispatcher.UIThread.RunJobs();

		using (Assert.EnterMultipleScope())
		{
			Assert.That(model.Type, Is.EqualTo(EmitterAnimationType.SteamPuff1));
			Assert.That(model.EmitterVerticalPos, Is.EqualTo(3));
		}
	}

	[AvaloniaTest]
	public void VehicleSoundObjectView_BuildsAndBinds()
	{
		var viewModel = new VehicleFrictionSoundViewModel(new FrictionSound());
		var view = new VehicleSoundObjectView { DataContext = viewModel };

		var window = ShowView(view, 600, 60);

		viewModel.SoundObject = new SoundReferenceViewModel(MakeHeader("SND1", ObjectType.Sound));
		Dispatcher.UIThread.RunJobs();

		Assert.That(view.GetVisualDescendants().OfType<TextBlock>().Any(x => x.Text == "SND1"), Is.True);
	}

	[AvaloniaTest]
	public void VehicleFrictionSoundView_BuildsAndBinds()
	{
		var model = new FrictionSound();
		var viewModel = new VehicleFrictionSoundViewModel(model);
		var view = new VehicleFrictionSoundView { DataContext = viewModel };

		var window = ShowView(view, 700, 300);
		var inputs = view.GetVisualDescendants().OfType<NumericUpDown>().ToList();
		Assert.That(inputs, Has.Count.EqualTo(6));

		inputs[0].Value = -25;
		inputs[1].Value = 7;
		Dispatcher.UIThread.RunJobs();

		using (Assert.EnterMultipleScope())
		{
			Assert.That(model.MinSpeed, Is.EqualTo(-25));
			Assert.That(model.SpeedFreqFactor, Is.EqualTo(7));
		}
	}

	[AvaloniaTest]
	public void VehicleSimpleMotorSoundView_BuildsAndBinds()
	{
		var model = new SimpleMotorSound();
		var viewModel = new VehicleSimpleMotorSoundViewModel(model);
		var view = new VehicleSimpleMotorSoundView { DataContext = viewModel };

		var window = ShowView(view, 700, 400);
		var inputs = view.GetVisualDescendants().OfType<NumericUpDown>().ToList();
		Assert.That(inputs, Has.Count.EqualTo(11));

		inputs[0].Value = 100;
		Dispatcher.UIThread.RunJobs();

		Assert.That(model.IdleFrequency, Is.EqualTo(100));
	}

	[AvaloniaTest]
	public void VehicleGearboxMotorSoundView_BuildsAndBinds()
	{
		var model = new GearboxMotorSound();
		var viewModel = new VehicleGearboxMotorSoundViewModel(model);
		var view = new VehicleGearboxMotorSoundView { DataContext = viewModel };

		var window = ShowView(view, 700, 600);
		var inputs = view.GetVisualDescendants().OfType<NumericUpDown>().ToList();
		Assert.That(inputs, Has.Count.EqualTo(16));

		inputs[0].Value = 100;
		Dispatcher.UIThread.RunJobs();

		Assert.That(model.IdleFrequency, Is.EqualTo(100));
	}
}
