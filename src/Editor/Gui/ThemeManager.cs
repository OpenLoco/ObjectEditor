using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Media;
using Avalonia.Styling;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Gui;

/// <summary>
/// Applies a <see cref="ColourTheme"/> to the running application.
/// <para>
/// The variant-scoped dictionary in <c>Assets/Themes/ThemeResources.axaml</c> is written with two key sets:
/// the app's semantic tokens (which all app AXAML binds to) and Fluent's own derived resource keys
/// (ButtonBackground, TextControlBackground, …) mapped onto those same tokens, so built-in controls
/// follow the theme too.
/// </para>
/// </summary>
public static class ThemeManager
{
	const string ThemeDictionaryMarker = "BackgroundBrush";

	static ResourceDictionary? themeDictionary;
	static Application? cachedApplication;
	static readonly Dictionary<string, ColourThemeProperty> propertiesByName =
		ColourTheme.Properties.ToDictionary(p => p.Name, StringComparer.Ordinal);

	public static event EventHandler? ThemeApplied;

	public static void ApplySavedThemes(ColourThemeSettings settings)
	{
		ApplyTheme(settings.ResolveLightTheme(), ThemeVariant.Light);
		ApplyTheme(settings.ResolveDarkTheme(), ThemeVariant.Dark);
	}

	public static void ApplyTheme(ColourTheme theme, ThemeVariant variant)
	{
		var tokens = FindThemeDictionary();
		if (tokens == null)
		{
			return;
		}

		var tokenDict = GetOrCreateThemeDictionary(tokens, variant);

		// Brushes are mutated in place rather than replaced: writing a dictionary entry raises
		// ResourcesChanged, which re-evaluates every resource binding in the visual tree. Mutating
		// the shared brush instance only invalidates rendering, so live edits stay responsive.
		var brushes = GetOrCreateBrushCache(variant);

		foreach (var prop in ColourTheme.Properties)
		{
			if (!Color.TryParse(prop.Get(theme), out var color))
			{
				continue;
			}

			if (prop.IsColorResource)
			{
				if (tokenDict.TryGetValue(prop.ResourceKey, out var existing) && existing is Color existingColor && existingColor == color)
				{
					continue;
				}

				tokenDict[prop.ResourceKey] = color;
				continue;
			}

			if (!brushes.TryGetValue(prop.Name, out var brush))
			{
				// Reuse the brush declared in ThemeResources.axaml so the first apply doesn't
				// rewrite the dictionary either.
				if (tokenDict.TryGetValue(prop.ResourceKey, out var existing) && existing is SolidColorBrush existingBrush)
				{
					brush = existingBrush;
				}
				else
				{
					brush = new SolidColorBrush(color);
					tokenDict[prop.ResourceKey] = brush;
				}

				brushes[prop.Name] = brush;
			}

			if (brush.Color != color)
			{
				brush.Color = color;
			}
		}

		foreach (var (fluentKey, tokenName) in FluentThemeBridge.Map)
		{
			if (!brushes.TryGetValue(tokenName, out var brush))
			{
				continue;
			}

			// All Fluent keys that map to the same token share one brush instance, so a colour
			// change is a single property write regardless of how many keys point at it.
			if (tokenDict.TryGetValue(fluentKey, out var existing) && ReferenceEquals(existing, brush))
			{
				continue;
			}

			tokenDict[fluentKey] = brush;
		}

		ThemeApplied?.Invoke(null, EventArgs.Empty);
	}

	static readonly Dictionary<ThemeVariant, Dictionary<string, SolidColorBrush>> brushCaches = [];

	static Dictionary<string, SolidColorBrush> GetOrCreateBrushCache(ThemeVariant variant)
	{
		if (!brushCaches.TryGetValue(variant, out var cache))
		{
			cache = new Dictionary<string, SolidColorBrush>(StringComparer.Ordinal);
			brushCaches[variant] = cache;
		}

		return cache;
	}

	static void ResetCachesFor(Application app)
	{
		if (ReferenceEquals(cachedApplication, app))
		{
			return;
		}

		cachedApplication = app;
		themeDictionary = null;
		brushCaches.Clear();
	}

	static ResourceDictionary GetOrCreateThemeDictionary(ResourceDictionary root, ThemeVariant variant)
	{
		if (root.ThemeDictionaries.TryGetValue(variant, out var provider) && provider is ResourceDictionary dict)
		{
			return dict;
		}

		dict = new ResourceDictionary();
		((IThemeVariantProvider)dict).Key = variant;
		root.ThemeDictionaries[variant] = dict;
		return dict;
	}

	static ResourceDictionary? FindThemeDictionary()
	{
		var app = Application.Current;
		if (app == null)
		{
			return null;
		}

		ResetCachesFor(app);

		themeDictionary ??= FindThemeDictionary(app.Resources);
		return themeDictionary;
	}

	static ResourceDictionary? FindThemeDictionary(IResourceProvider provider)
	{
		if (provider is ResourceDictionary rd)
		{
			return FindThemeDictionary(rd);
		}

		if (provider is ResourceInclude include)
		{
			return FindThemeDictionary(include.Loaded);
		}

		return null;
	}

	static ResourceDictionary? FindThemeDictionary(IResourceDictionary resources)
	{
		if (resources is ResourceDictionary rd)
		{
			if (rd.ThemeDictionaries.TryGetValue(ThemeVariant.Light, out var light)
				&& light is ResourceDictionary lightDict
				&& lightDict.ContainsKey(ThemeDictionaryMarker))
			{
				return rd;
			}

			foreach (var merged in rd.MergedDictionaries)
			{
				var found = FindThemeDictionary(merged);
				if (found != null)
				{
					return found;
				}
			}
		}
		else if (resources is ResourceInclude include)
		{
			return FindThemeDictionary(include.Loaded);
		}

		return null;
	}
}

/// <summary>
/// Maps Fluent's derived resource keys onto the app's semantic colour tokens.
/// Fluent resolves these keys with <c>DynamicResource</c>, so overriding them in application resources
/// re-themes every built-in control live.
/// </summary>
public static class FluentThemeBridge
{
	static readonly Lazy<IReadOnlyDictionary<string, string>> map = new(BuildMap);

	public static IReadOnlyDictionary<string, string> Map => map.Value;

	static Dictionary<string, string> BuildMap()
	{
		var map = new Dictionary<string, string>(StringComparer.Ordinal);

		foreach (var key in FluentKeys)
		{
			var token = MapKey(key);
			if (token != null)
			{
				map[key] = token;
			}
		}

		return map;
	}

	enum Kind
	{
		Background,
		Foreground,
		Border,
	}

