using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.NUnit;
using Avalonia.Threading;
using Dat.Types.SCV5;
using Gui.ViewModels.Loco.SCV5;
using Gui.Views;
using NUnit.Framework;
using System.Reactive;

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
public sealed class Map3DProjectionTests
{
	[AvaloniaTest]
	public void CaptureCopiesCameraState()
	{
		var camera = new Map3DCamera();
		camera.Frame(Map3DTestHelpers.FlatScene(2, 2, 2));
		camera.Orbit(0.3f, -0.1f);
		camera.Zoom(0.5f);

		var state = camera.Capture();

		Assert.That(state.Target, Is.EqualTo(camera.Target));
		Assert.That(state.Yaw, Is.EqualTo(camera.Yaw));
		Assert.That(state.Pitch, Is.EqualTo(camera.Pitch));
		Assert.That(state.Distance, Is.EqualTo(camera.Distance));
		Assert.That(state.FieldOfView, Is.EqualTo(camera.FieldOfView));
		Assert.That(state.SceneRadius, Is.EqualTo(camera.SceneRadius));
	}

	[AvaloniaTest]
	public void WriteViewProjectionMapsTargetAndScreenCoordinates()
	{
		var camera = new Map3DCamera();
		var scene = Map3DTestHelpers.FlatScene(4, 4, 4);
		camera.Frame(scene);
		var state = camera.Capture();
		var projection = state.CreateProjection(640, 480);
		var matrix = new float[16];

		projection.WriteViewProjection(matrix, 640, 480, 1f, 1000f);

		Assert.That(matrix.All(float.IsFinite), Is.True);

		var targetClip = Clip(matrix, projection.Eye + projection.Forward * state.Distance);
		Assert.That(targetClip.X, Is.EqualTo(0f).Within(1e-3f));
		Assert.That(targetClip.Y, Is.EqualTo(0f).Within(1e-3f));
		Assert.That(targetClip.W, Is.EqualTo(state.Distance).Within(1e-3f));

		var nearClip = Clip(matrix, projection.Eye + projection.Forward * 1f);
		var farClip = Clip(matrix, projection.Eye + projection.Forward * 1000f);
		Assert.That(nearClip.Z / nearClip.W, Is.EqualTo(-1f).Within(1e-3f));
		Assert.That(farClip.Z / farClip.W, Is.EqualTo(1f).Within(1e-3f));

		var viewPoint = new Map3DViewPoint(3f, 4f, 5f);
		projection.ProjectViewPoint(viewPoint, out var screenX, out var screenY);
		var world = projection.Eye + (projection.Right * viewPoint.X) + (projection.Up * viewPoint.Y) + (projection.Forward * viewPoint.Z);
		var clip = Clip(matrix, world);
		var ndcX = clip.X / clip.W;
		var ndcY = clip.Y / clip.W;
		Assert.That((ndcX * 0.5f + 0.5f) * 640f, Is.EqualTo(screenX).Within(1e-2f));
		Assert.That((0.5f - (ndcY * 0.5f)) * 480f, Is.EqualTo(screenY).Within(1e-2f));
	}

	[AvaloniaTest]
	public void WriteViewProjectionRejectsShortSpan()
	{
		var camera = new Map3DCamera();
		camera.Frame(Map3DTestHelpers.FlatScene(1, 1, 0));
		var projection = camera.Capture().CreateProjection(640, 480);

		Assert.Throws<ArgumentException>(() => projection.WriteViewProjection(new float[15], 640, 480, 1f, 100f));
	}

	[AvaloniaTest]
	public void WriteViewProjectionClampsViewportAndPlanes()
	{
		var camera = new Map3DCamera();
		var scene = Map3DTestHelpers.FlatScene(1, 1, 0);
		camera.Frame(scene);
		var state = camera.Capture();
		var projection = state.CreateProjection(1, 1);
		var matrix = new float[16];

		projection.WriteViewProjection(matrix, 0, -5, -1f, 0f);

		Assert.That(matrix.All(float.IsFinite), Is.True);
		var targetClip = Clip(matrix, projection.Eye + projection.Forward * state.Distance);
		Assert.That(targetClip.X, Is.EqualTo(0f).Within(1e-3f));
		Assert.That(targetClip.Y, Is.EqualTo(0f).Within(1e-3f));
		var nearClip = Clip(matrix, projection.Eye + projection.Forward * 0.01f);
		Assert.That(nearClip.Z / nearClip.W, Is.EqualTo(-1f).Within(1e-2f));
	}

