using ReactiveUI;
using System;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Reactive;
using System.Reactive.Linq;
using System.Threading.Tasks;

namespace Gui.ViewModels;

/// <summary>
/// Helpers for list editors whose item limits are part of the object file format. The limits have to be
/// enforced, not just displayed: the add command is disabled at the limit and the action itself refuses
/// to add, so the list cannot be overfilled even if the command is invoked programmatically.
/// </summary>
public static class ListCapacity
{
	/// <summary>
	/// An observable of the current item count, re-evaluated whenever the collection changes.
	/// </summary>
	public static IObservable<int> CountChanges<T>(ObservableCollection<T> items)
	{
		ArgumentNullException.ThrowIfNull(items);

		return Observable
			.FromEventPattern<NotifyCollectionChangedEventHandler, NotifyCollectionChangedEventArgs>(
				h => items.CollectionChanged += h,
				h => items.CollectionChanged -= h)
			.Select(_ => items.Count)
			.StartWith(items.Count);
	}

	/// <summary>
	/// An observable that is true while <paramref name="items"/> holds fewer than
	/// <paramref name="maxCount"/> items, re-evaluated whenever the list changes.
	/// </summary>
	public static IObservable<bool> HasCapacity<T>(ObservableCollection<T> items, int maxCount)
		=> CountChanges(items).Select(count => count < maxCount);

	/// <summary>
	/// Creates an add command for <paramref name="items"/> that is disabled once the list holds
	/// <paramref name="maxCount"/> items, and that refuses to add beyond that limit.
	/// </summary>
	public static ReactiveCommand<Unit, Unit> CreateAddCommand<T>(ObservableCollection<T> items, int maxCount, Func<T> factory)
	{
		ArgumentNullException.ThrowIfNull(items);
		ArgumentNullException.ThrowIfNull(factory);

		return ReactiveCommand.Create(
			() =>
			{
				if (items.Count < maxCount)
				{
					items.Add(factory());
				}
			},
			HasCapacity(items, maxCount));
	}

	/// <summary>
	/// Creates an async add command for <paramref name="items"/> that is disabled once the list holds
	/// <paramref name="maxCount"/> items, and that refuses to add beyond that limit.
	/// </summary>
	public static ReactiveCommand<Unit, Unit> CreateAddCommand<T>(ObservableCollection<T> items, int maxCount, Func<Task> addAsync)
	{
		ArgumentNullException.ThrowIfNull(items);
		ArgumentNullException.ThrowIfNull(addAsync);

		return ReactiveCommand.CreateFromTask(
			async () =>
			{
				if (items.Count < maxCount)
				{
					await addAsync();
				}
			},
			HasCapacity(items, maxCount));
	}
}