	static string? MapKey(string key)
	{
		if (Stems.TryGetValue(key, out var exact))
		{
			return exact;
		}

		var (stem, state) = SplitState(key);
		if (!Stems.TryGetValue(stem, out var baseToken))
		{
			return null;
		}

		// Stems that already encode a state (e.g. RadioButtonOuterEllipseCheckedFill) keep their token.
		if (stem.Contains("Checked", StringComparison.Ordinal)
			|| stem.Contains("Selected", StringComparison.Ordinal)
			|| stem.Contains("Indeterminate", StringComparison.Ordinal))
		{
			return baseToken;
		}

		// ToggleSwitch's "On"/"Off" suffixes are the switch state, not a pointer state. Without this
		// guard the generic state handling below maps e.g. ToggleSwitchKnobFillOnPointerOver to
		// SurfaceElevated, which makes the knob vanish against the switch track on hover.
		if (stem.EndsWith("On", StringComparison.Ordinal) || stem.EndsWith("Off", StringComparison.Ordinal))
		{
			return baseToken;
		}

		return ApplyState(baseToken, KindOf(stem), state);
	}

	static Kind KindOf(string stem)
	{
		if (stem.EndsWith("Foreground", StringComparison.Ordinal) || stem.EndsWith("Chevron", StringComparison.Ordinal))
		{
			return Kind.Foreground;
		}

		if (stem.EndsWith("BorderBrush", StringComparison.Ordinal)
			|| stem.EndsWith("Stroke", StringComparison.Ordinal)
			|| stem.EndsWith("PipeFill", StringComparison.Ordinal))
		{
			return Kind.Border;
		}

		return Kind.Background;
	}

	static string ApplyState(string baseToken, Kind kind, string state)
	{
		if (state.Length == 0)
		{
			return baseToken;
		}

		if (state.Contains("Disabled", StringComparison.Ordinal))
		{
			return kind switch
			{
				Kind.Foreground => nameof(ColourTheme.TextSubtle),
				Kind.Border => nameof(ColourTheme.BorderSubtle),
				_ => nameof(ColourTheme.SurfaceSunken),
			};
		}

		if (state.Contains("PointerOver", StringComparison.Ordinal) || state.Contains("Hover", StringComparison.Ordinal))
		{
			return kind switch
			{
				Kind.Foreground => nameof(ColourTheme.Foreground),
				Kind.Border => nameof(ColourTheme.BorderStrong),
				_ => nameof(ColourTheme.SurfaceElevated),
			};
		}

		if (state.Contains("Pressed", StringComparison.Ordinal))
		{
			return kind switch
			{
				Kind.Foreground => nameof(ColourTheme.Foreground),
				Kind.Border => nameof(ColourTheme.BorderStrong),
				_ => nameof(ColourTheme.SurfaceSunken),
			};
		}

		if (state.Contains("Selected", StringComparison.Ordinal))
		{
			return kind switch
			{
				Kind.Foreground => nameof(ColourTheme.Foreground),
				Kind.Border => nameof(ColourTheme.Primary),
				_ => nameof(ColourTheme.PrimarySubtle),
			};
		}

		if (state.Contains("Checked", StringComparison.Ordinal) || state.Contains("Indeterminate", StringComparison.Ordinal))
		{
			return kind switch
			{
				Kind.Foreground => nameof(ColourTheme.PrimaryForeground),
				Kind.Border => nameof(ColourTheme.Primary),
				_ => nameof(ColourTheme.Primary),
			};
		}

		if (state.Contains("Unchecked", StringComparison.Ordinal))
		{
			return kind switch
			{
				Kind.Foreground => nameof(ColourTheme.Foreground),
				Kind.Border => nameof(ColourTheme.BorderStrong),
				_ => nameof(ColourTheme.Surface),
			};
		}

		if (state.Contains("Focused", StringComparison.Ordinal))
		{
			return kind switch
			{
				Kind.Foreground => nameof(ColourTheme.Foreground),
				Kind.Border => nameof(ColourTheme.Ring),
				_ => nameof(ColourTheme.Surface),
			};
		}

		if (state.Contains("Unfocused", StringComparison.Ordinal))
		{
			return kind switch
			{
				Kind.Foreground => nameof(ColourTheme.Foreground),
				Kind.Border => nameof(ColourTheme.Border),
				_ => nameof(ColourTheme.Surface),
			};
		}

		if (state.Contains("Visited", StringComparison.Ordinal) || state.Contains("Today", StringComparison.Ordinal))
		{
			return kind switch
			{
				Kind.Foreground => nameof(ColourTheme.Primary),
				Kind.Border => nameof(ColourTheme.Primary),
				_ => nameof(ColourTheme.PrimarySubtle),
			};
		}

		return baseToken;
	}

	static (string Stem, string State) SplitState(string key)
	{
		foreach (var suffix in StateSuffixes)
		{
			if (key.EndsWith(suffix, StringComparison.Ordinal) && key.Length > suffix.Length)
			{
				return (key[..^suffix.Length], suffix);
			}
		}

		return (key, string.Empty);
	}

	/// <summary>Longest-first so compound states (SelectedPointerOver) win over their tails.</summary>
	static readonly string[] StateSuffixes =
	[
		"SelectedPointerOver", "SelectedPressed", "SelectedDisabled", "SelectedHover",
		"CheckedPointerOver", "CheckedPressed", "CheckedDisabled",
		"IndeterminatePointerOver", "IndeterminatePressed", "IndeterminateDisabled",
		"UncheckedPointerOver", "UncheckedPressed", "UncheckedDisabled",
		"PointerOver", "Pressed", "Disabled", "Focused", "Unfocused", "Hover",
		"Selected", "Checked", "Indeterminate", "Unchecked", "Visited", "Today", "SubMenuOpened",
	];