	private static (float X, float Y, float Z, float W) Clip(float[] matrix, Vec3 point)
		=> (
			(matrix[0] * point.X) + (matrix[4] * point.Y) + (matrix[8] * point.Z) + matrix[12],
			(matrix[1] * point.X) + (matrix[5] * point.Y) + (matrix[9] * point.Z) + matrix[13],
			(matrix[2] * point.X) + (matrix[6] * point.Y) + (matrix[10] * point.Z) + matrix[14],
			(matrix[3] * point.X) + (matrix[7] * point.Y) + (matrix[11] * point.Z) + matrix[15]);
}

[TestFixture]
public sealed class Map3DMeshBuilderTests
{
	[Test]
	public void BuildRejectsNullScene()
		=> Assert.Throws<ArgumentNullException>(() => Map3DMeshBuilder.Build(null!));

	[Test]
	public void EmptySceneProducesEmptyMesh()
	{
		var mesh = Map3DMeshBuilder.Build(new Map3DScene(0, 0));

		Assert.That(mesh.TerrainQuadCount, Is.EqualTo(0));
		Assert.That(mesh.FaceQuadCount, Is.EqualTo(0));
		Assert.That(mesh.VertexCount, Is.EqualTo(0));
		Assert.That(mesh.IndexCount, Is.EqualTo(0));
		Assert.That(mesh.TriangleCount, Is.EqualTo(0));
	}

	[Test]
	public void FlatSceneProducesIndexedTerrainMesh()
	{
		var mesh = Map3DMeshBuilder.Build(Map3DTestHelpers.FlatScene(2, 2, 0));

		Assert.That(mesh.TerrainQuadCount, Is.EqualTo(4));
		Assert.That(mesh.FaceQuadCount, Is.EqualTo(0));
		Assert.That(mesh.VertexCount, Is.EqualTo(16));
		Assert.That(mesh.IndexCount, Is.EqualTo(24));
		Assert.That(mesh.TriangleCount, Is.EqualTo(8));

		Assert.That(mesh.Vertices[0], Is.EqualTo(0f).Within(1e-4f));
		Assert.That(mesh.Vertices[1], Is.EqualTo(0f).Within(1e-4f));
		Assert.That(mesh.Vertices[2], Is.EqualTo(0f).Within(1e-4f));
		Assert.That(mesh.Vertices[3], Is.EqualTo(0f).Within(1e-4f));
		Assert.That(mesh.Vertices[4], Is.EqualTo(0f).Within(1e-4f));
		Assert.That(mesh.Vertices[5], Is.EqualTo(1f).Within(1e-4f));
		Assert.That(mesh.Vertices[6], Is.EqualTo(111f / 255f).Within(1e-4f));
		Assert.That(mesh.Vertices[7], Is.EqualTo(75f / 255f).Within(1e-4f));
		Assert.That(mesh.Vertices[8], Is.EqualTo(23f / 255f).Within(1e-4f));
		Assert.That(mesh.Vertices[9], Is.EqualTo(1f).Within(1e-4f));
		Assert.That(mesh.Vertices[Map3DMesh.FloatsPerVertex], Is.EqualTo(32f).Within(1e-4f));

		Assert.That(mesh.Indices[0..6], Is.EqualTo(new uint[] { 0, 1, 2, 0, 2, 3 }));
		Assert.That(mesh.Indices[6..12], Is.EqualTo(new uint[] { 4, 5, 6, 4, 6, 7 }));
	}

