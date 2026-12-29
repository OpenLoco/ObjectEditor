using Common;
using Dat.Loaders;
using Definitions.ObjectModels.Objects.Vehicle;
using Definitions.ObjectModels.Types;
using PropertyModels.ComponentModel.DataAnnotations;
using ReactiveUI;
using System;
using System.Collections.Specialized;
using System.ComponentModel.DataAnnotations;
using System.Reactive;
using System.Threading.Tasks;

using System.Diagnostics.CodeAnalysis;

namespace Gui.ViewModels.Loco.Objects.Vehicle;

/// <summary>
/// Edits the objects a vehicle depends on: the track or road it runs on, its rack rail, the vehicles it
/// can be coupled to, and the track extras it requires.
/// </summary>
[UnconditionalSuppressMessage("Trimming", "IL2026", Justification = TrimmingJustifications.DataAnnotations)]
public class VehicleDependenciesViewModel : ReactiveObject, IViewModel, IDisposable
{
	readonly VehicleObject model;
	bool disposed;

	TrackOrRoadReferenceViewModel? roadOrTrackType;
	TrackExtraReferenceViewModel? rackRail;

	public VehicleDependenciesViewModel(VehicleObject model)
	{
		ArgumentNullException.ThrowIfNull(model);

		this.model = model;

		CompatibleVehicles = new(model.CompatibleVehicles, h => new VehicleReferenceViewModel(h), list => model.CompatibleVehicles = [.. list]);
		RequiredTrackExtras = new(model.RequiredTrackExtras, h => new TrackExtraReferenceViewModel(h), list => model.RequiredTrackExtras = [.. list]);

		roadOrTrackType = model.RoadOrTrackType is { } roadOrTrackTypeModel ? new(roadOrTrackTypeModel) : null;
		rackRail = model.RackRail is { } rackRailModel ? new(rackRailModel) : null;

		RoadOrTrackTypeEditor = new ObjectReferenceEntryViewModel(
			() => RoadOrTrackType,
			typeof(TrackOrRoadReferenceViewModel),
			reference => RoadOrTrackType = reference as TrackOrRoadReferenceViewModel);
		RackRailEditor = new ObjectReferenceEntryViewModel(
			() => RackRail,
			typeof(TrackExtraReferenceViewModel),
			reference => RackRail = reference as TrackExtraReferenceViewModel);

		AddCompatibleVehicleCommand = ListCapacity.CreateAddCommand(
			CompatibleVehicles, VehicleObjectLoader.Constants.CompatibleVehicleCount, AddCompatibleVehicleAsync);
		RemoveCompatibleVehicleCommand = ReactiveCommand.Create<VehicleReferenceViewModel>(x => CompatibleVehicles.Remove(x));
		AddRequiredTrackExtraCommand = ListCapacity.CreateAddCommand(
			RequiredTrackExtras, VehicleObjectLoader.Constants.RequiredTrackExtrasCount, AddRequiredTrackExtraAsync);
		RemoveRequiredTrackExtraCommand = ReactiveCommand.Create<TrackExtraReferenceViewModel>(x => RequiredTrackExtras.Remove(x));

		PickRoadOrTrackTypeCommand = ReactiveCommand.CreateFromTask(PickRoadOrTrackTypeAsync);
		ClearRoadOrTrackTypeCommand = ReactiveCommand.Create(() => { RoadOrTrackType = null; });
		PickRackRailCommand = ReactiveCommand.CreateFromTask(PickRackRailAsync);
		ClearRackRailCommand = ReactiveCommand.Create(() => { RackRail = null; });

		CompatibleVehicles.CollectionChanged += OnReferenceListChanged;
		RequiredTrackExtras.CollectionChanged += OnReferenceListChanged;
	}

	public string DisplayName
		=> "Dependencies";

	/// <summary>The maximum number of compatible vehicles, from the object file format.</summary>
	public static int MaxCompatibleVehicles
		=> VehicleObjectLoader.Constants.CompatibleVehicleCount;

	/// <summary>The maximum number of required track extras, from the object file format.</summary>
	public static int MaxRequiredTrackExtras
		=> VehicleObjectLoader.Constants.RequiredTrackExtrasCount;

	/// <summary>Compatible vehicle count against its limit, for the view's counter label.</summary>
	public string CompatibleVehiclesSummary
		=> $"{CompatibleVehicles.Count} of {MaxCompatibleVehicles}";

	/// <summary>Required track extra count against its limit, for the view's counter label.</summary>
	public string RequiredTrackExtrasSummary
		=> $"{RequiredTrackExtras.Count} of {MaxRequiredTrackExtras}";

	[ConditionTarget]
	public bool AnyRoadOrTrackType
	{
		get => model.Flags.HasFlag(VehicleObjectFlags.AnyRoadType);
		set
		{
			model.Flags = model.Flags.ToggleFlag(VehicleObjectFlags.AnyRoadType, value);

			if (roadOrTrackType == null && model.Flags.HasFlag(VehicleObjectFlags.AnyRoadType))
			{
				RoadOrTrackType = new TrackOrRoadReferenceViewModel { ObjectType = ObjectType.Road };
			}

			this.RaisePropertyChanged();
		}
	}

	[ConditionTarget]
	[PropertyVisibilityCondition(nameof(AnyRoadOrTrackType), false)]
	public TrackOrRoadReferenceViewModel? RoadOrTrackType
	{
		get => roadOrTrackType;
		set
		{
			roadOrTrackType = value;
			model.RoadOrTrackType = value?.Model;
			this.RaisePropertyChanged();
			this.RaisePropertyChanged(nameof(RoadOrTrackTypeName));
			RoadOrTrackTypeEditor?.Refresh();
		}
	}

