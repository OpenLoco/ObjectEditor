using Dat.Loaders;
using Definitions.ObjectModels.Objects.Vehicle;
using ReactiveUI;
using System;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Reactive;

using System.Diagnostics.CodeAnalysis;

namespace Gui.ViewModels.Loco.Objects.Vehicle;

/// <summary>
/// Edits the vehicle's car components, body sprites and bogie sprites. These three lists are what the
/// vehicle's sprites are built from, so they are edited together in one view rather than being buried
/// in the property grid.
/// </summary>
[UnconditionalSuppressMessage("Trimming", "IL2026", Justification = TrimmingJustifications.DataAnnotations)]
public class VehicleComponentsViewModel : ReactiveObject, IViewModel, IDisposable
{
	readonly VehicleObject model;
	bool disposed;

	public VehicleComponentsViewModel(VehicleObject model)
	{
		ArgumentNullException.ThrowIfNull(model);

		this.model = model;

		CarComponents = [with(model.CarComponents.Select(x => new VehicleObjectCarViewModel(x)).ToList())];
		BodySprites = [with(model.BodySprites.Select(x => new VehicleBodySpriteViewModel(x)).ToList())];
		BogieSprites = [with(model.BogieSprites.Select(x => new VehicleBogieSpriteViewModel(x)).ToList())];

		AddCarComponentCommand = ListCapacity.CreateAddCommand(
			CarComponents, VehicleObjectLoader.Constants.MaxCarComponents, () => new VehicleObjectCarViewModel(new VehicleObjectCar()));
		RemoveCarComponentCommand = ReactiveCommand.Create<VehicleObjectCarViewModel>(x => CarComponents.Remove(x));
		AddBodySpriteCommand = ListCapacity.CreateAddCommand(
			BodySprites, VehicleObjectLoader.Constants.MaxBodySprites, () => new VehicleBodySpriteViewModel(new BodySprite()));
		RemoveBodySpriteCommand = ReactiveCommand.Create<VehicleBodySpriteViewModel>(x => BodySprites.Remove(x));
		AddBogieSpriteCommand = ListCapacity.CreateAddCommand(
			BogieSprites, VehicleObjectLoader.Constants.MaxBogieSprites, () => new VehicleBogieSpriteViewModel(new BogieSprite()));
		RemoveBogieSpriteCommand = ReactiveCommand.Create<VehicleBogieSpriteViewModel>(x => BogieSprites.Remove(x));

		CarComponents.CollectionChanged += OnCollectionChanged;
		BodySprites.CollectionChanged += OnCollectionChanged;
		BogieSprites.CollectionChanged += OnCollectionChanged;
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
	public ObservableCollection<VehicleObjectCarViewModel> CarComponents { get; }

	[Length(0, VehicleObjectLoader.Constants.MaxBodySprites)]
	public ObservableCollection<VehicleBodySpriteViewModel> BodySprites { get; }

	[Length(0, VehicleObjectLoader.Constants.MaxBogieSprites)]
	public ObservableCollection<VehicleBogieSpriteViewModel> BogieSprites { get; }

	public ReactiveCommand<Unit, Unit> AddCarComponentCommand { get; }
	public ReactiveCommand<VehicleObjectCarViewModel, Unit> RemoveCarComponentCommand { get; }
	public ReactiveCommand<Unit, Unit> AddBodySpriteCommand { get; }
	public ReactiveCommand<VehicleBodySpriteViewModel, Unit> RemoveBodySpriteCommand { get; }
	public ReactiveCommand<Unit, Unit> AddBogieSpriteCommand { get; }
	public ReactiveCommand<VehicleBogieSpriteViewModel, Unit> RemoveBogieSpriteCommand { get; }

	/// <summary>Writes the sprite lists back to the object model.</summary>
	public void SynchronizeToModel()
	{
		model.CarComponents = [.. CarComponents.Select(x => x.Model)];
		model.BodySprites = [.. BodySprites.Select(x => x.Model)];
		model.BogieSprites = [.. BogieSprites.Select(x => x.Model)];
	}

	void OnCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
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
			CarComponents.CollectionChanged -= OnCollectionChanged;
			BodySprites.CollectionChanged -= OnCollectionChanged;
			BogieSprites.CollectionChanged -= OnCollectionChanged;
		}

		disposed = true;
	}
}
