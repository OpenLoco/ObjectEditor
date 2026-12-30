namespace Definitions.ObjectModels.Graphics;

[Flags]
public enum GraphicsElementFlags : uint16_t
{
	None = 0,
	HasTransparency = 1 << 0,
	IsBgr24 = 1 << 1,
	HasZoomSprites = 1 << 2,
	OnlyDrawnAtFullZoom = 1 << 3,
}