using Dat.Types.SCV5;
using System;
using System.Collections.Generic;

namespace Gui.ViewModels.Loco.SCV5;

public static class Map3DBuilder
{
	// OpenLoco World constants: tile size 32 world units; BaseZ/ClearZ are smallZ (4 world units);
	// SurfaceElement::Water is a microZ (16 world units).
	public const float TileSize = 32f;
	public const float SmallZStep = 4f;
	public const float MicroZStep = 16f;
	public const float WaterLift = 0.5f;
	public const float TrackWidth = 10f;
	public const float TrackHeight = 3f;
	public const float RoadWidth = 18f;
	public const float RoadHeight = 2.5f;
	public const float TreeWidth = 8f;
	public const int MaxTerrainRenderResolution = 128;
	public const uint TrackColour = (131u << 16) | (151u << 8) | 151u;
	public const uint RoadColour = (52u << 16) | (74u << 8) | 74u;
	public const uint WaterColour = (60u << 16) | (130u << 8) | 170u;
	public const uint TreeColour = (71u << 16) | (175u << 8) | 39u;
	public const uint EmptyTerrainColour = (96u << 16) | (120u << 8) | 64u;

	static readonly int[] TreeQuadrantX = [8, 24, 24, 8];
	static readonly int[] TreeQuadrantY = [8, 8, 24, 24];

	public static Map3DScene Build(List<TileElement>[,] tileMap, int width, int height)
	{
		ArgumentNullException.ThrowIfNull(tileMap);
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);

		var scene = new Map3DScene(width, height);
		Array.Fill(scene.TerrainColours, EmptyTerrainColour);
		var cornerSums = new float[scene.CornerHeights.Length];
		var cornerCounts = new int[scene.CornerHeights.Length];
		var faces = scene.Faces;
		var columns = tileMap.GetLength(0);
		var rows = tileMap.GetLength(1);

		for (var y = 0; y < height && y < rows; ++y)
		{
			for (var x = 0; x < width && x < columns; ++x)
			{
				var elements = tileMap[x, y];
				if (elements is null || elements.Count == 0)
				{
					continue;
				}

				SurfaceElement? surface = null;
				foreach (var element in elements)
				{
					if (element is SurfaceElement surfaceElement)
					{
						surface = surfaceElement;
						break;
					}
				}

				if (surface is not null)
				{
					AddSurface(scene, cornerSums, cornerCounts, x, y, surface);
				}

				foreach (var element in elements)
				{
					switch (element)
					{
						case TrackElement track:
							AddTrack(faces, x, y, track);
							scene.TrackCount++;
							break;
						case RoadElement road:
							AddRoad(faces, x, y, road);
							scene.RoadCount++;
							break;
						case TreeElement tree:
							AddTree(faces, x, y, tree);
							scene.TreeCount++;
							break;
					}
				}
			}
		}

		for (var i = 0; i < scene.CornerHeights.Length; ++i)
		{
			scene.CornerHeights[i] = cornerCounts[i] > 0 ? cornerSums[i] / cornerCounts[i] : 0f;
		}

