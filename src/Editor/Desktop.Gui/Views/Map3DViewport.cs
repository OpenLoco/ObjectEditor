using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.OpenGL;
using Avalonia.OpenGL.Controls;
using Avalonia.Rendering;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Gui.ViewModels.Loco.SCV5;
using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace Gui.Views;

/// <summary>
/// Hardware-accelerated OpenGL viewport that draws the tile element map mesh.
/// </summary>
public sealed class Map3DViewport : OpenGlControlBase, ICustomHitTest
{
	const int GL_COLOR_BUFFER_BIT = 0x4000;
	const int GL_DEPTH_BUFFER_BIT = 0x100;
	const int GL_DEPTH_TEST = 0xB71;
	const int GL_LEQUAL = 0x203;
	const int GL_BLEND = 0xBE2;
	const int GL_TRIANGLES = 0x4;
	const int GL_FLOAT = 0x1406;
	const int GL_UNSIGNED_INT = 0x1405;
	const int GL_ARRAY_BUFFER = 0x8892;
	const int GL_ELEMENT_ARRAY_BUFFER = 0x8893;
	const int GL_STATIC_DRAW = 0x88E4;
	const int GL_VERTEX_SHADER = 0x8B31;
	const int GL_FRAGMENT_SHADER = 0x8B30;
	const int MaxPixelSize = 4096;

	const string VertexShaderDesktop = """
		#version 150
		in vec3 aPosition;
		in vec3 aNormal;
		in vec4 aColour;
		uniform mat4 uViewProjection;
		out vec3 vNormal;
		out vec4 vColour;
		void main()
		{
			gl_Position = uViewProjection * vec4(aPosition, 1.0);
			vNormal = aNormal;
			vColour = aColour;
		}
		""";

	const string FragmentShaderDesktop = """
		#version 150
		in vec3 vNormal;
		in vec4 vColour;
		out vec4 fragColor;
		void main()
		{
			vec3 lightDirection = normalize(vec3(-0.45, -0.35, 0.82));
			float intensity = 0.38 + 0.62 * max(dot(normalize(vNormal), lightDirection), 0.0);
			fragColor = vec4(vColour.rgb * intensity, 1.0);
		}
		""";

	const string VertexShaderEs = """
		#version 300 es
		precision highp float;
		in vec3 aPosition;
		in vec3 aNormal;
		in vec4 aColour;
		uniform mat4 uViewProjection;
		out vec3 vNormal;
		out vec4 vColour;
		void main()
		{
			gl_Position = uViewProjection * vec4(aPosition, 1.0);
			vNormal = aNormal;
			vColour = aColour;
		}
		""";

	const string FragmentShaderEs = """
		#version 300 es
		precision highp float;
		in vec3 vNormal;
		in vec4 vColour;
		out vec4 fragColor;
		void main()
		{
			vec3 lightDirection = normalize(vec3(-0.45, -0.35, 0.82));
			float intensity = 0.38 + 0.62 * max(dot(normalize(vNormal), lightDirection), 0.0);
			fragColor = vec4(vColour.rgb * intensity, 1.0);
		}
		""";

	readonly List<Visual> observedAncestors = [];
	readonly float[] matrixBuffer = new float[16];
	Map3DViewModel? viewModel;
	Point? lastPointerPosition;
	bool attached;
	int pixelWidth = 1;
	int pixelHeight = 1;
	int program;
	int uniformViewProjection = -1;
	int vbo;
	int ebo;
	int vao;
	int uploadedIndexCount;
	Map3DMesh? uploadedMesh;
	bool glReady;

	public Map3DViewport()
	{
		ClipToBounds = true;
	}

	public bool HitTest(Point point) => new Rect(Bounds.Size).Contains(point);

	protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
	{
		base.OnPropertyChanged(change);

		if (change.Property == IsVisibleProperty)
		{
			UpdateActiveState();
		}
	}

	protected override void OnDataContextChanged(EventArgs e)
	{
		base.OnDataContextChanged(e);
		AttachViewModel(DataContext as Map3DViewModel);
	}

	protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
	{
		base.OnAttachedToVisualTree(e);
		attached = true;
		SubscribeToAncestorVisibility();
		UpdatePixelSize();
		UpdateViewportSize();
		UpdateActiveState();
	}

	protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
	{
		attached = false;
		UnsubscribeFromAncestorVisibility();
		UpdateActiveState();
		base.OnDetachedFromVisualTree(e);
	}

	protected override void OnSizeChanged(SizeChangedEventArgs e)
	{
		base.OnSizeChanged(e);
		UpdatePixelSize();
		UpdateViewportSize(e.NewSize);
	}

	protected override void OnPointerPressed(PointerPressedEventArgs e)
	{
		base.OnPointerPressed(e);

		if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
		{
			return;
		}

		lastPointerPosition = e.GetPosition(this);
		e.Pointer.Capture(this);
		e.Handled = true;
	}

	protected override void OnPointerMoved(PointerEventArgs e)
	{
		base.OnPointerMoved(e);

		if (viewModel is null || lastPointerPosition is not { } last)
		{
			return;
		}

		var current = e.GetPosition(this);
		var delta = current - last;
		lastPointerPosition = current;
		viewModel.OrbitByPixels((float)delta.X, (float)delta.Y);
		e.Handled = true;
	}

	protected override void OnPointerReleased(PointerReleasedEventArgs e)
	{
		base.OnPointerReleased(e);

		if (lastPointerPosition is null)
		{
			return;
		}

		lastPointerPosition = null;
		e.Pointer.Capture(null);
		e.Handled = true;
	}

	protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
	{
		base.OnPointerCaptureLost(e);
		lastPointerPosition = null;
	}

	protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
	{
		base.OnPointerWheelChanged(e);

		if (viewModel is null)
		{
			return;
		}

		viewModel.ZoomByWheelDelta((float)e.Delta.Y);
		e.Handled = true;
	}

	void OnRenderRequested(object? sender, EventArgs e)
	{
		if (!attached)
		{
			return;
		}

		if (Dispatcher.UIThread.CheckAccess())
		{
			RequestNextFrameRendering();
			return;
		}

		Dispatcher.UIThread.Post(() =>
		{
			if (attached)
			{
				RequestNextFrameRendering();
			}
		});
	}

	void AttachViewModel(Map3DViewModel? newViewModel)
	{
		if (ReferenceEquals(viewModel, newViewModel))
		{
			UpdateActiveState();
			return;
		}

		if (viewModel is not null)
		{
			viewModel.RenderRequested -= OnRenderRequested;
			viewModel.IsActive = false;
		}

		viewModel = newViewModel;

		if (viewModel is not null)
		{
			viewModel.RenderRequested += OnRenderRequested;
			UpdateViewportSize();
		}

		UpdateActiveState();
	}

	void UpdatePixelSize()
	{
		var scaling = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1.0;
		pixelWidth = Math.Clamp((int)Math.Round(Bounds.Width * scaling), 1, MaxPixelSize);
		pixelHeight = Math.Clamp((int)Math.Round(Bounds.Height * scaling), 1, MaxPixelSize);
	}

	void UpdateViewportSize(Size? size = null)
	{
		var actualSize = size ?? Bounds.Size;
		var width = (int)Math.Round(actualSize.Width);
		var height = (int)Math.Round(actualSize.Height);

		if (width > 0 && height > 0)
		{
			viewModel?.Resize(width, height);
		}
	}

	void SubscribeToAncestorVisibility()
	{
		UnsubscribeFromAncestorVisibility();

		foreach (var ancestor in this.GetVisualAncestors())
		{
			observedAncestors.Add(ancestor);
			ancestor.PropertyChanged += OnAncestorPropertyChanged;
		}
	}

	void UnsubscribeFromAncestorVisibility()
	{
		foreach (var ancestor in observedAncestors)
		{
			ancestor.PropertyChanged -= OnAncestorPropertyChanged;
		}

		observedAncestors.Clear();
	}

