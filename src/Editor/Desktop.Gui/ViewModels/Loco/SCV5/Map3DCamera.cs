using System;

namespace Gui.ViewModels.Loco.SCV5;

/// <summary>
/// Orbit camera used by the 3D map viewport. World axes follow the OpenLoco map:
/// X/Y are the map plane (32 world units per tile) and Z is height.
/// </summary>
public sealed class Map3DCamera
{
	public const float DefaultYaw = -0.75f;
	public const float DefaultPitch = 0.60f;
	public const float MinPitch = 0.08f;
	public const float MaxPitch = 1.45f;
	public const float DefaultFieldOfView = MathF.PI / 3f;
	public const float MinDistanceFactor = 0.25f;
	public const float MaxDistanceFactor = 4f;
	const float FitMargin = 1.05f;

	public Vec3 Target { get; set; }
	public float Yaw { get; set; } = DefaultYaw;
	public float Pitch { get; set; } = DefaultPitch;
	public float Distance { get; set; } = 1f;
	public float FieldOfView { get; set; } = DefaultFieldOfView;
	public float SceneRadius { get; private set; } = 1f;

	public void Frame(Map3DScene scene)
	{
		ArgumentNullException.ThrowIfNull(scene);
		SceneRadius = MathF.Max(scene.Radius, 1f);
		Target = scene.Center;
		Yaw = DefaultYaw;
		Pitch = DefaultPitch;
		Distance = FitDistance(SceneRadius);
	}

	public float FitDistance(float radius)
		=> (radius * FitMargin) / MathF.Max(MathF.Sin(FieldOfView * 0.5f), 0.01f);

	public void Orbit(float deltaYaw, float deltaPitch)
	{
		if (!float.IsFinite(deltaYaw) || !float.IsFinite(deltaPitch))
		{
			return;
		}

		Yaw = WrapAngle(Yaw + deltaYaw);
		Pitch = Math.Clamp(Pitch + deltaPitch, MinPitch, MaxPitch);
	}

	public void Zoom(float factor)
	{
		if (!float.IsFinite(factor) || factor <= 0f)
		{
			return;
		}

		Distance = Math.Clamp(Distance * factor, SceneRadius * MinDistanceFactor, SceneRadius * MaxDistanceFactor);
	}

	public Map3DCameraState Capture() => new(Target, Yaw, Pitch, Distance, FieldOfView, SceneRadius);

	public Map3DProjection CreateProjection(float viewportWidth, float viewportHeight)
		=> Capture().CreateProjection(viewportWidth, viewportHeight);

	static float WrapAngle(float radians)
	{
		const float twoPi = MathF.PI * 2f;
		radians %= twoPi;
		if (radians > MathF.PI)
		{
			radians -= twoPi;
		}
		else if (radians < -MathF.PI)
		{
			radians += twoPi;
		}

		return radians;
	}
}

public readonly record struct Map3DCameraState(
	Vec3 Target,
	float Yaw,
	float Pitch,
	float Distance,
	float FieldOfView,
	float SceneRadius)
{
	public Map3DProjection CreateProjection(float viewportWidth, float viewportHeight)
	{
		var width = MathF.Max(viewportWidth, 1f);
		var height = MathF.Max(viewportHeight, 1f);
		var cosPitch = MathF.Cos(Pitch);
		var offset = new Vec3(cosPitch * MathF.Cos(Yaw), cosPitch * MathF.Sin(Yaw), MathF.Sin(Pitch)) * Distance;
		var eye = Target + offset;
		var forward = Vec3.Normalize(Target - eye);
		var right = Vec3.Normalize(Vec3.Cross(forward, new Vec3(0f, 0f, 1f)));
		var up = Vec3.Cross(right, forward);
		// Fit by the smaller viewport dimension so wide and tall viewports both keep the map in frame.
		var focal = (MathF.Min(width, height) * 0.5f) / MathF.Tan(FieldOfView * 0.5f);
		return new Map3DProjection(eye, right, up, forward, focal, width * 0.5f, height * 0.5f);
	}
}

public readonly record struct Map3DViewPoint(float X, float Y, float Z);

public readonly record struct Map3DProjection(
	Vec3 Eye,
	Vec3 Right,
	Vec3 Up,
	Vec3 Forward,
	float Focal,
	float CenterX,
	float CenterY)
{
	public Map3DViewPoint ToViewSpace(Vec3 world)
	{
		var relative = world - Eye;
		return new Map3DViewPoint(Vec3.Dot(relative, Right), Vec3.Dot(relative, Up), Vec3.Dot(relative, Forward));
	}

	public bool Project(Vec3 world, out float screenX, out float screenY, out float depth)
	{
		var view = ToViewSpace(world);
		depth = view.Z;
		if (view.Z <= 0f)
		{
			screenX = 0f;
			screenY = 0f;
			return false;
		}

		ProjectViewPoint(view, out screenX, out screenY);
		return true;
	}

	public void ProjectViewPoint(Map3DViewPoint view, out float screenX, out float screenY)
	{
		var invDepth = 1f / view.Z;
		screenX = CenterX + (view.X * Focal * invDepth);
		screenY = CenterY - (view.Y * Focal * invDepth);
	}

	/// <summary>
	/// Writes a column-major OpenGL view-projection matrix matching <see cref="Project"/> into <paramref name="destination"/>.
	/// Depth is mapped to NDC [-1, 1] for positive view-space Z (distance from the eye along <see cref="Forward"/>).
	/// </summary>
	public void WriteViewProjection(Span<float> destination, float viewportWidth, float viewportHeight, float nearPlane, float farPlane)
	{
		if (destination.Length < 16)
		{
			throw new ArgumentException("Destination must hold at least 16 floats.", nameof(destination));
		}

		var width = MathF.Max(viewportWidth, 1f);
		var height = MathF.Max(viewportHeight, 1f);
		nearPlane = MathF.Max(nearPlane, 0.01f);
		farPlane = MathF.Max(farPlane, nearPlane + 0.01f);

		var rightX = Right.X;
		var rightY = Right.Y;
		var rightZ = Right.Z;
		var rightW = -Vec3.Dot(Right, Eye);
		var upX = Up.X;
		var upY = Up.Y;
		var upZ = Up.Z;
		var upW = -Vec3.Dot(Up, Eye);
		var forwardX = Forward.X;
		var forwardY = Forward.Y;
		var forwardZ = Forward.Z;
		var forwardW = -Vec3.Dot(Forward, Eye);

		var scaleX = 2f * Focal / width;
		var scaleY = 2f * Focal / height;
		var depthScale = (farPlane + nearPlane) / (farPlane - nearPlane);
		var depthOffset = -2f * farPlane * nearPlane / (farPlane - nearPlane);

		// Row 0: clip X
		destination[0] = scaleX * rightX;
		destination[4] = scaleX * rightY;
		destination[8] = scaleX * rightZ;
		destination[12] = scaleX * rightW;
		// Row 1: clip Y
		destination[1] = scaleY * upX;
		destination[5] = scaleY * upY;
		destination[9] = scaleY * upZ;
		destination[13] = scaleY * upW;
		// Row 2: clip Z
		destination[2] = depthScale * forwardX;
		destination[6] = depthScale * forwardY;
		destination[10] = depthScale * forwardZ;
		destination[14] = (depthScale * forwardW) + depthOffset;
		// Row 3: clip W
		destination[3] = forwardX;
		destination[7] = forwardY;
		destination[11] = forwardZ;
		destination[15] = forwardW;
	}
}