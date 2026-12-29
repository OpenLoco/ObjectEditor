using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;

namespace Gui;

internal static class BindingListExtensions
{
	[UnconditionalSuppressMessage("Trimming", "IL2026", Justification = TrimmingJustifications.BindingList)]
	public static BindingList<T> ToBindingListSafe<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)] T>(this IEnumerable<T> source)
		=> new([.. source]);
}
