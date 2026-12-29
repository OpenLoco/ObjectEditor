using Dat.Loaders;
using Definitions.ObjectModels.Objects.Cargo;
using Definitions.ObjectModels.Objects.Vehicle;
using ReactiveUI;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Reactive;
using System.Reactive.Linq;

using System.Diagnostics.CodeAnalysis;

namespace Gui.ViewModels.Loco.Objects.Vehicle;

/// <summary>
/// Edits the vehicle's cargo: the two cargo slots (how much of each cargo it can carry) and the sprite
/// offset used for each cargo category. The object model stores the categories and their sprite offsets
/// in two separate structures that must stay in step, so both are edited together here and written back
/// as a single consistent set.
/// </summary>
[UnconditionalSuppressMessage("Trimming", "IL2026", Justification = TrimmingJustifications.ReactiveUi)]
public class VehicleCargoViewModel : ReactiveObject, IViewModel, IDisposable
{
	readonly VehicleObject model;
	readonly CargoCategoryBudget categoryBudget = new(VehicleObjectLoader.Constants.CargoTypeSpriteOffsetsLength);
	bool disposed;
	bool synchronizing;

	public VehicleCargoViewModel(VehicleObject model)
	{
		ArgumentNullException.ThrowIfNull(model);

		this.model = model;

		var offsetStore = new CargoCategoryOffsetStore();
		CargoSlot1 = new("Cargo 1", GetMaxCargo(0), GetCategories(0), model.CargoTypeSpriteOffsets, categoryBudget, offsetStore);
		CargoSlot2 = new("Cargo 2", GetMaxCargo(1), GetCategories(1), model.CargoTypeSpriteOffsets, categoryBudget, offsetStore);

		CargoSlot1.Changed += OnSlotChanged;
		CargoSlot2.Changed += OnSlotChanged;
	}

	uint8_t GetMaxCargo(int index)
		=> index < model.MaxCargo.Count ? model.MaxCargo[index] : (uint8_t)0;

	IEnumerable<CargoCategory> GetCategories(int index)
		=> index < model.CompatibleCargoCategories.Length && model.CompatibleCargoCategories[index] != null
			? model.CompatibleCargoCategories[index]
			: [];

	public string DisplayName
		=> "Cargo";

	public CargoSlotViewModel CargoSlot1 { get; }

	public CargoSlotViewModel CargoSlot2 { get; }

	/// <summary>
	/// How many of the two cargo slots are in use. Derived from the slots, and written to the object
	/// model on save, so it is shown read-only.
	/// </summary>
	public uint8_t NumSimultaneousCargoTypes
		=> (uint8_t)((CargoSlot1.HasCargo ? 1 : 0) + (CargoSlot2.HasCargo ? 1 : 0));

	/// <summary>The maximum number of cargo slots, from the object file format.</summary>
	public static int MaxCargoSlots
		=> VehicleObjectLoader.Constants.MaxCompatibleCargoCategories;

	/// <summary>
	/// The maximum number of cargo categories across both slots, from the object file format. The sprite
	/// offset table is shared by the slots, so this is a total rather than a per-slot limit.
	/// </summary>
	public static int MaxCargoCategories
		=> VehicleObjectLoader.Constants.CargoTypeSpriteOffsetsLength;

	/// <summary>The shared category budget, for the view's counter label.</summary>
	public CargoCategoryBudget CategoryBudget
		=> categoryBudget;

	void OnSlotChanged(object? sender, EventArgs e)
	{
		if (synchronizing)
		{
			return;
		}

		SynchronizeToModel();
		this.RaisePropertyChanged(nameof(NumSimultaneousCargoTypes));
	}

