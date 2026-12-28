using Avalonia.Media.Imaging;
using Avalonia.Threading;
using ReactiveUI;
using System;

namespace Gui.ViewModels.Loco.SCV5;

/// <summary>
/// Owns the 3D scene, orbit camera, software renderer and auto-rotation loop for a save-game/scenario map.
/// The scene is built once per load and the render loop only runs while the viewport is active and visible.
/// </summary>
public sealed class Map3DViewModel : ReactiveObject, IDisposable
{
	public const int FrameIntervalMilliseconds = 40;
	public const float AutoRotateRadiansPerTick = 0.01f;
	public const float OrbitRadiansPerPixel = 0.008f;
	public const float ZoomInFactor = 0.88f;
	public const int DefaultViewportWidth = 640;
	public const int DefaultViewportHeight = 480;
	public const int MaxViewportSize = 2048;

	readonly Map3DRenderer renderer = new();
	Map3DScene? scene;
	WriteableBitmap? bitmap;
	DispatcherTimer? timer;
	bool isAutoRotating = true;
	bool isActive;
	int viewportWidth = DefaultViewportWidth;
	int viewportHeight = DefaultViewportHeight;
	bool disposed;

	public Map3DCamera Camera { get; } = new();

	public ReactiveCommand<System.Reactive.Unit, System.Reactive.Unit> ResetViewCommand { get; }

	public event EventHandler? FrameRendered;

	public Map3DViewModel()
	{
		ResetViewCommand = ReactiveCommand.Create(ResetView);
	}

	public Map3DScene? Scene
	{
		get => scene;
		private set => this.RaiseAndSetIfChanged(ref scene, value);
	}

	public bool HasScene => scene is not null;

	public WriteableBitmap? Bitmap
	{
		get => bitmap;
		private set => this.RaiseAndSetIfChanged(ref bitmap, value);
	}

	public int ViewportWidth => viewportWidth;

	public int ViewportHeight => viewportHeight;

	public bool IsAutoRotating
	{
		get => isAutoRotating;
		set
		{
			var changed = isAutoRotating != value;
			_ = this.RaiseAndSetIfChanged(ref isAutoRotating, value);
			if (changed)
			{
				UpdateRenderLoop();
			}
		}
	}

	/// <summary>
	/// Set by the viewport control. While inactive no frames or timers are produced.
	/// </summary>
	public bool IsActive
	{
		get => isActive;
		set
		{
			var changed = isActive != value;
			_ = this.RaiseAndSetIfChanged(ref isActive, value);
			if (!changed)
			{
				return;
			}

			UpdateRenderLoop();
			if (value)
			{
				Render();
			}
		}
	}

	public bool IsRenderLoopRunning => timer is { IsEnabled: true };

	public void LoadScene(Map3DScene? scene)
	{
		if (disposed)
		{
			return;
		}

		var previous = this.scene;
		this.RaiseAndSetIfChanged(ref this.scene, scene, nameof(Scene));
		if (!ReferenceEquals(previous, scene))
		{
			this.RaisePropertyChanged(nameof(HasScene));
		}

		if (scene is not null)
		{
			Camera.Frame(scene);
		}

		UpdateRenderLoop();

		if (scene is null)
		{
			Bitmap = null;
			FrameRendered?.Invoke(this, EventArgs.Empty);
		}
		else if (isActive)
		{
			Render();
		}
	}

	public void Resize(int width, int height)
	{
		if (disposed)
		{
			return;
		}

		width = Math.Clamp(width, 1, MaxViewportSize);
		height = Math.Clamp(height, 1, MaxViewportSize);
		if (width == viewportWidth && height == viewportHeight)
		{
			return;
		}

		viewportWidth = width;
		viewportHeight = height;
		if (isActive && scene is not null)
		{
			Render();
		}
	}

	public void AdvanceAutoRotation(float deltaRadians = AutoRotateRadiansPerTick)
	{
		if (disposed || scene is null)
		{
			return;
		}

		Camera.Orbit(deltaRadians, 0f);
		Render();
	}

	public void OrbitByPixels(float deltaX, float deltaY)
	{
		if (disposed || scene is null)
		{
			return;
		}

		Camera.Orbit(deltaX * OrbitRadiansPerPixel, -deltaY * OrbitRadiansPerPixel);
		Render();
	}

	public void ZoomByWheelDelta(float delta)
	{
		if (disposed || scene is null || delta == 0f || !float.IsFinite(delta))
		{
			return;
		}

		Camera.Zoom(MathF.Pow(ZoomInFactor, Math.Clamp(delta, -3f, 3f)));
		Render();
	}

	public void ResetView()
	{
		if (disposed || scene is null)
		{
			return;
		}

		Camera.Frame(scene);
		Render();
	}

	public void Dispose()
	{
		if (disposed)
		{
			return;
		}

		disposed = true;
		StopTimer();
		FrameRendered = null;
		Bitmap = null;
		renderer.Dispose();
		GC.SuppressFinalize(this);
	}

	void Render()
	{
		if (disposed || !isActive || scene is null)
		{
			return;
		}

		_ = renderer.Resize(viewportWidth, viewportHeight);
		var rendered = renderer.Render(scene, Camera);
		if (!ReferenceEquals(rendered, bitmap))
		{
			Bitmap = rendered;
		}

		FrameRendered?.Invoke(this, EventArgs.Empty);
	}

	void UpdateRenderLoop()
	{
		var shouldRun = !disposed && scene is not null && isActive && isAutoRotating;
		if (!shouldRun)
		{
			StopTimer();
			return;
		}

		if (timer is null)
		{
			timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(FrameIntervalMilliseconds) };
			timer.Tick += OnTimerTick;
		}

		if (!timer.IsEnabled)
		{
			timer.Start();
		}
	}

	void StopTimer()
	{
		if (timer is null)
		{
			return;
		}

		timer.Stop();
		timer.Tick -= OnTimerTick;
		timer = null;
	}

	void OnTimerTick(object? sender, EventArgs e)
	{
		if (disposed || !isActive || !isAutoRotating || scene is null)
		{
			UpdateRenderLoop();
			return;
		}

		AdvanceAutoRotation();
	}
}