using Dat.Loaders;
using Definitions.ObjectModels.Objects.Cargo;
using Definitions.ObjectModels.Objects.Vehicle;
using Definitions.ObjectModels.Types;
using Gui.ViewModels;
using Gui.ViewModels.Loco.Objects.Vehicle;
using NUnit.Framework;
using System.Reactive.Linq;

namespace Tests;

[TestFixture]
public class VehicleViewModelTests
{
	static ObjectModelHeader MakeHeader(string name, ObjectType type, uint checksum = 0)
		=> new(name, type, ObjectSource.Custom, checksum);

	static VehicleObject MakeVehicle()
		=> new()
		{
			MaxCargo = [0, 0],
			CompatibleCargoCategories = [[], []],
			CargoTypeSpriteOffsets = [],
		};

	[Test]
	public void Components_AddingACarComponent_WritesItToTheModel()
	{
		var model = MakeVehicle();
		using var viewModel = new VehicleComponentsViewModel(model);

		viewModel.AddCarComponentCommand.Execute().Subscribe();

		using (Assert.EnterMultipleScope())
		{
			Assert.That(viewModel.CarComponents, Has.Count.EqualTo(1));
			Assert.That(model.CarComponents, Has.Count.EqualTo(1));
		}
	}

	[Test]
	public void Components_RemovingABodySprite_WritesItToTheModel()
	{
		var model = MakeVehicle();
		model.BodySprites = [new BodySprite(), new BodySprite()];
		using var viewModel = new VehicleComponentsViewModel(model);

		viewModel.RemoveBodySpriteCommand.Execute(viewModel.BodySprites[0]).Subscribe();

		using (Assert.EnterMultipleScope())
		{
			Assert.That(viewModel.BodySprites, Has.Count.EqualTo(1));
			Assert.That(model.BodySprites, Has.Count.EqualTo(1));
		}
	}

	[Test]
	public void Components_NumCarComponents_IsWrittenToTheModel()
	{
		var model = MakeVehicle();
		using var viewModel = new VehicleComponentsViewModel(model);

		viewModel.NumCarComponents = 3;

		Assert.That(model.NumCarComponents, Is.EqualTo(3));
	}

	[Test]
	public void Cargo_AddingACategory_CreatesTheMatchingSpriteOffset()
	{
		var model = MakeVehicle();
		using var viewModel = new VehicleCargoViewModel(model);

		viewModel.CargoSlot1.MaxCargo = 4;
		viewModel.CargoSlot1.AddCategoryCommand.Execute().Subscribe();

		using (Assert.EnterMultipleScope())
		{
			Assert.That(model.MaxCargo[0], Is.EqualTo(4));
			Assert.That(model.CompatibleCargoCategories[0], Has.Count.EqualTo(1));
			Assert.That(model.CargoTypeSpriteOffsets, Has.Count.EqualTo(1));
			Assert.That(model.CargoTypeSpriteOffsets.ContainsKey(model.CompatibleCargoCategories[0][0]), Is.True);
		}
	}

	[Test]
	public void Cargo_RemovingACategory_RemovesItsSpriteOffset()
	{
		var model = MakeVehicle();
		model.MaxCargo = [4, 0];
		model.CompatibleCargoCategories = [[CargoCategory.Coal], []];
		model.CargoTypeSpriteOffsets = new() { [CargoCategory.Coal] = 7 };
		using var viewModel = new VehicleCargoViewModel(model);

		viewModel.CargoSlot1.SelectedCategory = viewModel.CargoSlot1.Categories[0];
		viewModel.CargoSlot1.RemoveCategoryCommand.Execute().Subscribe();

		using (Assert.EnterMultipleScope())
		{
			Assert.That(model.CompatibleCargoCategories[0], Is.Empty);
			Assert.That(model.CargoTypeSpriteOffsets, Is.Empty);
		}
	}

	[Test]
	public void Cargo_NumSimultaneousCargoTypes_CountsTheSlotsInUse()
	{
		var model = MakeVehicle();
		using var viewModel = new VehicleCargoViewModel(model);

		Assert.That(viewModel.NumSimultaneousCargoTypes, Is.Zero);

		viewModel.CargoSlot1.MaxCargo = 1;
		Assert.That(model.NumSimultaneousCargoTypes, Is.EqualTo(1));

		viewModel.CargoSlot2.MaxCargo = 2;
		Assert.That(model.NumSimultaneousCargoTypes, Is.EqualTo(2));
	}

