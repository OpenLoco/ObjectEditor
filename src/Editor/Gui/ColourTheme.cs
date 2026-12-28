using Avalonia.Media;
using Avalonia.Styling;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Gui;

public sealed class ColourThemeProperty
{
	public required string Name { get; init; }
	public required string ResourceKey { get; init; }
	public required string DisplayName { get; init; }
	public required string Category { get; init; }
	public required bool IsColorResource { get; init; }
	public required Func<ColourTheme, string> Get { get; init; }
	public required Action<ColourTheme, string> Set { get; init; }
}

/// <summary>
/// A semantic colour theme. The token set is deliberately small: surfaces, typography, borders,
/// brand/interactive accents and status pairs, plus a few app-specific preview colours.
/// </summary>
public class ColourTheme
{
	public string Name { get; set; } = "Custom";

	// Surfaces & containers
	public string Background { get; set; } = "#FFF2F2F2";
	public string Surface { get; set; } = "#FFFFFFFF";
	public string SurfaceElevated { get; set; } = "#FFFFFFFF";
	public string SurfaceHover { get; set; } = "#FFE6E6E6";
	public string SurfaceSunken { get; set; } = "#FFF2F2F2";
	public string Overlay { get; set; } = "#66000000";

	// Typography & icons
	public string Foreground { get; set; } = "#FF000000";
	public string TextMuted { get; set; } = "#99000000";
	public string TextSubtle { get; set; } = "#66000000";
	public string IconMuted { get; set; } = "#99000000";

	// Borders & dividers
	public string Border { get; set; } = "#33000000";
	public string BorderSubtle { get; set; } = "#19000000";
	public string BorderStrong { get; set; } = "#66000000";
	public string Ring { get; set; } = "#FF0078D4";

	// Brand & interactive accents
	public string Primary { get; set; } = "#FF0078D4";
	public string PrimaryForeground { get; set; } = "#FFFFFFFF";
	public string PrimarySubtle { get; set; } = "#1A0078D4";
	public string Secondary { get; set; } = "#FFE6E6E6";
	public string SecondaryForeground { get; set; } = "#FF000000";
	public string Accent { get; set; } = "#FF19AE91";
	public string AccentForeground { get; set; } = "#FFFFFFFF";
	public string Category { get; set; } = "#FF4F46E5";

	// Semantic status
	public string Success { get; set; } = "#FF228B22";
	public string SuccessForeground { get; set; } = "#FFFFFFFF";
	public string Warning { get; set; } = "#FFEEE8AA";
	public string WarningForeground { get; set; } = "#FF000000";
	public string Danger { get; set; } = "#FFDC143C";
	public string DangerForeground { get; set; } = "#FFFFFFFF";
	public string Info { get; set; } = "#FF4169E1";
	public string InfoForeground { get; set; } = "#FFFFFFFF";

	// App-specific preview colours
	public string PreviewBackground { get; set; } = "#FFB0C4DE";
	public string ImagePreviewBackground { get; set; } = "#FF4682B4";
	public string ImagePreviewBorder { get; set; } = "#FFFFD700";
	public string ImagePreviewOrigin { get; set; } = "#FFFF0000";

