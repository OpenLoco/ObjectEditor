using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using System;

namespace Gui.ViewModels.Loco.SCV5;

/// <summary>
/// Software rasterizer for <see cref="Map3DScene"/> into an RGBA <see cref="WriteableBitmap"/>.
/// Uses a perspective camera, flat directional lighting, backface culling and an inverse-depth buffer.
/// </summary>
public sealed class Map3DRenderer : IDisposable
{
	const float NearPlane = 1f;
	const int MaxViewportSize = 2048;
	const int BackgroundTopR = 26;
	const int BackgroundTopG = 36;
	const int BackgroundTopB = 50;
	const int BackgroundBottomR = 10;
	const int BackgroundBottomG = 13;
	const int BackgroundBottomB = 18;
	const float AmbientLight = 0.38f;
	const float DiffuseLight = 0.62f;
	static readonly Vec3 LightDirection = Vec3.Normalize(new Vec3(-0.45f, -0.35f, 0.82f));

	WriteableBitmap? bitmap;
	float[] invDepthBuffer = [];
	int width;
	int height;

	public int Width => width;

	public int Height => height;

	public WriteableBitmap? Bitmap => bitmap;

	public bool Resize(int newWidth, int newHeight)
	{
		newWidth = Math.Clamp(newWidth, 1, MaxViewportSize);
		newHeight = Math.Clamp(newHeight, 1, MaxViewportSize);
		if (newWidth == width && newHeight == height && bitmap is not null)
		{
			return false;
		}

		var previous = bitmap;
		width = newWidth;
		height = newHeight;
		bitmap = new WriteableBitmap(new PixelSize(width, height), new Vector(96, 96), PixelFormat.Rgba8888);
		invDepthBuffer = new float[width * height];
		previous?.Dispose();
		return true;
	}

	public WriteableBitmap? Render(Map3DScene scene, Map3DCamera camera)
	{
		ArgumentNullException.ThrowIfNull(scene);
		ArgumentNullException.ThrowIfNull(camera);
		if (bitmap is null || width <= 0 || height <= 0)
		{
			return bitmap;
		}

		var projection = camera.CreateProjection(width, height);
		using var framebuffer = bitmap.Lock();
		unsafe
		{
			var pixels = (byte*)framebuffer.Address;
			var rowBytes = framebuffer.RowBytes;
			Clear(pixels, rowBytes);
			Array.Fill(invDepthBuffer, 0f);
			RenderTerrain(scene, projection, pixels, rowBytes);
			RenderFaces(scene, projection, pixels, rowBytes);
		}

		return bitmap;
	}

	public void Dispose()
	{
		bitmap?.Dispose();
		bitmap = null;
		invDepthBuffer = [];
		width = 0;
		height = 0;
	}

	unsafe void Clear(byte* pixels, int rowBytes)
	{
		for (var y = 0; y < height; ++y)
		{
			var t = height > 1 ? y / (float)(height - 1) : 0f;
			var r = (byte)MathF.Round(BackgroundTopR + ((BackgroundBottomR - BackgroundTopR) * t));
			var g = (byte)MathF.Round(BackgroundTopG + ((BackgroundBottomG - BackgroundTopG) * t));
			var b = (byte)MathF.Round(BackgroundTopB + ((BackgroundBottomB - BackgroundTopB) * t));
			var packed = PackColour(r, g, b);
			var row = (uint*)(pixels + (y * rowBytes));
			for (var x = 0; x < width; ++x)
			{
				row[x] = packed;
			}
		}
	}