		BuildTerrainRenderGrid(scene);
		AddWaterFaces(scene);
		FinaliseBounds(scene, faces);
		return scene;
	}

	static void AddSurface(Map3DScene scene, float[] cornerSums, int[] cornerCounts, int x, int y, SurfaceElement surface)
	{
		var baseHeight = surface.BaseZ * SmallZStep;
		var slope = surface.Slope;
		var cornerBits = slope & 0x0F;
		var lift = ((slope & 0x10) != 0 ? 2f : 1f) * SmallZStep;
		var north = baseHeight + ((cornerBits & 0x01) != 0 ? lift : 0f);
		var east = baseHeight + ((cornerBits & 0x02) != 0 ? lift : 0f);
		var south = baseHeight + ((cornerBits & 0x04) != 0 ? lift : 0f);
		var west = baseHeight + ((cornerBits & 0x08) != 0 ? lift : 0f);

		var stride = scene.Width + 1;
		AccumulateCorner(cornerSums, cornerCounts, (y * stride) + x, north);
		AccumulateCorner(cornerSums, cornerCounts, (y * stride) + x + 1, east);
		AccumulateCorner(cornerSums, cornerCounts, ((y + 1) * stride) + x + 1, south);
		AccumulateCorner(cornerSums, cornerCounts, ((y + 1) * stride) + x, west);

		var terrain = surface.TerrainType();
		scene.TerrainColours[(y * scene.Width) + x] = Map3DColour.FromRgb(
			111 + surface.BaseZ - (terrain * 8),
			75 + surface.BaseZ + (terrain * 8),
			23 + surface.BaseZ + (terrain * 8));

		var waterLevel = surface.Water & 0x1F;
		if (waterLevel != 0)
		{
			scene.WaterHeights[(y * scene.Width) + x] = (waterLevel * MicroZStep) + WaterLift;
			scene.WaterCount++;
		}
	}

	static void AccumulateCorner(float[] sums, int[] counts, int index, float height)
	{
		sums[index] += height;
		counts[index]++;
	}

	/// <summary>
	/// Builds a decimated terrain grid used by the renderer, keeping large custom maps
	/// responsive while still using every corner height for the full-resolution data.
	/// </summary>
	static void BuildTerrainRenderGrid(Map3DScene scene)
	{
		var maxDimension = Math.Max(scene.Width, scene.Height);
		var step = Math.Max(1, (int)MathF.Ceiling(maxDimension / (float)MaxTerrainRenderResolution));
		var columns = (scene.Width + step - 1) / step;
		var rows = (scene.Height + step - 1) / step;
		var stride = columns + 1;

		var cornerX = new float[stride];
		var cornerY = new float[rows + 1];
		var cornerIndicesX = new int[stride];
		var cornerIndicesY = new int[rows + 1];
		for (var gx = 0; gx <= columns; ++gx)
		{
			var tileCornerX = Math.Min(gx * step, scene.Width);
			cornerIndicesX[gx] = tileCornerX;
			cornerX[gx] = tileCornerX * TileSize;
		}

		for (var gy = 0; gy <= rows; ++gy)
		{
			var tileCornerY = Math.Min(gy * step, scene.Height);
			cornerIndicesY[gy] = tileCornerY;
			cornerY[gy] = tileCornerY * TileSize;
		}

		var heights = new float[stride * (rows + 1)];
		for (var gy = 0; gy <= rows; ++gy)
		{
			var cornerTileY = cornerIndicesY[gy];
			for (var gx = 0; gx <= columns; ++gx)
			{
				heights[(gy * stride) + gx] = scene.GetCornerHeight(cornerIndicesX[gx], cornerTileY);
			}
		}

		var colours = new uint[columns * rows];
		for (var gy = 0; gy < rows; ++gy)
		{
			var tileY = Math.Min(gy * step, scene.Height - 1);
			for (var gx = 0; gx < columns; ++gx)
			{
				var tileX = Math.Min(gx * step, scene.Width - 1);
				colours[(gy * columns) + gx] = scene.GetTerrainColour(tileX, tileY);
			}
		}

		scene.TerrainStep = step;
		scene.TerrainColumns = columns;
		scene.TerrainRows = rows;
		scene.TerrainCornerX = cornerX;
		scene.TerrainCornerY = cornerY;
		scene.TerrainHeights = heights;
		scene.TerrainTileColours = colours;
	}

	static void AddWaterFaces(Map3DScene scene)
	{
		var columns = scene.TerrainColumns;
		var rows = scene.TerrainRows;
		var step = scene.TerrainStep;
		for (var gy = 0; gy < rows; ++gy)
		{
			var tileY0 = gy * step;
			var tileY1 = Math.Min(tileY0 + step, scene.Height);
			var y0 = scene.TerrainCornerY[gy];
			var y1 = scene.TerrainCornerY[gy + 1];
			for (var gx = 0; gx < columns; ++gx)
			{
				var tileX0 = gx * step;
				var tileX1 = Math.Min(tileX0 + step, scene.Width);
				var sum = 0f;
				var count = 0;
				for (var ty = tileY0; ty < tileY1; ++ty)
				{
					for (var tx = tileX0; tx < tileX1; ++tx)
					{
						var waterHeight = scene.GetWaterHeight(tx, ty);
						if (waterHeight > 0f)
						{
							sum += waterHeight;
							count++;
						}
					}
				}

				if (count == 0)
				{
					continue;
				}

				var height = sum / count;
				var x0 = scene.TerrainCornerX[gx];
				var x1 = scene.TerrainCornerX[gx + 1];
				scene.Faces.Add(new Map3DQuad(
					new Vec3(x0, y0, height),
					new Vec3(x1, y0, height),
					new Vec3(x1, y1, height),
					new Vec3(x0, y1, height),
					WaterColour));
			}
		}
	}

	static void AddTrack(List<Map3DQuad> faces, int x, int y, TrackElement track)
	{
		var alongY = ((track.TypeByte & 0x03) & 1) == 0;
		var centreX = (x * TileSize) + (TileSize * 0.5f);
		var centreY = (y * TileSize) + (TileSize * 0.5f);
		var halfLength = TileSize * 0.5f;
		var halfWidth = TrackWidth * 0.5f;
		var baseZ = track.BaseZ * SmallZStep;
		if (alongY)
		{
			AddBox(faces, centreX - halfWidth, centreX + halfWidth, centreY - halfLength, centreY + halfLength, baseZ, baseZ + TrackHeight, TrackColour);
		}
		else
		{
			AddBox(faces, centreX - halfLength, centreX + halfLength, centreY - halfWidth, centreY + halfWidth, baseZ, baseZ + TrackHeight, TrackColour);
		}
	}

	static void AddRoad(List<Map3DQuad> faces, int x, int y, RoadElement road)
	{
		var alongY = ((road.TypeByte & 0x03) & 1) == 0;
		var centreX = (x * TileSize) + (TileSize * 0.5f);
		var centreY = (y * TileSize) + (TileSize * 0.5f);
		var halfLength = TileSize * 0.5f;
		var halfWidth = RoadWidth * 0.5f;
		var baseZ = road.BaseZ * SmallZStep;
		if (alongY)
		{
			AddBox(faces, centreX - halfWidth, centreX + halfWidth, centreY - halfLength, centreY + halfLength, baseZ, baseZ + RoadHeight, RoadColour);
		}
		else
		{
			AddBox(faces, centreX - halfLength, centreX + halfLength, centreY - halfWidth, centreY + halfWidth, baseZ, baseZ + RoadHeight, RoadColour);
		}
	}

	static void AddTree(List<Map3DQuad> faces, int x, int y, TreeElement tree)
	{
		var growth = tree._5 & 0x0F;
		var quadrant = (tree.TypeByte >> 6) & 0x03;
		var centreX = (x * TileSize) + TreeQuadrantX[quadrant];
		var centreY = (y * TileSize) + TreeQuadrantY[quadrant];
		var baseZ = tree.BaseZ * SmallZStep;
		var height = (4 + growth) * SmallZStep;
		var halfWidth = TreeWidth * 0.5f;
		AddBox(faces, centreX - halfWidth, centreX + halfWidth, centreY - halfWidth, centreY + halfWidth, baseZ, baseZ + height, TreeColour);
	}

	static void AddBox(List<Map3DQuad> faces, float minX, float maxX, float minY, float maxY, float baseZ, float topZ, uint colour)
	{
		faces.Add(new Map3DQuad(
			new Vec3(minX, minY, topZ),
			new Vec3(maxX, minY, topZ),
			new Vec3(maxX, maxY, topZ),
			new Vec3(minX, maxY, topZ),
			colour));
		faces.Add(new Map3DQuad(
			new Vec3(minX, minY, baseZ),
			new Vec3(maxX, minY, baseZ),
			new Vec3(maxX, minY, topZ),
			new Vec3(minX, minY, topZ),
			colour));
		faces.Add(new Map3DQuad(
			new Vec3(maxX, minY, baseZ),
			new Vec3(maxX, maxY, baseZ),
			new Vec3(maxX, maxY, topZ),
			new Vec3(maxX, minY, topZ),
			colour));
		faces.Add(new Map3DQuad(
			new Vec3(maxX, maxY, baseZ),
			new Vec3(minX, maxY, baseZ),
			new Vec3(minX, maxY, topZ),
			new Vec3(maxX, maxY, topZ),
			colour));
		faces.Add(new Map3DQuad(
			new Vec3(minX, maxY, baseZ),
			new Vec3(minX, minY, baseZ),
			new Vec3(minX, minY, topZ),
			new Vec3(minX, maxY, topZ),
			colour));
	}

	static void FinaliseBounds(Map3DScene scene, List<Map3DQuad> faces)
	{
		var any = false;
		var minZ = float.MaxValue;
		var maxZ = float.MinValue;

		foreach (var height in scene.CornerHeights)
		{
			UpdateHeight(height, ref minZ, ref maxZ, ref any);
		}

		foreach (var face in faces)
		{
			UpdateHeight(face.A.Z, ref minZ, ref maxZ, ref any);
			UpdateHeight(face.B.Z, ref minZ, ref maxZ, ref any);
			UpdateHeight(face.C.Z, ref minZ, ref maxZ, ref any);
			UpdateHeight(face.D.Z, ref minZ, ref maxZ, ref any);
		}

		if (!any)
		{
			minZ = 0f;
			maxZ = 0f;
		}

		scene.MinHeight = minZ;
		scene.MaxHeight = maxZ;
		var halfX = scene.Width * TileSize * 0.5f;
		var halfY = scene.Height * TileSize * 0.5f;
		var halfZ = (maxZ - minZ) * 0.5f;
		scene.Center = new Vec3(halfX, halfY, (minZ + maxZ) * 0.5f);
		scene.Radius = MathF.Sqrt((halfX * halfX) + (halfY * halfY) + (halfZ * halfZ));
	}

	static void UpdateHeight(float value, ref float minZ, ref float maxZ, ref bool any)
	{
		if (!any)
		{
			minZ = value;
			maxZ = value;
			any = true;
			return;
		}

		minZ = MathF.Min(minZ, value);
		maxZ = MathF.Max(maxZ, value);
	}
}