	void OnAncestorPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
	{
		if (e.Property == IsVisibleProperty)
		{
			UpdateActiveState();
		}
	}

	void UpdateActiveState()
	{
		if (viewModel is not null)
		{
			viewModel.IsActive = attached && IsEffectivelyVisible && IsEffectivelyVisibleByAncestors();
		}
	}

	bool IsEffectivelyVisibleByAncestors()
	{
		foreach (var ancestor in this.GetVisualAncestors())
		{
			if (!ancestor.IsVisible)
			{
				return false;
			}
		}

		return true;
	}

	protected override unsafe void OnOpenGlInit(GlInterface gl)
	{
		ResetGlState();

		int vertexShader = 0;
		int fragmentShader = 0;

		try
		{
			var isEs = gl.ContextInfo.Version.Type == GlProfileType.OpenGLES;
			vertexShader = CreateShader(gl, GL_VERTEX_SHADER, isEs ? VertexShaderEs : VertexShaderDesktop);
			fragmentShader = CreateShader(gl, GL_FRAGMENT_SHADER, isEs ? FragmentShaderEs : FragmentShaderDesktop);

			program = gl.CreateProgram();
			if (program == 0)
			{
				throw new InvalidOperationException("Failed to create OpenGL program.");
			}

			gl.AttachShader(program, vertexShader);
			gl.AttachShader(program, fragmentShader);
			gl.BindAttribLocationString(program, 0, "aPosition");
			gl.BindAttribLocationString(program, 1, "aNormal");
			gl.BindAttribLocationString(program, 2, "aColour");

			var linkError = gl.LinkProgramAndGetError(program);
			if (linkError is not null)
			{
				throw new InvalidOperationException($"Failed to link OpenGL program: {linkError}");
			}

			uniformViewProjection = gl.GetUniformLocationString(program, "uViewProjection");
			glReady = true;
		}
		catch (Exception ex)
		{
			Trace.WriteLine($"Map3DViewport OpenGL initialisation failed: {ex.Message}");
			glReady = false;
			CleanupGlResources(gl);
		}
		finally
		{
			if (vertexShader != 0)
			{
				gl.DeleteShader(vertexShader);
			}

			if (fragmentShader != 0)
			{
				gl.DeleteShader(fragmentShader);
			}
		}
	}

	protected override void OnOpenGlDeinit(GlInterface gl)
	{
		try
		{
			CleanupGlResources(gl);
		}
		catch (Exception ex)
		{
			Trace.WriteLine($"Map3DViewport OpenGL cleanup failed: {ex.Message}");
		}
	}

	protected override void OnOpenGlLost()
	{
		ResetGlState();
	}

	protected override unsafe void OnOpenGlRender(GlInterface gl, int fb)
	{
		var width = pixelWidth;
		var height = pixelHeight;
		gl.Viewport(0, 0, width, height);
		gl.ClearColor(16f / 255f, 20f / 255f, 28f / 255f, 1f);
		gl.ClearDepth(1f);
		gl.Clear(GL_COLOR_BUFFER_BIT | GL_DEPTH_BUFFER_BIT);
		gl.Enable(GL_DEPTH_TEST);
		gl.DepthMask(1);
		gl.DepthFunc(GL_LEQUAL);
		gl.Disable(GL_BLEND);

		if (!glReady || viewModel is null || !viewModel.TryGetRenderSnapshot(out var snapshot))
		{
			return;
		}

		var mesh = snapshot.Mesh;
		if (mesh.IndexCount == 0)
		{
			return;
		}

		if (!ReferenceEquals(uploadedMesh, mesh))
		{
			UploadMesh(gl, mesh);
		}

		if (uploadedIndexCount == 0)
		{
			return;
		}

		gl.UseProgram(program);

		if (vao != 0)
		{
			gl.BindVertexArray(vao);
		}

		gl.BindBuffer(GL_ARRAY_BUFFER, vbo);
		gl.BindBuffer(GL_ELEMENT_ARRAY_BUFFER, ebo);

		var stride = Map3DMesh.StrideBytes;
		gl.VertexAttribPointer(0, 3, GL_FLOAT, 0, stride, (IntPtr)Map3DMesh.PositionOffsetBytes);
		gl.VertexAttribPointer(1, 3, GL_FLOAT, 0, stride, (IntPtr)Map3DMesh.NormalOffsetBytes);
		gl.VertexAttribPointer(2, 4, GL_FLOAT, 0, stride, (IntPtr)Map3DMesh.ColourOffsetBytes);
		gl.EnableVertexAttribArray(0);
		gl.EnableVertexAttribArray(1);
		gl.EnableVertexAttribArray(2);

		var camera = snapshot.Camera;
		var nearPlane = MathF.Max(0.5f, camera.Distance * 0.02f);
		var farPlane = camera.Distance + (camera.SceneRadius * 2.5f);
		camera.CreateProjection(width, height).WriteViewProjection(matrixBuffer, width, height, nearPlane, farPlane);

		fixed (float* matrix = matrixBuffer)
		{
			gl.UniformMatrix4fv(uniformViewProjection, 1, false, matrix);
		}

		gl.DrawElements(GL_TRIANGLES, uploadedIndexCount, GL_UNSIGNED_INT, IntPtr.Zero);

		if (vao != 0)
		{
			gl.BindVertexArray(0);
		}
	}

