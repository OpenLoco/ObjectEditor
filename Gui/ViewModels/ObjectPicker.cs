using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Definitions.ObjectModels.Types;
using Gui.Views;
using Index;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Gui.ViewModels;

/// <summary>
/// Shows the object selection dialog and returns the header of the object the user picked, restricted to
/// the object types the caller allows. Shared by the inline reference editor and the reference list
/// editors so every place that picks an object reference behaves the same way.
/// </summary>
public static class ObjectPicker
{
	/// <summary>
	/// Prompts the user to pick an object of one of <paramref name="allowedObjectTypes"/>. Returns null
	/// when the user cancels, or when the editor knows of no object the reference may point at.
	/// </summary>
	public static async Task<ObjectModelHeader?> PickAsync(IReadOnlySet<ObjectType> allowedObjectTypes)
	{
		var owner = Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime app
			? app.MainWindow
			: null;

		if (owner is null)
		{
			return null;
		}

		var candidates = GetCandidateObjects(allowedObjectTypes);
		if (!candidates.Any())
		{
			return null;
		}

		var dialogViewModel = new ObjectSelectionWindowViewModel(candidates);
		var dialog = new ObjectSelectionWindow { DataContext = dialogViewModel };

		var result = await dialog.ShowDialog<ObjectSelectionWindowViewModel?>(owner);
		if (result?.SelectedObject is not { DatChecksum: not null } selected)
		{
			return null;
		}

		return new ObjectModelHeader(selected.DisplayName, selected.ObjectType, selected.ObjectSource, selected.DatChecksum.Value);
	}

	/// <summary>The objects known to the editor that a reference of the given types may point at.</summary>
	public static IEnumerable<ObjectIndexEntry> GetCandidateObjects(IReadOnlySet<ObjectType> allowedObjectTypes)
	{
		var objectIndex = TryGetObjectIndex();
		if (objectIndex is null)
		{
			return [];
		}

		return objectIndex.Objects
			.Where(entry => entry.DatChecksum.HasValue && allowedObjectTypes.Contains(entry.ObjectType))
			.OrderBy(entry => entry.DisplayName, StringComparer.OrdinalIgnoreCase)
			.ToArray();
	}

	static ObjectIndex? TryGetObjectIndex()
	{
		foreach (var window in App.GetOpenWindows())
		{
			if (window.DataContext is MainWindowViewModel mainWindowViewModel)
			{
				return mainWindowViewModel.EditorContext.ObjectIndex;
			}
		}

		return null;
	}
}
