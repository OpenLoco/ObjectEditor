namespace Gui;

internal static class TrimmingJustifications
{
	public const string ReactiveUi = "ReactiveUI expression-based APIs are annotated RequiresUnreferencedCode. The editor preserves view-model metadata for trimming and verifies these paths in trimmed smoke tests.";
	public const string DataAnnotations = "LengthAttribute/MaxLengthAttribute only use reflection for non-ICollection types. These properties are List<T>/BindingList<T>/ObservableCollection<T> (ICollection) and object-model metadata is preserved for trimming.";
	public const string BindingList = "BindingList<T> uses PropertyDescriptors for ListChanged notifications. View-model and object-model metadata exposed to the property grid is preserved for trimming.";
	public const string ReactiveUiAndDataAnnotations = "This view model uses ReactiveUI expression APIs and DataAnnotations Length/MaxLength attributes annotated RequiresUnreferencedCode. View-model and object-model metadata is preserved for trimming and verified by smoke tests.";
	public const string ViewMetadata = "ReactiveUI WhenActivated uses reflection-based view binding metadata. Views and view-model properties are preserved for trimming and verified by smoke tests.";
}
