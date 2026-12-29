using Definitions.ObjectModels.Objects.Cargo;
using Definitions.ObjectModels.Objects.Vehicle;
using Definitions.ObjectModels.Types;
using Gui.ViewModels;
using Gui.ViewModels.Loco.Objects.Vehicle;
using NUnit.Framework;
using System;
using System.ComponentModel;
using System.Reactive.Linq;

namespace Tests;

/// <summary>
/// Unit tests for the bespoke view models that back the individual vehicle sub-struct editors.
/// Every editor writes through to its underlying model object, so these tests cover both directions.
/// </summary>
[TestFixture]
public class VehicleHelperViewModelTests
{
	static ObjectModelHeader MakeHeader(string name, ObjectType type, uint checksum = 0)
		=> new(name, type, ObjectSource.Custom, checksum);

	[Test]
	public void VehicleObjectCarViewModel_ReadsAndWritesEveryField()
	{
		var model = new VehicleObjectCar
		{
			FrontBogiePosition = 1,
			BackBogiePosition = 2,
			FrontBogieSpriteIndex = 3,
			BackBogieSpriteIndex = 4,
			BodySpriteIndex = 5,
			EmitterHorizontalOffset = 6,
		};
		var viewModel = new VehicleObjectCarViewModel(model);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(viewModel.FrontBogiePosition, Is.EqualTo(1));
			Assert.That(viewModel.BackBogiePosition, Is.EqualTo(2));
			Assert.That(viewModel.FrontBogieSpriteIndex, Is.EqualTo(3));
			Assert.That(viewModel.BackBogieSpriteIndex, Is.EqualTo(4));
			Assert.That(viewModel.BodySpriteIndex, Is.EqualTo(5));
			Assert.That(viewModel.EmitterHorizontalOffset, Is.EqualTo(6));
		}

		viewModel.FrontBogiePosition = 11;
		viewModel.BackBogiePosition = 12;
		viewModel.FrontBogieSpriteIndex = 13;
		viewModel.BackBogieSpriteIndex = 14;
		viewModel.BodySpriteIndex = 15;
		viewModel.EmitterHorizontalOffset = 16;