	public static IReadOnlyList<ColourThemeProperty> Properties { get; } =
	[
		// Surfaces
		new() { Name = nameof(Background), ResourceKey = "BackgroundBrush", DisplayName = "Background", Category = "Surfaces", IsColorResource = false, Get = t => t.Background, Set = (t, v) => t.Background = v },
		new() { Name = nameof(Surface), ResourceKey = "SurfaceBrush", DisplayName = "Surface", Category = "Surfaces", IsColorResource = false, Get = t => t.Surface, Set = (t, v) => t.Surface = v },
		new() { Name = nameof(SurfaceElevated), ResourceKey = "SurfaceElevatedBrush", DisplayName = "Surface (Elevated)", Category = "Surfaces", IsColorResource = false, Get = t => t.SurfaceElevated, Set = (t, v) => t.SurfaceElevated = v },
		new() { Name = nameof(SurfaceHover), ResourceKey = "SurfaceHoverBrush", DisplayName = "Surface (Hover)", Category = "Surfaces", IsColorResource = false, Get = t => t.SurfaceHover, Set = (t, v) => t.SurfaceHover = v },
		new() { Name = nameof(SurfaceSunken), ResourceKey = "SurfaceSunkenBrush", DisplayName = "Surface (Sunken)", Category = "Surfaces", IsColorResource = false, Get = t => t.SurfaceSunken, Set = (t, v) => t.SurfaceSunken = v },
		new() { Name = nameof(Overlay), ResourceKey = "OverlayBrush", DisplayName = "Overlay", Category = "Surfaces", IsColorResource = false, Get = t => t.Overlay, Set = (t, v) => t.Overlay = v },

		// Typography
		new() { Name = nameof(Foreground), ResourceKey = "ForegroundBrush", DisplayName = "Foreground", Category = "Typography", IsColorResource = false, Get = t => t.Foreground, Set = (t, v) => t.Foreground = v },
		new() { Name = nameof(TextMuted), ResourceKey = "TextMutedBrush", DisplayName = "Text (Muted)", Category = "Typography", IsColorResource = false, Get = t => t.TextMuted, Set = (t, v) => t.TextMuted = v },
		new() { Name = nameof(TextSubtle), ResourceKey = "TextSubtleBrush", DisplayName = "Text (Subtle)", Category = "Typography", IsColorResource = false, Get = t => t.TextSubtle, Set = (t, v) => t.TextSubtle = v },
		new() { Name = nameof(IconMuted), ResourceKey = "IconMutedBrush", DisplayName = "Icon (Muted)", Category = "Typography", IsColorResource = false, Get = t => t.IconMuted, Set = (t, v) => t.IconMuted = v },

		// Borders
		new() { Name = nameof(Border), ResourceKey = "BorderBrush", DisplayName = "Border", Category = "Borders", IsColorResource = false, Get = t => t.Border, Set = (t, v) => t.Border = v },
		new() { Name = nameof(BorderSubtle), ResourceKey = "BorderSubtleBrush", DisplayName = "Border (Subtle)", Category = "Borders", IsColorResource = false, Get = t => t.BorderSubtle, Set = (t, v) => t.BorderSubtle = v },
		new() { Name = nameof(BorderStrong), ResourceKey = "BorderStrongBrush", DisplayName = "Border (Strong)", Category = "Borders", IsColorResource = false, Get = t => t.BorderStrong, Set = (t, v) => t.BorderStrong = v },
		new() { Name = nameof(Ring), ResourceKey = "RingBrush", DisplayName = "Focus Ring", Category = "Borders", IsColorResource = false, Get = t => t.Ring, Set = (t, v) => t.Ring = v },

		// Brand & interactive
		new() { Name = nameof(Primary), ResourceKey = "PrimaryBrush", DisplayName = "Primary", Category = "Brand", IsColorResource = false, Get = t => t.Primary, Set = (t, v) => t.Primary = v },
		new() { Name = nameof(PrimaryForeground), ResourceKey = "PrimaryForegroundBrush", DisplayName = "Primary Foreground", Category = "Brand", IsColorResource = false, Get = t => t.PrimaryForeground, Set = (t, v) => t.PrimaryForeground = v },
		new() { Name = nameof(PrimarySubtle), ResourceKey = "PrimarySubtleBrush", DisplayName = "Primary (Subtle)", Category = "Brand", IsColorResource = false, Get = t => t.PrimarySubtle, Set = (t, v) => t.PrimarySubtle = v },
		new() { Name = nameof(Secondary), ResourceKey = "SecondaryBrush", DisplayName = "Secondary", Category = "Brand", IsColorResource = false, Get = t => t.Secondary, Set = (t, v) => t.Secondary = v },
		new() { Name = nameof(SecondaryForeground), ResourceKey = "SecondaryForegroundBrush", DisplayName = "Secondary Foreground", Category = "Brand", IsColorResource = false, Get = t => t.SecondaryForeground, Set = (t, v) => t.SecondaryForeground = v },
		new() { Name = nameof(Accent), ResourceKey = "AccentBrush", DisplayName = "Accent", Category = "Brand", IsColorResource = false, Get = t => t.Accent, Set = (t, v) => t.Accent = v },
		new() { Name = nameof(AccentForeground), ResourceKey = "AccentForegroundBrush", DisplayName = "Accent Foreground", Category = "Brand", IsColorResource = false, Get = t => t.AccentForeground, Set = (t, v) => t.AccentForeground = v },
		new() { Name = nameof(Category), ResourceKey = "CategoryBrush", DisplayName = "Category", Category = "Brand", IsColorResource = false, Get = t => t.Category, Set = (t, v) => t.Category = v },

		// Status
		new() { Name = nameof(Success), ResourceKey = "SuccessBrush", DisplayName = "Success", Category = "Status", IsColorResource = false, Get = t => t.Success, Set = (t, v) => t.Success = v },
		new() { Name = nameof(SuccessForeground), ResourceKey = "SuccessForegroundBrush", DisplayName = "Success Foreground", Category = "Status", IsColorResource = false, Get = t => t.SuccessForeground, Set = (t, v) => t.SuccessForeground = v },
		new() { Name = nameof(Warning), ResourceKey = "WarningBrush", DisplayName = "Warning", Category = "Status", IsColorResource = false, Get = t => t.Warning, Set = (t, v) => t.Warning = v },
		new() { Name = nameof(WarningForeground), ResourceKey = "WarningForegroundBrush", DisplayName = "Warning Foreground", Category = "Status", IsColorResource = false, Get = t => t.WarningForeground, Set = (t, v) => t.WarningForeground = v },
		new() { Name = nameof(Danger), ResourceKey = "DangerBrush", DisplayName = "Danger", Category = "Status", IsColorResource = false, Get = t => t.Danger, Set = (t, v) => t.Danger = v },
		new() { Name = nameof(DangerForeground), ResourceKey = "DangerForegroundBrush", DisplayName = "Danger Foreground", Category = "Status", IsColorResource = false, Get = t => t.DangerForeground, Set = (t, v) => t.DangerForeground = v },
		new() { Name = nameof(Info), ResourceKey = "InfoBrush", DisplayName = "Info", Category = "Status", IsColorResource = false, Get = t => t.Info, Set = (t, v) => t.Info = v },
		new() { Name = nameof(InfoForeground), ResourceKey = "InfoForegroundBrush", DisplayName = "Info Foreground", Category = "Status", IsColorResource = false, Get = t => t.InfoForeground, Set = (t, v) => t.InfoForeground = v },

		// Preview
		new() { Name = nameof(PreviewBackground), ResourceKey = "PreviewBackgroundBrush", DisplayName = "Preview Background", Category = "Preview", IsColorResource = false, Get = t => t.PreviewBackground, Set = (t, v) => t.PreviewBackground = v },
		new() { Name = nameof(ImagePreviewBackground), ResourceKey = "ImagePreviewBackgroundColor", DisplayName = "Image Preview Background", Category = "Preview", IsColorResource = true, Get = t => t.ImagePreviewBackground, Set = (t, v) => t.ImagePreviewBackground = v },
		new() { Name = nameof(ImagePreviewBorder), ResourceKey = "ImagePreviewBorderColor", DisplayName = "Image Preview Border", Category = "Preview", IsColorResource = true, Get = t => t.ImagePreviewBorder, Set = (t, v) => t.ImagePreviewBorder = v },
		new() { Name = nameof(ImagePreviewOrigin), ResourceKey = "ImagePreviewOriginColor", DisplayName = "Image Preview Origin", Category = "Preview", IsColorResource = true, Get = t => t.ImagePreviewOrigin, Set = (t, v) => t.ImagePreviewOrigin = v },
	];

