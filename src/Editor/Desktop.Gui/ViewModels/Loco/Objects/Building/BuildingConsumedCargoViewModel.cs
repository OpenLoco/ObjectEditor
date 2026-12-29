using Definitions.ObjectModels.Objects.Building;
using Definitions.ObjectModels.Types;
using ReactiveUI;
using System.ComponentModel;

namespace Gui.ViewModels.Loco.Objects.Building;

[TypeConverter(typeof(ExpandableObjectConverter))]
public class BuildingConsumedCargoViewModel : ReactiveObject
{
	CargoReferenceViewModel? cargo;

	public BuildingConsumedCargoViewModel()
		: this(new BuildingConsumedCargo())
	{ }

	public BuildingConsumedCargoViewModel(BuildingConsumedCargo model)
	{
		Model = model;
		cargo = IsEmpty(model.Cargo) ? null : new CargoReferenceViewModel(model.Cargo);
	}

	[Browsable(false)]
	public BuildingConsumedCargo Model { get; }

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
	/// Amount of cargo consumed, in eighths of a unit.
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
