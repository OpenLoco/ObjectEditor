using Dat.Loaders;
using Definitions.ObjectModels.Objects.Vehicle;
using ReactiveUI;
using System;
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Reactive;

namespace Gui.ViewModels.Loco.Objects.Vehicle;

/// <summary>
/// Edits the vehicle's car components, body sprites and bogie sprites. These three lists are what the
/// vehicle's sprites are built from, so they are edited together in one view rather than being buried
/// in the property grid.
/// </summary>
public class VehicleComponentsViewModel : ReactiveObject, IViewModel, IDisposable
{
	readonly VehicleObject model;
	bool disposed;

	public VehicleComponentsViewModel(VehicleObject model)
	{
		ArgumentNullException.ThrowIfNull(model);

		this.model = model;

		CarComponents = [with(model.CarComponents)];
		BodySprites = [with(model.BodySprites)];
		BogieSprites = [with(model.BogieSprites)];

		AddCarComponentCommand = ListCapacity.CreateAddCommand(
			CarComponents, VehicleObjectLoader.Constants.MaxCarComponents, () => new VehicleObjectCar());
		RemoveCarComponentCommand = ReactiveCommand.Create<VehicleObjectCar>(x => CarComponents.Remove(x));
		AddBodySpriteCommand = ListCapacity.CreateAddCommand(
			BodySprites, VehicleObjectLoader.Constants.MaxBodySprites, () => new BodySprite());
		RemoveBodySpriteCommand = ReactiveCommand.Create<BodySprite>(x => BodySprites.Remove(x));
		AddBogieSpriteCommand = ListCapacity.CreateAddCommand(
			BogieSprites, VehicleObjectLoader.Constants.MaxBogieSprites, () => new BogieSprite());
		RemoveBogieSpriteCommand = ReactiveCommand.Create<BogieSprite>(x => BogieSprites.Remove(x));

		CarComponents.ListChanged += OnListChanged;
		BodySprites.ListChanged += OnListChanged;
		BogieSprites.ListChanged += OnListChanged;
	}

	public string DisplayName
		=> "Components";

	/// <summary>The maximum number of car components, from the object file format.</summary>
	public static int MaxCarComponents
		=> VehicleObjectLoader.Constants.MaxCarComponents;

	/// <summary>The maximum number of body sprites, from the object file format.</summary>
	public static int MaxBodySprites
		=> VehicleObjectLoader.Constants.MaxBodySprites;

	/// <summary>The maximum number of bogie sprites, from the object file format.</summary>
	public static int MaxBogieSprites
		=> VehicleObjectLoader.Constants.MaxBogieSprites;

	/// <summary>Car component count against its limit, for the view's counter label.</summary>
	public string CarComponentsSummary
		=> $"{CarComponents.Count} of {MaxCarComponents}";

	/// <summary>Body sprite count against its limit, for the view's counter label.</summary>
	public string BodySpritesSummary
		=> $"{BodySprites.Count} of {MaxBodySprites}";

	/// <summary>Bogie sprite count against its limit, for the view's counter label.</summary>
	public string BogieSpritesSummary
		=> $"{BogieSprites.Count} of {MaxBogieSprites}";

	/// <summary>The car component limit as a decimal, for the numeric input's Maximum.</summary>
	public decimal MaxCarComponentsValue
		=> MaxCarComponents;

	[Range(0, VehicleObjectLoader.Constants.MaxCarComponents)]
	public uint8_t NumCarComponents
	{
		get => model.NumCarComponents;
		set
		{
			if (model.NumCarComponents == value)
			{
				return;
			}

			model.NumCarComponents = value;
			this.RaisePropertyChanged();
		}
	}

	[Length(0, VehicleObjectLoader.Constants.MaxCarComponents)]
	public BindingList<VehicleObjectCar> CarComponents { get; }

	[Length(0, VehicleObjectLoader.Constants.MaxBodySprites)]
	public BindingList<BodySprite> BodySprites { get; }

	[Length(0, VehicleObjectLoader.Constants.MaxBogieSprites)]
	public BindingList<BogieSprite> BogieSprites { get; }

	public ReactiveCommand<Unit, Unit> AddCarComponentCommand { get; }
	public ReactiveCommand<VehicleObjectCar, Unit> RemoveCarComponentCommand { get; }
	public ReactiveCommand<Unit, Unit> AddBodySpriteCommand { get; }
	public ReactiveCommand<BodySprite, Unit> RemoveBodySpriteCommand { get; }
	public ReactiveCommand<Unit, Unit> AddBogieSpriteCommand { get; }
	public ReactiveCommand<BogieSprite, Unit> RemoveBogieSpriteCommand { get; }

	/// <summary>Writes the sprite lists back to the object model.</summary>
	public void SynchronizeToModel()
	{
		model.CarComponents = [.. CarComponents];
		model.BodySprites = [.. BodySprites];
		model.BogieSprites = [.. BogieSprites];
	}

	void OnListChanged(object? sender, ListChangedEventArgs e)
	{
		SynchronizeToModel();

		this.RaisePropertyChanged(nameof(CarComponentsSummary));
		this.RaisePropertyChanged(nameof(BodySpritesSummary));
		this.RaisePropertyChanged(nameof(BogieSpritesSummary));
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
			CarComponents.ListChanged -= OnListChanged;
			BodySprites.ListChanged -= OnListChanged;
			BogieSprites.ListChanged -= OnListChanged;
		}

		disposed = true;
	}
}