	public const string LocoLightName = "loco-light";
	public const string LocoDarkName = "loco-dark";
	public const string SolarizedLightName = "solarized-light";
	public const string SolarizedDarkName = "solarized-dark";

	public static IReadOnlyList<ColourTheme> CreateBuiltInThemes() =>
	[
		CreateLocoLight(),
		CreateLocoDark(),
		CreateSolarizedLight(),
		CreateSolarizedDark(),
	];

	public static ColourTheme CreateLocoLight() => new()
	{
		Name = LocoLightName,
		Background = "#FFF2F2F2",
		Surface = "#FFFFFFFF",
		SurfaceElevated = "#FFFFFFFF",
		SurfaceHover = "#FFE6E6E6",
		SurfaceSunken = "#FFF2F2F2",
		Overlay = "#66000000",
		Foreground = "#FF000000",
		TextMuted = "#99000000",
		TextSubtle = "#66000000",
		IconMuted = "#99000000",
		Border = "#33000000",
		BorderSubtle = "#19000000",
		BorderStrong = "#66000000",
		Ring = "#FF0078D4",
		Primary = "#FF0078D4",
		PrimaryForeground = "#FFFFFFFF",
		PrimarySubtle = "#1A0078D4",
		Secondary = "#FFE6E6E6",
		SecondaryForeground = "#FF000000",
		Accent = "#FF19AE91",
		AccentForeground = "#FFFFFFFF",
		Category = "#FF4F46E5",
		Success = "#FF228B22",
		SuccessForeground = "#FFFFFFFF",
		Warning = "#FFEEE8AA",
		WarningForeground = "#FF000000",
		Danger = "#FFDC143C",
		DangerForeground = "#FFFFFFFF",
		Info = "#FF4169E1",
		InfoForeground = "#FFFFFFFF",
		PreviewBackground = "#FFB0C4DE",
		ImagePreviewBackground = "#FF4682B4",
		ImagePreviewBorder = "#FFFFD700",
		ImagePreviewOrigin = "#FFFF0000",
	};

