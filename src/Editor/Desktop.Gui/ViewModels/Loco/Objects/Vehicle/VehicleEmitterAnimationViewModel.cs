using Definitions.ObjectModels.Objects.Vehicle;
using Definitions.ObjectModels.Types;
using ReactiveUI;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Reactive;
using System.Threading.Tasks;

namespace Gui.ViewModels.Loco.Objects.Vehicle;

/// <summary>
/// Edits a single particle emitter: its animation type, vertical position and the steam object that
/// provides the animation sprites.
/// </summary>
public class VehicleEmitterAnimationViewModel : ReactiveObject
{
	SteamReferenceViewModel? animationObject;

	public VehicleEmitterAnimationViewModel(EmitterAnimation model)
	{
		ArgumentNullException.ThrowIfNull(model);
		Model = model;
		animationObject = CreateReference(model.AnimationObject);
		Editor = new ObjectReferenceEntryViewModel(
			() => AnimationObject,
			typeof(SteamReferenceViewModel),
			reference => AnimationObject = reference as SteamReferenceViewModel);
		PickAnimationObjectCommand = ReactiveCommand.CreateFromTask(PickAnimationObjectAsync);
		ClearAnimationObjectCommand = ReactiveCommand.Create(() => { AnimationObject = null; });
	}

	[Browsable(false)]
	public EmitterAnimation Model { get; }

	/// <summary>The emitter animation types, for the type picker.</summary>
	public static IReadOnlyList<EmitterAnimationType> AvailableTypes { get; } = Enum.GetValues<EmitterAnimationType>();

	public EmitterAnimationType Type
	{
		get => Model.Type;
		set
		{
			if (Model.Type == value)
			{
				return;
			}

			Model.Type = value;
			this.RaisePropertyChanged();
			this.RaisePropertyChanged(nameof(IsAnimationSet));
		}
	}

	/// <summary>True when the emitter is in use. Empty emitters have no animation object in the file.</summary>
	public bool IsAnimationSet
		=> Model.Type != EmitterAnimationType.None;

	public uint8_t EmitterVerticalPos
	{
		get => Model.EmitterVerticalPos;
		set
		{
			if (Model.EmitterVerticalPos == value)
			{
				return;
			}

			Model.EmitterVerticalPos = value;
			this.RaisePropertyChanged();
		}
	}

	/// <summary>The steam object providing the animation sprites, or null when unset.</summary>
	public SteamReferenceViewModel? AnimationObject
	{
		get => animationObject;
		set
		{
			if (ReferenceEquals(animationObject, value))
			{
				return;
			}

			animationObject = value;
			Model.AnimationObject = value?.Model!;
			this.RaisePropertyChanged();
			this.RaisePropertyChanged(nameof(AnimationObjectName));
			this.RaisePropertyChanged(nameof(HasAnimationObject));
			Editor?.Refresh();
		}
	}

	/// <summary>The inline pick/clear/manual reference editor for <see cref="AnimationObject"/>.</summary>
	public ObjectReferenceEntryViewModel Editor { get; }

	/// <summary>True when the emitter points at a named steam object.</summary>
	public bool HasAnimationObject
		=> animationObject is not null && !IsPlaceholderName(animationObject.Name);

	/// <summary>The name of the animation object, or a placeholder when unset.</summary>
	public string AnimationObjectName
		=> HasAnimationObject ? animationObject!.Name : "(none)";

	public ReactiveCommand<Unit, Unit> PickAnimationObjectCommand { get; }
	public ReactiveCommand<Unit, Unit> ClearAnimationObjectCommand { get; }

	static SteamReferenceViewModel? CreateReference(ObjectModelHeader? header)
		=> header is null || IsPlaceholderName(header.Name) ? null : new SteamReferenceViewModel(header);

	static bool IsPlaceholderName(string name)
		=> string.IsNullOrWhiteSpace(name) || name == "<obj>";

	async Task PickAnimationObjectAsync()
	{
		var header = await ObjectPicker.PickAsync(new SteamReferenceViewModel().AllowedObjectTypes);
		if (header is not null)
		{
			AnimationObject = new SteamReferenceViewModel(header);
		}
	}
}
