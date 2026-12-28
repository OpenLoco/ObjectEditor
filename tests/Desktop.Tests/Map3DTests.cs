using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.NUnit;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Dat.Types.SCV5;
using Gui.ViewModels.Loco.SCV5;
using Gui.Views;
using NUnit.Framework;
using System.Reactive;
using System.Runtime.InteropServices;

namespace Tests;

static class Map3DTestHelpers
{
	public static List<TileElement>[,] CreateMap(int width, int height)
	{
		var map = new List<TileElement>[width, height];
		for (var y = 0; y < height; ++y)
		{
			for (var x = 0; x < width; ++x)
			{
				map[x, y] = [];
			}
		}

		return map;
	}

	public static SurfaceElement Surface(byte baseZ = 0, byte slope = 0, byte water = 0, byte terrain = 0)
		=> new() { Type = ElementType.Surface, BaseZ = baseZ, Slope = slope, Water = water, Terrain = terrain };

	public static TrackElement Track(byte baseZ, byte rotation)
	{
		var element = new TrackElement { Type = ElementType.Track, BaseZ = baseZ };
		element.TypeByte |= (byte)(rotation & 0x03);
		return element;
	}

	public static RoadElement Road(byte baseZ, byte rotation)
	{
		var element = new RoadElement { Type = ElementType.Road, BaseZ = baseZ };
		element.TypeByte |= (byte)(rotation & 0x03);
		return element;
	}

	public static TreeElement Tree(byte baseZ, byte quadrant, byte growth)
	{
		var element = new TreeElement { Type = ElementType.Tree, BaseZ = baseZ, _5 = growth };
		element.TypeByte = (byte)(element.TypeByte | ((quadrant & 0x03) << 6));
		return element;
	}

	public static (float MinX, float MaxX, float MinY, float MaxY, float MinZ, float MaxZ) Bounds(Map3DScene scene)
	{
		var minX = float.MaxValue;
		var maxX = float.MinValue;
		var minY = float.MaxValue;
		var maxY = float.MinValue;
		var minZ = float.MaxValue;
		var maxZ = float.MinValue;
		foreach (var face in scene.Faces)
		{
			Update(face.A);
			Update(face.B);
			Update(face.C);
			Update(face.D);
		}

		return (minX, maxX, minY, maxY, minZ, maxZ);

		void Update(Vec3 point)
		{
			minX = MathF.Min(minX, point.X);
			maxX = MathF.Max(maxX, point.X);
			minY = MathF.Min(minY, point.Y);
			maxY = MathF.Max(maxY, point.Y);
			minZ = MathF.Min(minZ, point.Z);
			maxZ = MathF.Max(maxZ, point.Z);
		}
	}

	public static Map3DScene FlatScene(int width = 1, int height = 1, byte baseZ = 0)
	{
		var map = CreateMap(width, height);
		for (var y = 0; y < height; ++y)
		{
			for (var x = 0; x < width; ++x)
			{
				map[x, y].Add(Surface(baseZ: baseZ));
			}
		}

		return Map3DBuilder.Build(map, width, height);
	}

	public static byte[] ReadPixels(WriteableBitmap bitmap)
	{
		using var framebuffer = bitmap.Lock();
		var bytes = new byte[framebuffer.RowBytes * framebuffer.Size.Height];
		Marshal.Copy(framebuffer.Address, bytes, 0, bytes.Length);
		return bytes;
	}

	public static (byte R, byte G, byte B) BackgroundAt(int y, int height)
	{
		var t = height > 1 ? y / (float)(height - 1) : 0f;
		return (
			(byte)MathF.Round(26 + ((10 - 26) * t)),
			(byte)MathF.Round(36 + ((13 - 36) * t)),
			(byte)MathF.Round(50 + ((18 - 50) * t)));
	}

	public static int CountNonBackgroundPixels(WriteableBitmap bitmap)
	{
		using var framebuffer = bitmap.Lock();
		var bytes = new byte[framebuffer.RowBytes * framebuffer.Size.Height];
		Marshal.Copy(framebuffer.Address, bytes, 0, bytes.Length);
		var width = framebuffer.Size.Width;
		var height = framebuffer.Size.Height;
		var count = 0;
		for (var y = 0; y < height; ++y)
		{
			var background = BackgroundAt(y, height);
			for (var x = 0; x < width; ++x)
			{
				var index = (y * framebuffer.RowBytes) + (x * 4);
				if (bytes[index] != background.R || bytes[index + 1] != background.G || bytes[index + 2] != background.B)
				{
					count++;
				}
			}
		}

		return count;
	}
}

[TestFixture]
public sealed class Map3DTypesTests
{
	[Test]
	public void Vec3Operations()
	{
		var a = new Vec3(1f, 2f, 3f);
		var b = new Vec3(4f, -5f, 6f);
		Assert.That(a + b, Is.EqualTo(new Vec3(5f, -3f, 9f)));
		Assert.That(a - b, Is.EqualTo(new Vec3(-3f, 7f, -3f)));
		Assert.That(a * 2f, Is.EqualTo(new Vec3(2f, 4f, 6f)));
		Assert.That(Vec3.Dot(a, b), Is.EqualTo(12f));
		Assert.That(Vec3.Cross(new Vec3(1f, 0f, 0f), new Vec3(0f, 1f, 0f)), Is.EqualTo(new Vec3(0f, 0f, 1f)));

		var normalized = Vec3.Normalize(new Vec3(0f, 3f, 4f));
		Assert.That(normalized.X, Is.EqualTo(0f).Within(1e-5f));
		Assert.That(normalized.Y, Is.EqualTo(0.6f).Within(1e-5f));
		Assert.That(normalized.Z, Is.EqualTo(0.8f).Within(1e-5f));
		Assert.That(Vec3.Normalize(default), Is.EqualTo(default(Vec3)));
	}

	[Test]
	public void FromRgbPacksAndClamps()
	{
		Assert.That(Map3DColour.FromRgb(255, 0, 128), Is.EqualTo(0xFF0080u));
		Assert.That(Map3DColour.FromRgb(-5, 300, 10), Is.EqualTo(0x00FF0Au));
	}