	public static ColourTheme CreateLocoDark() => new()
	{
		Name = LocoDarkName,
		Background = "#FF0F1115",
		Surface = "#FF161920",
		SurfaceElevated = "#FF1E222B",
		SurfaceHover = "#FF2F3545",
		SurfaceSunken = "#FF0F1115",
		Overlay = "#CC000000",
		Foreground = "#FFE2E8F0",
		TextMuted = "#FF94A3B8",
		TextSubtle = "#FF64748B",
		IconMuted = "#FF64748B",
		Border = "#FF2A2F3D",
		BorderSubtle = "#FF1C2029",
		BorderStrong = "#FF3A4152",
		Ring = "#FF22D3EE",
		Primary = "#FF06B6D4",
		PrimaryForeground = "#FF020617",
		PrimarySubtle = "#FF14303B",
		Secondary = "#FF1E222B",
		SecondaryForeground = "#FFE2E8F0",
		Accent = "#FF22D3EE",
		AccentForeground = "#FF020617",
		Category = "#FF818CF8",
		Success = "#FF16292A",
		SuccessForeground = "#FF6EE7B7",
		Warning = "#FF3A2E12",
		WarningForeground = "#FFFBBF24",
		Danger = "#FF3A1A22",
		DangerForeground = "#FFF8A0AB",
		Info = "#FF152932",
		InfoForeground = "#FF67E8F9",
		PreviewBackground = "#FF1E222B",
		ImagePreviewBackground = "#FF1E222B",
		ImagePreviewBorder = "#FF22D3EE",
		ImagePreviewOrigin = "#FFF8A0AB",
	};