		using (Assert.EnterMultipleScope())
		{
			Assert.That(model.FrontBogiePosition, Is.EqualTo(11));
			Assert.That(model.BackBogiePosition, Is.EqualTo(12));
			Assert.That(model.FrontBogieSpriteIndex, Is.EqualTo(13));
			Assert.That(model.BackBogieSpriteIndex, Is.EqualTo(14));
			Assert.That(model.BodySpriteIndex, Is.EqualTo(15));
			Assert.That(model.EmitterHorizontalOffset, Is.EqualTo(16));
		}
	}

	[Test]
	public void VehicleObjectCarViewModel_RejectsNullModel()
		=> Assert.Throws<ArgumentNullException>(() => new VehicleObjectCarViewModel(null!));

	[Test]
	public void VehicleBodySpriteViewModel_ReadsAndWritesNumericFields()
	{
		var model = new BodySprite
		{
			NumFlatRotationFrames = 8,
			NumSlopedRotationFrames = 4,
			NumAnimationFrames = 1,
			NumCargoLoadFrames = 2,
			NumCargoFrames = 3,
			NumRollFrames = 1,
			HalfLength = 4,
		};
		var viewModel = new VehicleBodySpriteViewModel(model);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(viewModel.NumFlatRotationFrames, Is.EqualTo(8));
			Assert.That(viewModel.NumSlopedRotationFrames, Is.EqualTo(4));
			Assert.That(viewModel.NumAnimationFrames, Is.EqualTo(1));
			Assert.That(viewModel.NumCargoLoadFrames, Is.EqualTo(2));
			Assert.That(viewModel.NumCargoFrames, Is.EqualTo(3));
			Assert.That(viewModel.NumRollFrames, Is.EqualTo(1));
			Assert.That(viewModel.HalfLength, Is.EqualTo(4));
		}

		viewModel.NumFlatRotationFrames = 16;
		viewModel.NumSlopedRotationFrames = 8;
		viewModel.NumAnimationFrames = 2;
		viewModel.NumCargoLoadFrames = 3;
		viewModel.NumCargoFrames = 4;
		viewModel.NumRollFrames = 3;
		viewModel.HalfLength = 9;

		using (Assert.EnterMultipleScope())
		{
			Assert.That(model.NumFlatRotationFrames, Is.EqualTo(16));
			Assert.That(model.NumSlopedRotationFrames, Is.EqualTo(8));
			Assert.That(model.NumAnimationFrames, Is.EqualTo(2));
			Assert.That(model.NumCargoLoadFrames, Is.EqualTo(3));
			Assert.That(model.NumCargoFrames, Is.EqualTo(4));
			Assert.That(model.NumRollFrames, Is.EqualTo(3));
			Assert.That(model.HalfLength, Is.EqualTo(9));
		}
	}

	[Test]
	public void VehicleBodySpriteViewModel_Flags_ToggleAndSynchronize()
	{
		var model = new BodySprite();
		var viewModel = new VehicleBodySpriteViewModel(model);
		var changedProperties = new List<string?>();
		viewModel.PropertyChanged += (_, e) => changedProperties.Add(e.PropertyName);

		viewModel.HasSprites = true;
		using (Assert.EnterMultipleScope())
		{
			Assert.That(model.Flags.HasFlag(BodySpriteFlags.HasSprites), Is.True);
			Assert.That(viewModel.Flags.HasFlag(BodySpriteFlags.HasSprites), Is.True);
			Assert.That(changedProperties, Does.Contain(nameof(VehicleBodySpriteViewModel.HasSprites)));
			Assert.That(changedProperties, Does.Contain(nameof(VehicleBodySpriteViewModel.Flags)));
		}

		viewModel.HasBrakingLights = true;
		viewModel.HasSpeedAnimation = true;
		viewModel.HasSprites = false;

		using (Assert.EnterMultipleScope())
		{
			Assert.That(model.Flags.HasFlag(BodySpriteFlags.HasSprites), Is.False);
			Assert.That(model.Flags.HasFlag(BodySpriteFlags.HasBrakingLights), Is.True);
			Assert.That(model.Flags.HasFlag(BodySpriteFlags.HasSpeedAnimation), Is.True);
		}

		viewModel.Flags = BodySpriteFlags.HasGentleSprites | BodySpriteFlags.HasSteepSprites;

		using (Assert.EnterMultipleScope())
		{
			Assert.That(viewModel.HasGentleSprites, Is.True);
			Assert.That(viewModel.HasSteepSprites, Is.True);
			Assert.That(viewModel.HasBrakingLights, Is.False);
			Assert.That(viewModel.RotationalSymmetry, Is.False);
		}
	}

	[Test]
	public void VehicleBodySpriteViewModel_RejectsNullModel()
		=> Assert.Throws<ArgumentNullException>(() => new VehicleBodySpriteViewModel(null!));

	[Test]
	public void VehicleBogieSpriteViewModel_ReadsAndWritesNumericFields()
	{
		var model = new BogieSprite
		{
			NumAnimationFrames = 2,
			Width = 10,
			HeightNegative = 3,
			HeightPositive = 4,
		};
		var viewModel = new VehicleBogieSpriteViewModel(model);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(viewModel.NumAnimationFrames, Is.EqualTo(2));
			Assert.That(viewModel.Width, Is.EqualTo(10));
			Assert.That(viewModel.HeightNegative, Is.EqualTo(3));
			Assert.That(viewModel.HeightPositive, Is.EqualTo(4));
		}

		viewModel.NumAnimationFrames = 4;
		viewModel.Width = 20;
		viewModel.HeightNegative = 5;
		viewModel.HeightPositive = 6;

		using (Assert.EnterMultipleScope())
		{
			Assert.That(model.NumAnimationFrames, Is.EqualTo(4));
			Assert.That(model.Width, Is.EqualTo(20));
			Assert.That(model.HeightNegative, Is.EqualTo(5));
			Assert.That(model.HeightPositive, Is.EqualTo(6));
		}
	}

	[Test]
	public void VehicleBogieSpriteViewModel_Flags_ToggleAndSynchronize()
	{
		var model = new BogieSprite();
		var viewModel = new VehicleBogieSpriteViewModel(model);

		viewModel.HasSprites = true;
		viewModel.RotationalSymmetry = true;
		viewModel.LargerBoundingBox = true;

		using (Assert.EnterMultipleScope())
		{
			Assert.That(model.Flags.HasFlag(BogieSpriteFlags.HasSprites), Is.True);
			Assert.That(model.Flags.HasFlag(BogieSpriteFlags.RotationalSymmetry), Is.True);
			Assert.That(model.Flags.HasFlag(BogieSpriteFlags.LargerBoundingBox), Is.True);
		}

		viewModel.Flags = BogieSpriteFlags.HasGentleSprites | BogieSpriteFlags.HasSteepSprites;

		using (Assert.EnterMultipleScope())
		{
			Assert.That(viewModel.HasGentleSprites, Is.True);
			Assert.That(viewModel.HasSteepSprites, Is.True);
			Assert.That(viewModel.HasSprites, Is.False);
			Assert.That(viewModel.LargerBoundingBox, Is.False);
		}
	}

	[Test]
	public void VehicleBogieSpriteViewModel_RejectsNullModel()
		=> Assert.Throws<ArgumentNullException>(() => new VehicleBogieSpriteViewModel(null!));

	[Test]
	public void VehicleEmitterAnimationViewModel_ReadsAndWritesTypeAndPosition()
	{
		var model = new EmitterAnimation
		{
			Type = EmitterAnimationType.SteamPuff1,
			EmitterVerticalPos = 5,
		};
		var viewModel = new VehicleEmitterAnimationViewModel(model);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(viewModel.Type, Is.EqualTo(EmitterAnimationType.SteamPuff1));
			Assert.That(viewModel.EmitterVerticalPos, Is.EqualTo(5));
			Assert.That(viewModel.IsAnimationSet, Is.True);
			Assert.That(VehicleEmitterAnimationViewModel.AvailableTypes, Is.EquivalentTo(Enum.GetValues<EmitterAnimationType>()));
		}

		viewModel.Type = EmitterAnimationType.DieselExhaust2;
		viewModel.EmitterVerticalPos = 9;
		using (Assert.EnterMultipleScope())
		{
			Assert.That(model.Type, Is.EqualTo(EmitterAnimationType.DieselExhaust2));
			Assert.That(model.EmitterVerticalPos, Is.EqualTo(9));
		}

		viewModel.Type = EmitterAnimationType.None;
		Assert.That(viewModel.IsAnimationSet, Is.False);
	}

	[Test]
	public void VehicleEmitterAnimationViewModel_AnimationObject_HandlesPlaceholderAndWriteBack()
	{
		// The model default constructor creates a placeholder header even for an empty emitter.
		var model = new EmitterAnimation();
		var viewModel = new VehicleEmitterAnimationViewModel(model);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(viewModel.AnimationObject, Is.Null);
			Assert.That(viewModel.HasAnimationObject, Is.False);
			Assert.That(viewModel.AnimationObjectName, Is.EqualTo("(none)"));
		}

		viewModel.AnimationObject = new SteamReferenceViewModel(MakeHeader("STEAM1", ObjectType.Steam));
		using (Assert.EnterMultipleScope())
		{
			Assert.That(model.AnimationObject.Name, Is.EqualTo("STEAM1"));
			Assert.That(viewModel.HasAnimationObject, Is.True);
			Assert.That(viewModel.AnimationObjectName, Is.EqualTo("STEAM1"));
		}

		viewModel.ClearAnimationObjectCommand.Execute().Subscribe();
		using (Assert.EnterMultipleScope())
		{
			Assert.That(model.AnimationObject, Is.Null);
			Assert.That(viewModel.AnimationObject, Is.Null);
			Assert.That(viewModel.HasAnimationObject, Is.False);
			Assert.That(viewModel.AnimationObjectName, Is.EqualTo("(none)"));
		}
	}

	[Test]
	public void VehicleEmitterAnimationViewModel_RejectsNullModel()
		=> Assert.Throws<ArgumentNullException>(() => new VehicleEmitterAnimationViewModel(null!));

	[Test]
	public void VehicleFrictionSoundViewModel_ReadsAndWritesEveryField()
	{
		var model = new FrictionSound
		{
			MinSpeed = -5,
			SpeedFreqFactor = 1,
			BaseFrequency = 100,
			SpeedVolumeFactor = 2,
			BaseVolume = 3,
			MaxVolume = 4,
		};
		var viewModel = new VehicleFrictionSoundViewModel(model);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(viewModel.MinSpeed, Is.EqualTo(-5));
			Assert.That(viewModel.SpeedFreqFactor, Is.EqualTo(1));
			Assert.That(viewModel.BaseFrequency, Is.EqualTo(100));
			Assert.That(viewModel.SpeedVolumeFactor, Is.EqualTo(2));
			Assert.That(viewModel.BaseVolume, Is.EqualTo(3));
			Assert.That(viewModel.MaxVolume, Is.EqualTo(4));
		}

		viewModel.MinSpeed = 25;
		viewModel.SpeedFreqFactor = 6;
		viewModel.BaseFrequency = 200;
		viewModel.SpeedVolumeFactor = 7;
		viewModel.BaseVolume = 8;
		viewModel.MaxVolume = 9;

		using (Assert.EnterMultipleScope())
		{
			Assert.That(model.MinSpeed, Is.EqualTo(25));
			Assert.That(model.SpeedFreqFactor, Is.EqualTo(6));
			Assert.That(model.BaseFrequency, Is.EqualTo(200));
			Assert.That(model.SpeedVolumeFactor, Is.EqualTo(7));
			Assert.That(model.BaseVolume, Is.EqualTo(8));
			Assert.That(model.MaxVolume, Is.EqualTo(9));
		}
	}

	[Test]
	public void VehicleSimpleMotorSoundViewModel_ReadsAndWritesEveryField()
	{
		var model = new SimpleMotorSound
		{
			IdleFrequency = 1,
			IdleVolume = 2,
			CoastingFrequency = 3,
			CoastingVolume = 4,
			AccelerationBaseFrequency = 5,
			AccelerationVolume = 6,
			FreqIncreaseStep = 7,
			FreqDecreaseStep = 8,
			VolumeIncreaseStep = 9,
			VolumeDecreaseStep = 10,
			SpeedFrequencyFactor = 11,
		};
		var viewModel = new VehicleSimpleMotorSoundViewModel(model);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(viewModel.IdleFrequency, Is.EqualTo(1));
			Assert.That(viewModel.IdleVolume, Is.EqualTo(2));
			Assert.That(viewModel.CoastingFrequency, Is.EqualTo(3));
			Assert.That(viewModel.CoastingVolume, Is.EqualTo(4));
			Assert.That(viewModel.AccelerationBaseFrequency, Is.EqualTo(5));
			Assert.That(viewModel.AccelerationVolume, Is.EqualTo(6));
			Assert.That(viewModel.FreqIncreaseStep, Is.EqualTo(7));
			Assert.That(viewModel.FreqDecreaseStep, Is.EqualTo(8));
			Assert.That(viewModel.VolumeIncreaseStep, Is.EqualTo(9));
			Assert.That(viewModel.VolumeDecreaseStep, Is.EqualTo(10));
			Assert.That(viewModel.SpeedFrequencyFactor, Is.EqualTo(11));
		}

		viewModel.IdleFrequency = 11;
		viewModel.IdleVolume = 12;
		viewModel.CoastingFrequency = 13;
		viewModel.CoastingVolume = 14;
		viewModel.AccelerationBaseFrequency = 15;
		viewModel.AccelerationVolume = 16;
		viewModel.FreqIncreaseStep = 17;
		viewModel.FreqDecreaseStep = 18;
		viewModel.VolumeIncreaseStep = 19;
		viewModel.VolumeDecreaseStep = 20;
		viewModel.SpeedFrequencyFactor = 21;

		using (Assert.EnterMultipleScope())
		{
			Assert.That(model.IdleFrequency, Is.EqualTo(11));
			Assert.That(model.IdleVolume, Is.EqualTo(12));
			Assert.That(model.CoastingFrequency, Is.EqualTo(13));
			Assert.That(model.CoastingVolume, Is.EqualTo(14));
			Assert.That(model.AccelerationBaseFrequency, Is.EqualTo(15));
			Assert.That(model.AccelerationVolume, Is.EqualTo(16));
			Assert.That(model.FreqIncreaseStep, Is.EqualTo(17));
			Assert.That(model.FreqDecreaseStep, Is.EqualTo(18));
			Assert.That(model.VolumeIncreaseStep, Is.EqualTo(19));
			Assert.That(model.VolumeDecreaseStep, Is.EqualTo(20));
			Assert.That(model.SpeedFrequencyFactor, Is.EqualTo(21));
		}
	}

	[Test]
	public void VehicleGearboxMotorSoundViewModel_ReadsAndWritesEveryField()
	{
		var model = new GearboxMotorSound
		{
			IdleFrequency = 1,
			IdleVolume = 2,
			FirstGearFrequency = 3,
			FirstGearSpeed = -4,
			SecondGearFrequencyOffset = 5,
			SecondGearSpeed = -6,
			ThirdGearFrequencyOffset = 7,
			ThirdGearSpeed = -8,
			FourthGearFrequencyOffset = 9,
			CoastingVolume = 10,
			AcceleratingVolume = 11,
			FreqIncreaseStep = 12,
			FreqDecreaseStep = 13,
			VolumeIncreaseStep = 14,
			VolumeDecreaseStep = 15,
			SpeedFrequencyFactor = 16,
		};
		var viewModel = new VehicleGearboxMotorSoundViewModel(model);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(viewModel.IdleFrequency, Is.EqualTo(1));
			Assert.That(viewModel.IdleVolume, Is.EqualTo(2));
			Assert.That(viewModel.FirstGearFrequency, Is.EqualTo(3));
			Assert.That(viewModel.FirstGearSpeed, Is.EqualTo(-4));
			Assert.That(viewModel.SecondGearFrequencyOffset, Is.EqualTo(5));
			Assert.That(viewModel.SecondGearSpeed, Is.EqualTo(-6));
			Assert.That(viewModel.ThirdGearFrequencyOffset, Is.EqualTo(7));
			Assert.That(viewModel.ThirdGearSpeed, Is.EqualTo(-8));
			Assert.That(viewModel.FourthGearFrequencyOffset, Is.EqualTo(9));
			Assert.That(viewModel.CoastingVolume, Is.EqualTo(10));
			Assert.That(viewModel.AcceleratingVolume, Is.EqualTo(11));
			Assert.That(viewModel.FreqIncreaseStep, Is.EqualTo(12));
			Assert.That(viewModel.FreqDecreaseStep, Is.EqualTo(13));
			Assert.That(viewModel.VolumeIncreaseStep, Is.EqualTo(14));
			Assert.That(viewModel.VolumeDecreaseStep, Is.EqualTo(15));
			Assert.That(viewModel.SpeedFrequencyFactor, Is.EqualTo(16));
		}

		viewModel.IdleFrequency = 21;
		viewModel.IdleVolume = 22;
		viewModel.FirstGearFrequency = 23;
		viewModel.FirstGearSpeed = 24;
		viewModel.SecondGearFrequencyOffset = 25;
		viewModel.SecondGearSpeed = 26;
		viewModel.ThirdGearFrequencyOffset = 27;
		viewModel.ThirdGearSpeed = 28;
		viewModel.FourthGearFrequencyOffset = 29;
		viewModel.CoastingVolume = 30;
		viewModel.AcceleratingVolume = 31;
		viewModel.FreqIncreaseStep = 32;
		viewModel.FreqDecreaseStep = 33;
		viewModel.VolumeIncreaseStep = 34;
		viewModel.VolumeDecreaseStep = 35;
		viewModel.SpeedFrequencyFactor = 36;

		using (Assert.EnterMultipleScope())
		{
			Assert.That(model.IdleFrequency, Is.EqualTo(21));
			Assert.That(model.IdleVolume, Is.EqualTo(22));
			Assert.That(model.FirstGearFrequency, Is.EqualTo(23));
			Assert.That(model.FirstGearSpeed, Is.EqualTo(24));
			Assert.That(model.SecondGearFrequencyOffset, Is.EqualTo(25));
			Assert.That(model.SecondGearSpeed, Is.EqualTo(26));
			Assert.That(model.ThirdGearFrequencyOffset, Is.EqualTo(27));
			Assert.That(model.ThirdGearSpeed, Is.EqualTo(28));
			Assert.That(model.FourthGearFrequencyOffset, Is.EqualTo(29));
			Assert.That(model.CoastingVolume, Is.EqualTo(30));
			Assert.That(model.AcceleratingVolume, Is.EqualTo(31));
			Assert.That(model.FreqIncreaseStep, Is.EqualTo(32));
			Assert.That(model.FreqDecreaseStep, Is.EqualTo(33));
			Assert.That(model.VolumeIncreaseStep, Is.EqualTo(34));
			Assert.That(model.VolumeDecreaseStep, Is.EqualTo(35));
			Assert.That(model.SpeedFrequencyFactor, Is.EqualTo(36));
		}
	}

	[Test]
	public void VehicleSoundViewModels_SoundObject_HandlesNullableAndWriteBack()
	{
		var friction = new FrictionSound();
		var frictionViewModel = new VehicleFrictionSoundViewModel(friction);
		using (Assert.EnterMultipleScope())
		{
			Assert.That(frictionViewModel.SoundObject, Is.Null);
			Assert.That(frictionViewModel.HasSoundObject, Is.False);
			Assert.That(frictionViewModel.SoundObjectName, Is.EqualTo("(none)"));
		}

		frictionViewModel.SoundObject = new SoundReferenceViewModel(MakeHeader("SND1", ObjectType.Sound));
		using (Assert.EnterMultipleScope())
		{
			Assert.That(friction.SoundObject.Name, Is.EqualTo("SND1"));
			Assert.That(frictionViewModel.HasSoundObject, Is.True);
			Assert.That(frictionViewModel.SoundObjectName, Is.EqualTo("SND1"));
		}

		frictionViewModel.ClearSoundObjectCommand.Execute().Subscribe();
		using (Assert.EnterMultipleScope())
		{
			Assert.That(friction.SoundObject, Is.Null);
			Assert.That(frictionViewModel.SoundObject, Is.Null);
			Assert.That(frictionViewModel.HasSoundObject, Is.False);
		}

		var simpleMotor = new SimpleMotorSound();
		var simpleViewModel = new VehicleSimpleMotorSoundViewModel(simpleMotor);
		simpleViewModel.SoundObject = new SoundReferenceViewModel(MakeHeader("SND2", ObjectType.Sound));
		Assert.That(simpleMotor.SoundObject.Name, Is.EqualTo("SND2"));

		var gearbox = new GearboxMotorSound();
		var gearboxViewModel = new VehicleGearboxMotorSoundViewModel(gearbox);
		gearboxViewModel.SoundObject = new SoundReferenceViewModel(MakeHeader("SND3", ObjectType.Sound));
		Assert.That(gearbox.SoundObject.Name, Is.EqualTo("SND3"));
	}

	[Test]
	public void VehicleSoundViewModels_RejectNullModel()
	{
		using (Assert.EnterMultipleScope())
		{
			_ = Assert.Throws<ArgumentNullException>(() => new VehicleFrictionSoundViewModel(null!));
			_ = Assert.Throws<ArgumentNullException>(() => new VehicleSimpleMotorSoundViewModel(null!));
			_ = Assert.Throws<ArgumentNullException>(() => new VehicleGearboxMotorSoundViewModel(null!));
		}
	}

	[Test]
	public void ReferenceViewModel_Editor_ManualEditingCommitsInPlaceAndTracksChanges()
	{
		var reference = new CargoReferenceViewModel(MakeHeader("COAL", ObjectType.Cargo));
		var editor = reference.Editor;

		using (Assert.EnterMultipleScope())
		{
			Assert.That(editor.Reference, Is.SameAs(reference));
			Assert.That(editor.ReferenceName, Is.EqualTo("COAL"));
			Assert.That(editor.IsManualEditorVisible, Is.False);
		}

		editor.IsManualEditorVisible = true;
		Assert.That(editor.Reference, Is.SameAs(reference));

		reference.Name = "CUSTOM";
		Assert.That(editor.ReferenceName, Is.EqualTo("CUSTOM"));

		editor.ClearCommand.Execute().Subscribe();

		using (Assert.EnterMultipleScope())
		{
			Assert.That(reference.Name, Is.Empty);
			Assert.That(editor.HasReference, Is.False);
			Assert.That(editor.ReferenceName, Is.EqualTo("(none)"));
		}
	}

	[Test]
	public void Dependencies_ScalarEditor_ManualEditingCreatesAndUpdatesTheReference()
	{
		var model = new VehicleObject();
		using var viewModel = new VehicleDependenciesViewModel(model);

		Assert.That(viewModel.RoadOrTrackTypeEditor.Reference, Is.Null);

		viewModel.RoadOrTrackTypeEditor.IsManualEditorVisible = true;

		using (Assert.EnterMultipleScope())
		{
			Assert.That(viewModel.RoadOrTrackType, Is.Not.Null);
			Assert.That(viewModel.RoadOrTrackTypeEditor.Reference, Is.SameAs(viewModel.RoadOrTrackType));
			Assert.That(model.RoadOrTrackType, Is.SameAs(viewModel.RoadOrTrackType!.Model));
		}

		viewModel.RoadOrTrackType!.Name = "MYROAD";
		Assert.That(model.RoadOrTrackType!.Name, Is.EqualTo("MYROAD"));
	}

	[Test]
	public void Sounds_ScalarEditors_ManualEditingCreatesAndUpdatesTheReference()
	{
		var model = new VehicleObject { DrivingSoundType = DrivingSoundType.Friction };
		using var viewModel = new VehicleSoundsViewModel(model);

		viewModel.DrivingSoundEditor.IsManualEditorVisible = true;
		viewModel.DrivingSound!.Name = "DRIVESOUND";
		using (Assert.EnterMultipleScope())
		{
			Assert.That(viewModel.DrivingSoundEditor.Reference, Is.SameAs(viewModel.DrivingSound));
			Assert.That(model.DrivingSound!.Name, Is.EqualTo("DRIVESOUND"));
		}

		viewModel.FrictionSound.Editor.IsManualEditorVisible = true;
		viewModel.FrictionSound.SoundObject = new SoundReferenceViewModel(MakeHeader("FRICTION1", ObjectType.Sound));
		using (Assert.EnterMultipleScope())
		{
			Assert.That(viewModel.FrictionSound.Editor.Reference, Is.SameAs(viewModel.FrictionSound.SoundObject));
			Assert.That(model.FrictionSound!.SoundObject.Name, Is.EqualTo("FRICTION1"));
		}

		var emitter = new EmitterAnimation { Type = EmitterAnimationType.SteamPuff1 };
		var emitterViewModel = new VehicleEmitterAnimationViewModel(emitter);
		emitterViewModel.Editor.IsManualEditorVisible = true;
		emitterViewModel.AnimationObject!.Name = "STEAMANIM";
		using (Assert.EnterMultipleScope())
		{
			Assert.That(emitterViewModel.Editor.Reference, Is.SameAs(emitterViewModel.AnimationObject));
			Assert.That(emitter.AnimationObject.Name, Is.EqualTo("STEAMANIM"));
		}
	}

	[Test]
	public void CargoCategoryEntryViewModel_CategoryAndOverrideStayInSync()
	{
		var viewModel = new CargoCategoryEntryViewModel(CargoCategory.Coal, 1);

		viewModel.Override = 500;
		using (Assert.EnterMultipleScope())
		{
			Assert.That(viewModel.Category, Is.EqualTo((CargoCategory)500));
			Assert.That(viewModel.Override, Is.EqualTo(500));
		}

		viewModel.Category = CargoCategory.Goods;
		using (Assert.EnterMultipleScope())
		{
			Assert.That(viewModel.Category, Is.EqualTo(CargoCategory.Goods));
			Assert.That(viewModel.Override, Is.EqualTo((ushort)CargoCategory.Goods));
		}
	}
}