	[Test]
	public void SceneAllocatesBuffersAndIndexesByRowMajor()
	{
		var scene = new Map3DScene(2, 3);
		Assert.That(scene.Width, Is.EqualTo(2));
		Assert.That(scene.Height, Is.EqualTo(3));
		Assert.That(scene.TileCount, Is.EqualTo(6));
		Assert.That(scene.CornerHeights, Has.Length.EqualTo(12));
		Assert.That(scene.TerrainColours, Has.Length.EqualTo(6));
		Assert.That(scene.WaterHeights, Has.Length.EqualTo(6));

		scene.CornerHeights[(1 * 3) + 2] = 7f;
		scene.TerrainColours[(1 * 2) + 1] = 0x1234u;
		scene.WaterHeights[(2 * 2) + 0] = 12f;
		Assert.That(scene.GetCornerHeight(2, 1), Is.EqualTo(7f));
		Assert.That(scene.GetTerrainColour(1, 1), Is.EqualTo(0x1234u));
		Assert.That(scene.GetWaterHeight(0, 2), Is.EqualTo(12f));
		Assert.That(new Map3DScene(0, 0).TileCount, Is.Zero);
	}
}

[TestFixture]
public sealed class Map3DBuilderTests
{
	[Test]
	public void BuildRejectsInvalidArguments()
	{
		_ = Assert.Throws<ArgumentNullException>(() => Map3DBuilder.Build(null!, 1, 1));
		_ = Assert.Throws<ArgumentOutOfRangeException>(() => Map3DBuilder.Build(Map3DTestHelpers.CreateMap(1, 1), 0, 1));
		_ = Assert.Throws<ArgumentOutOfRangeException>(() => Map3DBuilder.Build(Map3DTestHelpers.CreateMap(1, 1), 1, 0));
	}

	[Test]
	public void FlatSurfaceProducesHeightmapAndColour()
	{
		var map = Map3DTestHelpers.CreateMap(2, 1);
		map[0, 0].Add(Map3DTestHelpers.Surface(baseZ: 10, terrain: 3));
		var scene = Map3DBuilder.Build(map, 2, 1);

		Assert.That(scene.GetCornerHeight(0, 0), Is.EqualTo(40f));
		Assert.That(scene.GetCornerHeight(1, 0), Is.EqualTo(40f));
		Assert.That(scene.GetCornerHeight(1, 1), Is.EqualTo(40f));
		Assert.That(scene.GetCornerHeight(0, 1), Is.EqualTo(40f));
		Assert.That(scene.GetCornerHeight(2, 0), Is.Zero);
		Assert.That(scene.GetCornerHeight(2, 1), Is.Zero);
		Assert.That(scene.GetTerrainColour(0, 0), Is.EqualTo(Map3DColour.FromRgb(111 + 10 - 24, 75 + 10 + 24, 23 + 10 + 24)));
		Assert.That(scene.GetTerrainColour(1, 0), Is.EqualTo(Map3DBuilder.EmptyTerrainColour));
		Assert.That(scene.Faces, Is.Empty);
		Assert.That(scene.TerrainStep, Is.EqualTo(1));
		Assert.That(scene.MinHeight, Is.Zero);
		Assert.That(scene.MaxHeight, Is.EqualTo(40f));
	}

	[TestCase(0x01, 0, 0)]
	[TestCase(0x02, 1, 0)]
	[TestCase(0x04, 1, 1)]
	[TestCase(0x08, 0, 1)]
	public void SlopeLiftsSingleCorner(byte slope, int liftedX, int liftedY)
	{
		var map = Map3DTestHelpers.CreateMap(1, 1);
		map[0, 0].Add(Map3DTestHelpers.Surface(baseZ: 2, slope: slope));
		var scene = Map3DBuilder.Build(map, 1, 1);

		for (var y = 0; y <= 1; ++y)
		{
			for (var x = 0; x <= 1; ++x)
			{
				var expected = x == liftedX && y == liftedY ? 12f : 8f;
				Assert.That(scene.GetCornerHeight(x, y), Is.EqualTo(expected), $"corner ({x},{y})");
			}
		}
	}

	[Test]
	public void DoubleSlopeAndNonSlopeBits()
	{
		var map = Map3DTestHelpers.CreateMap(1, 1);
		map[0, 0].Add(Map3DTestHelpers.Surface(slope: 0x11));
		var scene = Map3DBuilder.Build(map, 1, 1);
		Assert.That(scene.GetCornerHeight(0, 0), Is.EqualTo(8f));
		Assert.That(scene.GetCornerHeight(1, 0), Is.Zero);
		Assert.That(scene.GetCornerHeight(1, 1), Is.Zero);
		Assert.That(scene.GetCornerHeight(0, 1), Is.Zero);

		var maskMap = Map3DTestHelpers.CreateMap(1, 1);
		maskMap[0, 0].Add(Map3DTestHelpers.Surface(baseZ: 1, slope: 0xE0));
		var masked = Map3DBuilder.Build(maskMap, 1, 1);
		Assert.That(masked.GetCornerHeight(0, 0), Is.EqualTo(4f));
	}

	[Test]
	public void AdjacentSurfacesAverageSharedCornerHeights()
	{
		var map = Map3DTestHelpers.CreateMap(2, 1);
		map[0, 0].Add(Map3DTestHelpers.Surface(baseZ: 0));
		map[1, 0].Add(Map3DTestHelpers.Surface(baseZ: 10));
		var scene = Map3DBuilder.Build(map, 2, 1);

		Assert.That(scene.GetCornerHeight(0, 0), Is.Zero);
		Assert.That(scene.GetCornerHeight(0, 1), Is.Zero);
		Assert.That(scene.GetCornerHeight(1, 0), Is.EqualTo(20f));
		Assert.That(scene.GetCornerHeight(1, 1), Is.EqualTo(20f));
		Assert.That(scene.GetCornerHeight(2, 0), Is.EqualTo(40f));
		Assert.That(scene.GetCornerHeight(2, 1), Is.EqualTo(40f));
	}

