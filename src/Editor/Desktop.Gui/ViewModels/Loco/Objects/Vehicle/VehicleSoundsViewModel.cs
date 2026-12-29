using Dat.Loaders;
using Definitions.ObjectModels.Objects.Vehicle;
using PropertyModels.ComponentModel.DataAnnotations;
using ReactiveUI;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Reactive;
using System.Threading.Tasks;

namespace Gui.ViewModels.Loco.Objects.Vehicle;

/// <summary>
/// Edits everything the vehicle uses to make noise or smoke: its driving sound (one of three mutually
/// exclusive sound structures), the sound objects it references, its start and crossing sounds, and its
/// particle emitters.
/// </summary>
public class VehicleSoundsViewModel : ReactiveObject, IViewModel, IDisposable
{
	readonly VehicleObject model;
	bool disposed;

	SoundReferenceViewModel? drivingSound;

	public VehicleSoundsViewModel(VehicleObject model)
	{
		ArgumentNullException.ThrowIfNull(model);

		this.model = model;

		// The loader requires the sound structure matching DrivingSoundType to be present, so make sure
		// all three exist and write them straight back to the model.
		FrictionSound = new(model.FrictionSound ?? new FrictionSound());
		SimpleMotorSound = new(model.SimpleMotorSound ?? new SimpleMotorSound());
		GearboxMotorSound = new(model.GearboxMotorSound ?? new GearboxMotorSound());
		model.FrictionSound = FrictionSound.Model;
		model.SimpleMotorSound = SimpleMotorSound.Model;
		model.GearboxMotorSound = GearboxMotorSound.Model;

		drivingSound = model.DrivingSound is { } drivingSoundModel ? new(drivingSoundModel) : null;

		StartSounds = new(model.StartSounds, h => new SoundReferenceViewModel(h), list => model.StartSounds = [.. list]);
		CrossingSounds = new(model.CrossingSounds, h => new SoundReferenceViewModel(h), list => model.CrossingSounds = [.. list]);
		ParticleEmitters = [with(model.ParticleEmitters.Select(x => new VehicleEmitterAnimationViewModel(x)).ToList())];

		PickDrivingSoundCommand = ReactiveCommand.CreateFromTask(PickDrivingSoundAsync);
		ClearDrivingSoundCommand = ReactiveCommand.Create(() => { DrivingSound = null; });
		AddStartSoundCommand = ListCapacity.CreateAddCommand(
			StartSounds, VehicleObjectLoader.Constants.MaxStartSounds, AddStartSoundAsync);
		RemoveStartSoundCommand = ReactiveCommand.Create<SoundReferenceViewModel>(x => StartSounds.Remove(x));
		AddCrossingSoundCommand = ListCapacity.CreateAddCommand(
			CrossingSounds, VehicleObjectLoader.Constants.MaxCrossingSounds, AddCrossingSoundAsync);
		RemoveCrossingSoundCommand = ReactiveCommand.Create<SoundReferenceViewModel>(x => CrossingSounds.Remove(x));
		AddParticleEmitterCommand = ListCapacity.CreateAddCommand(
			ParticleEmitters, VehicleObjectLoader.Constants.MaxEmitterAnimations, () => new VehicleEmitterAnimationViewModel(new EmitterAnimation()));
		RemoveParticleEmitterCommand = ReactiveCommand.Create<VehicleEmitterAnimationViewModel>(x => ParticleEmitters.Remove(x));

		ParticleEmitters.ListChanged += OnParticleEmittersChanged;
	}

	public string DisplayName
		=> "Sounds";

	/// <summary>The driving sound types, for the sound type picker.</summary>
	public static IReadOnlyList<DrivingSoundType> DrivingSoundTypes { get; } = Enum.GetValues<DrivingSoundType>();

	/// <summary>The maximum number of start sounds, from the object file format.</summary>
	public static int MaxStartSounds
		=> VehicleObjectLoader.Constants.MaxStartSounds;

	/// <summary>The maximum number of crossing sounds, from the object file format.</summary>
	public static int MaxCrossingSounds
		=> VehicleObjectLoader.Constants.MaxCrossingSounds;

	/// <summary>The maximum number of particle emitters, from the object file format.</summary>
	public static int MaxParticleEmitters
		=> VehicleObjectLoader.Constants.MaxEmitterAnimations;

	/// <summary>Start sound count against its limit, for the view's counter label.</summary>
	public string StartSoundsSummary
		=> $"{StartSounds.Count} of {MaxStartSounds}";

	/// <summary>Crossing sound count against its limit, for the view's counter label.</summary>
	public string CrossingSoundsSummary
		=> $"{CrossingSounds.Count} of {MaxCrossingSounds}";

	/// <summary>Particle emitter count against its limit, for the view's counter label.</summary>
	public string ParticleEmittersSummary
		=> $"{ParticleEmitters.Count} of {MaxParticleEmitters}";

	[ConditionTarget]
	public DrivingSoundType DrivingSoundType
	{
		get => model.DrivingSoundType;
		set
		{
			if (model.DrivingSoundType == value)
			{
				return;
			}

			model.DrivingSoundType = value;
			this.RaisePropertyChanged();
			this.RaisePropertyChanged(nameof(IsDrivingSoundTypeSet));
			this.RaisePropertyChanged(nameof(IsFrictionSound));
			this.RaisePropertyChanged(nameof(IsSimpleMotorSound));
			this.RaisePropertyChanged(nameof(IsGearboxMotorSound));
		}
	}

