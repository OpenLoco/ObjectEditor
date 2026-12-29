using Avalonia;
using Avalonia.Logging;
using ReactiveUI.Avalonia;
using System;
using System.CommandLine;
using System.Linq;

namespace Gui;

class Program
{
	// Initialization code. Don't use any Avalonia, third-party APIs or any
	// SynchronizationContext-reliant code before AppMain is called: things aren't initialized
	// yet and stuff might break.
	[STAThread]
	public static void Main(string[] args)
	{
		if (args.Contains("--self-test"))
		{
			Environment.Exit(TrimmingSmokeTest.Run());
		}

		_ = ParseArgs(args);
		_ = BuildAvaloniaApp()
			.StartWithClassicDesktopLifetime(args);
	}

	static int ParseArgs(string[] args)
	{
		var allowAdminOption = new Option<bool>("--allow-admin-because-i-know-i-am-doing-the-wrong-thing")
		{
			Description = "Allows you to run the editor as admin. There is no reason to do so.",
		};

		var rootCommand = new RootCommand("OpenLoco Object Editor")
		{
			allowAdminOption
		};

		rootCommand.SetAction(parseResult =>
		{
			var allowAdminMode = parseResult.GetValue(allowAdminOption);
			Console.WriteLine($"isAdminAllowed: {allowAdminMode}");
			if (!allowAdminMode && Common.PlatformSpecific.RunningAsAdmin())
			{
				Console.Error.WriteLine("This application should not be run with elevated privileges. Please run it as a regular user.");
				Environment.Exit(-1);
			}

			return 0;
		});

		return rootCommand.Parse(args).Invoke();
	}

	// Avalonia configuration, don't remove; also used by visual designer.
	public static AppBuilder BuildAvaloniaApp()
		=> AppBuilder.Configure<App>()
			.UsePlatformDetect()
			.WithInterFont()
			.LogToTrace(LogEventLevel.Verbose, LogArea.Binding)
			.UseReactiveUI(_ => { });
}
