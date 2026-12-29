using Definitions.ObjectModels.Objects.Cargo;
using ReactiveUI;
using System.Collections.Generic;

namespace Gui.ViewModels.Loco.Objects.Vehicle;

/// <summary>
/// Shares one sprite-offset value per cargo category across every slot that uses the category. The
/// object model stores a single offset per category, so duplicate categories in both slots must show
/// and edit the same value rather than silently discarding one slot's edits.
/// </summary>
public sealed class CargoCategoryOffsetStore
{
	readonly Dictionary<CargoCategory, CargoCategoryOffsetState> states = [];

	public CargoCategoryOffsetState Get(CargoCategory category, uint8_t initialOffset = 0)
	{
		if (!states.TryGetValue(category, out var state))
		{
			state = new CargoCategoryOffsetState(category, initialOffset);
			states[category] = state;
		}

		return state;
	}
}

/// <summary>
/// The shared sprite offset for one cargo category. Each cargo category entry binding to the same
/// category observes the same state object, so editing the offset in either slot updates both.
/// </summary>
public sealed class CargoCategoryOffsetState : ReactiveObject
{
	uint8_t offset;

	public CargoCategoryOffsetState(CargoCategory category, uint8_t offset)
	{
		Category = category;
		this.offset = offset;
	}

	public CargoCategory Category { get; }

	public uint8_t Offset
	{
		get => offset;
		set
		{
			if (offset == value)
			{
				return;
			}

			offset = value;
			this.RaisePropertyChanged();
		}
	}
}