	[Test]
	public void FaceQuadsAreAppendedAfterTerrain()
	{
		var scene = new Map3DScene(1, 1)
		{
			TerrainColumns = 1,
			TerrainRows = 1,
			TerrainCornerX = [0f, 32f],
			TerrainCornerY = [0f, 32f],
			TerrainHeights = [0f, 0f, 0f, 0f],
			TerrainTileColours = [Map3DColour.FromRgb(10, 20, 30)],
		};
		scene.Faces.Add(new Map3DQuad(
			new Vec3(1, 1, 5),
			new Vec3(2, 1, 5),
			new Vec3(2, 2, 5),
			new Vec3(1, 2, 5),
			Map3DColour.FromRgb(200, 100, 50)));

		var mesh = Map3DMeshBuilder.Build(scene);

		Assert.That(mesh.TerrainQuadCount, Is.EqualTo(1));
		Assert.That(mesh.FaceQuadCount, Is.EqualTo(1));
		Assert.That(mesh.VertexCount, Is.EqualTo(8));
		Assert.That(mesh.IndexCount, Is.EqualTo(12));
		var faceOffset = Map3DMesh.FloatsPerVertex * 4;
		Assert.That(mesh.Vertices[faceOffset], Is.EqualTo(1f).Within(1e-4f));
		Assert.That(mesh.Vertices[faceOffset + 1], Is.EqualTo(1f).Within(1e-4f));
		Assert.That(mesh.Vertices[faceOffset + 2], Is.EqualTo(5f).Within(1e-4f));
		Assert.That(mesh.Vertices[faceOffset + 5], Is.EqualTo(1f).Within(1e-4f));
		Assert.That(mesh.Vertices[faceOffset + 6], Is.EqualTo(200f / 255f).Within(1e-4f));
		Assert.That(mesh.Vertices[faceOffset + 7], Is.EqualTo(100f / 255f).Within(1e-4f));
		Assert.That(mesh.Vertices[faceOffset + 8], Is.EqualTo(50f / 255f).Within(1e-4f));
		Assert.That(mesh.Indices[6..12], Is.EqualTo(new uint[] { 4, 5, 6, 4, 6, 7 }));
	}

	[Test]
	public void DegenerateQuadUsesUpwardFallbackNormal()
	{
		var scene = new Map3DScene(0, 0);
		var point = new Vec3(4, 7, 9);
		scene.Faces.Add(new Map3DQuad(point, point, point, point, Map3DColour.FromRgb(1, 2, 3)));

		var mesh = Map3DMeshBuilder.Build(scene);

		Assert.That(mesh.VertexCount, Is.EqualTo(4));
		for (var vertex = 0; vertex < 4; ++vertex)
		{
			var offset = vertex * Map3DMesh.FloatsPerVertex;
			Assert.That(mesh.Vertices[offset + 3], Is.EqualTo(0f).Within(1e-4f));
			Assert.That(mesh.Vertices[offset + 4], Is.EqualTo(0f).Within(1e-4f));
			Assert.That(mesh.Vertices[offset + 5], Is.EqualTo(1f).Within(1e-4f));
		}
	}

	[Test]
	public void BuildFromMapIncludesTerrainWaterTrackRoadAndTreeGeometry()
	{
		var map = Map3DTestHelpers.CreateMap(2, 2);
		map[0, 0].Add(Map3DTestHelpers.Surface(water: 3));
		map[0, 0].Add(Map3DTestHelpers.Track(0, 0));
		map[1, 0].Add(Map3DTestHelpers.Surface());
		map[1, 0].Add(Map3DTestHelpers.Road(0, 1));
		map[0, 1].Add(Map3DTestHelpers.Surface());
		map[0, 1].Add(Map3DTestHelpers.Tree(0, 2, 4));
		map[1, 1].Add(Map3DTestHelpers.Surface());

		var scene = Map3DBuilder.Build(map, 2, 2);
		var mesh = Map3DMeshBuilder.Build(scene);

		Assert.That(scene.WaterCount, Is.EqualTo(1));
		Assert.That(scene.TrackCount, Is.EqualTo(1));
		Assert.That(scene.RoadCount, Is.EqualTo(1));
		Assert.That(scene.TreeCount, Is.EqualTo(1));
		Assert.That(scene.Faces, Is.Not.Empty);
		Assert.That(mesh.TerrainQuadCount, Is.EqualTo(4));
		Assert.That(mesh.FaceQuadCount, Is.EqualTo(scene.Faces.Count));
		Assert.That(mesh.VertexCount, Is.EqualTo((mesh.TerrainQuadCount + mesh.FaceQuadCount) * 4));
		Assert.That(mesh.IndexCount, Is.EqualTo((mesh.TerrainQuadCount + mesh.FaceQuadCount) * 6));
	}
}

