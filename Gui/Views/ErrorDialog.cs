using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using MsBox.Avalonia;
using MsBox.Avalonia.Dto;
using MsBox.Avalonia.Enums;
using System.Threading.Tasks;

namespace Gui.Views;

public static class ErrorDialog
{
	/// <summary>Shows a modal error dialog owned by the main window, so the user must acknowledge the
	/// failure before continuing to interact with the editor.</summary>
	public static async Task ShowAsync(string title, string message)
	{
		var box = MessageBoxManager.GetMessageBoxStandard(new MessageBoxStandardParams
		{
			ContentTitle = title,
			ContentMessage = message,
			ButtonDefinitions = ButtonEnum.Ok,
			Icon = Icon.Error,
			WindowStartupLocation = WindowStartupLocation.CenterOwner,
			Topmost = true,
			ShowInCenter = true,
			SizeToContent = SizeToContent.WidthAndHeight,
			MinHeight = 170,
		});

		var owner = Application.Current?.ApplicationLifetime switch
		{
			IClassicDesktopStyleApplicationLifetime desktop => desktop.MainWindow,
			_ => null,
		};

		if (owner == null)
		{
			_ = await box.ShowAsync();
		}
		else
		{
			_ = await box.ShowWindowDialogAsync(owner);
		}
	}
}
