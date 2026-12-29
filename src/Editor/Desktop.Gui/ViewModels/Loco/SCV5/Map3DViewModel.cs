using Avalonia.Threading;
using ReactiveUI;
using System;

namespace Gui.ViewModels.Loco.SCV5;

/// <summary>
/// Owns the 3D scene, orbit camera and auto-rotation loop for a save-game/scenario map.
/// The scene and GPU-ready mesh are built once per load, and the render loop only runs while
/// the viewport is active, visible and auto-rotation is enabled.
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

	readonly object renderLock = new();
	Map3DScene? scene;
	Map3DMesh? mesh;
	DispatcherTimer? timer;
	bool isAutoRotating = true;
	bool isActive;
	int viewportWidth = DefaultViewportWidth;
	int viewportHeight = DefaultViewportHeight;
	bool disposed;

	public Map3DCamera Camera { get; } = new();

	public ReactiveCommand<System.Reactive.Unit, System.Reactive.Unit> ResetViewCommand { get; }

	/// <summary>
	/// Raised when the viewport should draw a new frame. The viewport control listens and schedules an OpenGL frame.
	/// </summary>
	public event EventHandler? RenderRequested;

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

	public Map3DMesh? Mesh
	{
		get
		{
			lock (renderLock)
			{
				return mesh;
			}
		}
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
				RequestRender();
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

		var builtMesh = scene is null ? null : Map3DMeshBuilder.Build(scene);
		var previous = this.scene;
		lock (renderLock)
		{
			mesh = builtMesh;
			if (scene is not null)
			{
				Camera.Frame(scene);
			}

			this.scene = scene;
		}

		if (!ReferenceEquals(previous, scene))
		{
			this.RaisePropertyChanged(nameof(Scene));
			this.RaisePropertyChanged(nameof(HasScene));
		}

		UpdateRenderLoop();
		if (isActive)
		{
			// Request a frame even when clearing the scene so the viewport erases the previous mesh.
			RequestRender(redrawWithoutScene: true);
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
		RequestRender();
	}

	public void AdvanceAutoRotation(float deltaRadians = AutoRotateRadiansPerTick)
	{
		if (disposed || scene is null)
		{
			return;
		}

		lock (renderLock)
		{
			Camera.Orbit(deltaRadians, 0f);
		}

		RequestRender();
	}

	public void OrbitByPixels(float deltaX, float deltaY)
	{
		if (disposed || scene is null)
		{
			return;
		}

		lock (renderLock)
		{
			Camera.Orbit(deltaX * OrbitRadiansPerPixel, -deltaY * OrbitRadiansPerPixel);
		}

		RequestRender();
	}

	public void ZoomByWheelDelta(float delta)
	{
		if (disposed || scene is null || delta == 0f || !float.IsFinite(delta))
		{
			return;
		}

		lock (renderLock)
		{
			Camera.Zoom(MathF.Pow(ZoomInFactor, Math.Clamp(delta, -3f, 3f)));
		}

		RequestRender();
	}

	public void ResetView()
	{
		if (disposed || scene is null)
		{
			return;
		}

		lock (renderLock)
		{
			Camera.Frame(scene);
		}

		RequestRender();
	}

	/// <summary>
	/// Copies an immutable mesh and camera snapshot for the OpenGL render thread.
	/// </summary>
	public bool TryGetRenderSnapshot(out Map3DRenderSnapshot snapshot)
	{
		lock (renderLock)
		{
			if (disposed || mesh is null)
			{
				snapshot = default;
				return false;
			}

			snapshot = new Map3DRenderSnapshot(mesh, Camera.Capture());
			return true;
		}
	}

	public void Dispose()
	{
		if (disposed)
		{
			return;
		}

		disposed = true;
		StopTimer();
		RenderRequested = null;
		lock (renderLock)
		{
			mesh = null;
		}

		GC.SuppressFinalize(this);
	}

	void RequestRender(bool redrawWithoutScene = false)
	{
		if (disposed || !isActive)
		{
			return;
		}

		if (scene is null && !redrawWithoutScene)
		{
			return;
		}

		RenderRequested?.Invoke(this, EventArgs.Empty);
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

/// <summary>Immutable mesh and camera state handed from the UI thread to the OpenGL render thread.</summary>
public readonly record struct Map3DRenderSnapshot(Map3DMesh Mesh, Map3DCameraState Camera);