	[Test]
	public void WaterSurfaceCreatesFlatWaterQuad()
	{
		var map = Map3DTestHelpers.CreateMap(1, 1);
		map[0, 0].Add(Map3DTestHelpers.Surface(baseZ: 1, water: 3));
		var scene = Map3DBuilder.Build(map, 1, 1);

		Assert.That(scene.WaterCount, Is.EqualTo(1));
		Assert.That(scene.GetWaterHeight(0, 0), Is.EqualTo((3 * 16f) + 0.5f));
		var face = scene.Faces.Single();
		Assert.That(face.Colour, Is.EqualTo(Map3DBuilder.WaterColour));
		Assert.That(face.A, Is.EqualTo(new Vec3(0f, 0f, 48.5f)));
		Assert.That(face.B, Is.EqualTo(new Vec3(32f, 0f, 48.5f)));
		Assert.That(face.C, Is.EqualTo(new Vec3(32f, 32f, 48.5f)));
		Assert.That(face.D, Is.EqualTo(new Vec3(0f, 32f, 48.5f)));
	}

	[Test]
	public void WaterLevelUsesLowFiveBits()
	{
		var map = Map3DTestHelpers.CreateMap(1, 1);
		map[0, 0].Add(Map3DTestHelpers.Surface(water: 0x23));
		var scene = Map3DBuilder.Build(map, 1, 1);

		Assert.That(scene.GetWaterHeight(0, 0), Is.EqualTo((3 * 16f) + 0.5f));
		Assert.That(scene.WaterCount, Is.EqualTo(1));
		Assert.That(scene.Faces, Has.Count.EqualTo(1));
	}

	[Test]
	public void EmptyMapProducesFlatZeroScene()
	{
		var map = Map3DTestHelpers.CreateMap(2, 2);
		map[0, 0] = null!;
		var scene = Map3DBuilder.Build(map, 2, 2);

		Assert.That(scene.CornerHeights, Is.All.EqualTo(0f));
		Assert.That(scene.TerrainColours, Is.All.EqualTo(Map3DBuilder.EmptyTerrainColour));
		Assert.That(scene.Faces, Is.Empty);
		Assert.That(scene.MinHeight, Is.Zero);
		Assert.That(scene.MaxHeight, Is.Zero);
		Assert.That(scene.Center, Is.EqualTo(new Vec3(32f, 32f, 0f)));
		Assert.That(scene.Radius, Is.EqualTo(MathF.Sqrt(2048f)).Within(1e-4f));
		Assert.That(scene.TileCount, Is.EqualTo(4));
	}

	[TestCase(0)]
	[TestCase(2)]
	public void TrackAlongNorthSouthBounds(byte rotation)
	{
		var map = Map3DTestHelpers.CreateMap(1, 1);
		map[0, 0].Add(Map3DTestHelpers.Track(baseZ: 5, rotation: rotation));
		var scene = Map3DBuilder.Build(map, 1, 1);

		Assert.That(scene.TrackCount, Is.EqualTo(1));
		Assert.That(scene.Faces, Has.Count.EqualTo(5));
		Assert.That(scene.Faces.Select(face => face.Colour), Is.All.EqualTo(Map3DBuilder.TrackColour));
		var bounds = Map3DTestHelpers.Bounds(scene);
		Assert.That(bounds.MinX, Is.EqualTo(11f).Within(1e-4f));
		Assert.That(bounds.MaxX, Is.EqualTo(21f).Within(1e-4f));
		Assert.That(bounds.MinY, Is.EqualTo(0f).Within(1e-4f));
		Assert.That(bounds.MaxY, Is.EqualTo(32f).Within(1e-4f));
		Assert.That(bounds.MinZ, Is.EqualTo(20f).Within(1e-4f));
		Assert.That(bounds.MaxZ, Is.EqualTo(23f).Within(1e-4f));
	}

	[TestCase(1)]
	[TestCase(3)]
	public void TrackAlongEastWestBounds(byte rotation)
	{
		var map = Map3DTestHelpers.CreateMap(1, 1);
		map[0, 0].Add(Map3DTestHelpers.Track(baseZ: 5, rotation: rotation));
		var scene = Map3DBuilder.Build(map, 1, 1);

		var bounds = Map3DTestHelpers.Bounds(scene);
		Assert.That(bounds.MinX, Is.EqualTo(0f).Within(1e-4f));
		Assert.That(bounds.MaxX, Is.EqualTo(32f).Within(1e-4f));
		Assert.That(bounds.MinY, Is.EqualTo(11f).Within(1e-4f));
		Assert.That(bounds.MaxY, Is.EqualTo(21f).Within(1e-4f));
	}

	[Test]
	public void RoadCreatesRaisedBox()
	{
		var map = Map3DTestHelpers.CreateMap(1, 1);
		map[0, 0].Add(Map3DTestHelpers.Road(baseZ: 2, rotation: 1));
		var scene = Map3DBuilder.Build(map, 1, 1);

		Assert.That(scene.RoadCount, Is.EqualTo(1));
		Assert.That(scene.Faces, Has.Count.EqualTo(5));
		Assert.That(scene.Faces.Select(face => face.Colour), Is.All.EqualTo(Map3DBuilder.RoadColour));
		var bounds = Map3DTestHelpers.Bounds(scene);
		Assert.That(bounds.MinX, Is.EqualTo(0f).Within(1e-4f));
		Assert.That(bounds.MaxX, Is.EqualTo(32f).Within(1e-4f));
		Assert.That(bounds.MinY, Is.EqualTo(7f).Within(1e-4f));
		Assert.That(bounds.MaxY, Is.EqualTo(25f).Within(1e-4f));
		Assert.That(bounds.MinZ, Is.EqualTo(8f).Within(1e-4f));
		Assert.That(bounds.MaxZ, Is.EqualTo(10.5f).Within(1e-4f));
	}