	/// <summary>True when the vehicle has any driving sound at all, ie the sound object reference is used.</summary>
	public bool IsDrivingSoundTypeSet
		=> model.DrivingSoundType != DrivingSoundType.None;

	/// <summary>The sound object the vehicle uses for its driving sound.</summary>
	public SoundReferenceViewModel? DrivingSound
	{
		get => drivingSound;
		set
		{
			drivingSound = value;
			model.DrivingSound = value?.Model;
			this.RaisePropertyChanged();
			this.RaisePropertyChanged(nameof(DrivingSoundName));
		}
	}

	/// <summary>The name of the driving sound object, or a placeholder when unset.</summary>
	public string DrivingSoundName
		=> string.IsNullOrWhiteSpace(DrivingSound?.Name) ? "(none)" : DrivingSound!.Name;

	public bool IsFrictionSound
		=> model.DrivingSoundType == DrivingSoundType.Friction;

	public bool IsSimpleMotorSound
		=> model.DrivingSoundType == DrivingSoundType.SimpleMotor;

	public bool IsGearboxMotorSound
		=> model.DrivingSoundType == DrivingSoundType.GearboxMotor;

	public VehicleFrictionSoundViewModel FrictionSound { get; }

	public VehicleSimpleMotorSoundViewModel SimpleMotorSound { get; }

	public VehicleGearboxMotorSoundViewModel GearboxMotorSound { get; }

	[Description("The sounds the vehicle can make when starting. Essentially it's \"horn\"")]
	[Length(0, VehicleObjectLoader.Constants.MaxStartSounds)]
	public ObjectReferenceList<SoundReferenceViewModel> StartSounds { get; }

	[Description("The sounds the vehicle can make when crossing a rail crossing. Essentially it's \"whistle\"")]
	[Length(0, VehicleObjectLoader.Constants.MaxCrossingSounds)]
	public ObjectReferenceList<SoundReferenceViewModel> CrossingSounds { get; }

	[Length(0, VehicleObjectLoader.Constants.MaxEmitterAnimations)]
	public BindingList<VehicleEmitterAnimationViewModel> ParticleEmitters { get; }

	public ReactiveCommand<Unit, Unit> PickDrivingSoundCommand { get; }
	public ReactiveCommand<Unit, Unit> ClearDrivingSoundCommand { get; }
	public ReactiveCommand<Unit, Unit> AddStartSoundCommand { get; }
	public ReactiveCommand<SoundReferenceViewModel, Unit> RemoveStartSoundCommand { get; }
	public ReactiveCommand<Unit, Unit> AddCrossingSoundCommand { get; }
	public ReactiveCommand<SoundReferenceViewModel, Unit> RemoveCrossingSoundCommand { get; }
	public ReactiveCommand<Unit, Unit> AddParticleEmitterCommand { get; }
	public ReactiveCommand<VehicleEmitterAnimationViewModel, Unit> RemoveParticleEmitterCommand { get; }

	[Description("If 0, boat has a single wake animation. if > 0, boat has 2 wakes, offset horizontally by this value")]
	public uint8_t ShipWakeSpacing
	{
		get => model.ShipWakeSpacing;
		set
		{
			if (model.ShipWakeSpacing == value)
			{
				return;
			}

			model.ShipWakeSpacing = value;
			this.RaisePropertyChanged();
		}
	}

	/// <summary>Writes the reference lists and sound structures back to the object model.</summary>
	public void SynchronizeToModel()
	{
		StartSounds.Synchronize();
		CrossingSounds.Synchronize();

		model.FrictionSound = FrictionSound.Model;
		model.SimpleMotorSound = SimpleMotorSound.Model;
		model.GearboxMotorSound = GearboxMotorSound.Model;
		model.ParticleEmitters = [.. ParticleEmitters.Select(x => x.Model)];

		this.RaisePropertyChanged(nameof(StartSoundsSummary));
		this.RaisePropertyChanged(nameof(CrossingSoundsSummary));
		this.RaisePropertyChanged(nameof(ParticleEmittersSummary));
	}

	async Task PickDrivingSoundAsync()
	{
		var header = await ObjectPicker.PickAsync(new SoundReferenceViewModel().AllowedObjectTypes);
		if (header != null)
		{
			DrivingSound = new SoundReferenceViewModel(header);
		}
	}

	async Task AddStartSoundAsync()
	{
		var header = await ObjectPicker.PickAsync(new SoundReferenceViewModel().AllowedObjectTypes);
		if (header != null)
		{
			StartSounds.Add(new SoundReferenceViewModel(header));
		}
	}

	async Task AddCrossingSoundAsync()
	{
		var header = await ObjectPicker.PickAsync(new SoundReferenceViewModel().AllowedObjectTypes);
		if (header != null)
		{
			CrossingSounds.Add(new SoundReferenceViewModel(header));
		}
	}

	void OnParticleEmittersChanged(object? sender, ListChangedEventArgs e)
	{
		model.ParticleEmitters = [.. ParticleEmitters.Select(x => x.Model)];
		this.RaisePropertyChanged(nameof(ParticleEmittersSummary));
	}

	public void Dispose()
	{
		Dispose(disposing: true);
		GC.SuppressFinalize(this);
	}

	protected virtual void Dispose(bool disposing)
	{
		if (disposed)
		{
			return;
		}

		if (disposing)
		{
			ParticleEmitters.ListChanged -= OnParticleEmittersChanged;
		}

		disposed = true;
	}
}
