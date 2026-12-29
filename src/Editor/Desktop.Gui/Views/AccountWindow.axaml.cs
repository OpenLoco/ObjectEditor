using Gui.ViewModels;
using ReactiveUI;
using ReactiveUI.Avalonia;
using System.Reactive;

namespace Gui.Views;

public partial class AccountWindow : ReactiveWindow<AccountViewModel>
{
	public AccountWindow()
	{
		InitializeComponent();
		_ = this.WhenActivated(d => d(ViewModel!.CloseCommand.Subscribe(Observer.Create<Unit>(_ => Close(ViewModel)))));
	}
}