	[TestCase(0, 40f, 72f)]
	[TestCase(1, 56f, 72f)]
	[TestCase(2, 56f, 88f)]
	[TestCase(3, 40f, 88f)]
	public void TreeCreatesBoxInQuadrant(byte quadrant, float centreX, float centreY)
	{
		var map = Map3DTestHelpers.CreateMap(2, 3);
		map[1, 2].Add(Map3DTestHelpers.Tree(baseZ: 3, quadrant: quadrant, growth: 5));
		var scene = Map3DBuilder.Build(map, 2, 3);

		Assert.That(scene.TreeCount, Is.EqualTo(1));
		Assert.That(scene.Faces, Has.Count.EqualTo(5));
		Assert.That(scene.Faces.Select(face => face.Colour), Is.All.EqualTo(Map3DBuilder.TreeColour));
		var bounds = Map3DTestHelpers.Bounds(scene);
		Assert.That(bounds.MinX, Is.EqualTo(centreX - 4f).Within(1e-4f));
		Assert.That(bounds.MaxX, Is.EqualTo(centreX + 4f).Within(1e-4f));
		Assert.That(bounds.MinY, Is.EqualTo(centreY - 4f).Within(1e-4f));
		Assert.That(bounds.MaxY, Is.EqualTo(centreY + 4f).Within(1e-4f));
		Assert.That(bounds.MinZ, Is.EqualTo(12f).Within(1e-4f));
		Assert.That(bounds.MaxZ, Is.EqualTo(48f).Within(1e-4f));
	}

	[Test]
	public void TreeGrowthMasksHighBits()
	{
		var map = Map3DTestHelpers.CreateMap(1, 1);
		var tree = Map3DTestHelpers.Tree(baseZ: 1, quadrant: 0, growth: 0);
		tree._5 = 0xD5;
		map[0, 0].Add(tree);
		var scene = Map3DBuilder.Build(map, 1, 1);

		var bounds = Map3DTestHelpers.Bounds(scene);
		Assert.That(bounds.MinZ, Is.EqualTo(4f).Within(1e-4f));
		Assert.That(bounds.MaxZ, Is.EqualTo(40f).Within(1e-4f));
	}

	[Test]
	public void LargeMapDecimatesTerrainRenderGrid()
	{
		var map = Map3DTestHelpers.CreateMap(129, 65);
		map[128, 64].Add(Map3DTestHelpers.Surface(baseZ: 7));
		var scene = Map3DBuilder.Build(map, 129, 65);

		Assert.That(scene.TerrainStep, Is.EqualTo(2));
		Assert.That(scene.TerrainColumns, Is.EqualTo(65));
		Assert.That(scene.TerrainRows, Is.EqualTo(33));
		Assert.That(scene.TerrainCornerX, Has.Length.EqualTo(66));
		Assert.That(scene.TerrainCornerY, Has.Length.EqualTo(34));
		Assert.That(scene.TerrainCornerX[^1], Is.EqualTo(129 * 32f));
		Assert.That(scene.TerrainCornerY[^1], Is.EqualTo(65 * 32f));
		Assert.That(scene.TerrainHeights, Has.Length.EqualTo(66 * 34));
		Assert.That(scene.TerrainTileColours, Has.Length.EqualTo(65 * 33));
		Assert.That(scene.GetTerrainRenderHeight(65, 33), Is.EqualTo(28f));
		Assert.That(scene.TerrainTileColours[^1], Is.EqualTo(scene.GetTerrainColour(128, 64)));
		Assert.That(scene.CornerHeights, Has.Length.EqualTo(130 * 66));
	}

	[Test]
	public void MapWithinRenderResolutionKeepsFullResolutionGrid()
	{
		var scene = Map3DBuilder.Build(Map3DTestHelpers.CreateMap(128, 128), 128, 128);
		Assert.That(scene.TerrainStep, Is.EqualTo(1));
		Assert.That(scene.TerrainColumns, Is.EqualTo(128));
		Assert.That(scene.TerrainRows, Is.EqualTo(128));
		Assert.That(scene.TerrainHeights, Has.Length.EqualTo(129 * 129));
	}

	[Test]
	public void BoundsIncludeTerrainAndFaceGeometry()
	{
		var map = Map3DTestHelpers.CreateMap(1, 1);
		map[0, 0].Add(Map3DTestHelpers.Surface(baseZ: 1));
		map[0, 0].Add(Map3DTestHelpers.Tree(baseZ: 1, quadrant: 0, growth: 15));
		var scene = Map3DBuilder.Build(map, 1, 1);

		Assert.That(scene.MinHeight, Is.EqualTo(4f));
		Assert.That(scene.MaxHeight, Is.EqualTo(80f));
		Assert.That(scene.Center, Is.EqualTo(new Vec3(16f, 16f, 42f)));
		Assert.That(scene.Radius, Is.EqualTo(MathF.Sqrt((16f * 16f) + (16f * 16f) + (38f * 38f))).Within(1e-4f));
	}
}

[TestFixture]
public sealed class Map3DCameraTests
{
	[Test]
	public void FrameRejectsNullScene()
	{
		var camera = new Map3DCamera();
		_ = Assert.Throws<ArgumentNullException>(() => camera.Frame(null!));
	}

	[Test]
	public void FrameCentresAndFitsScene()
	{
		var scene = new Map3DScene(1, 1) { Center = new Vec3(16f, 16f, 10f), Radius = 100f };
		var camera = new Map3DCamera();
		camera.Frame(scene);

		Assert.That(camera.Target, Is.EqualTo(new Vec3(16f, 16f, 10f)));
		Assert.That(camera.Yaw, Is.EqualTo(Map3DCamera.DefaultYaw));
		Assert.That(camera.Pitch, Is.EqualTo(Map3DCamera.DefaultPitch));
		Assert.That(camera.SceneRadius, Is.EqualTo(100f));
		Assert.That(camera.Distance, Is.EqualTo(210f).Within(1e-3f));
	}

