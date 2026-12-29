using Gui.ViewModels;
using ReactiveUI;
using ReactiveUI.Avalonia;
using System.Reactive;

using System.Diagnostics.CodeAnalysis;

namespace Gui.Views;

[UnconditionalSuppressMessage("Trimming", "IL2026", Justification = TrimmingJustifications.ViewMetadata)]
public partial class AccountWindow : ReactiveWindow<AccountViewModel>
{
	public AccountWindow()
	{
		InitializeComponent();
		_ = this.WhenActivated(d => d(ViewModel!.CloseCommand.Subscribe(Observer.Create<Unit>(_ => Close(ViewModel)))));
	}
}