	/// <summary>The inline pick/clear/manual reference editor for <see cref="RoadOrTrackType"/>.</summary>
	public ObjectReferenceEntryViewModel RoadOrTrackTypeEditor { get; }

	/// <summary>The name of the track or road object, or a placeholder when unset.</summary>
	public string RoadOrTrackTypeName
		=> string.IsNullOrWhiteSpace(RoadOrTrackType?.Name) ? "(none)" : RoadOrTrackType!.Name;

	[ConditionTarget]
	public bool HasRackRail
	{
		get => model.Flags.HasFlag(VehicleObjectFlags.RackRail);
		set
		{
			model.Flags = model.Flags.ToggleFlag(VehicleObjectFlags.RackRail, value);

			if (rackRail == null && model.Flags.HasFlag(VehicleObjectFlags.RackRail))
			{
				RackRail = new TrackExtraReferenceViewModel();
			}

			this.RaisePropertyChanged();
		}
	}

	[ConditionTarget]
	[PropertyVisibilityCondition(nameof(HasRackRail), true)]
	public TrackExtraReferenceViewModel? RackRail
	{
		get => rackRail;
		set
		{
			rackRail = value;
			model.RackRail = value?.Model;
			this.RaisePropertyChanged();
			this.RaisePropertyChanged(nameof(RackRailName));
			RackRailEditor?.Refresh();
		}
	}

	/// <summary>The inline pick/clear/manual reference editor for <see cref="RackRail"/>.</summary>
	public ObjectReferenceEntryViewModel RackRailEditor { get; }

	/// <summary>The name of the rack rail object, or a placeholder when unset.</summary>
	public string RackRailName
		=> string.IsNullOrWhiteSpace(RackRail?.Name) ? "(none)" : RackRail!.Name;

	[Length(0, VehicleObjectLoader.Constants.CompatibleVehicleCount)]
	public ObjectReferenceList<VehicleReferenceViewModel> CompatibleVehicles { get; }

	[Length(0, VehicleObjectLoader.Constants.RequiredTrackExtrasCount)]
	public ObjectReferenceList<TrackExtraReferenceViewModel> RequiredTrackExtras { get; }

	public ReactiveCommand<Unit, Unit> AddCompatibleVehicleCommand { get; }
	public ReactiveCommand<VehicleReferenceViewModel, Unit> RemoveCompatibleVehicleCommand { get; }
	public ReactiveCommand<Unit, Unit> AddRequiredTrackExtraCommand { get; }
	public ReactiveCommand<TrackExtraReferenceViewModel, Unit> RemoveRequiredTrackExtraCommand { get; }
	public ReactiveCommand<Unit, Unit> PickRoadOrTrackTypeCommand { get; }
	public ReactiveCommand<Unit, Unit> ClearRoadOrTrackTypeCommand { get; }
	public ReactiveCommand<Unit, Unit> PickRackRailCommand { get; }
	public ReactiveCommand<Unit, Unit> ClearRackRailCommand { get; }

	/// <summary>Writes the reference lists back to the object model.</summary>
	public void SynchronizeToModel()
	{
		CompatibleVehicles.Synchronize();
		RequiredTrackExtras.Synchronize();

		RaiseReferenceSummaries();
	}

	void OnReferenceListChanged(object? sender, NotifyCollectionChangedEventArgs e)
		=> RaiseReferenceSummaries();

	void RaiseReferenceSummaries()
	{
		this.RaisePropertyChanged(nameof(CompatibleVehiclesSummary));
		this.RaisePropertyChanged(nameof(RequiredTrackExtrasSummary));
	}

	async Task AddCompatibleVehicleAsync()
	{
		if (CompatibleVehicles.Count >= MaxCompatibleVehicles)
		{
			return;
		}

		var header = await ObjectPicker.PickAsync(new VehicleReferenceViewModel().AllowedObjectTypes);
		if (header != null && CompatibleVehicles.Count < MaxCompatibleVehicles)
		{
			CompatibleVehicles.Add(new VehicleReferenceViewModel(header));
		}
	}

	async Task AddRequiredTrackExtraAsync()
	{
		if (RequiredTrackExtras.Count >= MaxRequiredTrackExtras)
		{
			return;
		}

		var header = await ObjectPicker.PickAsync(new TrackExtraReferenceViewModel().AllowedObjectTypes);
		if (header != null && RequiredTrackExtras.Count < MaxRequiredTrackExtras)
		{
			RequiredTrackExtras.Add(new TrackExtraReferenceViewModel(header));
		}
	}

	async Task PickRoadOrTrackTypeAsync()
	{
		var header = await ObjectPicker.PickAsync(new TrackOrRoadReferenceViewModel().AllowedObjectTypes);
		if (header != null)
		{
			RoadOrTrackType = new TrackOrRoadReferenceViewModel(header);
		}
	}

	async Task PickRackRailAsync()
	{
		var header = await ObjectPicker.PickAsync(new TrackExtraReferenceViewModel().AllowedObjectTypes);
		if (header != null)
		{
			RackRail = new TrackExtraReferenceViewModel(header);
		}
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
			CompatibleVehicles.CollectionChanged -= OnReferenceListChanged;
			RequiredTrackExtras.CollectionChanged -= OnReferenceListChanged;
		}

		disposed = true;
	}
}