	[Test]
	public void FrameClampsTinyRadiusToOne()
	{
		var camera = new Map3DCamera();
		camera.Frame(new Map3DScene(0, 0));

		Assert.That(camera.SceneRadius, Is.EqualTo(1f));
		Assert.That(camera.Distance, Is.EqualTo(2.1f).Within(1e-4f));
	}

	[Test]
	public void OrbitWrapsYawAndClampsPitch()
	{
		var camera = new Map3DCamera();
		camera.Yaw = 0f;
		camera.Orbit(10f, 0f);
		Assert.That(camera.Yaw, Is.EqualTo(10f - (4f * MathF.PI)).Within(1e-4f));
		Assert.That(camera.Pitch, Is.EqualTo(Map3DCamera.DefaultPitch));

		camera.Yaw = 0f;
		camera.Orbit(-10f, 0f);
		Assert.That(camera.Yaw, Is.EqualTo(-10f + (4f * MathF.PI)).Within(1e-4f));

		camera.Orbit(0f, 100f);
		Assert.That(camera.Pitch, Is.EqualTo(Map3DCamera.MaxPitch));
		camera.Orbit(0f, -100f);
		Assert.That(camera.Pitch, Is.EqualTo(Map3DCamera.MinPitch));
	}

	[Test]
	public void OrbitIgnoresNonFiniteDeltas()
	{
		var camera = new Map3DCamera();
		var yaw = camera.Yaw;
		var pitch = camera.Pitch;
		camera.Orbit(float.NaN, 0f);
		camera.Orbit(0f, float.PositiveInfinity);
		Assert.That(camera.Yaw, Is.EqualTo(yaw));
		Assert.That(camera.Pitch, Is.EqualTo(pitch));
	}

	[Test]
	public void ZoomClampsToSceneRadius()
	{
		var camera = new Map3DCamera();
		camera.Frame(new Map3DScene(1, 1) { Radius = 100f });
		var fitted = camera.Distance;

		camera.Zoom(0.5f);
		Assert.That(camera.Distance, Is.EqualTo(fitted * 0.5f).Within(1e-3f));
		camera.Zoom(0.0001f);
		Assert.That(camera.Distance, Is.EqualTo(100f * Map3DCamera.MinDistanceFactor).Within(1e-4f));
		camera.Zoom(1e6f);
		Assert.That(camera.Distance, Is.EqualTo(100f * Map3DCamera.MaxDistanceFactor).Within(1e-4f));

		camera.Distance = 50f;
		camera.Zoom(0f);
		camera.Zoom(-2f);
		camera.Zoom(float.NaN);
		camera.Zoom(float.PositiveInfinity);
		Assert.That(camera.Distance, Is.EqualTo(50f));
	}

	[Test]
	public void ProjectionCentresTargetAndUsesShorterDimension()
	{
		var camera = new Map3DCamera();
		camera.Frame(new Map3DScene(1, 1) { Center = new Vec3(10f, 20f, 30f), Radius = 100f });
		var projection = camera.CreateProjection(800f, 600f);

		Assert.That(projection.CenterX, Is.EqualTo(400f));
		Assert.That(projection.CenterY, Is.EqualTo(300f));
		Assert.That(projection.Focal, Is.EqualTo(300f * MathF.Sqrt(3f)).Within(1e-2f));
		Assert.That(projection.Project(camera.Target, out var sx, out var sy, out var depth), Is.True);
		Assert.That(sx, Is.EqualTo(400f).Within(1e-3f));
		Assert.That(sy, Is.EqualTo(300f).Within(1e-3f));
		Assert.That(depth, Is.EqualTo(camera.Distance).Within(1e-2f));

		var portrait = camera.CreateProjection(200f, 1000f);
		Assert.That(portrait.Focal, Is.EqualTo(100f * MathF.Sqrt(3f)).Within(1e-2f));

		var clamped = camera.CreateProjection(0f, -10f);
		Assert.That(clamped.CenterX, Is.EqualTo(0.5f));
		Assert.That(clamped.CenterY, Is.EqualTo(0.5f));
	}

	[Test]
	public void ProjectRejectsPointsBehindCamera()
	{
		var camera = new Map3DCamera();
		camera.Frame(new Map3DScene(1, 1) { Radius = 100f });
		var projection = camera.CreateProjection(640f, 480f);
		var behind = projection.Eye - (projection.Forward * 10f);

		Assert.That(projection.Project(behind, out var sx, out var sy, out var depth), Is.False);
		Assert.That(sx, Is.Zero);
		Assert.That(sy, Is.Zero);
		Assert.That(depth, Is.EqualTo(-10f).Within(1e-3f));
	}

	[Test]
	public void ViewSpaceAndProjectViewPoint()
	{
		var camera = new Map3DCamera();
		camera.Frame(new Map3DScene(1, 1) { Radius = 100f });
		var projection = camera.CreateProjection(640f, 480f);
		var world = projection.Eye + (projection.Right * 3f) + (projection.Up * 4f) + (projection.Forward * 5f);

		var view = projection.ToViewSpace(world);
		Assert.That(view.X, Is.EqualTo(3f).Within(1e-3f));
		Assert.That(view.Y, Is.EqualTo(4f).Within(1e-3f));
		Assert.That(view.Z, Is.EqualTo(5f).Within(1e-3f));

		projection.ProjectViewPoint(view, out var sx, out var sy);
		Assert.That(sx, Is.EqualTo(320f + ((3f * projection.Focal) / 5f)).Within(1e-2f));
		Assert.That(sy, Is.EqualTo(240f - ((4f * projection.Focal) / 5f)).Within(1e-2f));
	}
}

