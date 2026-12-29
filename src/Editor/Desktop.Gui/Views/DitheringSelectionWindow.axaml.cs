using Gui.ViewModels;
using ReactiveUI;
using ReactiveUI.Avalonia;
using System.Reactive;

using System.Diagnostics.CodeAnalysis;

namespace Gui.Views;

[UnconditionalSuppressMessage("Trimming", "IL2026", Justification = TrimmingJustifications.ViewMetadata)]
public partial class DitheringSelectionWindow : ReactiveWindow<DitheringSelectionWindowViewModel>
{
	public DitheringSelectionWindow()
	{
		InitializeComponent();
		_ = this.WhenActivated(d =>
		{
			d(ViewModel!.ConfirmCommand.Subscribe(Observer.Create<System.Reactive.Unit>(_ => Close(ViewModel))));
			d(ViewModel!.CancelCommand.Subscribe(Observer.Create<System.Reactive.Unit>(_ => Close(null))));
		});
	}
}