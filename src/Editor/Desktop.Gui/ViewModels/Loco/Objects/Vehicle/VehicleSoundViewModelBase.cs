using Definitions.ObjectModels.Types;
using ReactiveUI;
using System;
using System.Reactive;
using System.Threading.Tasks;

namespace Gui.ViewModels.Loco.Objects.Vehicle;

/// <summary>
/// Shared editing surface for the three mutually exclusive driving sound structures. Each structure
/// can reference the sound object it plays and exposes its own numeric parameters via a derived class.
/// </summary>
public abstract class VehicleSoundViewModelBase : ReactiveObject
{
	Action<ObjectModelHeader?>? setModelSoundObject;
	SoundReferenceViewModel? soundObject;

	protected VehicleSoundViewModelBase()
	{
		PickSoundObjectCommand = ReactiveCommand.CreateFromTask(PickSoundObjectAsync);
		ClearSoundObjectCommand = ReactiveCommand.Create(() => { SoundObject = null; });
	}

	/// <summary>The sound object the structure plays, or null when unset.</summary>
	public SoundReferenceViewModel? SoundObject
	{
		get => soundObject;
		set
		{
			if (ReferenceEquals(soundObject, value))
			{
				return;
			}

			soundObject = value;
			setModelSoundObject?.Invoke(value?.Model);
			this.RaisePropertyChanged();
			this.RaisePropertyChanged(nameof(SoundObjectName));
			this.RaisePropertyChanged(nameof(HasSoundObject));
		}
	}

	/// <summary>True when the sound object reference is set.</summary>
	public bool HasSoundObject
		=> soundObject is not null && !string.IsNullOrWhiteSpace(soundObject.Name);

	/// <summary>The name of the sound object, or a placeholder when unset.</summary>
	public string SoundObjectName
		=> HasSoundObject ? soundObject!.Name : "(none)";

	public ReactiveCommand<Unit, Unit> PickSoundObjectCommand { get; }
	public ReactiveCommand<Unit, Unit> ClearSoundObjectCommand { get; }

	protected void InitializeSoundObject(ObjectModelHeader? initial, Action<ObjectModelHeader?> setter)
	{
		setModelSoundObject = setter;
		soundObject = initial is null ? null : new SoundReferenceViewModel(initial);
	}

	async Task PickSoundObjectAsync()
	{
		var header = await ObjectPicker.PickAsync(new SoundReferenceViewModel().AllowedObjectTypes);
		if (header is not null)
		{
			SoundObject = new SoundReferenceViewModel(header);
		}
	}
}
