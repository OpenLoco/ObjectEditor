using Avalonia.Controls;
using MsBox.Avalonia;
using MsBox.Avalonia.Dto;
using MsBox.Avalonia.Enums;
using System.Threading.Tasks;

namespace Gui.Services;

public interface IUserDialogs
{
	Task<bool> ConfirmAsync(string title, string message);
}

public sealed class MessageBoxUserDialogs : IUserDialogs
{
	public async Task<bool> ConfirmAsync(string title, string message)
	{
		var box = MessageBoxManager.GetMessageBoxStandard(new MessageBoxStandardParams
		{
			ContentTitle = title,
			ContentHeader = title,
			ContentMessage = message,
			ButtonDefinitions = ButtonEnum.YesNo,
			Icon = Icon.Warning,
			WindowStartupLocation = WindowStartupLocation.CenterOwner,
			Topmost = true,
			SizeToContent = SizeToContent.WidthAndHeight,
			ShowInCenter = true,
		});

		return await box.ShowAsync() == ButtonResult.Yes;
	}
}