[TestFixture]
public sealed class Map3DRendererTests
{
	[AvaloniaTest]
	public void ResizeClampsAndReusesDimensions()
	{
		using var renderer = new Map3DRenderer();

		Assert.That(renderer.Resize(0, 0), Is.True);
		Assert.That(renderer.Bitmap, Is.Not.Null);
		Assert.That(renderer.Bitmap!.PixelSize, Is.EqualTo(new PixelSize(1, 1)));

		Assert.That(renderer.Resize(1, 1), Is.False);
		Assert.That(renderer.Resize(64, 32), Is.True);
		Assert.That(renderer.Bitmap!.PixelSize, Is.EqualTo(new PixelSize(64, 32)));
		Assert.That(renderer.Resize(99999, 10), Is.True);
		Assert.That(renderer.Bitmap!.PixelSize, Is.EqualTo(new PixelSize(2048, 10)));
	}

	[Test]
	public void RenderGuardsNullArguments()
	{
		using var renderer = new Map3DRenderer();
		_ = Assert.Throws<ArgumentNullException>(() => renderer.Render(null!, new Map3DCamera()));
		_ = Assert.Throws<ArgumentNullException>(() => renderer.Render(new Map3DScene(0, 0), null!));
		Assert.That(renderer.Render(new Map3DScene(0, 0), new Map3DCamera()), Is.Null);
	}

	[AvaloniaTest]
	public void EmptySceneRendersBackgroundGradient()
	{
		using var renderer = new Map3DRenderer();
		Assert.That(renderer.Resize(2, 2), Is.True);
		var scene = new Map3DScene(0, 0);
		var camera = new Map3DCamera();
		camera.Frame(scene);

		var bitmap = renderer.Render(scene, camera);
		Assert.That(bitmap, Is.Not.Null);

		var bytes = Map3DTestHelpers.ReadPixels(bitmap!);
		var stride = bytes.Length / 2;
		Assert.That(bytes[0], Is.EqualTo(26));
		Assert.That(bytes[1], Is.EqualTo(36));
		Assert.That(bytes[2], Is.EqualTo(50));
		Assert.That(bytes[3], Is.EqualTo(255));
		Assert.That(bytes[stride + 0], Is.EqualTo(10));
		Assert.That(bytes[stride + 1], Is.EqualTo(13));
		Assert.That(bytes[stride + 2], Is.EqualTo(18));
		Assert.That(bytes[stride + 3], Is.EqualTo(255));
		Assert.That(Map3DTestHelpers.CountNonBackgroundPixels(bitmap!), Is.Zero);
	}

	[AvaloniaTest]
	public void SceneGeometryDrawsOverBackground()
	{
		using var renderer = new Map3DRenderer();
		Assert.That(renderer.Resize(64, 64), Is.True);

		var flat = Map3DTestHelpers.FlatScene(1, 1, 2);
		var camera = new Map3DCamera();
		camera.Frame(flat);
		var flatBitmap = renderer.Render(flat, camera)!;
		Assert.That(Map3DTestHelpers.CountNonBackgroundPixels(flatBitmap), Is.GreaterThan(0));
		var flatPixels = Map3DTestHelpers.ReadPixels(flatBitmap);

		var map = Map3DTestHelpers.CreateMap(1, 1);
		map[0, 0].Add(Map3DTestHelpers.Surface(baseZ: 2));
		map[0, 0].Add(Map3DTestHelpers.Track(baseZ: 2, rotation: 0));
		map[0, 0].Add(Map3DTestHelpers.Road(baseZ: 2, rotation: 1));
		map[0, 0].Add(Map3DTestHelpers.Tree(baseZ: 2, quadrant: 0, growth: 10));
		var detailed = Map3DBuilder.Build(map, 1, 1);
		camera.Frame(detailed);
		var detailedBitmap = renderer.Render(detailed, camera)!;
		Assert.That(Map3DTestHelpers.CountNonBackgroundPixels(detailedBitmap), Is.GreaterThan(0));
		Assert.That(Map3DTestHelpers.ReadPixels(detailedBitmap), Is.Not.EqualTo(flatPixels));
	}

	[AvaloniaTest]
	public void NearPlaneClippingDoesNotThrow()
	{
		using var renderer = new Map3DRenderer();
		Assert.That(renderer.Resize(32, 32), Is.True);
		var scene = Map3DTestHelpers.FlatScene(4, 4, 40);
		var camera = new Map3DCamera();
		camera.Frame(scene);
		camera.Distance = 1f;

		var bitmap = renderer.Render(scene, camera);
		Assert.That(bitmap, Is.Not.Null);
	}

	[AvaloniaTest]
	public void DisposeClearsStateAndIsIdempotent()
	{
		var renderer = new Map3DRenderer();
		Assert.That(renderer.Resize(8, 8), Is.True);
		renderer.Dispose();
		Assert.That(renderer.Bitmap, Is.Null);
		Assert.That(renderer.Width, Is.Zero);
		Assert.That(renderer.Height, Is.Zero);
		renderer.Dispose();
	}
}

[TestFixture]
public sealed class Map3DViewModelTests
{
	[AvaloniaTest]
	public void DefaultsAreInactiveButAutoRotating()
	{
		using var vm = new Map3DViewModel();
		Assert.That(vm.IsAutoRotating, Is.True);
		Assert.That(vm.IsActive, Is.False);
		Assert.That(vm.HasScene, Is.False);
		Assert.That(vm.Scene, Is.Null);
		Assert.That(vm.Bitmap, Is.Null);
		Assert.That(vm.IsRenderLoopRunning, Is.False);
		Assert.That(vm.ViewportWidth, Is.EqualTo(Map3DViewModel.DefaultViewportWidth));
		Assert.That(vm.ViewportHeight, Is.EqualTo(Map3DViewModel.DefaultViewportHeight));
		Assert.That(vm.Camera, Is.Not.Null);
		Assert.That(vm.ResetViewCommand, Is.Not.Null);
	}

	[AvaloniaTest]
	public void InactiveViewModelLoadsWithoutRenderingOrTimer()
	{
		using var vm = new Map3DViewModel();
		vm.Resize(64, 48);
		var scene = Map3DTestHelpers.FlatScene(1, 1, 1);
		vm.LoadScene(scene);

		Assert.That(vm.HasScene, Is.True);
		Assert.That(vm.Scene, Is.SameAs(scene));
		Assert.That(vm.ViewportWidth, Is.EqualTo(64));
		Assert.That(vm.ViewportHeight, Is.EqualTo(48));
		Assert.That(vm.Bitmap, Is.Null);
		Assert.That(vm.IsRenderLoopRunning, Is.False);
	}