	/// <summary>Writes both cargo slots back to the object model.</summary>
	public void SynchronizeToModel()
	{
		if (synchronizing)
		{
			return;
		}

		synchronizing = true;
		try
		{
			EnsureModelCargoSlots();

			model.MaxCargo[0] = CargoSlot1.MaxCargo;
			model.MaxCargo[1] = CargoSlot2.MaxCargo;
			model.CompatibleCargoCategories[0] = [.. CargoSlot1.Categories.Select(x => x.Category)];
			model.CompatibleCargoCategories[1] = [.. CargoSlot2.Categories.Select(x => x.Category)];

			// The sprite offsets are a dictionary keyed by category, and the loader requires an entry for
			// every category in use. Rebuild it in place so the slots keep a valid reference to it.
			model.CargoTypeSpriteOffsets.Clear();
			foreach (var (category, offset) in CargoSlot1.BuildSpriteOffsets(CargoSlot2))
			{
				model.CargoTypeSpriteOffsets[category] = offset;
			}

			model.NumSimultaneousCargoTypes = NumSimultaneousCargoTypes;
		}
		finally
		{
			synchronizing = false;
		}
	}

	/// <summary>
	/// Makes sure the model has both cargo slots, so writing to them cannot fail on a partially
	/// populated object.
	/// </summary>
	void EnsureModelCargoSlots()
	{
		while (model.MaxCargo.Count < 2)
		{
			model.MaxCargo.Add(0);
		}

		if (model.CompatibleCargoCategories.Length < 2)
		{
			var categories = new List<CargoCategory>[2];
			for (var i = 0; i < categories.Length; ++i)
			{
				categories[i] = i < model.CompatibleCargoCategories.Length && model.CompatibleCargoCategories[i] != null
					? model.CompatibleCargoCategories[i]
					: [];
			}

			model.CompatibleCargoCategories = categories;
		}

		for (var i = 0; i < model.CompatibleCargoCategories.Length; ++i)
		{
			model.CompatibleCargoCategories[i] ??= [];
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
			CargoSlot1.Changed -= OnSlotChanged;
			CargoSlot2.Changed -= OnSlotChanged;
			CargoSlot1.Dispose();
			CargoSlot2.Dispose();
		}

		disposed = true;
	}
}

/// <summary>
/// One of the vehicle's two cargo slots: how much of the cargo it carries, and which cargo categories
/// (with their sprite offsets) belong to it.
/// </summary>
[UnconditionalSuppressMessage("Trimming", "IL2026", Justification = TrimmingJustifications.ReactiveUi)]
public class CargoSlotViewModel : ReactiveObject, IDisposable
{
	readonly Dictionary<CargoCategory, uint8_t> spriteOffsets;
	readonly CargoCategoryBudget budget;
	readonly CargoCategoryOffsetStore offsetStore;
	bool disposed;

	uint8_t maxCargo;
	CargoCategoryEntryViewModel? selectedCategory;

	public CargoSlotViewModel(
		string displayName,
		uint8_t maxCargo,
		IEnumerable<CargoCategory> categories,
		Dictionary<CargoCategory, uint8_t> spriteOffsets,
		CargoCategoryBudget budget,
		CargoCategoryOffsetStore offsetStore)
	{
		ArgumentNullException.ThrowIfNull(categories);
		ArgumentNullException.ThrowIfNull(spriteOffsets);
		ArgumentNullException.ThrowIfNull(budget);
		ArgumentNullException.ThrowIfNull(offsetStore);

		DisplayName = displayName;
		this.maxCargo = maxCargo;
		this.spriteOffsets = spriteOffsets;
		this.budget = budget;
		this.offsetStore = offsetStore;

		Categories = [with(categories.Select(c => new CargoCategoryEntryViewModel(c, spriteOffsets.GetValueOrDefault(c), offsetStore)))];
		foreach (var category in Categories)
		{
			category.PropertyChanged += OnCategoryChanged;
		}

		Categories.CollectionChanged += OnCategoriesChanged;
		budget.Register(this);

		AddCategoryCommand = ReactiveCommand.Create(
			AddCategory,
			budget.WhenAnyValue(x => x.HasCapacity));
		RemoveCategoryCommand = ReactiveCommand.Create(RemoveCategory, this.WhenAnyValue(x => x.SelectedCategory).Select(x => x != null));
	}