	// Solarized palette (Ethan Schoonover): base03 #002b36, base02 #073642, base01 #586e75,
	// base00 #657b83, base0 #839496, base1 #93a1a1, base2 #eee8d5, base3 #fdf6e3,
	// yellow #b58900, orange #cb4b16, red #dc322f, magenta #d33682, violet #6c71c4,
	// blue #268bd2, cyan #2aa198, green #859900.
	public static ColourTheme CreateSolarizedLight() => new()
	{
		Name = SolarizedLightName,
		Background = "#FFFDF6E3",
		Surface = "#FFEEE8D5",
		SurfaceElevated = "#FFFDF6E3",
		SurfaceHover = "#FFEAE2CE",
		SurfaceSunken = "#FFE4DDC8",
		Overlay = "#66002B36",
		Foreground = "#FF657B83",
		TextMuted = "#FF586E75",
		TextSubtle = "#FF93A1A1",
		IconMuted = "#FF586E75",
		Border = "#FFD3CBB8",
		BorderSubtle = "#FFE4DDC8",
		BorderStrong = "#FF93A1A1",
		Ring = "#FF268BD2",
		Primary = "#FF268BD2",
		PrimaryForeground = "#FFFDF6E3",
		PrimarySubtle = "#FFDCE8F0",
		Secondary = "#FFEEE8D5",
		SecondaryForeground = "#FF586E75",
		Accent = "#FF2AA198",
		AccentForeground = "#FFFDF6E3",
		Category = "#FF6C71C4",
		Success = "#FF859900",
		SuccessForeground = "#FFFDF6E3",
		Warning = "#FFB58900",
		WarningForeground = "#FFFDF6E3",
		Danger = "#FFDC322F",
		DangerForeground = "#FFFDF6E3",
		Info = "#FF268BD2",
		InfoForeground = "#FFFDF6E3",
		PreviewBackground = "#FFEEE8D5",
		ImagePreviewBackground = "#FFEEE8D5",
		ImagePreviewBorder = "#FFB58900",
		ImagePreviewOrigin = "#FFDC322F",
	};

	public static ColourTheme CreateSolarizedDark() => new()
	{
		Name = SolarizedDarkName,
		Background = "#FF002B36",
		Surface = "#FF073642",
		SurfaceElevated = "#FF0A4452",
		SurfaceHover = "#FF175263",
		SurfaceSunken = "#FF001F27",
		Overlay = "#CC001016",
		Foreground = "#FF839496",
		TextMuted = "#FF93A1A1",
		TextSubtle = "#FF586E75",
		IconMuted = "#FF93A1A1",
		Border = "#FF0F4B5A",
		BorderSubtle = "#FF0A3A46",
		BorderStrong = "#FF586E75",
		Ring = "#FF268BD2",
		Primary = "#FF268BD2",
		PrimaryForeground = "#FF002B36",
		PrimarySubtle = "#FF0B3F52",
		Secondary = "#FF073642",
		SecondaryForeground = "#FF93A1A1",
		Accent = "#FF2AA198",
		AccentForeground = "#FF002B36",
		Category = "#FF6C71C4",
		Success = "#FF859900",
		SuccessForeground = "#FF002B36",
		Warning = "#FFB58900",
		WarningForeground = "#FF002B36",
		Danger = "#FFDC322F",
		DangerForeground = "#FF002B36",
		Info = "#FF268BD2",
		InfoForeground = "#FF002B36",
		PreviewBackground = "#FF073642",
		ImagePreviewBackground = "#FF073642",
		ImagePreviewBorder = "#FFB58900",
		ImagePreviewOrigin = "#FFDC322F",
	};

	public ColourTheme Clone()
	{
		var clone = new ColourTheme();
		clone.CopyFrom(this);
		clone.Name = Name;
		return clone;
	}

	public void CopyFrom(ColourTheme other)
	{
		foreach (var prop in Properties)
		{
			prop.Set(this, prop.Get(other));
		}
	}

	public void Normalize(ColourTheme fallback)
	{
		foreach (var prop in Properties)
		{
			var value = prop.Get(this);
			if (string.IsNullOrWhiteSpace(value) || !Color.TryParse(value, out _))
			{
				prop.Set(this, prop.Get(fallback));
			}
		}
	}
}

