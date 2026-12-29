using Gui.ViewModels;
using ReactiveUI;
using ReactiveUI.Avalonia;

using System.Diagnostics.CodeAnalysis;

namespace Gui.Views;

[UnconditionalSuppressMessage("Trimming", "IL2026", Justification = TrimmingJustifications.ViewMetadata)]
public partial class MainWindow : ReactiveWindow<MainWindowViewModel>
{
	public MainWindow()
	{
		InitializeComponent();
		_ = this.WhenActivated(action => action(ViewModel!.OpenEditorSettingsWindow.RegisterHandler(this.DoShowDialogAsync<EditorSettingsWindowViewModel, EditSettingsWindow>)));
		_ = this.WhenActivated(action => action(ViewModel!.OpenLogWindow.RegisterHandler(this.DoShow<LogWindowViewModel, LogWindow>)));
		_ = this.WhenActivated(action => action(ViewModel!.OpenAccountWindow.RegisterHandler(this.DoShowDialogAsync<AccountViewModel, AccountWindow>)));
		_ = this.WhenActivated(action => action(ViewModel!.OpenNewObjectWizard.RegisterHandler(this.DoShowDialogAsync<NewObjectWizardViewModel, NewObjectWizardWindow>)));
	}
}