	public event EventHandler? Changed;

	public string DisplayName { get; }

	/// <summary>How much of this cargo the vehicle can carry. Zero means the slot is unused.</summary>
	public uint8_t MaxCargo
	{
		get => maxCargo;
		set
		{
			if (maxCargo == value)
			{
				return;
			}

			maxCargo = value;
			this.RaisePropertyChanged();
			this.RaisePropertyChanged(nameof(HasCargo));
			Changed?.Invoke(this, EventArgs.Empty);
		}
	}

	public bool HasCargo
		=> MaxCargo > 0;

	public ObservableCollection<CargoCategoryEntryViewModel> Categories { get; }

	public CargoCategoryEntryViewModel? SelectedCategory
	{
		get => selectedCategory;
		set => this.RaiseAndSetIfChanged(ref selectedCategory, value);
	}

	public ReactiveCommand<Unit, Unit> AddCategoryCommand { get; }

	public ReactiveCommand<Unit, Unit> RemoveCategoryCommand { get; }

	/// <summary>
	/// Builds the object model's cargo-category-to-sprite-offset dictionary from this slot and any other
	/// slots, so every category in use has exactly one offset.
	/// </summary>
	public Dictionary<CargoCategory, uint8_t> BuildSpriteOffsets(params CargoSlotViewModel[] otherSlots)
	{
		var offsets = new Dictionary<CargoCategory, uint8_t>();

		foreach (var slot in otherSlots.Prepend(this))
		{
			foreach (var entry in slot.Categories)
			{
				offsets[entry.Category] = entry.Offset;
			}
		}

		return offsets;
	}

	void AddCategory()
	{
		if (!budget.HasCapacity)
		{
			return;
		}

		// Pick the first named category that is not already used by this slot, so adding a row gives a
		// sensible starting value rather than a duplicate.
		var used = Categories.Select(x => x.Category).ToHashSet();
		var category = Enum.GetValues<CargoCategory>()
			.Where(x => x is not CargoCategory.None and not CargoCategory.NULL && !used.Contains(x))
			.FirstOrDefault(CargoCategory.None);

		var entry = new CargoCategoryEntryViewModel(category, spriteOffsets.GetValueOrDefault(category), offsetStore);
		entry.PropertyChanged += OnCategoryChanged;
		Categories.Add(entry);
		SelectedCategory = entry;
	}

	void RemoveCategory()
	{
		if (SelectedCategory != null)
		{
			_ = Categories.Remove(SelectedCategory);
		}
	}

	void OnCategoriesChanged(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e)
	{
		if (e.OldItems != null)
		{
			foreach (CargoCategoryEntryViewModel entry in e.OldItems)
			{
				entry.PropertyChanged -= OnCategoryChanged;
				entry.Dispose();
			}
		}

		if (e.NewItems != null)
		{
			foreach (CargoCategoryEntryViewModel entry in e.NewItems)
			{
				entry.PropertyChanged += OnCategoryChanged;
			}
		}

		Changed?.Invoke(this, EventArgs.Empty);
		budget.NotifyCapacityChanged();
	}

	void OnCategoryChanged(object? sender, PropertyChangedEventArgs e)
		=> Changed?.Invoke(this, EventArgs.Empty);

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
			Categories.CollectionChanged -= OnCategoriesChanged;
			foreach (var category in Categories)
			{
				category.PropertyChanged -= OnCategoryChanged;
				category.Dispose();
			}

			budget.Unregister(this);
		}

		disposed = true;
	}
}

/// <summary>
/// Tracks how many cargo categories the vehicle's slots use in total. The object file stores one sprite
/// offset per category in a fixed-size table shared by both slots, so the limit applies across the slots
/// rather than to each one individually.
/// </summary>
public sealed class CargoCategoryBudget : ReactiveObject
{
	readonly HashSet<CargoSlotViewModel> slots = [];
	readonly int maxCount;