	unsafe void RenderTerrain(Map3DScene scene, Map3DProjection projection, byte* pixels, int rowBytes)
	{
		var columns = scene.TerrainColumns;
		var rows = scene.TerrainRows;
		if (columns <= 0 || rows <= 0)
		{
			return;
		}

		var stride = columns + 1;
		var xs = scene.TerrainCornerX;
		var ys = scene.TerrainCornerY;
		var heights = scene.TerrainHeights;
		for (var gy = 0; gy < rows; ++gy)
		{
			var y0 = ys[gy];
			var y1 = ys[gy + 1];
			var topRow = gy * stride;
			var bottomRow = (gy + 1) * stride;
			var colourRow = gy * columns;
			for (var gx = 0; gx < columns; ++gx)
			{
				var x0 = xs[gx];
				var x1 = xs[gx + 1];
				var a = new Vec3(x0, y0, heights[topRow + gx]);
				var b = new Vec3(x1, y0, heights[topRow + gx + 1]);
				var c = new Vec3(x1, y1, heights[bottomRow + gx + 1]);
				var d = new Vec3(x0, y1, heights[bottomRow + gx]);
				DrawQuad(projection, a, b, c, d, scene.TerrainTileColours[colourRow + gx], pixels, rowBytes);
			}
		}
	}

	unsafe void RenderFaces(Map3DScene scene, Map3DProjection projection, byte* pixels, int rowBytes)
	{
		foreach (var face in scene.Faces)
		{
			DrawQuad(projection, face.A, face.B, face.C, face.D, face.Colour, pixels, rowBytes);
		}
	}

	unsafe void DrawQuad(Map3DProjection projection, Vec3 a, Vec3 b, Vec3 c, Vec3 d, uint colour, byte* pixels, int rowBytes)
	{
		var normal = Vec3.Cross(b - a, c - a);
		var lengthSquared = Vec3.Dot(normal, normal);
		if (lengthSquared <= 1e-6f)
		{
			return;
		}

		var faceNormal = normal * (1f / MathF.Sqrt(lengthSquared));
		var centre = (a + b + c + d) * 0.25f;
		if (Vec3.Dot(faceNormal, projection.Eye - centre) <= 0f)
		{
			return;
		}

		var light = MathF.Max(Vec3.Dot(faceNormal, LightDirection), 0f);
		var shaded = Shade(colour, AmbientLight + (DiffuseLight * light));
		var va = projection.ToViewSpace(a);
		var vb = projection.ToViewSpace(b);
		var vc = projection.ToViewSpace(c);
		var vd = projection.ToViewSpace(d);
		DrawViewTriangle(projection, va, vb, vc, shaded, pixels, rowBytes);
		DrawViewTriangle(projection, va, vc, vd, shaded, pixels, rowBytes);
	}

	unsafe void DrawViewTriangle(Map3DProjection projection, Map3DViewPoint a, Map3DViewPoint b, Map3DViewPoint c, uint colour, byte* pixels, int rowBytes)
	{
		var insideA = a.Z >= NearPlane;
		var insideB = b.Z >= NearPlane;
		var insideC = c.Z >= NearPlane;
		if (!insideA && !insideB && !insideC)
		{
			return;
		}

		if (insideA && insideB && insideC)
		{
			RasterizeTriangle(projection, a, b, c, colour, pixels, rowBytes);
			return;
		}

		Span<Map3DViewPoint> polygon = stackalloc Map3DViewPoint[4];
		var count = ClipAgainstNearPlane(a, b, c, polygon);
		for (var i = 1; i < count - 1; ++i)
		{
			RasterizeTriangle(projection, polygon[0], polygon[i], polygon[i + 1], colour, pixels, rowBytes);
		}
	}

	static int ClipAgainstNearPlane(Map3DViewPoint a, Map3DViewPoint b, Map3DViewPoint c, Span<Map3DViewPoint> output)
	{
		Span<Map3DViewPoint> input = stackalloc Map3DViewPoint[3];
		input[0] = a;
		input[1] = b;
		input[2] = c;
		var count = 0;
		var previous = input[2];
		var previousInside = previous.Z >= NearPlane;
		for (var i = 0; i < 3; ++i)
		{
			var current = input[i];
			var currentInside = current.Z >= NearPlane;
			if (currentInside != previousInside)
			{
				var t = (NearPlane - previous.Z) / (current.Z - previous.Z);
				output[count++] = new Map3DViewPoint(
					previous.X + ((current.X - previous.X) * t),
					previous.Y + ((current.Y - previous.Y) * t),
					NearPlane);
			}

			if (currentInside)
			{
				output[count++] = current;
			}

			previous = current;
			previousInside = currentInside;
		}

		return count;
	}

