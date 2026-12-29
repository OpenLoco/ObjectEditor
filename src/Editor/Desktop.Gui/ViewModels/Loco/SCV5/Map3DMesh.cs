using System;

namespace Gui.ViewModels.Loco.SCV5;

/// <summary>
/// Immutable interleaved GPU mesh built once from a <see cref="Map3DScene"/>.
/// Vertex layout: position (x, y, z), normal (x, y, z), colour (r, g, b, a).
/// </summary>
public sealed class Map3DMesh
{
	public const int FloatsPerVertex = 10;
	public const int StrideBytes = FloatsPerVertex * sizeof(float);
	public const int PositionOffsetBytes = 0;
	public const int NormalOffsetBytes = 3 * sizeof(float);
	public const int ColourOffsetBytes = 6 * sizeof(float);

	public float[] Vertices { get; }
	public uint[] Indices { get; }
	public int TerrainQuadCount { get; }
	public int FaceQuadCount { get; }

	public int VertexCount => Vertices.Length / FloatsPerVertex;
	public int IndexCount => Indices.Length;
	public int TriangleCount => Indices.Length / 3;

	public Map3DMesh(float[] vertices, uint[] indices, int terrainQuadCount, int faceQuadCount)
	{
		Vertices = vertices;
		Indices = indices;
		TerrainQuadCount = terrainQuadCount;
		FaceQuadCount = faceQuadCount;
	}
}

public static class Map3DMeshBuilder
{
	public static Map3DMesh Build(Map3DScene scene)
	{
		ArgumentNullException.ThrowIfNull(scene);

		var columns = Math.Max(0, scene.TerrainColumns);
		var rows = Math.Max(0, scene.TerrainRows);
		var stride = columns + 1;
		var terrainValid = columns > 0 && rows > 0
			&& scene.TerrainCornerX.Length > columns
			&& scene.TerrainCornerY.Length > rows
			&& scene.TerrainHeights.Length >= (rows + 1) * stride
			&& scene.TerrainTileColours.Length >= columns * rows;
		var terrainQuads = terrainValid ? columns * rows : 0;
		var faceQuads = scene.Faces.Count;
		var quadCount = terrainQuads + faceQuads;
		if (quadCount == 0)
		{
			return new Map3DMesh([], [], 0, 0);
		}

		var vertices = new float[quadCount * 4 * Map3DMesh.FloatsPerVertex];
		var indices = new uint[quadCount * 6];
		var vertexOffset = 0;
		var indexOffset = 0;

		if (terrainValid)
		{
			for (var gy = 0; gy < rows; gy++)
			{
				var y0 = scene.TerrainCornerY[gy];
				var y1 = scene.TerrainCornerY[gy + 1];
				for (var gx = 0; gx < columns; gx++)
				{
					var x0 = scene.TerrainCornerX[gx];
					var x1 = scene.TerrainCornerX[gx + 1];
					var top = gy * stride;
					var bottom = (gy + 1) * stride;
					var a = new Vec3(x0, y0, scene.TerrainHeights[top + gx]);
					var b = new Vec3(x1, y0, scene.TerrainHeights[top + gx + 1]);
					var c = new Vec3(x1, y1, scene.TerrainHeights[bottom + gx + 1]);
					var d = new Vec3(x0, y1, scene.TerrainHeights[bottom + gx]);
					var colour = scene.TerrainTileColours[(gy * columns) + gx];
					WriteQuad(vertices, indices, ref vertexOffset, ref indexOffset, a, b, c, d, colour);
				}
			}
		}

		foreach (var face in scene.Faces)
		{
			WriteQuad(vertices, indices, ref vertexOffset, ref indexOffset, face.A, face.B, face.C, face.D, face.Colour);
		}

		return new Map3DMesh(vertices, indices, terrainQuads, faceQuads);
	}

	static void WriteQuad(float[] vertices, uint[] indices, ref int vertexOffset, ref int indexOffset, Vec3 a, Vec3 b, Vec3 c, Vec3 d, uint colour)
	{
		var normal = QuadNormal(a, b, c, d);
		var r = ((colour >> 16) & 0xFF) / 255f;
		var g = ((colour >> 8) & 0xFF) / 255f;
		var bl = (colour & 0xFF) / 255f;
		var baseVertex = vertexOffset / Map3DMesh.FloatsPerVertex;
		WriteVertex(vertices, ref vertexOffset, a, normal, r, g, bl);
		WriteVertex(vertices, ref vertexOffset, b, normal, r, g, bl);
		WriteVertex(vertices, ref vertexOffset, c, normal, r, g, bl);
		WriteVertex(vertices, ref vertexOffset, d, normal, r, g, bl);
		indices[indexOffset++] = (uint)baseVertex;
		indices[indexOffset++] = (uint)(baseVertex + 1);
		indices[indexOffset++] = (uint)(baseVertex + 2);
		indices[indexOffset++] = (uint)baseVertex;
		indices[indexOffset++] = (uint)(baseVertex + 2);
		indices[indexOffset++] = (uint)(baseVertex + 3);
	}

	static void WriteVertex(float[] vertices, ref int offset, Vec3 position, Vec3 normal, float r, float g, float b)
	{
		vertices[offset++] = position.X;
		vertices[offset++] = position.Y;
		vertices[offset++] = position.Z;
		vertices[offset++] = normal.X;
		vertices[offset++] = normal.Y;
		vertices[offset++] = normal.Z;
		vertices[offset++] = r;
		vertices[offset++] = g;
		vertices[offset++] = b;
		vertices[offset++] = 1f;
	}

	static Vec3 QuadNormal(Vec3 a, Vec3 b, Vec3 c, Vec3 d)
	{
		var normal = Vec3.Cross(b - a, c - a);
		if (Vec3.Dot(normal, normal) <= 1e-10f)
		{
			normal = Vec3.Cross(c - a, d - a);
		}

		var normalized = Vec3.Normalize(normal);
		return Vec3.Dot(normalized, normalized) > 0f ? normalized : new Vec3(0f, 0f, 1f);
	}
}
