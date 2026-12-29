using System;
using System.Collections.Generic;

namespace Gui.ViewModels.Loco.SCV5;

public readonly record struct Vec3(float X, float Y, float Z)
{
	public static Vec3 operator +(Vec3 a, Vec3 b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);

	public static Vec3 operator -(Vec3 a, Vec3 b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);

	public static Vec3 operator *(Vec3 a, float scale) => new(a.X * scale, a.Y * scale, a.Z * scale);

	public static float Dot(Vec3 a, Vec3 b) => (a.X * b.X) + (a.Y * b.Y) + (a.Z * b.Z);

	public static Vec3 Cross(Vec3 a, Vec3 b)
		=> new((a.Y * b.Z) - (a.Z * b.Y), (a.Z * b.X) - (a.X * b.Z), (a.X * b.Y) - (a.Y * b.X));

	public static Vec3 Normalize(Vec3 value)
	{
		var length = MathF.Sqrt(Dot(value, value));
		return length > 1e-6f ? new Vec3(value.X / length, value.Y / length, value.Z / length) : default;
	}
}

public static class Map3DColour
{
	public static uint FromRgb(int r, int g, int b)
		=> ((uint)Math.Clamp(r, 0, 255) << 16) | ((uint)Math.Clamp(g, 0, 255) << 8) | (uint)Math.Clamp(b, 0, 255);
}

public readonly record struct Map3DQuad(Vec3 A, Vec3 B, Vec3 C, Vec3 D, uint Colour);

public sealed class Map3DScene
{
	public Map3DScene(int width, int height)
	{
		Width = width;
		Height = height;
		CornerHeights = new float[(width + 1) * (height + 1)];
		TerrainColours = new uint[width * height];
		WaterHeights = new float[width * height];
	}

	public int Width { get; }
	public int Height { get; }

	/// <summary>Full-resolution corner heights derived from the surface tile elements.</summary>
	public float[] CornerHeights { get; }

	/// <summary>Full-resolution terrain colour, one per tile.</summary>
	public uint[] TerrainColours { get; }

	/// <summary>Full-resolution water surface height per tile; 0 when the tile has no water.</summary>
	public float[] WaterHeights { get; }

	/// <summary>Water, track, road and tree geometry.</summary>
	public List<Map3DQuad> Faces { get; } = [];

	public int WaterCount { get; internal set; }
	public int TrackCount { get; internal set; }
	public int RoadCount { get; internal set; }
	public int TreeCount { get; internal set; }
	public float MinHeight { get; set; }
	public float MaxHeight { get; set; }
	public Vec3 Center { get; set; }
	public float Radius { get; set; }
	public int TileCount => Width * Height;

	/// <summary>Tile stride used for the decimated render terrain grid.</summary>
	public int TerrainStep { get; internal set; } = 1;
	public int TerrainColumns { get; internal set; }
	public int TerrainRows { get; internal set; }
	public float[] TerrainCornerX { get; internal set; } = [];
	public float[] TerrainCornerY { get; internal set; } = [];
	public float[] TerrainHeights { get; internal set; } = [];
	public uint[] TerrainTileColours { get; internal set; } = [];

	public float GetCornerHeight(int cornerX, int cornerY)
		=> CornerHeights[(cornerY * (Width + 1)) + cornerX];

	public uint GetTerrainColour(int x, int y)
		=> TerrainColours[(y * Width) + x];

	public float GetWaterHeight(int x, int y)
		=> WaterHeights[(y * Width) + x];

	public float GetTerrainRenderHeight(int cornerX, int cornerY)
		=> TerrainHeights[(cornerY * (TerrainColumns + 1)) + cornerX];
}