	static int CreateShader(GlInterface gl, int shaderType, string source)
	{
		var shader = gl.CreateShader(shaderType);
		if (shader == 0)
		{
			throw new InvalidOperationException("Failed to create OpenGL shader.");
		}

		var error = gl.CompileShaderAndGetError(shader, source);
		if (error is not null)
		{
			gl.DeleteShader(shader);
			throw new InvalidOperationException($"Failed to compile OpenGL shader: {error}");
		}

		return shader;
	}

	unsafe void UploadMesh(GlInterface gl, Map3DMesh mesh)
	{
		ReleaseMeshBuffers(gl);

		if (vao == 0 && gl.IsGenVertexArraysAvailable && gl.IsBindVertexArrayAvailable)
		{
			vao = gl.GenVertexArray();
		}

		if (vao != 0)
		{
			gl.BindVertexArray(vao);
		}

		vbo = gl.GenBuffer();
		ebo = gl.GenBuffer();
		gl.BindBuffer(GL_ARRAY_BUFFER, vbo);

		fixed (float* vertices = mesh.Vertices)
		{
			gl.BufferData(GL_ARRAY_BUFFER, (IntPtr)(mesh.Vertices.Length * sizeof(float)), (IntPtr)vertices, GL_STATIC_DRAW);
		}

		gl.BindBuffer(GL_ELEMENT_ARRAY_BUFFER, ebo);

		fixed (uint* indices = mesh.Indices)
		{
			gl.BufferData(GL_ELEMENT_ARRAY_BUFFER, (IntPtr)(mesh.Indices.Length * sizeof(uint)), (IntPtr)indices, GL_STATIC_DRAW);
		}

		uploadedMesh = mesh;
		uploadedIndexCount = mesh.IndexCount;
	}

	void ReleaseMeshBuffers(GlInterface gl)
	{
		if (vbo != 0)
		{
			gl.DeleteBuffer(vbo);
			vbo = 0;
		}

		if (ebo != 0)
		{
			gl.DeleteBuffer(ebo);
			ebo = 0;
		}

		uploadedMesh = null;
		uploadedIndexCount = 0;
	}

	void CleanupGlResources(GlInterface gl)
	{
		ReleaseMeshBuffers(gl);

		if (vao != 0 && gl.IsDeleteVertexArraysAvailable)
		{
			gl.DeleteVertexArray(vao);
		}

		vao = 0;

		if (program != 0)
		{
			gl.DeleteProgram(program);
			program = 0;
		}

		uniformViewProjection = -1;
		glReady = false;
	}

	void ResetGlState()
	{
		program = 0;
		uniformViewProjection = -1;
		vbo = 0;
		ebo = 0;
		vao = 0;
		uploadedIndexCount = 0;
		uploadedMesh = null;
		glReady = false;
	}
}