	/// <summary>Fluent resource key stem → semantic token.</summary>
	static readonly Dictionary<string, string> Stems = new(StringComparer.Ordinal)
	{
		// Backgrounds
		["AccentButtonBackground"] = nameof(ColourTheme.Primary),
		["AutoCompleteBoxSuggestionsListBackground"] = nameof(ColourTheme.SurfaceElevated),
		["ButtonBackground"] = nameof(ColourTheme.Surface),
		["CalendarDatePickerBackground"] = nameof(ColourTheme.Surface),
		["CalendarDatePickerLightDismissOverlayBackground"] = nameof(ColourTheme.Overlay),
		["CalendarViewBackground"] = nameof(ColourTheme.Surface),
		["CalendarViewCalendarItemRevealBackground"] = nameof(ColourTheme.SurfaceElevated),
		["CalendarViewNavigationButtonBackground"] = nameof(ColourTheme.Surface),
		["CalendarViewOutOfScopeBackground"] = nameof(ColourTheme.SurfaceSunken),
		["CaptionButtonBackground"] = nameof(ColourTheme.Surface),
		["CheckBoxBackground"] = nameof(ColourTheme.Surface),
		["CheckBoxCheckBackgroundFill"] = nameof(ColourTheme.Surface),
		["ComboBoxBackground"] = nameof(ColourTheme.Surface),
		["ComboBoxDropDownBackground"] = nameof(ColourTheme.SurfaceElevated),
		["ComboBoxItemBackground"] = nameof(ColourTheme.Surface),
		["DatePickerButtonBackground"] = nameof(ColourTheme.Surface),
		["DatePickerFlyoutPresenterBackground"] = nameof(ColourTheme.SurfaceElevated),
		["DatePickerFlyoutPresenterHighlightFill"] = nameof(ColourTheme.PrimarySubtle),
		["DatePickerFlyoutPresenterSpacerFill"] = nameof(ColourTheme.BorderSubtle),
		["DatePickerSpacerFill"] = nameof(ColourTheme.BorderSubtle),
		["ExpanderChevronBackground"] = nameof(ColourTheme.Surface),
		["ExpanderContentBackground"] = nameof(ColourTheme.Surface),
		["ExpanderHeaderBackground"] = nameof(ColourTheme.Surface),
		["FlyoutPresenterBackground"] = nameof(ColourTheme.SurfaceElevated),
		["GroupBoxBackground"] = nameof(ColourTheme.Surface),
		["HyperlinkButtonBackground"] = nameof(ColourTheme.Surface),
		["MenuFlyoutItemBackground"] = nameof(ColourTheme.SurfaceElevated),
		// Flyout items sit on MenuFlyoutPresenterBackground (SurfaceElevated), so the hover/selected
		// background must be a distinct token or the highlight is invisible in both themes.
		["MenuFlyoutItemBackgroundPointerOver"] = nameof(ColourTheme.SurfaceHover),
		["MenuFlyoutPresenterBackground"] = nameof(ColourTheme.SurfaceElevated),
		["RadioButtonBackground"] = nameof(ColourTheme.Surface),
		["RadioButtonOuterEllipseCheckedFill"] = nameof(ColourTheme.Primary),
		["RadioButtonOuterEllipseFill"] = nameof(ColourTheme.Surface),
		["RefreshVisualizerBackground"] = nameof(ColourTheme.Surface),
		["RepeatButtonBackground"] = nameof(ColourTheme.Surface),
		["ScrollBarBackground"] = nameof(ColourTheme.Surface),
		["ScrollBarButtonBackground"] = nameof(ColourTheme.Surface),
		["ScrollBarPanningThumbBackground"] = nameof(ColourTheme.BorderStrong),
		["ScrollBarPanningThumbBackgroundColor"] = nameof(ColourTheme.BorderStrong),
		["ScrollBarThumbBackgroundColor"] = nameof(ColourTheme.BorderStrong),
		["ScrollBarThumbFill"] = nameof(ColourTheme.BorderStrong),
		["ScrollBarTrackFill"] = nameof(ColourTheme.SurfaceSunken),
		["ScrollViewerScrollBarsSeparatorBackground"] = nameof(ColourTheme.BorderSubtle),
		["SliderContainerBackground"] = nameof(ColourTheme.Surface),
		["SliderContainerBackgroundDisabled"] = nameof(ColourTheme.SurfaceSunken),
		["SliderContainerBackgroundPointerOver"] = nameof(ColourTheme.Surface),
		["SliderContainerBackgroundPressed"] = nameof(ColourTheme.Surface),
		["SliderInlineTickBarFill"] = nameof(ColourTheme.BorderSubtle),
		["SliderThumbBackground"] = nameof(ColourTheme.Primary),
		["SliderThumbBackgroundDisabled"] = nameof(ColourTheme.BorderStrong),
		["SliderThumbBackgroundPointerOver"] = nameof(ColourTheme.Primary),
		["SliderThumbBackgroundPressed"] = nameof(ColourTheme.Primary),
		["SliderTickBarFill"] = nameof(ColourTheme.BorderSubtle),
		["SliderTrackFill"] = nameof(ColourTheme.Border),
		["SliderTrackFillDisabled"] = nameof(ColourTheme.BorderSubtle),
		["SliderTrackFillPointerOver"] = nameof(ColourTheme.Border),
		["SliderTrackFillPressed"] = nameof(ColourTheme.Border),
		["SliderTrackValueFill"] = nameof(ColourTheme.Primary),
		["SliderTrackValueFillDisabled"] = nameof(ColourTheme.Border),
		["SliderTrackValueFillPointerOver"] = nameof(ColourTheme.Primary),
		["SliderTrackValueFillPressed"] = nameof(ColourTheme.Primary),
		["SplitButtonBackground"] = nameof(ColourTheme.Surface),
		["SplitViewLightDismissOverlayBackground"] = nameof(ColourTheme.Overlay),
		["TabControlBackground"] = nameof(ColourTheme.Surface),
		["TabItemHeaderBackground"] = nameof(ColourTheme.Surface),
		["TableViewColumnHeaderSeparatorBackground"] = nameof(ColourTheme.BorderSubtle),
		["TableViewRowBackground"] = nameof(ColourTheme.Surface),
		["TextControlBackground"] = nameof(ColourTheme.Surface),
		["TextControlButtonBackground"] = nameof(ColourTheme.Surface),
		["TextControlSelectionHighlightColor"] = nameof(ColourTheme.PrimarySubtle),
		["TimePickerButtonBackground"] = nameof(ColourTheme.Surface),
		["TimePickerFlyoutPresenterBackground"] = nameof(ColourTheme.SurfaceElevated),
		["TimePickerFlyoutPresenterHighlightFill"] = nameof(ColourTheme.PrimarySubtle),
		["TimePickerFlyoutPresenterSpacerFill"] = nameof(ColourTheme.BorderSubtle),
		["TimePickerSpacerFill"] = nameof(ColourTheme.BorderSubtle),
		["TitleBarBackgroundBrush"] = nameof(ColourTheme.Background),
		["ToggleButtonBackground"] = nameof(ColourTheme.Surface),
		["ToggleSwitchFillOff"] = nameof(ColourTheme.SurfaceSunken),
		["ToggleSwitchFillOn"] = nameof(ColourTheme.Primary),
		["ToggleSwitchKnobFillOff"] = nameof(ColourTheme.Foreground),
		["ToggleSwitchKnobFillOn"] = nameof(ColourTheme.PrimaryForeground),
		["ToolTipBackground"] = nameof(ColourTheme.SurfaceElevated),
		["TreeViewItemBackground"] = nameof(ColourTheme.Surface),

		// Foregrounds
		["AccentButtonForeground"] = nameof(ColourTheme.PrimaryForeground),
		["ButtonForeground"] = nameof(ColourTheme.Foreground),
		["CalendarDatePickerForeground"] = nameof(ColourTheme.Foreground),
		["CalendarDatePickerTextForeground"] = nameof(ColourTheme.Foreground),
		["CalendarViewBlackoutForeground"] = nameof(ColourTheme.TextSubtle),
		["CalendarViewCalendarItemForeground"] = nameof(ColourTheme.Foreground),
		["CalendarViewForeground"] = nameof(ColourTheme.Foreground),
		["CalendarViewNavigationButtonForeground"] = nameof(ColourTheme.Foreground),
		["CalendarViewOutOfScopeForeground"] = nameof(ColourTheme.TextSubtle),
		["CalendarViewTodayForeground"] = nameof(ColourTheme.Primary),
		["CalendarViewWeekDayForeground"] = nameof(ColourTheme.TextSubtle),
		["CaptionButtonForeground"] = nameof(ColourTheme.Foreground),
		["CheckBoxCheckGlyphForeground"] = nameof(ColourTheme.PrimaryForeground),
		["CheckBoxForeground"] = nameof(ColourTheme.Foreground),
		["ComboBoxDropDownGlyphForeground"] = nameof(ColourTheme.Foreground),
		["ComboBoxForeground"] = nameof(ColourTheme.Foreground),
		["ComboBoxItemForeground"] = nameof(ColourTheme.Foreground),
		["ComboBoxPlaceHolderForeground"] = nameof(ColourTheme.TextSubtle),
		["DatePickerButtonForeground"] = nameof(ColourTheme.Foreground),
		["ExpanderChevronForeground"] = nameof(ColourTheme.Foreground),
		["ExpanderHeaderForeground"] = nameof(ColourTheme.Foreground),
		["GroupBoxHeaderForeground"] = nameof(ColourTheme.Foreground),
		["HyperlinkButtonForeground"] = nameof(ColourTheme.Primary),
		["MenuFlyoutItemForeground"] = nameof(ColourTheme.Foreground),
		["MenuFlyoutItemKeyboardAcceleratorTextForeground"] = nameof(ColourTheme.TextMuted),
		["MenuFlyoutSubItemChevron"] = nameof(ColourTheme.Foreground),
		["RadioButtonForeground"] = nameof(ColourTheme.Foreground),
		["RefreshVisualizerForeground"] = nameof(ColourTheme.Primary),
		["RepeatButtonForeground"] = nameof(ColourTheme.Foreground),
		["ScrollBarButtonArrowForeground"] = nameof(ColourTheme.Foreground),
		["ScrollBarForeground"] = nameof(ColourTheme.Surface),
		["SplitButtonForeground"] = nameof(ColourTheme.Foreground),
		["TabItemHeaderForeground"] = nameof(ColourTheme.Foreground),
		["TableViewRowForeground"] = nameof(ColourTheme.Foreground),
		["TextControlButtonForeground"] = nameof(ColourTheme.Foreground),
		["TextControlForeground"] = nameof(ColourTheme.Foreground),
		["TextControlPlaceholderForeground"] = nameof(ColourTheme.TextSubtle),
		["TimePickerButtonForeground"] = nameof(ColourTheme.Foreground),
		["ToggleButtonForeground"] = nameof(ColourTheme.Foreground),
		["ToggleSwitchContentForeground"] = nameof(ColourTheme.Foreground),
		["ToggleSwitchHeaderForeground"] = nameof(ColourTheme.TextSubtle),
		["ToolTipForeground"] = nameof(ColourTheme.Foreground),
		["TreeViewItemForeground"] = nameof(ColourTheme.Foreground),

		// Borders
		["AccentButtonBorderBrush"] = nameof(ColourTheme.Primary),
		["AutoCompleteBoxSuggestionsListBorderBrush"] = nameof(ColourTheme.Border),
		["ButtonBorderBrush"] = nameof(ColourTheme.Border),
		["CalendarDatePickerBorderBrush"] = nameof(ColourTheme.Border),
		["CalendarViewBorderBrush"] = nameof(ColourTheme.Border),
		["CalendarViewCalendarItemRevealBorderBrush"] = nameof(ColourTheme.BorderSubtle),
		["CalendarViewHoverBorderBrush"] = nameof(ColourTheme.BorderStrong),
		["CalendarViewNavigationButtonBorderBrush"] = nameof(ColourTheme.Border),
		["CalendarViewPressedBorderBrush"] = nameof(ColourTheme.BorderStrong),
		["CalendarViewSelectedBorderBrush"] = nameof(ColourTheme.Primary),
		["CalendarViewSelectedHoverBorderBrush"] = nameof(ColourTheme.Primary),
		["CalendarViewSelectedPressedBorderBrush"] = nameof(ColourTheme.Primary),
		["CaptionButtonBorderBrush"] = nameof(ColourTheme.Border),
		["CheckBoxBorderBrush"] = nameof(ColourTheme.BorderStrong),
		["CheckBoxCheckBackgroundStroke"] = nameof(ColourTheme.BorderStrong),
		["ComboBoxBackgroundBorderBrush"] = nameof(ColourTheme.Border),
		["ComboBoxBorderBrush"] = nameof(ColourTheme.Border),
		["ComboBoxDropDownBorderBrush"] = nameof(ColourTheme.Border),
		["ComboBoxItemBorderBrush"] = nameof(ColourTheme.Border),
		["DatePickerButtonBorderBrush"] = nameof(ColourTheme.Border),
		["DatePickerFlyoutPresenterBorderBrush"] = nameof(ColourTheme.Border),
		["ExpanderChevronBorderBrush"] = nameof(ColourTheme.Border),
		["ExpanderContentBorderBrush"] = nameof(ColourTheme.Border),
		["ExpanderHeaderBorderBrush"] = nameof(ColourTheme.Border),
		["FlyoutBorderThemeBrush"] = nameof(ColourTheme.Border),
		["GroupBoxBorderBrush"] = nameof(ColourTheme.Border),
		["HyperlinkButtonBorderBrush"] = nameof(ColourTheme.Border),
		["MenuFlyoutPresenterBorderBrush"] = nameof(ColourTheme.Border),
		["RadioButtonBorderBrush"] = nameof(ColourTheme.Border),
		["RadioButtonOuterEllipseCheckedStroke"] = nameof(ColourTheme.Primary),
		["RadioButtonOuterEllipseStroke"] = nameof(ColourTheme.BorderStrong),
		["RepeatButtonBorderBrush"] = nameof(ColourTheme.Border),
		["ScrollBarBorderBrush"] = nameof(ColourTheme.Border),
		["ScrollBarButtonBorderBrush"] = nameof(ColourTheme.Border),
		["ScrollBarTrackStroke"] = nameof(ColourTheme.BorderSubtle),
		["SliderTrackStroke"] = nameof(ColourTheme.BorderSubtle),
		["SplitButtonBorderBrush"] = nameof(ColourTheme.Border),
		["TextControlBorderBrush"] = nameof(ColourTheme.Border),
		["TextControlButtonBorderBrush"] = nameof(ColourTheme.Border),
		["TimePickerButtonBorderBrush"] = nameof(ColourTheme.Border),
		["TimePickerFlyoutPresenterBorderBrush"] = nameof(ColourTheme.Border),
		["ToggleButtonBorderBrush"] = nameof(ColourTheme.Border),
		["ToggleSwitchStrokeOff"] = nameof(ColourTheme.BorderStrong),
		["ToggleSwitchStrokeOn"] = nameof(ColourTheme.Primary),
		["ToolTipBorderBrush"] = nameof(ColourTheme.Border),
		["TreeViewItemBorderBrush"] = nameof(ColourTheme.Border),
	};

