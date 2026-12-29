using Avalonia;
using Avalonia.Headless;
using Gui;
using ReactiveUI;
using ReactiveUI.Avalonia;

[assembly: AvaloniaTestApplication(typeof(Tests.TestAppBuilder))]

namespace Tests;

/// <summary>
/// Headless Avalonia application used by <c>[AvaloniaTest]</c> tests. View-models such as
/// <see cref="Gui.ViewModels.Graphics.ImageTableViewModel"/> need Avalonia platform services because they
/// create bitmaps and dispatcher timers.
/// </summary>
public static class TestAppBuilder
{
	public static AppBuilder BuildAvaloniaApp()
		=> AppBuilder.Configure<App>()
			.UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
			.UseSkia()
			.UseReactiveUI(_ =>
			{
				// ReactiveUiTestSetup builds ReactiveUI before the headless app starts, so UseReactiveUI
				// skips its own BuildApp and never applies the Avalonia scheduler.
				RxSchedulers.MainThreadScheduler = AvaloniaScheduler.Instance;
			});
}