	[Test]
	public void Cargo_OffsetChange_IsWrittenToTheModel()
	{
		var model = MakeVehicle();
		model.MaxCargo = [4, 0];
		model.CompatibleCargoCategories = [[CargoCategory.Goods], []];
		model.CargoTypeSpriteOffsets = new() { [CargoCategory.Goods] = 0 };
		using var viewModel = new VehicleCargoViewModel(model);

		viewModel.CargoSlot1.Categories[0].Offset = 9;

		Assert.That(model.CargoTypeSpriteOffsets[CargoCategory.Goods], Is.EqualTo(9));
	}

	[Test]
	public void Dependencies_AnyRoadOrTrackType_TogglesTheFlagAndCreatesAReference()
	{
		var model = MakeVehicle();
		using var viewModel = new VehicleDependenciesViewModel(model);

		viewModel.AnyRoadOrTrackType = true;

		using (Assert.EnterMultipleScope())
		{
			Assert.That(model.Flags.HasFlag(VehicleObjectFlags.AnyRoadType), Is.True);
			Assert.That(viewModel.RoadOrTrackType, Is.Not.Null);
			Assert.That(viewModel.RoadOrTrackType!.ObjectType, Is.EqualTo(ObjectType.Road));
		}
	}

	[Test]
	public void Dependencies_HasRackRail_TogglesTheFlagAndCreatesAReference()
	{
		var model = MakeVehicle();
		using var viewModel = new VehicleDependenciesViewModel(model);

		viewModel.HasRackRail = true;

		using (Assert.EnterMultipleScope())
		{
			Assert.That(model.Flags.HasFlag(VehicleObjectFlags.RackRail), Is.True);
			Assert.That(viewModel.RackRail, Is.Not.Null);
		}
	}

	[Test]
	public void Dependencies_AddingACompatibleVehicle_WritesItToTheModel()
	{
		var model = MakeVehicle();
		using var viewModel = new VehicleDependenciesViewModel(model);

		viewModel.CompatibleVehicles.Add(new VehicleReferenceViewModel(MakeHeader("TRAIN1", ObjectType.Vehicle)));

		using (Assert.EnterMultipleScope())
		{
			Assert.That(model.CompatibleVehicles, Has.Count.EqualTo(1));
			Assert.That(model.CompatibleVehicles[0].Name, Is.EqualTo("TRAIN1"));
		}
	}