	[AvaloniaTest]
	public void ActivatingRendersAndTogglesAutoRotationTimer()
	{
		using var vm = new Map3DViewModel();
		vm.Resize(64, 48);
		vm.LoadScene(Map3DTestHelpers.FlatScene(1, 1, 1));

		vm.IsActive = true;
		Assert.That(vm.Bitmap, Is.Not.Null);
		Assert.That(vm.Bitmap!.PixelSize, Is.EqualTo(new PixelSize(64, 48)));
		Assert.That(vm.IsRenderLoopRunning, Is.True);

		vm.IsAutoRotating = false;
		Assert.That(vm.IsRenderLoopRunning, Is.False);
		vm.IsAutoRotating = true;
		Assert.That(vm.IsRenderLoopRunning, Is.True);

		vm.IsActive = false;
		Assert.That(vm.IsRenderLoopRunning, Is.False);
		Assert.That(vm.Bitmap, Is.Not.Null);
	}

	[AvaloniaTest]
	public void LoadingNullSceneClearsBitmapAndStopsLoop()
	{
		using var vm = new Map3DViewModel();
		vm.Resize(32, 24);
		vm.LoadScene(Map3DTestHelpers.FlatScene(1, 1, 1));
		vm.IsActive = true;
		var rendered = 0;
		vm.FrameRendered += (_, _) => rendered++;

		vm.LoadScene(null);
		Assert.That(vm.HasScene, Is.False);
		Assert.That(vm.Scene, Is.Null);
		Assert.That(vm.Bitmap, Is.Null);
		Assert.That(vm.IsRenderLoopRunning, Is.False);
		Assert.That(rendered, Is.EqualTo(1));
	}

	[AvaloniaTest]
	public void LoadingNewSceneReframesCamera()
	{
		using var vm = new Map3DViewModel();
		var first = Map3DTestHelpers.FlatScene(1, 1, 1);
		var second = new Map3DScene(2, 2) { Center = new Vec3(50f, 60f, 70f), Radius = 90f };
		vm.LoadScene(first);
		vm.LoadScene(second);

		Assert.That(vm.Scene, Is.SameAs(second));
		Assert.That(vm.Camera.Target, Is.EqualTo(new Vec3(50f, 60f, 70f)));
		Assert.That(vm.Camera.SceneRadius, Is.EqualTo(90f));
		Assert.That(vm.Camera.Distance, Is.EqualTo(189f).Within(1e-2f));
	}

	[AvaloniaTest]
	public void ResizeClampsAndRerendersWhenActive()
	{
		using var vm = new Map3DViewModel();
		vm.LoadScene(Map3DTestHelpers.FlatScene(1, 1, 1));
		vm.Resize(20, 10);
		vm.IsActive = true;

		vm.Resize(48, 36);
		Assert.That(vm.ViewportWidth, Is.EqualTo(48));
		Assert.That(vm.ViewportHeight, Is.EqualTo(36));
		Assert.That(vm.Bitmap!.PixelSize, Is.EqualTo(new PixelSize(48, 36)));

		vm.Resize(0, 0);
		Assert.That(vm.ViewportWidth, Is.EqualTo(1));
		Assert.That(vm.ViewportHeight, Is.EqualTo(1));

		vm.Resize(99999, 20);
		Assert.That(vm.ViewportWidth, Is.EqualTo(Map3DViewModel.MaxViewportSize));
		Assert.That(vm.ViewportHeight, Is.EqualTo(20));
	}

	[AvaloniaTest]
	public void ManualCameraControlsMoveCameraAndRaiseFrame()
	{
		using var vm = new Map3DViewModel();
		vm.Resize(32, 32);
		vm.LoadScene(Map3DTestHelpers.FlatScene(1, 1, 1));
		vm.IsActive = true;
		var rendered = 0;
		vm.FrameRendered += (_, _) => rendered++;

		var yaw = vm.Camera.Yaw;
		vm.AdvanceAutoRotation();
		Assert.That(vm.Camera.Yaw, Is.EqualTo(yaw + Map3DViewModel.AutoRotateRadiansPerTick).Within(1e-4f));

		vm.OrbitByPixels(10f, -5f);
		Assert.That(vm.Camera.Yaw, Is.EqualTo(yaw + Map3DViewModel.AutoRotateRadiansPerTick + (10f * Map3DViewModel.OrbitRadiansPerPixel)).Within(1e-4f));
		Assert.That(vm.Camera.Pitch, Is.EqualTo(Map3DCamera.DefaultPitch + (5f * Map3DViewModel.OrbitRadiansPerPixel)).Within(1e-4f));

		var distance = vm.Camera.Distance;
		vm.ZoomByWheelDelta(1f);
		Assert.That(vm.Camera.Distance, Is.EqualTo(distance * Map3DViewModel.ZoomInFactor).Within(1e-3f));
		Assert.That(rendered, Is.EqualTo(3));
	}

	[AvaloniaTest]
	public void ZoomIgnoresZeroAndNonFiniteDeltas()
	{
		using var vm = new Map3DViewModel();
		vm.LoadScene(Map3DTestHelpers.FlatScene(1, 1, 1));
		var distance = vm.Camera.Distance;
		vm.ZoomByWheelDelta(0f);
		vm.ZoomByWheelDelta(float.NaN);
		vm.ZoomByWheelDelta(float.PositiveInfinity);
		Assert.That(vm.Camera.Distance, Is.EqualTo(distance));
	}