	/// <summary>Fluent's derived brush/colour resource keys (extracted from Avalonia.Themes.Fluent 12.1.1).</summary>
	static readonly string[] FluentKeys =
	[
		"AccentButtonBackground", "AccentButtonBackgroundDisabled", "AccentButtonBackgroundPointerOver", "AccentButtonBackgroundPressed",
		"AccentButtonBorderBrush", "AccentButtonBorderBrushDisabled", "AccentButtonBorderBrushPointerOver", "AccentButtonBorderBrushPressed",
		"AccentButtonForeground", "AccentButtonForegroundDisabled", "AccentButtonForegroundPointerOver", "AccentButtonForegroundPressed",
		"AutoCompleteBoxSuggestionsListBackground", "AutoCompleteBoxSuggestionsListBorderBrush",
		"ButtonBackground", "ButtonBackgroundDisabled", "ButtonBackgroundPointerOver", "ButtonBackgroundPressed",
		"ButtonBorderBrush", "ButtonBorderBrushDisabled", "ButtonBorderBrushPointerOver", "ButtonBorderBrushPressed",
		"ButtonForeground", "ButtonForegroundDisabled", "ButtonForegroundPointerOver", "ButtonForegroundPressed",
		"CalendarDatePickerBackground", "CalendarDatePickerBackgroundDisabled", "CalendarDatePickerBackgroundFocused", "CalendarDatePickerBackgroundPointerOver", "CalendarDatePickerBackgroundPressed",
		"CalendarDatePickerBorderBrush", "CalendarDatePickerBorderBrushDisabled", "CalendarDatePickerBorderBrushPointerOver", "CalendarDatePickerBorderBrushPressed",
		"CalendarDatePickerForeground", "CalendarDatePickerForegroundDisabled", "CalendarDatePickerLightDismissOverlayBackground",
		"CalendarDatePickerTextForeground", "CalendarDatePickerTextForegroundDisabled", "CalendarDatePickerTextForegroundSelected",
		"CalendarViewBackground", "CalendarViewBlackoutForeground", "CalendarViewBorderBrush", "CalendarViewCalendarItemForeground",
		"CalendarViewCalendarItemRevealBackground", "CalendarViewCalendarItemRevealBorderBrush", "CalendarViewForeground",
		"CalendarViewHoverBorderBrush", "CalendarViewNavigationButtonBackground", "CalendarViewNavigationButtonBorderBrush",
		"CalendarViewNavigationButtonBorderBrushPointerOver", "CalendarViewNavigationButtonForegroundPointerOver", "CalendarViewNavigationButtonForegroundPressed",
		"CalendarViewOutOfScopeBackground", "CalendarViewOutOfScopeForeground", "CalendarViewPressedBorderBrush",
		"CalendarViewSelectedBorderBrush", "CalendarViewSelectedHoverBorderBrush", "CalendarViewSelectedPressedBorderBrush",
		"CalendarViewTodayForeground", "CalendarViewWeekDayForegroundDisabled",
		"CaptionButtonBackground", "CaptionButtonBorderBrush", "CaptionButtonForeground",
		"CheckBoxBackgroundChecked", "CheckBoxBackgroundCheckedDisabled", "CheckBoxBackgroundCheckedPointerOver", "CheckBoxBackgroundCheckedPressed",
		"CheckBoxBackgroundIndeterminate", "CheckBoxBackgroundIndeterminateDisabled", "CheckBoxBackgroundIndeterminatePointerOver", "CheckBoxBackgroundIndeterminatePressed",
		"CheckBoxBackgroundUnchecked", "CheckBoxBackgroundUncheckedDisabled", "CheckBoxBackgroundUncheckedPointerOver", "CheckBoxBackgroundUncheckedPressed",
		"CheckBoxBorderBrushChecked", "CheckBoxBorderBrushCheckedDisabled", "CheckBoxBorderBrushCheckedPointerOver", "CheckBoxBorderBrushCheckedPressed",
		"CheckBoxBorderBrushIndeterminate", "CheckBoxBorderBrushIndeterminateDisabled", "CheckBoxBorderBrushIndeterminatePointerOver", "CheckBoxBorderBrushIndeterminatePressed",
		"CheckBoxBorderBrushUnchecked", "CheckBoxBorderBrushUncheckedDisabled", "CheckBoxBorderBrushUncheckedPointerOver", "CheckBoxBorderBrushUncheckedPressed",
		"CheckBoxCheckBackgroundFillChecked", "CheckBoxCheckBackgroundFillCheckedDisabled", "CheckBoxCheckBackgroundFillCheckedPointerOver", "CheckBoxCheckBackgroundFillCheckedPressed",
		"CheckBoxCheckBackgroundFillIndeterminate", "CheckBoxCheckBackgroundFillIndeterminateDisabled", "CheckBoxCheckBackgroundFillIndeterminatePointerOver", "CheckBoxCheckBackgroundFillIndeterminatePressed",
		"CheckBoxCheckBackgroundFillUnchecked", "CheckBoxCheckBackgroundFillUncheckedDisabled", "CheckBoxCheckBackgroundFillUncheckedPointerOver", "CheckBoxCheckBackgroundFillUncheckedPressed",
		"CheckBoxCheckBackgroundStrokeCheckedDisabled", "CheckBoxCheckBackgroundStrokeCheckedPointerOver", "CheckBoxCheckBackgroundStrokeCheckedPressed",
		"CheckBoxCheckBackgroundStrokeIndeterminate", "CheckBoxCheckBackgroundStrokeIndeterminateDisabled", "CheckBoxCheckBackgroundStrokeIndeterminatePointerOver", "CheckBoxCheckBackgroundStrokeIndeterminatePressed",
		"CheckBoxCheckBackgroundStrokeUnchecked", "CheckBoxCheckBackgroundStrokeUncheckedDisabled", "CheckBoxCheckBackgroundStrokeUncheckedPointerOver", "CheckBoxCheckBackgroundStrokeUncheckedPressed",
		"CheckBoxCheckGlyphForegroundChecked", "CheckBoxCheckGlyphForegroundCheckedDisabled", "CheckBoxCheckGlyphForegroundCheckedPointerOver", "CheckBoxCheckGlyphForegroundCheckedPressed",
		"CheckBoxCheckGlyphForegroundIndeterminate", "CheckBoxCheckGlyphForegroundIndeterminateDisabled", "CheckBoxCheckGlyphForegroundIndeterminatePointerOver", "CheckBoxCheckGlyphForegroundIndeterminatePressed",
		"CheckBoxCheckGlyphForegroundUnchecked", "CheckBoxCheckGlyphForegroundUncheckedDisabled", "CheckBoxCheckGlyphForegroundUncheckedPointerOver", "CheckBoxCheckGlyphForegroundUncheckedPressed",
		"CheckBoxForegroundChecked", "CheckBoxForegroundCheckedDisabled", "CheckBoxForegroundCheckedPointerOver", "CheckBoxForegroundCheckedPressed",
		"CheckBoxForegroundIndeterminate", "CheckBoxForegroundIndeterminateDisabled", "CheckBoxForegroundIndeterminatePointerOver", "CheckBoxForegroundIndeterminatePressed",
		"CheckBoxForegroundUnchecked", "CheckBoxForegroundUncheckedDisabled", "CheckBoxForegroundUncheckedPointerOver", "CheckBoxForegroundUncheckedPressed",
		"ComboBoxBackground", "ComboBoxBackgroundBorderBrushFocused", "ComboBoxBackgroundBorderBrushUnfocused", "ComboBoxBackgroundDisabled",
		"ComboBoxBackgroundPointerOver", "ComboBoxBackgroundPressed", "ComboBoxBackgroundUnfocused",
		"ComboBoxBorderBrush", "ComboBoxBorderBrushDisabled", "ComboBoxBorderBrushPointerOver", "ComboBoxBorderBrushPressed",
		"ComboBoxDropDownBackground", "ComboBoxDropDownBorderBrush", "ComboBoxDropDownGlyphForeground", "ComboBoxDropDownGlyphForegroundDisabled",
		"ComboBoxDropDownGlyphForegroundFocused", "ComboBoxDropDownGlyphForegroundFocusedPressed",
		"ComboBoxForeground", "ComboBoxForegroundDisabled", "ComboBoxForegroundFocused", "ComboBoxForegroundFocusedPressed",
		"ComboBoxItemBackground", "ComboBoxItemBackgroundDisabled", "ComboBoxItemBackgroundPointerOver", "ComboBoxItemBackgroundPressed",
		"ComboBoxItemBackgroundSelected", "ComboBoxItemBackgroundSelectedDisabled", "ComboBoxItemBackgroundSelectedPointerOver", "ComboBoxItemBackgroundSelectedPressed",
		"ComboBoxItemBorderBrushDisabled", "ComboBoxItemBorderBrushPointerOver", "ComboBoxItemBorderBrushPressed",
		"ComboBoxItemBorderBrushSelected", "ComboBoxItemBorderBrushSelectedDisabled", "ComboBoxItemBorderBrushSelectedPointerOver", "ComboBoxItemBorderBrushSelectedPressed",
		"ComboBoxItemForeground", "ComboBoxItemForegroundDisabled", "ComboBoxItemForegroundPointerOver", "ComboBoxItemForegroundPressed",
		"ComboBoxItemForegroundSelected", "ComboBoxItemForegroundSelectedDisabled", "ComboBoxItemForegroundSelectedPointerOver", "ComboBoxItemForegroundSelectedPressed",
		"ComboBoxPlaceHolderForeground", "ComboBoxPlaceHolderForegroundFocusedPressed",
		"DatePickerButtonBackground", "DatePickerButtonBackgroundDisabled", "DatePickerButtonBackgroundPointerOver", "DatePickerButtonBackgroundPressed",
		"DatePickerButtonBorderBrush", "DatePickerButtonBorderBrushDisabled", "DatePickerButtonBorderBrushPointerOver", "DatePickerButtonBorderBrushPressed",
		"DatePickerButtonForeground", "DatePickerButtonForegroundDisabled", "DatePickerButtonForegroundPointerOver", "DatePickerButtonForegroundPressed",
		"DatePickerFlyoutPresenterBackground", "DatePickerFlyoutPresenterBorderBrush", "DatePickerFlyoutPresenterHighlightFill", "DatePickerFlyoutPresenterSpacerFill",
		"DatePickerSpacerFill", "DatePickerSpacerFillDisabled",
		"ExpanderChevronBackground", "ExpanderChevronBackgroundDisabled", "ExpanderChevronBackgroundPointerOver", "ExpanderChevronBackgroundPressed",
		"ExpanderChevronBorderBrush", "ExpanderChevronBorderBrushDisabled", "ExpanderChevronBorderBrushPointerOver", "ExpanderChevronBorderBrushPressed",
		"ExpanderChevronForeground", "ExpanderChevronForegroundDisabled", "ExpanderChevronForegroundPointerOver", "ExpanderChevronForegroundPressed",
		"ExpanderContentBackground", "ExpanderContentBorderBrush",
		"ExpanderHeaderBackground", "ExpanderHeaderBackgroundDisabled", "ExpanderHeaderBackgroundPointerOver", "ExpanderHeaderBackgroundPressed",
		"ExpanderHeaderBorderBrush", "ExpanderHeaderBorderBrushDisabled", "ExpanderHeaderBorderBrushPointerOver", "ExpanderHeaderBorderBrushPressed",
		"ExpanderHeaderForeground", "ExpanderHeaderForegroundDisabled", "ExpanderHeaderForegroundPointerOver", "ExpanderHeaderForegroundPressed",
		"FlyoutBorderThemeBrush", "FlyoutPresenterBackground",
		"GroupBoxBackground", "GroupBoxBorderBrush", "GroupBoxHeaderForeground",
		"HyperlinkButtonBackground", "HyperlinkButtonBackgroundDisabled", "HyperlinkButtonBackgroundPointerOver", "HyperlinkButtonBackgroundPressed",
		"HyperlinkButtonBorderBrush", "HyperlinkButtonBorderBrushDisabled", "HyperlinkButtonBorderBrushPointerOver", "HyperlinkButtonBorderBrushPressed",
		"HyperlinkButtonForeground", "HyperlinkButtonForegroundDisabled", "HyperlinkButtonForegroundPointerOver", "HyperlinkButtonForegroundPressed",
		"HyperlinkButtonForegroundVisited", "HyperlinkButtonForegroundVisitedPointerOver", "HyperlinkButtonForegroundVisitedPressed",
		"MenuFlyoutItemBackground", "MenuFlyoutItemBackgroundDisabled", "MenuFlyoutItemBackgroundPointerOver", "MenuFlyoutItemBackgroundPressed",
		"MenuFlyoutItemForeground", "MenuFlyoutItemForegroundDisabled", "MenuFlyoutItemForegroundPointerOver", "MenuFlyoutItemForegroundPressed",
		"MenuFlyoutItemKeyboardAcceleratorTextForeground", "MenuFlyoutItemKeyboardAcceleratorTextForegroundDisabled",
		"MenuFlyoutItemKeyboardAcceleratorTextForegroundPointerOver", "MenuFlyoutItemKeyboardAcceleratorTextForegroundPressed",
		"MenuFlyoutPresenterBackground", "MenuFlyoutPresenterBorderBrush",
		"MenuFlyoutSubItemChevron", "MenuFlyoutSubItemChevronDisabled", "MenuFlyoutSubItemChevronPointerOver", "MenuFlyoutSubItemChevronPressed", "MenuFlyoutSubItemChevronSubMenuOpened",
		"RadioButtonBackground", "RadioButtonBackgroundDisabled", "RadioButtonBackgroundPointerOver", "RadioButtonBackgroundPressed",
		"RadioButtonBorderBrush", "RadioButtonBorderBrushDisabled", "RadioButtonBorderBrushPointerOver", "RadioButtonBorderBrushPressed",
		"RadioButtonForeground", "RadioButtonForegroundDisabled", "RadioButtonForegroundPointerOver", "RadioButtonForegroundPressed",
		"RadioButtonOuterEllipseCheckedFill", "RadioButtonOuterEllipseCheckedFillDisabled", "RadioButtonOuterEllipseCheckedFillPointerOver", "RadioButtonOuterEllipseCheckedFillPressed",
		"RadioButtonOuterEllipseCheckedStroke", "RadioButtonOuterEllipseCheckedStrokeDisabled", "RadioButtonOuterEllipseCheckedStrokePointerOver", "RadioButtonOuterEllipseCheckedStrokePressed",
		"RadioButtonOuterEllipseFill", "RadioButtonOuterEllipseFillDisabled", "RadioButtonOuterEllipseFillPointerOver", "RadioButtonOuterEllipseFillPressed",
		"RadioButtonOuterEllipseStroke", "RadioButtonOuterEllipseStrokeDisabled", "RadioButtonOuterEllipseStrokePointerOver", "RadioButtonOuterEllipseStrokePressed",
		"RefreshVisualizerBackground", "RefreshVisualizerForeground",
		"RepeatButtonBackground", "RepeatButtonBackgroundDisabled", "RepeatButtonBackgroundPointerOver", "RepeatButtonBackgroundPressed",
		"RepeatButtonBorderBrush", "RepeatButtonBorderBrushDisabled", "RepeatButtonBorderBrushPointerOver", "RepeatButtonBorderBrushPressed",
		"RepeatButtonForeground", "RepeatButtonForegroundDisabled", "RepeatButtonForegroundPointerOver", "RepeatButtonForegroundPressed",
		"ScrollBarBackground", "ScrollBarBackgroundPointerOver", "ScrollBarBorderBrush",
		"ScrollBarButtonArrowForeground", "ScrollBarButtonArrowForegroundDisabled", "ScrollBarButtonArrowForegroundPointerOver", "ScrollBarButtonArrowForegroundPressed",
		"ScrollBarButtonBackground", "ScrollBarButtonBackgroundPointerOver", "ScrollBarButtonBackgroundPressed",
		"ScrollBarButtonBorderBrush", "ScrollBarButtonBorderBrushDisabled", "ScrollBarButtonBorderBrushPointerOver", "ScrollBarButtonBorderBrushPressed",
		"ScrollBarForeground", "ScrollBarPanningThumbBackground", "ScrollBarPanningThumbBackgroundColor",
		"ScrollBarThumbBackgroundColor", "ScrollBarThumbFillDisabled", "ScrollBarThumbFillPointerOver", "ScrollBarThumbFillPressed",
		"ScrollBarTrackFill", "ScrollBarTrackFillPointerOver", "ScrollBarTrackStroke", "ScrollBarTrackStrokePointerOver",
		"ScrollViewerScrollBarsSeparatorBackground",
		"SliderContainerBackground", "SliderContainerBackgroundDisabled", "SliderContainerBackgroundPointerOver", "SliderContainerBackgroundPressed",
		"SliderInlineTickBarFill", "SliderThumbBackground", "SliderThumbBackgroundDisabled", "SliderThumbBackgroundPointerOver", "SliderThumbBackgroundPressed",
		"SliderTickBarFill", "SliderTickBarFillDisabled",
		"SliderTrackFill", "SliderTrackFillDisabled", "SliderTrackFillPointerOver", "SliderTrackFillPressed",
		"SliderTrackValueFill", "SliderTrackValueFillDisabled", "SliderTrackValueFillPointerOver", "SliderTrackValueFillPressed",
		"SplitButtonBackground", "SplitButtonBackgroundChecked", "SplitButtonBackgroundCheckedDisabled", "SplitButtonBackgroundCheckedPointerOver", "SplitButtonBackgroundCheckedPressed",
		"SplitButtonBackgroundDisabled", "SplitButtonBackgroundPointerOver", "SplitButtonBackgroundPressed",
		"SplitButtonBorderBrush", "SplitButtonBorderBrushChecked", "SplitButtonBorderBrushCheckedDisabled", "SplitButtonBorderBrushCheckedPointerOver", "SplitButtonBorderBrushCheckedPressed",
		"SplitButtonBorderBrushDisabled", "SplitButtonBorderBrushPointerOver", "SplitButtonBorderBrushPressed",
		"SplitButtonForeground", "SplitButtonForegroundChecked", "SplitButtonForegroundCheckedDisabled", "SplitButtonForegroundCheckedPointerOver", "SplitButtonForegroundCheckedPressed",
		"SplitButtonForegroundDisabled", "SplitButtonForegroundPointerOver", "SplitButtonForegroundPressed",
		"SplitViewLightDismissOverlayBackground",
		"TabControlBackground",
		"TabItemHeaderBackgroundDisabled", "TabItemHeaderBackgroundSelected", "TabItemHeaderBackgroundSelectedPointerOver", "TabItemHeaderBackgroundSelectedPressed",
		"TabItemHeaderBackgroundUnselected", "TabItemHeaderBackgroundUnselectedPointerOver", "TabItemHeaderBackgroundUnselectedPressed",
		"TabItemHeaderForegroundDisabled", "TabItemHeaderForegroundSelected", "TabItemHeaderForegroundSelectedPointerOver", "TabItemHeaderForegroundSelectedPressed",
		"TabItemHeaderForegroundUnselected", "TabItemHeaderForegroundUnselectedPointerOver", "TabItemHeaderForegroundUnselectedPressed",
		"TableViewColumnHeaderSeparatorBackground",
		"TableViewRowBackground", "TableViewRowBackgroundDisabled", "TableViewRowBackgroundPointerOver", "TableViewRowBackgroundPressed",
		"TableViewRowBackgroundSelected", "TableViewRowBackgroundSelectedPointerOver", "TableViewRowBackgroundSelectedPressed",
		"TableViewRowForegroundDisabled", "TableViewRowForegroundPointerOver", "TableViewRowForegroundPressed",
		"TableViewRowForegroundSelected", "TableViewRowForegroundSelectedPointerOver", "TableViewRowForegroundSelectedPressed",
		"TextControlBackground", "TextControlBackgroundDisabled", "TextControlBackgroundFocused", "TextControlBackgroundPointerOver",
		"TextControlBorderBrush", "TextControlBorderBrushDisabled", "TextControlBorderBrushFocused", "TextControlBorderBrushPointerOver",
		"TextControlButtonBackground", "TextControlButtonBackgroundPointerOver", "TextControlButtonBackgroundPressed",
		"TextControlButtonBorderBrush", "TextControlButtonBorderBrushPointerOver", "TextControlButtonBorderBrushPressed",
		"TextControlButtonForeground", "TextControlButtonForegroundPointerOver", "TextControlButtonForegroundPressed",
		"TextControlForeground", "TextControlForegroundDisabled", "TextControlForegroundFocused", "TextControlForegroundPointerOver",
		"TextControlPlaceholderForeground", "TextControlPlaceholderForegroundDisabled", "TextControlPlaceholderForegroundFocused", "TextControlPlaceholderForegroundPointerOver",
		"TextControlSelectionHighlightColor",
		"TimePickerButtonBackground", "TimePickerButtonBackgroundDisabled", "TimePickerButtonBackgroundPointerOver", "TimePickerButtonBackgroundPressed",
		"TimePickerButtonBorderBrush", "TimePickerButtonBorderBrushDisabled", "TimePickerButtonBorderBrushPointerOver", "TimePickerButtonBorderBrushPressed",
		"TimePickerButtonForeground", "TimePickerButtonForegroundDisabled", "TimePickerButtonForegroundPointerOver", "TimePickerButtonForegroundPressed",
		"TimePickerFlyoutPresenterBackground", "TimePickerFlyoutPresenterBorderBrush", "TimePickerFlyoutPresenterHighlightFill", "TimePickerFlyoutPresenterSpacerFill",
		"TimePickerSpacerFill", "TimePickerSpacerFillDisabled",
		"TitleBarBackgroundBrush",
		"ToggleButtonBackground", "ToggleButtonBackgroundChecked", "ToggleButtonBackgroundCheckedDisabled", "ToggleButtonBackgroundCheckedPointerOver", "ToggleButtonBackgroundCheckedPressed",
		"ToggleButtonBackgroundDisabled", "ToggleButtonBackgroundIndeterminate", "ToggleButtonBackgroundIndeterminateDisabled", "ToggleButtonBackgroundIndeterminatePointerOver", "ToggleButtonBackgroundIndeterminatePressed",
		"ToggleButtonBackgroundPointerOver", "ToggleButtonBackgroundPressed",
		"ToggleButtonBorderBrush", "ToggleButtonBorderBrushChecked", "ToggleButtonBorderBrushCheckedDisabled", "ToggleButtonBorderBrushCheckedPointerOver", "ToggleButtonBorderBrushCheckedPressed",
		"ToggleButtonBorderBrushDisabled", "ToggleButtonBorderBrushIndeterminate", "ToggleButtonBorderBrushIndeterminateDisabled", "ToggleButtonBorderBrushIndeterminatePointerOver", "ToggleButtonBorderBrushIndeterminatePressed",
		"ToggleButtonBorderBrushPointerOver", "ToggleButtonBorderBrushPressed",
		"ToggleButtonForeground", "ToggleButtonForegroundChecked", "ToggleButtonForegroundCheckedDisabled", "ToggleButtonForegroundCheckedPointerOver", "ToggleButtonForegroundCheckedPressed",
		"ToggleButtonForegroundDisabled", "ToggleButtonForegroundIndeterminate", "ToggleButtonForegroundIndeterminateDisabled", "ToggleButtonForegroundIndeterminatePointerOver", "ToggleButtonForegroundIndeterminatePressed",
		"ToggleButtonForegroundPointerOver", "ToggleButtonForegroundPressed",
		"ToggleSwitchContainerBackground", "ToggleSwitchContainerBackgroundPointerOver", "ToggleSwitchContainerBackgroundPressed",
		"ToggleSwitchContentForeground",
		"ToggleSwitchFillOff", "ToggleSwitchFillOffPointerOver", "ToggleSwitchFillOffPressed",
		"ToggleSwitchFillOn", "ToggleSwitchFillOnDisabled", "ToggleSwitchFillOnPointerOver", "ToggleSwitchFillOnPressed",
		"ToggleSwitchHeaderForegroundDisabled",
		"ToggleSwitchKnobFillOff", "ToggleSwitchKnobFillOffDisabled", "ToggleSwitchKnobFillOffPointerOver", "ToggleSwitchKnobFillOffPressed",
		"ToggleSwitchKnobFillOn", "ToggleSwitchKnobFillOnDisabled", "ToggleSwitchKnobFillOnPointerOver", "ToggleSwitchKnobFillOnPressed",
		"ToggleSwitchStrokeOff", "ToggleSwitchStrokeOffDisabled", "ToggleSwitchStrokeOffPointerOver", "ToggleSwitchStrokeOffPressed",
		"ToggleSwitchStrokeOn", "ToggleSwitchStrokeOnDisabled", "ToggleSwitchStrokeOnPointerOver", "ToggleSwitchStrokeOnPressed",
		"ToolTipBackground", "ToolTipBorderBrush", "ToolTipForeground",
		"TreeViewItemBackground", "TreeViewItemBackgroundDisabled", "TreeViewItemBackgroundPointerOver", "TreeViewItemBackgroundPressed",
		"TreeViewItemBackgroundSelected", "TreeViewItemBackgroundSelectedDisabled", "TreeViewItemBackgroundSelectedPointerOver", "TreeViewItemBackgroundSelectedPressed",
		"TreeViewItemBorderBrush", "TreeViewItemBorderBrushDisabled", "TreeViewItemBorderBrushPointerOver", "TreeViewItemBorderBrushPressed",
		"TreeViewItemBorderBrushSelected", "TreeViewItemBorderBrushSelectedDisabled", "TreeViewItemBorderBrushSelectedPointerOver", "TreeViewItemBorderBrushSelectedPressed",
		"TreeViewItemForeground", "TreeViewItemForegroundDisabled", "TreeViewItemForegroundPointerOver", "TreeViewItemForegroundPressed",
		"TreeViewItemForegroundSelected", "TreeViewItemForegroundSelectedDisabled", "TreeViewItemForegroundSelectedPointerOver", "TreeViewItemForegroundSelectedPressed",
	];
}