	unsafe void RasterizeTriangle(Map3DProjection projection, Map3DViewPoint a, Map3DViewPoint b, Map3DViewPoint c, uint colour, byte* pixels, int rowBytes)
	{
		var invA = 1f / a.Z;
		var invB = 1f / b.Z;
		var invC = 1f / c.Z;
		projection.ProjectViewPoint(a, out var ax, out var ay);
		projection.ProjectViewPoint(b, out var bx, out var by);
		projection.ProjectViewPoint(c, out var cx, out var cy);

		var area = ((bx - ax) * (cy - ay)) - ((cx - ax) * (by - ay));
		if (MathF.Abs(area) < 1e-4f)
		{
			return;
		}

		var invArea = 1f / area;
		var minX = Math.Max(0, (int)MathF.Floor(MathF.Min(ax, MathF.Min(bx, cx))));
		var maxX = Math.Min(width - 1, (int)MathF.Ceiling(MathF.Max(ax, MathF.Max(bx, cx))));
		var minY = Math.Max(0, (int)MathF.Floor(MathF.Min(ay, MathF.Min(by, cy))));
		var maxY = Math.Min(height - 1, (int)MathF.Ceiling(MathF.Max(ay, MathF.Max(by, cy))));
		if (minX > maxX || minY > maxY)
		{
			return;
		}

		// Barycentric edge functions w0 (a), w1 (b), w2 = 1 - w0 - w1 (c) sampled at pixel centres.
		var px = minX + 0.5f;
		var py = minY + 0.5f;
		var w0Row = (((bx - px) * (cy - py)) - ((cx - px) * (by - py))) * invArea;
		var w1Row = (((cx - px) * (ay - py)) - ((ax - px) * (cy - py))) * invArea;
		var dw0dx = (by - cy) * invArea;
		var dw0dy = (cx - bx) * invArea;
		var dw1dx = (cy - ay) * invArea;
		var dw1dy = (ax - cx) * invArea;
		var invRow = invC + (w0Row * (invA - invC)) + (w1Row * (invB - invC));
		var dInvDx = (dw0dx * (invA - invC)) + (dw1dx * (invB - invC));
		var dInvDy = (dw0dy * (invA - invC)) + (dw1dy * (invB - invC));

		for (var y = minY; y <= maxY; ++y)
		{
			var w0 = w0Row;
			var w1 = w1Row;
			var inv = invRow;
			var row = (uint*)(pixels + (y * rowBytes));
			var depthRow = y * width;
			for (var x = minX; x <= maxX; ++x)
			{
				if (w0 >= 0f && w1 >= 0f && w0 + w1 <= 1f)
				{
					var index = depthRow + x;
					if (inv > invDepthBuffer[index])
					{
						invDepthBuffer[index] = inv;
						row[x] = colour;
					}
				}

				w0 += dw0dx;
				w1 += dw1dx;
				inv += dInvDx;
			}

			w0Row += dw0dy;
			w1Row += dw1dy;
			invRow += dInvDy;
		}
	}

	static uint Shade(uint colour, float intensity)
	{
		var r = (byte)Math.Clamp(((colour >> 16) & 0xFF) * intensity, 0f, 255f);
		var g = (byte)Math.Clamp(((colour >> 8) & 0xFF) * intensity, 0f, 255f);
		var b = (byte)Math.Clamp((colour & 0xFF) * intensity, 0f, 255f);
		return PackColour(r, g, b);
	}

	static uint PackColour(byte r, byte g, byte b)
		=> (uint)r | ((uint)g << 8) | ((uint)b << 16) | (255u << 24);
}