	public CargoCategoryBudget(int maxCount)
	{
		this.maxCount = maxCount;
	}

	/// <summary>The number of categories in use across all registered slots.</summary>
	public int UsedCount
		=> slots.Sum(x => x.Categories.Count);

	/// <summary>True while there is room for another category in the shared sprite offset table.</summary>
	public bool HasCapacity
		=> UsedCount < maxCount;

	/// <summary>The number of categories in use against the shared limit, for the view's counter label.</summary>
	public string Summary
		=> $"{UsedCount} of {maxCount} categories used across both slots";

	internal void Register(CargoSlotViewModel slot)
	{
		_ = slots.Add(slot);
		NotifyCapacityChanged();
	}

	internal void Unregister(CargoSlotViewModel slot)
	{
		_ = slots.Remove(slot);
		NotifyCapacityChanged();
	}

	/// <summary>Re-evaluates <see cref="HasCapacity"/>; called when a slot's categories change.</summary>
	internal void NotifyCapacityChanged()
	{
		this.RaisePropertyChanged(nameof(HasCapacity));
		this.RaisePropertyChanged(nameof(Summary));
	}
}

/// <summary>
/// A single cargo category in a cargo slot, together with the sprite offset used to draw it. The
/// offset is backed by a shared <see cref="CargoCategoryOffsetState"/> so duplicate categories in both
/// slots stay in sync.
/// </summary>
public class CargoCategoryEntryViewModel : ReactiveObject, IDisposable
{
	readonly CargoCategoryOffsetStore offsetStore;
	CargoCategory category;
	CargoCategoryOffsetState offsetState;
	bool disposed;

	public CargoCategoryEntryViewModel(CargoCategory category, uint8_t offset)
		: this(category, offset, new CargoCategoryOffsetStore())
	{ }

	public CargoCategoryEntryViewModel(CargoCategory category, uint8_t offset, CargoCategoryOffsetStore offsetStore)
	{
		ArgumentNullException.ThrowIfNull(offsetStore);

		this.offsetStore = offsetStore;
		this.category = category;
		offsetState = offsetStore.Get(category, offset);
		offsetState.PropertyChanged += OnOffsetStateChanged;
	}

	/// <summary>The named cargo categories, for the category picker. Mods may use values outside this set.</summary>
	public IReadOnlyList<CargoCategory> AvailableCategories { get; } = Enum.GetValues<CargoCategory>();

	/// <summary>The named cargo category. Mods may use values outside the named set; use <see cref="Override"/> for those.</summary>
	public CargoCategory Category
	{
		get => category;
		set
		{
			if (category == value)
			{
				return;
			}

			var previousOffset = offsetState.Offset;
			offsetState.PropertyChanged -= OnOffsetStateChanged;
			category = value;
			offsetState = offsetStore.Get(category, previousOffset);
			offsetState.PropertyChanged += OnOffsetStateChanged;
			this.RaisePropertyChanged();
			this.RaisePropertyChanged(nameof(Override));
			this.RaisePropertyChanged(nameof(Offset));
		}
	}

	/// <summary>The raw category value, allowing categories that are not in the named enum.</summary>
	public uint16_t Override
	{
		get => (uint16_t)category;
		set => Category = (CargoCategory)value;
	}

	/// <summary>The sprite offset used when drawing this cargo category.</summary>
	public uint8_t Offset
	{
		get => offsetState.Offset;
		set => offsetState.Offset = value;
	}

	void OnOffsetStateChanged(object? sender, PropertyChangedEventArgs e)
	{
		if (e.PropertyName == nameof(CargoCategoryOffsetState.Offset))
		{
			this.RaisePropertyChanged(nameof(Offset));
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
			offsetState.PropertyChanged -= OnOffsetStateChanged;
		}

		disposed = true;
	}
}