[TestFixture]
public sealed class Map3DViewModelTests
{
	[AvaloniaTest]
	public void DefaultsAreSafe()
	{
		using var vm = new Map3DViewModel();

		Assert.That(vm.Scene, Is.Null);
		Assert.That(vm.HasScene, Is.False);
		Assert.That(vm.Mesh, Is.Null);
		Assert.That(vm.IsActive, Is.False);
		Assert.That(vm.IsAutoRotating, Is.True);
		Assert.That(vm.IsRenderLoopRunning, Is.False);
		Assert.That(vm.ViewportWidth, Is.EqualTo(Map3DViewModel.DefaultViewportWidth));
		Assert.That(vm.ViewportHeight, Is.EqualTo(Map3DViewModel.DefaultViewportHeight));
		Assert.That(vm.Camera, Is.Not.Null);
		Assert.That(vm.ResetViewCommand, Is.Not.Null);
		Assert.That(vm.TryGetRenderSnapshot(out _), Is.False);
	}

	[AvaloniaTest]
	public void InactiveLoadBuildsMeshWithoutStartingLoopOrRendering()
	{
		using var vm = new Map3DViewModel();
		var renders = 0;
		vm.RenderRequested += (_, _) => renders++;

		vm.Resize(64, 48);
		var scene = Map3DTestHelpers.FlatScene(2, 2, 2);
		vm.LoadScene(scene);

		Assert.That(vm.ViewportWidth, Is.EqualTo(64));
		Assert.That(vm.ViewportHeight, Is.EqualTo(48));
		Assert.That(vm.HasScene, Is.True);
		Assert.That(vm.Scene, Is.SameAs(scene));
		Assert.That(vm.Mesh, Is.Not.Null);
		Assert.That(vm.Mesh!.IndexCount, Is.GreaterThan(0));
		Assert.That(vm.IsRenderLoopRunning, Is.False);
		Assert.That(renders, Is.EqualTo(0));
	}

	[AvaloniaTest]
	public void ActivationStartsLoopAndAutoRotationToggleControlsIt()
	{
		using var vm = new Map3DViewModel();
		var renders = 0;
		vm.RenderRequested += (_, _) => renders++;
		vm.LoadScene(Map3DTestHelpers.FlatScene(1, 1, 1));

		vm.IsActive = true;
		Assert.That(renders, Is.EqualTo(1));
		Assert.That(vm.IsRenderLoopRunning, Is.True);
		Assert.That(vm.TryGetRenderSnapshot(out var snapshot), Is.True);
		Assert.That(snapshot.Mesh, Is.SameAs(vm.Mesh));
		Assert.That(snapshot.Camera.Distance, Is.EqualTo(vm.Camera.Distance));

		vm.IsAutoRotating = false;
		Assert.That(vm.IsRenderLoopRunning, Is.False);
		Assert.That(renders, Is.EqualTo(1));

		vm.IsAutoRotating = true;
		Assert.That(vm.IsRenderLoopRunning, Is.True);

		vm.IsActive = false;
		Assert.That(vm.IsRenderLoopRunning, Is.False);
	}

	[AvaloniaTest]
	public void LoadingNullSceneClearsMeshAndStopsLoop()
	{
		using var vm = new Map3DViewModel();
		vm.LoadScene(Map3DTestHelpers.FlatScene(1, 1, 1));
		vm.IsActive = true;
		var renders = 0;
		vm.RenderRequested += (_, _) => renders++;

		vm.LoadScene(null);

		Assert.That(vm.Scene, Is.Null);
		Assert.That(vm.HasScene, Is.False);
		Assert.That(vm.Mesh, Is.Null);
		Assert.That(vm.IsRenderLoopRunning, Is.False);
		Assert.That(vm.TryGetRenderSnapshot(out _), Is.False);
		Assert.That(renders, Is.EqualTo(1));
	}

	[AvaloniaTest]
	public void LoadingNewSceneReframesCameraAndReplacesMesh()
	{
		using var vm = new Map3DViewModel();
		vm.LoadScene(Map3DTestHelpers.FlatScene(2, 2, 1));
		var oldMesh = vm.Mesh;
		var scene = new Map3DScene(1, 1)
		{
			Center = new Vec3(50, 60, 70),
			Radius = 90,
		};

		vm.LoadScene(scene);

		Assert.That(vm.Scene, Is.SameAs(scene));
		Assert.That(vm.Mesh, Is.Not.Null);
		Assert.That(vm.Mesh, Is.Not.SameAs(oldMesh));
		Assert.That(vm.Camera.Target, Is.EqualTo(scene.Center));
		Assert.That(vm.Camera.SceneRadius, Is.EqualTo(90f));
		Assert.That(vm.Camera.Distance, Is.EqualTo(189f).Within(1e-3f));
		Assert.That(vm.Camera.Yaw, Is.EqualTo(Map3DCamera.DefaultYaw));
		Assert.That(vm.Camera.Pitch, Is.EqualTo(Map3DCamera.DefaultPitch));
	}