public class ColourThemeSettings
{
	/// <summary>
	/// Bumped whenever the built-in theme defaults change, so saved settings pick up the new
	/// defaults instead of keeping the previous ones forever.
	/// </summary>
	public const int CurrentBuiltInVersion = 3;

	/// <summary>
	/// Version of the built-in defaults the saved <see cref="BuiltInThemes"/> came from.
	/// Defaults to 0 so a settings file written before versioning existed is treated as stale.
	/// </summary>
	public int BuiltInVersion { get; set; }

	/// <summary>The built-in themes. Editable, but always present and never removable.</summary>
	public List<ColourTheme> BuiltInThemes { get; set; } = [.. ColourTheme.CreateBuiltInThemes()];

	/// <summary>User-created or imported themes.</summary>
	public List<ColourTheme> CustomThemes { get; set; } = [];

	/// <summary>Name of the theme used when the app is in light mode.</summary>
	public string LightThemeName { get; set; } = ColourTheme.LocoLightName;

	/// <summary>Name of the theme used when the app is in dark mode.</summary>
	public string DarkThemeName { get; set; } = ColourTheme.LocoDarkName;

	public IEnumerable<ColourTheme> AllThemes => BuiltInThemes.Concat(CustomThemes);

	public ColourTheme? FindTheme(string? name)
		=> string.IsNullOrWhiteSpace(name)
			? null
			: AllThemes.FirstOrDefault(t => string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase));

	public ColourTheme ResolveLightTheme() => FindTheme(LightThemeName) ?? FindTheme(ColourTheme.LocoLightName)!;

	public ColourTheme ResolveDarkTheme() => FindTheme(DarkThemeName) ?? FindTheme(ColourTheme.LocoDarkName)!;

	public ColourTheme ResolveThemeFor(ThemeVariant variant)
		=> variant == ThemeVariant.Dark ? ResolveDarkTheme() : ResolveLightTheme();

	public void Normalize()
	{
		BuiltInThemes ??= [];
		CustomThemes ??= [];

		// Built-ins are keyed by name so a saved settings file always has the full set, even if
		// new built-ins were added since it was written. When the shipped defaults have changed
		// since the file was saved, the built-ins are reset to the new defaults.
		var defaults = ColourTheme.CreateBuiltInThemes();
		var defaultsChanged = BuiltInVersion != CurrentBuiltInVersion;
		foreach (var defaultTheme in defaults)
		{
			var existing = BuiltInThemes.FirstOrDefault(t => string.Equals(t.Name, defaultTheme.Name, StringComparison.OrdinalIgnoreCase));
			if (existing == null)
			{
				BuiltInThemes.Add(defaultTheme);
				continue;
			}

			existing.Name = defaultTheme.Name;
			if (defaultsChanged)
			{
				existing.CopyFrom(defaultTheme);
			}
			else
			{
				existing.Normalize(defaultTheme);
			}
		}

		BuiltInVersion = CurrentBuiltInVersion;

		for (var i = BuiltInThemes.Count - 1; i >= 0; i--)
		{
			if (BuiltInThemes[i] is null || !defaults.Any(d => string.Equals(d.Name, BuiltInThemes[i].Name, StringComparison.OrdinalIgnoreCase)))
			{
				BuiltInThemes.RemoveAt(i);
			}
		}

		for (var i = CustomThemes.Count - 1; i >= 0; i--)
		{
			if (CustomThemes[i] is null)
			{
				CustomThemes.RemoveAt(i);
				continue;
			}

			CustomThemes[i].Normalize(ColourTheme.CreateLocoLight());
		}

		if (FindTheme(LightThemeName) == null)
		{
			LightThemeName = ColourTheme.LocoLightName;
		}

		if (FindTheme(DarkThemeName) == null)
		{
			DarkThemeName = ColourTheme.LocoDarkName;
		}
	}
}
