using Definitions.ObjectModels.Objects.Building;
using Definitions.ObjectModels.Types;
using ReactiveUI;
using System.ComponentModel;

namespace Gui.ViewModels.Loco.Objects.Building;

[TypeConverter(typeof(ExpandableObjectConverter))]
public class BuildingProducedCargoViewModel : ReactiveObject
{
	CargoReferenceViewModel? cargo;

	public BuildingProducedCargoViewModel()
		: this(new BuildingProducedCargo())
	{ }

	public BuildingProducedCargoViewModel(BuildingProducedCargo model)
	{
		Model = model;
		cargo = IsEmpty(model.Cargo) ? null : new CargoReferenceViewModel(model.Cargo);
	}

	[Browsable(false)]
	public BuildingProducedCargo Model { get; }

	[Browsable(false)]
	public bool HasCargo => cargo is not null && !IsEmpty(cargo.Model);

	public CargoReferenceViewModel? Cargo
	{
		get => cargo;
		set
		{
			if (ReferenceEquals(cargo, value))
			{
				return;
			}

			cargo = value;
			Model.Cargo = value?.Model ?? new ObjectModelHeader();
			this.RaisePropertyChanged();
		}
	}

	/// <summary>
	/// Minimum random value required for this cargo to be produced.
	/// </summary>
	public uint8_t ProductionThreshold
	{
		get => Model.ProductionThreshold;
		set
		{
			if (Model.ProductionThreshold != value)
			{
				Model.ProductionThreshold = value;
				this.RaisePropertyChanged();
			}
		}
	}

	/// <summary>
	/// Amount of cargo produced. For passenger cargo this is the population of the building.
	/// </summary>
	public uint8_t Quantity
	{
		get => Model.Quantity;
		set
		{
			if (Model.Quantity != value)
			{
				Model.Quantity = value;
				this.RaisePropertyChanged();
			}
		}
	}

	static bool IsEmpty(ObjectModelHeader header)
		=> string.IsNullOrWhiteSpace(header.Name) && header.DatChecksum == 0;
}