	[AvaloniaTest]
	public void ResizeClampsViewportAndRequestsRenderOnlyWhenActive()
	{
		using var vm = new Map3DViewModel();
		var renders = 0;
		vm.RenderRequested += (_, _) => renders++;

		vm.Resize(48, 36);
		Assert.That(vm.ViewportWidth, Is.EqualTo(48));
		Assert.That(vm.ViewportHeight, Is.EqualTo(36));
		vm.Resize(0, -5);
		Assert.That(vm.ViewportWidth, Is.EqualTo(1));
		Assert.That(vm.ViewportHeight, Is.EqualTo(1));
		vm.Resize(99999, 99999);
		Assert.That(vm.ViewportWidth, Is.EqualTo(Map3DViewModel.MaxViewportSize));
		Assert.That(vm.ViewportHeight, Is.EqualTo(Map3DViewModel.MaxViewportSize));
		Assert.That(renders, Is.EqualTo(0));

		vm.LoadScene(Map3DTestHelpers.FlatScene(1, 1, 0));
		vm.IsActive = true;
		renders = 0;
		vm.Resize(100, 80);
		Assert.That(renders, Is.EqualTo(1));
		vm.Resize(100, 80);
		Assert.That(renders, Is.EqualTo(1));
	}

	[AvaloniaTest]
	public void ManualControlsUpdateCameraAndRequestRender()
	{
		using var vm = new Map3DViewModel();
		var scene = Map3DTestHelpers.FlatScene(1, 1, 0);
		vm.LoadScene(scene);
		vm.IsActive = true;
		var renders = 0;
		vm.RenderRequested += (_, _) => renders++;

		var yaw = vm.Camera.Yaw;
		var pitch = vm.Camera.Pitch;
		var distance = vm.Camera.Distance;

		vm.AdvanceAutoRotation();
		Assert.That(vm.Camera.Yaw, Is.EqualTo(yaw + 0.01f).Within(1e-4f));
		Assert.That(renders, Is.EqualTo(1));

		vm.OrbitByPixels(10, -5);
		Assert.That(vm.Camera.Yaw, Is.EqualTo(yaw + 0.09f).Within(1e-4f));
		Assert.That(vm.Camera.Pitch, Is.EqualTo(pitch + 0.04f).Within(1e-4f));
		Assert.That(renders, Is.EqualTo(2));

		vm.ZoomByWheelDelta(1);
		Assert.That(vm.Camera.Distance, Is.EqualTo(distance * 0.88f).Within(1e-4f));
		Assert.That(renders, Is.EqualTo(3));

		vm.ResetView();
		Assert.That(vm.Camera.Target, Is.EqualTo(scene.Center));
		Assert.That(vm.Camera.Yaw, Is.EqualTo(Map3DCamera.DefaultYaw));
		Assert.That(vm.Camera.Pitch, Is.EqualTo(Map3DCamera.DefaultPitch));
		Assert.That(vm.Camera.Distance, Is.EqualTo(distance).Within(1e-4f));
		Assert.That(renders, Is.EqualTo(4));
	}

	[AvaloniaTest]
	public void OrbitPitchIsClampedAndYawWraps()
	{
		using var vm = new Map3DViewModel();
		vm.LoadScene(Map3DTestHelpers.FlatScene(1, 1, 0));

		vm.OrbitByPixels(0, -100000);
		Assert.That(vm.Camera.Pitch, Is.EqualTo(Map3DCamera.MaxPitch));
		vm.OrbitByPixels(0, 100000);
		Assert.That(vm.Camera.Pitch, Is.EqualTo(Map3DCamera.MinPitch));
		vm.OrbitByPixels(100000, 0);
		Assert.That(vm.Camera.Yaw, Is.InRange(-MathF.PI, MathF.PI));
	}

