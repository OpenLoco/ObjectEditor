using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Gui.ViewModels;
using System;
using System.Diagnostics.CodeAnalysis;

namespace Gui;

public class ViewLocator : IDataTemplate
{
	[UnconditionalSuppressMessage("Trimming", "IL2057", Justification = "Views follow the ViewModel->View naming convention and are all preserved by the ObjectEditor trimmer root.")]
	[UnconditionalSuppressMessage("Trimming", "IL2072", Justification = "View types and their parameterless constructors are preserved by the ObjectEditor trimmer root.")]
	public Control Build(object? data)
	{
		if (data == null)
		{
			return new TextBlock { Text = "<object passed in was null>" };
		}

		var name = data.GetType().FullName!.Replace("ViewModel", "View");
		var type = Type.GetType(name);

		if (type != null)
		{
			return (Control)Activator.CreateInstance(type)!;
		}

		return new TextBlock { Text = "Not Found: " + name };
	}

	public bool Match(object? data)
		=> data is ViewModelBase;
}