	[AvaloniaTest]
	public void ResetViewRestoresFramedCamera()
	{
		using var vm = new Map3DViewModel();
		vm.LoadScene(Map3DTestHelpers.FlatScene(1, 1, 1));
		var framedDistance = vm.Camera.Distance;
		vm.OrbitByPixels(40f, 20f);
		vm.ZoomByWheelDelta(2f);

		vm.ResetView();
		Assert.That(vm.Camera.Yaw, Is.EqualTo(Map3DCamera.DefaultYaw));
		Assert.That(vm.Camera.Pitch, Is.EqualTo(Map3DCamera.DefaultPitch));
		Assert.That(vm.Camera.Distance, Is.EqualTo(framedDistance).Within(1e-3f));

		vm.OrbitByPixels(40f, 20f);
		vm.ResetViewCommand.Execute().Subscribe(_ => { });
		Dispatcher.UIThread.RunJobs();
		Assert.That(vm.Camera.Yaw, Is.EqualTo(Map3DCamera.DefaultYaw));
		Assert.That(vm.Camera.Pitch, Is.EqualTo(Map3DCamera.DefaultPitch));
		Assert.That(vm.Camera.Distance, Is.EqualTo(framedDistance).Within(1e-3f));
	}

	[AvaloniaTest]
	public void ControlsWithoutSceneAreNoOps()
	{
		using var vm = new Map3DViewModel();
		Assert.DoesNotThrow(() =>
		{
			vm.AdvanceAutoRotation();
			vm.OrbitByPixels(10f, 10f);
			vm.ZoomByWheelDelta(1f);
			vm.ResetView();
		});
		Assert.That(vm.Bitmap, Is.Null);
		Assert.That(vm.IsRenderLoopRunning, Is.False);
		Assert.That(vm.Camera.Yaw, Is.EqualTo(Map3DCamera.DefaultYaw));
	}

	[AvaloniaTest]
	public void DisposeStopsLoopClearsBitmapAndIsIdempotent()
	{
		var vm = new Map3DViewModel();
		vm.Resize(32, 32);
		vm.LoadScene(Map3DTestHelpers.FlatScene(1, 1, 1));
		vm.IsActive = true;
		Assert.That(vm.IsRenderLoopRunning, Is.True);

		vm.Dispose();
		Assert.That(vm.IsRenderLoopRunning, Is.False);
		Assert.That(vm.Bitmap, Is.Null);

		vm.IsActive = true;
		Assert.That(vm.Bitmap, Is.Null);
		vm.Resize(64, 64);
		vm.LoadScene(null);
		vm.Dispose();
	}
}

[TestFixture]
public sealed class Map3DViewportTests
{
	[AvaloniaTest]
	public void ViewportTracksAttachmentVisibilityAndDataContextLifecycle()
	{
		using var vm = new Map3DViewModel();
		using var vm2 = new Map3DViewModel();
		vm.LoadScene(Map3DTestHelpers.FlatScene(2, 2, 2));
		vm2.LoadScene(Map3DTestHelpers.FlatScene(2, 2, 2));

		var viewport = new Map3DViewport
		{
			Width = 160,
			Height = 120,
			DataContext = vm,
		};
		var window = new Window
		{
			Width = 200,
			Height = 180,
			Content = viewport,
		};

		try
		{
			window.Show();
			window.UpdateLayout();
			Dispatcher.UIThread.RunJobs();

			Assert.That(vm.IsActive, Is.True);
			Assert.That(vm.IsRenderLoopRunning, Is.True);
			Assert.That(vm.Bitmap, Is.Not.Null);
			Assert.That(vm.ViewportWidth, Is.EqualTo(160));
			Assert.That(vm.ViewportHeight, Is.EqualTo(120));
			Assert.That(viewport.HitTest(new Point(10, 10)), Is.True);
			Assert.That(viewport.HitTest(new Point(-5, -5)), Is.False);

			viewport.IsVisible = false;
			window.UpdateLayout();
			Dispatcher.UIThread.RunJobs();
			Assert.That(vm.IsActive, Is.False);
			Assert.That(vm.IsRenderLoopRunning, Is.False);

			viewport.IsVisible = true;
			window.UpdateLayout();
			Dispatcher.UIThread.RunJobs();
			Assert.That(vm.IsActive, Is.True);
			Assert.That(vm.IsRenderLoopRunning, Is.True);

			viewport.DataContext = vm2;
			Dispatcher.UIThread.RunJobs();
			Assert.That(vm.IsActive, Is.False);
			Assert.That(vm.IsRenderLoopRunning, Is.False);
			Assert.That(vm2.IsActive, Is.True);
			Assert.That(vm2.IsRenderLoopRunning, Is.True);
			Assert.That(vm2.Bitmap, Is.Not.Null);
			Assert.That(vm2.ViewportWidth, Is.EqualTo(160));
			Assert.That(vm2.ViewportHeight, Is.EqualTo(120));

			viewport.DataContext = null;
			Dispatcher.UIThread.RunJobs();
			Assert.That(vm2.IsActive, Is.False);
			Assert.That(vm2.IsRenderLoopRunning, Is.False);

			window.Close();
			Dispatcher.UIThread.RunJobs();
			Assert.That(vm.IsActive, Is.False);
			Assert.That(vm2.IsActive, Is.False);
			Assert.That(vm.IsRenderLoopRunning, Is.False);
			Assert.That(vm2.IsRenderLoopRunning, Is.False);
		}
		finally
		{
			window.Close();
		}
	}

	[AvaloniaTest]
	public void ViewportRendersWithoutTimerWhenAutoRotationDisabled()
	{
		using var vm = new Map3DViewModel();
		vm.IsAutoRotating = false;
		vm.LoadScene(Map3DTestHelpers.FlatScene(2, 2, 2));

		var viewport = new Map3DViewport
		{
			Width = 80,
			Height = 60,
			DataContext = vm,
		};
		var window = new Window
		{
			Width = 120,
			Height = 100,
			Content = viewport,
		};

		try
		{
			window.Show();
			window.UpdateLayout();
			Dispatcher.UIThread.RunJobs();

			Assert.That(vm.IsActive, Is.True);
			Assert.That(vm.Bitmap, Is.Not.Null);
			Assert.That(vm.IsRenderLoopRunning, Is.False);
		}
		finally
		{
			window.Close();
		}
	}
}