	[AvaloniaTest]
	public void ZoomClampsDistanceAndIgnoresInvalidWheelDeltas()
	{
		using var vm = new Map3DViewModel();
		vm.LoadScene(Map3DTestHelpers.FlatScene(1, 1, 0));
		var radius = vm.Camera.SceneRadius;
		var distance = vm.Camera.Distance;

		vm.ZoomByWheelDelta(0);
		vm.ZoomByWheelDelta(float.NaN);
		vm.ZoomByWheelDelta(float.PositiveInfinity);
		Assert.That(vm.Camera.Distance, Is.EqualTo(distance));

		for (var i = 0; i < 200; ++i)
		{
			vm.ZoomByWheelDelta(100);
		}

		Assert.That(vm.Camera.Distance, Is.EqualTo(radius * Map3DCamera.MinDistanceFactor).Within(1e-3f));

		for (var i = 0; i < 200; ++i)
		{
			vm.ZoomByWheelDelta(-100);
		}

		Assert.That(vm.Camera.Distance, Is.EqualTo(radius * Map3DCamera.MaxDistanceFactor).Within(1e-3f));
	}

	[AvaloniaTest]
	public void ResetViewCommandRestoresCamera()
	{
		using var vm = new Map3DViewModel();
		var scene = Map3DTestHelpers.FlatScene(1, 1, 0);
		vm.LoadScene(scene);
		vm.OrbitByPixels(25, 10);
		vm.ZoomByWheelDelta(2);

		vm.ResetViewCommand.Execute().Subscribe();
		Dispatcher.UIThread.RunJobs();

		Assert.That(vm.Camera.Yaw, Is.EqualTo(Map3DCamera.DefaultYaw));
		Assert.That(vm.Camera.Pitch, Is.EqualTo(Map3DCamera.DefaultPitch));
		Assert.That(vm.Camera.Target, Is.EqualTo(scene.Center));
	}

	[AvaloniaTest]
	public void ControlsWithoutSceneAreNoOps()
	{
		using var vm = new Map3DViewModel();
		var renders = 0;
		vm.RenderRequested += (_, _) => renders++;
		vm.IsActive = true;

		vm.AdvanceAutoRotation();
		vm.OrbitByPixels(5, 5);
		vm.ZoomByWheelDelta(1);
		vm.ResetView();
		vm.Resize(50, 50);

		Assert.That(renders, Is.EqualTo(0));
		Assert.That(vm.Mesh, Is.Null);
		Assert.That(vm.HasScene, Is.False);
		Assert.That(vm.IsRenderLoopRunning, Is.False);
		Assert.That(vm.Camera.Yaw, Is.EqualTo(Map3DCamera.DefaultYaw));
		Assert.That(vm.Camera.Pitch, Is.EqualTo(Map3DCamera.DefaultPitch));
		Assert.That(vm.Camera.Distance, Is.EqualTo(1f));
		Assert.That(vm.TryGetRenderSnapshot(out _), Is.False);
	}

	[AvaloniaTest]
	public void DisposeStopsLoopClearsMeshAndIsIdempotent()
	{
		var vm = new Map3DViewModel();
		var renders = 0;
		vm.RenderRequested += (_, _) => renders++;
		vm.LoadScene(Map3DTestHelpers.FlatScene(1, 1, 1));
		vm.IsActive = true;
		Assert.That(vm.IsRenderLoopRunning, Is.True);

		vm.Dispose();
		Assert.That(vm.IsRenderLoopRunning, Is.False);
		Assert.That(vm.Mesh, Is.Null);
		Assert.That(vm.TryGetRenderSnapshot(out _), Is.False);
		Assert.DoesNotThrow(() => vm.Dispose());

		vm.AdvanceAutoRotation();
		vm.OrbitByPixels(5, 5);
		vm.ZoomByWheelDelta(1);
		vm.ResetView();
		vm.Resize(32, 32);
		vm.LoadScene(Map3DTestHelpers.FlatScene(1, 1, 1));
		Assert.That(renders, Is.EqualTo(1));
		Assert.That(vm.Mesh, Is.Null);
		Assert.That(vm.IsRenderLoopRunning, Is.False);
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
		var renders = 0;
		vm.RenderRequested += (_, _) => renders++;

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
			Assert.That(vm.Mesh, Is.Not.Null);
			Assert.That(vm.ViewportWidth, Is.EqualTo(160));
			Assert.That(vm.ViewportHeight, Is.EqualTo(120));
			Assert.That(viewport.HitTest(new Point(10, 10)), Is.True);
			Assert.That(viewport.HitTest(new Point(-5, -5)), Is.False);
			Assert.That(renders, Is.GreaterThan(0));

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
			Assert.That(vm2.Mesh, Is.Not.Null);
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
			Assert.That(vm.Mesh, Is.Not.Null);
			Assert.That(vm.IsRenderLoopRunning, Is.False);
		}
		finally
		{
			window.Close();
		}
	}
}
