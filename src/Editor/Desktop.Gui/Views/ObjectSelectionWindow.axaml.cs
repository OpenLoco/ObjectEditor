using Gui.ViewModels;
using ReactiveUI;
using ReactiveUI.Avalonia;
using System.Reactive;

using System.Diagnostics.CodeAnalysis;

namespace Gui.Views;

[UnconditionalSuppressMessage("Trimming", "IL2026", Justification = TrimmingJustifications.ViewMetadata)]
public partial class ObjectSelectionWindow : ReactiveWindow<ObjectSelectionWindowViewModel>
{
	public ObjectSelectionWindow()
	{
		InitializeComponent();
		_ = this.WhenActivated(d =>
		{
			d(ViewModel!.ConfirmCommand.Subscribe(Observer.Create<Unit>(_ => Close(ViewModel))));
			d(ViewModel!.CancelCommand.Subscribe(Observer.Create<Unit>(_ => Close(null))));
		});
	}
}