	[Test]
	public void Sounds_AllThreeSoundStructuresExistAfterConstruction()
	{
		var model = MakeVehicle();
		using var viewModel = new VehicleSoundsViewModel(model);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(model.FrictionSound, Is.SameAs(viewModel.FrictionSound.Model));
			Assert.That(model.SimpleMotorSound, Is.SameAs(viewModel.SimpleMotorSound.Model));
			Assert.That(model.GearboxMotorSound, Is.SameAs(viewModel.GearboxMotorSound.Model));
		}
	}

	[Test]
	public void Sounds_ActiveDrivingSound_FollowsTheDrivingSoundType()
	{
		var model = MakeVehicle();
		using var viewModel = new VehicleSoundsViewModel(model);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(viewModel.IsFrictionSound, Is.False);
			Assert.That(viewModel.IsSimpleMotorSound, Is.False);
			Assert.That(viewModel.IsGearboxMotorSound, Is.False);
		}

		viewModel.DrivingSoundType = DrivingSoundType.SimpleMotor;
		using (Assert.EnterMultipleScope())
		{
			Assert.That(viewModel.IsSimpleMotorSound, Is.True);
			Assert.That(viewModel.IsFrictionSound, Is.False);
		}

		viewModel.DrivingSoundType = DrivingSoundType.GearboxMotor;
		using (Assert.EnterMultipleScope())
		{
			Assert.That(viewModel.IsGearboxMotorSound, Is.True);
			Assert.That(viewModel.IsSimpleMotorSound, Is.False);
		}
	}

	[Test]
	public void Sounds_AddingAStartSound_WritesItToTheModel()
	{
		var model = MakeVehicle();
		using var viewModel = new VehicleSoundsViewModel(model);

		viewModel.StartSounds.Add(new SoundReferenceViewModel(MakeHeader("HORN1", ObjectType.Sound)));

		using (Assert.EnterMultipleScope())
		{
			Assert.That(model.StartSounds, Has.Count.EqualTo(1));
			Assert.That(model.StartSounds[0].Name, Is.EqualTo("HORN1"));
		}
	}

	[Test]
	public void Sounds_AddingAParticleEmitter_WritesItToTheModel()
	{
		var model = MakeVehicle();
		using var viewModel = new VehicleSoundsViewModel(model);

		viewModel.AddParticleEmitterCommand.Execute().Subscribe();

		using (Assert.EnterMultipleScope())
		{
			Assert.That(viewModel.ParticleEmitters, Has.Count.EqualTo(1));
			Assert.That(model.ParticleEmitters, Has.Count.EqualTo(1));
		}
	}

	[Test]
	public void VehicleViewModel_SynchronizeToModel_WritesEverySubViewModelBack()
	{
		var model = MakeVehicle();
		using var viewModel = new VehicleViewModel(model);

		viewModel.Components.AddBogieSpriteCommand.Execute().Subscribe();
		viewModel.Cargo.CargoSlot1.MaxCargo = 3;
		viewModel.Dependencies.CompatibleVehicles.Add(new VehicleReferenceViewModel(MakeHeader("TRAIN1", ObjectType.Vehicle)));
		viewModel.Sounds.StartSounds.Add(new SoundReferenceViewModel(MakeHeader("HORN1", ObjectType.Sound)));

		viewModel.SynchronizeToModel();

		using (Assert.EnterMultipleScope())
		{
			Assert.That(model.BogieSprites, Has.Count.EqualTo(1));
			Assert.That(model.MaxCargo[0], Is.EqualTo(3));
			Assert.That(model.CompatibleVehicles, Has.Count.EqualTo(1));
			Assert.That(model.StartSounds, Has.Count.EqualTo(1));
		}
	}

	[Test]
	public void VehicleViewModel_ExposesTheFourSubViewModels()
	{
		var model = MakeVehicle();
		using var viewModel = new VehicleViewModel(model);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(viewModel.Components, Is.Not.Null);
			Assert.That(viewModel.Cargo, Is.Not.Null);
			Assert.That(viewModel.Dependencies, Is.Not.Null);
			Assert.That(viewModel.Sounds, Is.Not.Null);
		}
	}

	[Test]
	public void FindViewModelType_ReturnsTheVehicleViewModel()
	{
		var vmType = ObjectEditorViewModel.FindViewModelType(typeof(VehicleObject));

		Assert.That(vmType, Is.EqualTo(typeof(VehicleViewModel)));
	}

	[Test]
	public void FindViewModelType_ReturnsTheBuildingViewModel()
	{
		var vmType = ObjectEditorViewModel.FindViewModelType(typeof(Definitions.ObjectModels.Objects.Building.BuildingObject));

		Assert.That(vmType, Is.EqualTo(typeof(Gui.ViewModels.Loco.Objects.Building.BuildingViewModel)));
	}

	[Test]
	public void Components_AddCarComponent_StopsAtTheLimit()
	{
		var model = MakeVehicle();
		using var viewModel = new VehicleComponentsViewModel(model);

		// Invoke the command more times than the limit allows; the list must not grow past it.
		for (var i = 0; i < VehicleObjectLoader.Constants.MaxCarComponents + 3; ++i)
		{
			viewModel.AddCarComponentCommand.Execute().Subscribe();
		}

		using (Assert.EnterMultipleScope())
		{
			Assert.That(viewModel.CarComponents, Has.Count.EqualTo(VehicleObjectLoader.Constants.MaxCarComponents));
			Assert.That(model.CarComponents, Has.Count.EqualTo(VehicleObjectLoader.Constants.MaxCarComponents));
		}
	}

	[Test]
	public void Components_AddBodySprite_StopsAtTheLimit()
	{
		var model = MakeVehicle();
		using var viewModel = new VehicleComponentsViewModel(model);

		for (var i = 0; i < VehicleObjectLoader.Constants.MaxBodySprites + 3; ++i)
		{
			viewModel.AddBodySpriteCommand.Execute().Subscribe();
		}

		using (Assert.EnterMultipleScope())
		{
			Assert.That(viewModel.BodySprites, Has.Count.EqualTo(VehicleObjectLoader.Constants.MaxBodySprites));
			Assert.That(model.BodySprites, Has.Count.EqualTo(VehicleObjectLoader.Constants.MaxBodySprites));
		}
	}

	[Test]
	public void Components_AddBogieSprite_StopsAtTheLimit()
	{
		var model = MakeVehicle();
		using var viewModel = new VehicleComponentsViewModel(model);

		for (var i = 0; i < VehicleObjectLoader.Constants.MaxBogieSprites + 3; ++i)
		{
			viewModel.AddBogieSpriteCommand.Execute().Subscribe();
		}

		using (Assert.EnterMultipleScope())
		{
			Assert.That(viewModel.BogieSprites, Has.Count.EqualTo(VehicleObjectLoader.Constants.MaxBogieSprites));
			Assert.That(model.BogieSprites, Has.Count.EqualTo(VehicleObjectLoader.Constants.MaxBogieSprites));
		}
	}

	[Test]
	public void Components_AddBecomesAvailableAgainAfterRemoving()
	{
		var model = MakeVehicle();
		using var viewModel = new VehicleComponentsViewModel(model);

		for (var i = 0; i < VehicleObjectLoader.Constants.MaxCarComponents; ++i)
		{
			viewModel.AddCarComponentCommand.Execute().Subscribe();
		}

		viewModel.RemoveCarComponentCommand.Execute(viewModel.CarComponents[0]).Subscribe();
		viewModel.AddCarComponentCommand.Execute().Subscribe();

		Assert.That(viewModel.CarComponents, Has.Count.EqualTo(VehicleObjectLoader.Constants.MaxCarComponents));
	}

	[Test]
	public void Sounds_AddStartSound_StopsAtTheLimit()
	{
		var model = MakeVehicle();
		using var viewModel = new VehicleSoundsViewModel(model);

		for (var i = 0; i < VehicleObjectLoader.Constants.MaxStartSounds; ++i)
		{
			viewModel.StartSounds.Add(new SoundReferenceViewModel(MakeHeader($"HORN{i}", ObjectType.Sound)));
		}

		// The command is disabled at the limit, so invoking it must not add anything.
		viewModel.AddStartSoundCommand.Execute().Subscribe();

		Assert.That(viewModel.StartSounds, Has.Count.EqualTo(VehicleObjectLoader.Constants.MaxStartSounds));
	}

	[Test]
	public void Sounds_AddCrossingSound_StopsAtTheLimit()
	{
		var model = MakeVehicle();
		using var viewModel = new VehicleSoundsViewModel(model);

		viewModel.CrossingSounds.Add(new SoundReferenceViewModel(MakeHeader("WHISTLE", ObjectType.Sound)));

		viewModel.AddCrossingSoundCommand.Execute().Subscribe();

		Assert.That(viewModel.CrossingSounds, Has.Count.EqualTo(VehicleObjectLoader.Constants.MaxCrossingSounds));
	}

	[Test]
	public void Sounds_AddParticleEmitter_StopsAtTheLimit()
	{
		var model = MakeVehicle();
		using var viewModel = new VehicleSoundsViewModel(model);

		for (var i = 0; i < VehicleObjectLoader.Constants.MaxEmitterAnimations + 3; ++i)
		{
			viewModel.AddParticleEmitterCommand.Execute().Subscribe();
		}

		using (Assert.EnterMultipleScope())
		{
			Assert.That(viewModel.ParticleEmitters, Has.Count.EqualTo(VehicleObjectLoader.Constants.MaxEmitterAnimations));
			Assert.That(model.ParticleEmitters, Has.Count.EqualTo(VehicleObjectLoader.Constants.MaxEmitterAnimations));
		}
	}

	[Test]
	public void Dependencies_AddCompatibleVehicle_StopsAtTheLimit()
	{
		var model = MakeVehicle();
		using var viewModel = new VehicleDependenciesViewModel(model);

		for (var i = 0; i < VehicleObjectLoader.Constants.CompatibleVehicleCount; ++i)
		{
			viewModel.CompatibleVehicles.Add(new VehicleReferenceViewModel(MakeHeader($"TRAIN{i}", ObjectType.Vehicle)));
		}

		viewModel.AddCompatibleVehicleCommand.Execute().Subscribe();

		Assert.That(viewModel.CompatibleVehicles, Has.Count.EqualTo(VehicleObjectLoader.Constants.CompatibleVehicleCount));
	}

	[Test]
	public void Dependencies_AddRequiredTrackExtra_StopsAtTheLimit()
	{
		var model = MakeVehicle();
		using var viewModel = new VehicleDependenciesViewModel(model);

		for (var i = 0; i < VehicleObjectLoader.Constants.RequiredTrackExtrasCount; ++i)
		{
			viewModel.RequiredTrackExtras.Add(new TrackExtraReferenceViewModel(MakeHeader($"EXTRA{i}", ObjectType.TrackExtra)));
		}

		viewModel.AddRequiredTrackExtraCommand.Execute().Subscribe();

		Assert.That(viewModel.RequiredTrackExtras, Has.Count.EqualTo(VehicleObjectLoader.Constants.RequiredTrackExtrasCount));
	}

	[Test]
	public void Cargo_AddCategory_StopsAtTheSharedSpriteOffsetLimit()
	{
		var model = MakeVehicle();
		using var viewModel = new VehicleCargoViewModel(model);

		// The limit is shared by both slots, so fill slot 1 and check slot 2 is blocked too.
		for (var i = 0; i < VehicleObjectLoader.Constants.CargoTypeSpriteOffsetsLength + 3; ++i)
		{
			viewModel.CargoSlot1.AddCategoryCommand.Execute().Subscribe();
		}

		viewModel.CargoSlot2.AddCategoryCommand.Execute().Subscribe();

		using (Assert.EnterMultipleScope())
		{
			Assert.That(viewModel.CargoSlot1.Categories, Has.Count.EqualTo(VehicleObjectLoader.Constants.CargoTypeSpriteOffsetsLength));
			Assert.That(viewModel.CargoSlot2.Categories, Is.Empty);
		}
	}

	[Test]
	public void Cargo_AddCategory_BecomesAvailableAgainAfterRemoving()
	{
		var model = MakeVehicle();
		using var viewModel = new VehicleCargoViewModel(model);

		for (var i = 0; i < VehicleObjectLoader.Constants.CargoTypeSpriteOffsetsLength; ++i)
		{
			viewModel.CargoSlot1.AddCategoryCommand.Execute().Subscribe();
		}

		viewModel.CargoSlot2.AddCategoryCommand.Execute().Subscribe();
		Assert.That(viewModel.CargoSlot2.Categories, Is.Empty);

		viewModel.CargoSlot1.SelectedCategory = viewModel.CargoSlot1.Categories[0];
		viewModel.CargoSlot1.RemoveCategoryCommand.Execute().Subscribe();
		viewModel.CargoSlot2.AddCategoryCommand.Execute().Subscribe();

		Assert.That(viewModel.CargoSlot2.Categories, Has.Count.EqualTo(1));
	}

	[Test]
	public void Components_EditingCarComponentHelper_WritesThroughToTheModel()
	{
		var model = MakeVehicle();
		using var viewModel = new VehicleComponentsViewModel(model);

		viewModel.AddCarComponentCommand.Execute().Subscribe();
		viewModel.CarComponents[0].FrontBogiePosition = 7;
		viewModel.CarComponents[0].BackBogiePosition = 8;
		viewModel.CarComponents[0].BodySpriteIndex = 2;

		using (Assert.EnterMultipleScope())
		{
			Assert.That(model.CarComponents, Has.Count.EqualTo(1));
			Assert.That(model.CarComponents[0].FrontBogiePosition, Is.EqualTo(7));
			Assert.That(model.CarComponents[0].BackBogiePosition, Is.EqualTo(8));
			Assert.That(model.CarComponents[0].BodySpriteIndex, Is.EqualTo(2));
		}

		viewModel.SynchronizeToModel();
		Assert.That(model.CarComponents[0].FrontBogiePosition, Is.EqualTo(7));
	}

	[Test]
	public void Components_EditingBodyAndBogieHelper_WritesThroughToTheModel()
	{
		var model = MakeVehicle();
		using var viewModel = new VehicleComponentsViewModel(model);

		viewModel.AddBodySpriteCommand.Execute().Subscribe();
		viewModel.AddBogieSpriteCommand.Execute().Subscribe();

		viewModel.BodySprites[0].HalfLength = 5;
		viewModel.BodySprites[0].HasSprites = true;
		viewModel.BogieSprites[0].Width = 6;
		viewModel.BogieSprites[0].HasSprites = true;

		using (Assert.EnterMultipleScope())
		{
			Assert.That(model.BodySprites, Has.Count.EqualTo(1));
			Assert.That(model.BodySprites[0].HalfLength, Is.EqualTo(5));
			Assert.That(model.BodySprites[0].Flags, Is.EqualTo(BodySpriteFlags.HasSprites));
			Assert.That(model.BogieSprites, Has.Count.EqualTo(1));
			Assert.That(model.BogieSprites[0].Width, Is.EqualTo(6));
			Assert.That(model.BogieSprites[0].Flags, Is.EqualTo(BogieSpriteFlags.HasSprites));
		}

		viewModel.SynchronizeToModel();
		Assert.That(model.BodySprites[0].HalfLength, Is.EqualTo(5));
	}

	[Test]
	public void Sounds_EditingParticleEmitterHelper_WritesThroughToTheModel()
	{
		var model = MakeVehicle();
		using var viewModel = new VehicleSoundsViewModel(model);

		viewModel.AddParticleEmitterCommand.Execute().Subscribe();
		viewModel.ParticleEmitters[0].Type = EmitterAnimationType.SteamPuff1;
		viewModel.ParticleEmitters[0].EmitterVerticalPos = 4;
		viewModel.ParticleEmitters[0].AnimationObject = new SteamReferenceViewModel(MakeHeader("STEAM1", ObjectType.Steam));

		using (Assert.EnterMultipleScope())
		{
			Assert.That(model.ParticleEmitters, Has.Count.EqualTo(1));
			Assert.That(model.ParticleEmitters[0].Type, Is.EqualTo(EmitterAnimationType.SteamPuff1));
			Assert.That(model.ParticleEmitters[0].EmitterVerticalPos, Is.EqualTo(4));
			Assert.That(model.ParticleEmitters[0].AnimationObject.Name, Is.EqualTo("STEAM1"));
		}

		viewModel.SynchronizeToModel();
		Assert.That(model.ParticleEmitters[0].Type, Is.EqualTo(EmitterAnimationType.SteamPuff1));
	}

	[Test]
	public void Sounds_EditingSoundHelperViews_WritesThroughToTheModel()
	{
		var model = MakeVehicle();
		using var viewModel = new VehicleSoundsViewModel(model);

		viewModel.FrictionSound.BaseFrequency = 120;
		viewModel.SimpleMotorSound.IdleFrequency = 80;
		viewModel.GearboxMotorSound.IdleFrequency = 90;

		viewModel.SynchronizeToModel();

		using (Assert.EnterMultipleScope())
		{
			Assert.That(model.FrictionSound, Is.Not.Null);
			Assert.That(model.FrictionSound!.BaseFrequency, Is.EqualTo(120));
			Assert.That(model.SimpleMotorSound, Is.Not.Null);
			Assert.That(model.SimpleMotorSound!.IdleFrequency, Is.EqualTo(80));
			Assert.That(model.GearboxMotorSound, Is.Not.Null);
			Assert.That(model.GearboxMotorSound!.IdleFrequency, Is.EqualTo(90));
		}
	}

	[Test]
	public void Sounds_StartAndCrossingSounds_ShareACombinedLimit()
	{
		var model = MakeVehicle();
		using var viewModel = new VehicleSoundsViewModel(model);

		viewModel.StartSounds.Add(new SoundReferenceViewModel(MakeHeader("HORN1", ObjectType.Sound)));
		viewModel.StartSounds.Add(new SoundReferenceViewModel(MakeHeader("HORN2", ObjectType.Sound)));
		viewModel.CrossingSounds.Add(new SoundReferenceViewModel(MakeHeader("WHISTLE", ObjectType.Sound)));

		using (Assert.EnterMultipleScope())
		{
			Assert.That(viewModel.AddStartSoundCommand.CanExecute.FirstAsync().Wait(), Is.False);
			Assert.That(viewModel.AddCrossingSoundCommand.CanExecute.FirstAsync().Wait(), Is.False);
			Assert.That(viewModel.TotalSoundsSummary, Does.StartWith("3 of 3"));
		}

		// Even if invoked directly, neither command may take the combined count past three.
		viewModel.AddStartSoundCommand.Execute().Subscribe();
		viewModel.AddCrossingSoundCommand.Execute().Subscribe();

		using (Assert.EnterMultipleScope())
		{
			Assert.That(viewModel.StartSounds, Has.Count.EqualTo(2));
			Assert.That(viewModel.CrossingSounds, Has.Count.EqualTo(1));
			Assert.That(model.StartSounds, Has.Count.EqualTo(2));
			Assert.That(model.CrossingSounds, Has.Count.EqualTo(1));
		}
	}

	[Test]
	public void Sounds_CrossingSounds_AreLimitedToOne()
	{
		var model = MakeVehicle();
		using var viewModel = new VehicleSoundsViewModel(model);

		viewModel.CrossingSounds.Add(new SoundReferenceViewModel(MakeHeader("WHISTLE", ObjectType.Sound)));

		using (Assert.EnterMultipleScope())
		{
			Assert.That(viewModel.AddStartSoundCommand.CanExecute.FirstAsync().Wait(), Is.True);
			Assert.That(viewModel.AddCrossingSoundCommand.CanExecute.FirstAsync().Wait(), Is.False);
		}

		viewModel.AddCrossingSoundCommand.Execute().Subscribe();
		Assert.That(viewModel.CrossingSounds, Has.Count.EqualTo(1));
	}

	[Test]
	public void Cargo_DuplicateCategoryInBothSlots_SharesItsOffset()
	{
		var model = MakeVehicle();
		using var viewModel = new VehicleCargoViewModel(model);

		viewModel.CargoSlot1.AddCategoryCommand.Execute().Subscribe();
		viewModel.CargoSlot2.AddCategoryCommand.Execute().Subscribe();

		var category = viewModel.CargoSlot1.Categories[0].Category;
		Assert.That(viewModel.CargoSlot2.Categories[0].Category, Is.EqualTo(category));

		viewModel.CargoSlot2.Categories[0].Offset = 9;

		using (Assert.EnterMultipleScope())
		{
			Assert.That(viewModel.CargoSlot1.Categories[0].Offset, Is.EqualTo(9));
			Assert.That(viewModel.CargoSlot2.Categories[0].Offset, Is.EqualTo(9));
			Assert.That(model.CargoTypeSpriteOffsets[category], Is.EqualTo(9));
		}
	}

	[Test]
	public void VehicleViewModel_SimpleScalarProperties_WriteThroughToTheModel()
	{
		var model = new VehicleObject();
		using var viewModel = new VehicleViewModel(model);

		viewModel.Mode = TransportMode.Road;
		viewModel.Type = VehicleType.Bus;
		viewModel.Weight = 101;
		viewModel.Power = 202;
		viewModel.Speed = 303;
		viewModel.DesignedYear = 1970;
		viewModel.ObsoleteYear = 1990;
		viewModel.Reliability = 80;
		viewModel.RackSpeed = 404;
		viewModel.Flags = VehicleObjectFlags.CanReverse;
		viewModel.CostIndex = 5;
		viewModel.CostFactor = 600;
		viewModel.RunCostIndex = 7;
		viewModel.RunCostFactor = 800;
		viewModel.SpecialColourSchemeIndex = CompanyColourType.BusAndTram;

		using (Assert.EnterMultipleScope())
		{
			Assert.That(model.Mode, Is.EqualTo(TransportMode.Road));
			Assert.That(model.Type, Is.EqualTo(VehicleType.Bus));
			Assert.That(model.Weight, Is.EqualTo(101));
			Assert.That(model.Power, Is.EqualTo(202));
			Assert.That(model.Speed, Is.EqualTo(303));
			Assert.That(model.DesignedYear, Is.EqualTo(1970));
			Assert.That(model.ObsoleteYear, Is.EqualTo(1990));
			Assert.That(model.Reliability, Is.EqualTo(80));
			Assert.That(model.RackSpeed, Is.EqualTo(404));
			Assert.That(model.Flags, Is.EqualTo(VehicleObjectFlags.CanReverse));
			Assert.That(model.CostIndex, Is.EqualTo(5));
			Assert.That(model.CostFactor, Is.EqualTo(600));
			Assert.That(model.RunCostIndex, Is.EqualTo(7));
			Assert.That(model.RunCostFactor, Is.EqualTo(800));
			Assert.That(model.CompanyColourSchemeIndex, Is.EqualTo(CompanyColourType.BusAndTram));
		}
	}
}
