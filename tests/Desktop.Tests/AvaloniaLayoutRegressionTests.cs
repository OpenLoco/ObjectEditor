using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Headless.NUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Dat.Types.Plugin;
using Dat.Types.Scores;
using Definitions.ObjectModels.Objects.Sound;
using Gui;
using Gui.Models;
using Gui.ViewModels;
using Gui.Views;
using Microsoft.Extensions.Logging.Abstractions;
using NUnit.Framework;
using ReactiveUI;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reactive;

namespace Tests;

/// <summary>
/// Headless layout regression tests for overlapping toolbars/content and fixed-width overflow.
/// </summary>
[TestFixture]
public class AvaloniaLayoutRegressionTests
{
	const double Tolerance = 0.5;

	sealed class TestAudioFileViewModel : IFileViewModel
	{
		public ReactiveCommand<Unit, Unit> ReloadCommand { get; init; } = ReactiveCommand.Create(() => { });
		public ReactiveCommand<Unit, Unit> SaveCommand { get; init; } = ReactiveCommand.Create(() => { });
		public ReactiveCommand<Unit, Unit> SaveAsCommand { get; init; } = ReactiveCommand.Create(() => { });
		public ReactiveCommand<Unit, Unit> DeleteLocalFileCommand { get; init; } = ReactiveCommand.Create(() => { });

		public event EventHandler<IFileViewModel>? DocumentRetargeted
		{
			add { }
			remove { }
		}

		public bool SaveIsVisible { get; set; } = true;
		public bool SaveAsIsVisible { get; set; } = true;
		public FileSystemItem CurrentFile { get; set; } = new("sounds", @"C:\locomotion\sounds.dat", null, null, null, FileLocation.Local);
		public bool IsLocalMode => CurrentFile.FileLocation == FileLocation.Local;
		public string ReloadText => "Reload";
		public string SaveText => "Save";
		public string SaveAsText => "Save As";
		public string DeleteLocalFileText => "Delete File";
		public string ReloadIcon => "DatabaseRefresh";
		public string SaveIcon => "ContentSave";
		public string SaveAsIcon => "ContentSavePlus";
		public string DeleteLocalFileIcon => "DeleteForever";

		public List<AudioViewModel> AudioViewModels { get; } = [];
	}

	sealed class TestAudioFileTemplate : IDataTemplate
	{
		public Control? Build(object? param)
			=> param is TestAudioFileViewModel vm ? new AudioListView { DataContext = vm.AudioViewModels } : null;

		public bool Match(object? data)
			=> data is TestAudioFileViewModel;
	}

	static AudioViewModel CreateAudio(string name)
	{
		var format = new SoundEffectWaveFormat
		{
			WaveFormatTag = 1,
			Channels = 1,
			SampleRate = 22050,
			AverageBytesPerSecond = 44100,
			BlockAlign = 2,
			BitsPerSample = 16,
			ExtraSize = 0,
		};
		return new AudioViewModel(NullLogger.Instance, name, format, new byte[44100]);
	}

	static Window ShowInWindow(Control content, double width, double height = 700, Action<Window>? configure = null)
	{
		var window = new Window { Content = content, Width = width, Height = height };
		configure?.Invoke(window);
		window.Show();
		window.UpdateLayout();
		Dispatcher.UIThread.RunJobs();
		return window;
	}

	static bool Overlaps(Rect a, Rect b)
		=> a.Left < b.Right - Tolerance
		&& b.Left < a.Right - Tolerance
		&& a.Top < b.Bottom - Tolerance
		&& b.Top < a.Bottom - Tolerance;

	static Rect BoundsIn(Visual visual, Visual ancestor)
	{
		var origin = visual.TranslatePoint(new Point(0, 0), ancestor);
		Assert.That(origin, Is.Not.Null, "Visual is not in the same visual tree");
		return new Rect(origin!.Value, visual.Bounds.Size);
	}

	static void AssertInside(Rect inner, Rect outer, string context)
	{
		Assert.That(inner.Width, Is.GreaterThan(Tolerance), $"{context}: expected non-zero width");
		Assert.That(inner.Height, Is.GreaterThan(Tolerance), $"{context}: expected non-zero height");
		Assert.That(inner.Left, Is.GreaterThanOrEqualTo(outer.Left - Tolerance), $"{context}: left overflow");
		Assert.That(inner.Top, Is.GreaterThanOrEqualTo(outer.Top - Tolerance), $"{context}: top overflow");
		Assert.That(inner.Right, Is.LessThanOrEqualTo(outer.Right + Tolerance), $"{context}: right overflow");
		Assert.That(inner.Bottom, Is.LessThanOrEqualTo(outer.Bottom + Tolerance), $"{context}: bottom overflow");
	}

	static void AssertDisjoint(Rect a, Rect b, string context)
		=> Assert.That(Overlaps(a, b), Is.False, $"{context}: computed bounds {a} and {b} overlap");

	static List<(string Label, Rect Bounds)> VisibleButtons(Visual root, Visual coordinateRoot)
		=> root.GetVisualDescendants()
			.OfType<Button>()
			.Where(b => b.IsVisible && b.Bounds.Width > Tolerance && b.Bounds.Height > Tolerance)
			.Select(b => (ButtonLabel(b), BoundsIn(b, coordinateRoot)))
			.ToList();

	static string ButtonLabel(Button button)
	{
		if (button.Content is string text)
		{
			return text;
		}

		return string.Join(" ", button.GetVisualDescendants()
			.OfType<TextBlock>()
			.Select(t => t.Text)
			.Where(t => !string.IsNullOrWhiteSpace(t)));
	}

	static void AssertButtonsInsideAndDisjoint(List<(string Label, Rect Bounds)> buttons, Rect outer, string context)
	{
		foreach (var button in buttons)
		{
			AssertInside(button.Bounds, outer, $"{context} button '{button.Label}'");
		}

		for (var i = 0; i < buttons.Count; i++)
		{
			for (var j = i + 1; j < buttons.Count; j++)
			{
				AssertDisjoint(buttons[i].Bounds, buttons[j].Bounds, $"{context} buttons '{buttons[i].Label}' and '{buttons[j].Label}'");
			}
		}
	}

	static void AssertAudioPanelLayout(AudioView panel, string expectedName, double width)
	{
		var panelRect = new Rect(panel.Bounds.Size);
		var header = panel.GetVisualDescendants().OfType<Grid>().SingleOrDefault(g => g.Name == "HeaderPanel");
		Assert.That(header, Is.Not.Null, $"width {width}: missing audio header");
		var headerRect = BoundsIn(header!, panel);
		AssertInside(headerRect, panelRect, $"width {width} audio header '{expectedName}'");

		var headerTexts = header!.GetVisualDescendants()
			.OfType<TextBlock>()
			.Where(t => t.IsVisible && !string.IsNullOrWhiteSpace(t.Text))
			.ToList();
		Assert.That(headerTexts, Has.Count.EqualTo(2), $"width {width}: unexpected header text count for '{expectedName}'");
		Assert.That(headerTexts[0].Text, Is.EqualTo(expectedName), $"width {width}: unexpected sound name");
		Assert.That(headerTexts[1].Text, Does.StartWith("Duration: "), $"width {width}: missing duration");

		var nameRect = BoundsIn(headerTexts[0], panel);
		var durationRect = BoundsIn(headerTexts[1], panel);
		AssertInside(nameRect, panelRect, $"width {width} audio name '{expectedName}'");
		AssertInside(durationRect, panelRect, $"width {width} audio duration '{expectedName}'");
		AssertDisjoint(nameRect, durationRect, $"width {width} audio header texts '{expectedName}'");

		var actions = panel.GetVisualDescendants().OfType<WrapPanel>().SingleOrDefault(w => w.Name == "ActionsPanel");
		if (OperatingSystem.IsWindows())
		{
			Assert.That(actions, Is.Not.Null, $"width {width}: missing audio actions for '{expectedName}'");
			Assert.That(actions!.IsVisible, Is.True, $"width {width}: audio actions should be visible for '{expectedName}'");
			var actionsRect = BoundsIn(actions, panel);
			AssertInside(actionsRect, panelRect, $"width {width} audio actions '{expectedName}'");
			AssertDisjoint(headerRect, actionsRect, $"width {width} audio header/actions '{expectedName}'");
			Assert.That(actionsRect.Top, Is.GreaterThanOrEqualTo(headerRect.Bottom - Tolerance), $"width {width}: audio actions must start below header for '{expectedName}'");

			var buttons = VisibleButtons(actions, panel);
			Assert.That(buttons.Select(b => b.Label), Is.EqualTo(new[] { "Play", "Pause", "Stop", "Import", "Export" }), $"width {width}: unexpected audio buttons for '{expectedName}'");
			AssertButtonsInsideAndDisjoint(buttons, panelRect, $"width {width} audio '{expectedName}'");
			foreach (var button in buttons)
			{
				AssertDisjoint(button.Bounds, headerRect, $"width {width} audio button '{button.Label}' vs header '{expectedName}'");
			}
		}
		else
		{
			Assert.That(actions, Is.Null, $"width {width}: actions should not render on non-Windows platforms");
		}
	}

	[AvaloniaTest]
	public void AudioListView_TwoPanels_RenderWithoutOverlap_AtMultipleWidths()
	{
		foreach (var width in new[] { 1000d, 560d, 320d })
		{
			using var first = CreateAudio("ClickPress");
			using var second = CreateAudio("Income");
			var view = new AudioListView { DataContext = new[] { first, second } };
			var window = ShowInWindow(view, width, 700);
			try
			{
				var panels = view.GetVisualDescendants().OfType<AudioView>().ToList();
				Assert.That(panels, Has.Count.EqualTo(2), $"width {width}: expected two stacked audio panels");

				var firstRect = BoundsIn(panels[0], view);
				var secondRect = BoundsIn(panels[1], view);
				AssertInside(firstRect, new Rect(view.Bounds.Size), $"width {width} first audio panel");
				AssertInside(secondRect, new Rect(view.Bounds.Size), $"width {width} second audio panel");
				AssertDisjoint(firstRect, secondRect, $"width {width} stacked audio panels");
				Assert.That(secondRect.Top, Is.GreaterThanOrEqualTo(firstRect.Bottom - Tolerance), $"width {width}: audio panels should stack vertically");

				AssertAudioPanelLayout(panels[0], "ClickPress", width);
				AssertAudioPanelLayout(panels[1], "Income", width);
			}
			finally
			{
				window.Close();
			}
		}
	}

	[AvaloniaTest]
	public void FileViewHost_WithAudioContent_ToolbarDoesNotOverlapContent()
	{
		foreach (var width in new[] { 1200d, 640d, 320d })
		{
			using var first = CreateAudio("ClickPress");
			using var second = CreateAudio("Income");
			var fileVm = new TestAudioFileViewModel();
			fileVm.AudioViewModels.AddRange([first, second]);
			var host = new FileViewHost { DataContext = fileVm };
			var window = ShowInWindow(host, width, 800, w => w.DataTemplates.Add(new TestAudioFileTemplate()));
			try
			{
				var hostRect = new Rect(host.Bounds.Size);
				var actionBar = host.FindControl<Border>("ActionBar");
				var contentHost = host.FindControl<ContentControl>("ContentHost");
				Assert.That(actionBar, Is.Not.Null, "missing file action bar");
				Assert.That(contentHost, Is.Not.Null, "missing file content host");

				var actionBarRect = BoundsIn(actionBar!, host);
				var contentHostRect = BoundsIn(contentHost!, host);
				AssertInside(actionBarRect, hostRect, $"width {width} file action bar");
				AssertInside(contentHostRect, hostRect, $"width {width} file content host");
				AssertDisjoint(actionBarRect, contentHostRect, $"width {width} file action bar vs content host");
				Assert.That(contentHostRect.Top, Is.GreaterThanOrEqualTo(actionBarRect.Bottom - Tolerance), $"width {width}: file content must start below the action bar");

				var actionButtons = VisibleButtons(actionBar, host);
				Assert.That(actionButtons.Select(b => b.Label), Is.EquivalentTo(new[] { "Reload", "Save", "Save As", "Delete File" }), $"width {width}: unexpected file action buttons");
				AssertButtonsInsideAndDisjoint(actionButtons, hostRect, $"width {width} file actions");

				var audioPanels = host.GetVisualDescendants().OfType<AudioView>().ToList();
				Assert.That(audioPanels, Has.Count.EqualTo(2), $"width {width}: expected two audio panels in file content");
				foreach (var panel in audioPanels)
				{
					var panelRect = BoundsIn(panel, host);
					AssertInside(panelRect, contentHostRect, $"width {width} audio panel in content");
					foreach (var action in actionButtons)
					{
						AssertDisjoint(action.Bounds, panelRect, $"width {width} file action '{action.Label}' vs audio panel");
					}
				}

				AssertAudioPanelLayout(audioPanels[0], "ClickPress", width);
				AssertAudioPanelLayout(audioPanels[1], "Income", width);

				if (width <= 320)
				{
					Assert.That(actionButtons.Select(b => Math.Round(b.Bounds.Top, 1)).Distinct().Count(), Is.GreaterThan(1), "narrow widths should wrap file action buttons");
				}
			}
			finally
			{
				window.Close();
			}
		}
	}

	[AvaloniaTest]
	public void FolderTreeView_LocalMode_TreeFillsAreaBelowToolbar()
	{
		using var vm = new DesignerFolderTreeViewModel();
		foreach (var width in new[] { 448d, 320d })
		{
			var view = new FolderTreeView { DataContext = vm };
			var window = ShowInWindow(view, width, 700);
			try
			{
				var tree = view.GetVisualDescendants().OfType<Control>().Single(c => c.GetType().Name == "TreeDataGrid");
				Assert.That(tree.IsVisible, Is.True, $"width {width}: local mode tree should be visible");
				var treeRect = BoundsIn(tree, view);
				Assert.That(treeRect.Width, Is.GreaterThan(width - 40), $"width {width}: tree should fill the folder panel width");
				Assert.That(treeRect.Height, Is.GreaterThan(250), $"width {width}: tree should fill the available height");
				AssertInside(treeRect, new Rect(view.Bounds.Size), $"width {width} folder tree");
			}
			finally
			{
				window.Close();
			}
		}
	}

	[AvaloniaTest]
	public void FolderTreeView_OnlineBrowseResults_FillAreaBelowToolbar()
	{
		using var vm = new DesignerOnlineBrowseResultsViewModel();
		var view = new FolderTreeView { DataContext = vm };
		var window = ShowInWindow(view, 500, 700);
		try
		{
			var results = view.GetVisualDescendants().OfType<OnlineBrowseResultsView>().Single();
			Assert.That(results.IsVisible, Is.True);
			var resultsRect = BoundsIn(results, view);
			Assert.That(resultsRect.Width, Is.GreaterThan(450), "online browse results should fill the folder panel width");
			Assert.That(resultsRect.Height, Is.GreaterThan(250), "online browse results should fill the available height");
			AssertInside(resultsRect, new Rect(view.Bounds.Size), "online browse results");
			Assert.That(view.GetVisualDescendants().OfType<Control>().Single(c => c.GetType().Name == "TreeDataGrid").IsVisible, Is.False, "tree should be hidden while showing online browse results");
		}
		finally
		{
			window.Close();
		}
	}

	[AvaloniaTest]
	public void RequiredObjectsView_NarrowWidth_ToolbarButtonsWrapWithoutOverflow()
	{
		using var vm = new RequiredObjectsListViewModel();
		var view = new RequiredObjectsView { DataContext = vm };
		var window = ShowInWindow(view, 420, 500);
		try
		{
			var viewRect = new Rect(view.Bounds.Size);
			var toolbar = view.GetVisualDescendants().OfType<Border>().Single(b => b.Classes.Contains("toolbar"));
			var toolbarRect = BoundsIn(toolbar, view);
			var buttons = VisibleButtons(toolbar, view);
			Assert.That(buttons, Has.Count.EqualTo(6));
			AssertButtonsInsideAndDisjoint(buttons, viewRect, "required objects toolbar");
			AssertInside(toolbarRect, viewRect, "required objects toolbar");

			var dataGrid = view.GetVisualDescendants().OfType<DataGrid>().Single();
			var dataGridRect = BoundsIn(dataGrid, view);
			Assert.That(dataGridRect.Top, Is.GreaterThanOrEqualTo(toolbarRect.Bottom - Tolerance), "required objects table must start below the toolbar");
			AssertDisjoint(toolbarRect, dataGridRect, "required objects toolbar vs table");
		}
		finally
		{
			window.Close();
		}
	}

	[AvaloniaTest]
	public void ColourThemeEditorView_NarrowWidth_HeaderControlsWrapWithoutOverflow()
	{
		var settings = new ColourThemeSettings();
		settings.Normalize();
		ThemeManager.ApplySavedThemes(settings);

		var vm = new ColourThemeEditorViewModel(settings);
		foreach (var width in new[] { 520d, 360d })
		{
			var view = new ColourThemeEditorView { DataContext = vm };
			var window = ShowInWindow(view, width, 700);
			try
			{
				var viewRect = new Rect(view.Bounds.Size);
				var headerCard = view.FindControl<Border>("HeaderCard");
				var entries = view.FindControl<ScrollViewer>("EntriesScrollViewer");
				Assert.That(headerCard, Is.Not.Null);
				Assert.That(entries, Is.Not.Null);
				var headerRect = BoundsIn(headerCard!, view);
				var entriesRect = BoundsIn(entries!, view);
				AssertInside(headerRect, viewRect, $"width {width} colour header");
				AssertInside(entriesRect, viewRect, $"width {width} colour entries");
				AssertDisjoint(headerRect, entriesRect, $"width {width} colour header vs entries");
				Assert.That(entriesRect.Top, Is.GreaterThanOrEqualTo(headerRect.Bottom - Tolerance), $"width {width}: colour entries must start below header");

				var controls = headerCard!.GetVisualDescendants()
					.OfType<Control>()
					.Where(c => c.IsVisible && (c.GetType() == typeof(Button) || c.GetType() == typeof(ComboBox)))
					.Select(c => (Label: c.GetType().Name, Bounds: BoundsIn(c, view)))
					.ToList();
				Assert.That(controls.Count, Is.GreaterThanOrEqualTo(7), $"width {width}: expected header actions");
				foreach (var control in controls)
				{
					AssertInside(control.Bounds, headerRect, $"width {width} colour header {control.Label}");
				}

				for (var i = 0; i < controls.Count; i++)
				{
					for (var j = i + 1; j < controls.Count; j++)
					{
						AssertDisjoint(controls[i].Bounds, controls[j].Bounds, $"width {width} colour header controls {i} and {j}");
					}
				}
			}
			finally
			{
				window.Close();
			}
		}
	}

	[AvaloniaTest]
	public void InflatableCurrencyView_NarrowWidth_InputsWrapInsideView()
	{
		var view = new InflatableCurrencyView { DataContext = new InflatableCurrencyViewModel() };
		var window = ShowInWindow(view, 320, 420);
		try
		{
			var viewRect = new Rect(view.Bounds.Size);
			var numericInputs = view.GetVisualDescendants().OfType<NumericUpDown>().Where(n => n.IsVisible).ToList();
			var textBoxes = view.GetVisualDescendants()
				.OfType<TextBox>()
				.Where(tb => tb.IsVisible && !tb.GetVisualAncestors().OfType<NumericUpDown>().Any())
				.ToList();
			Assert.That(numericInputs, Has.Count.EqualTo(3));
			Assert.That(textBoxes, Has.Count.EqualTo(2));

			var inputs = numericInputs.Cast<Control>().Concat(textBoxes)
				.Select(c => (Label: c.GetType().Name, Bounds: BoundsIn(c, view)))
				.ToList();
			foreach (var input in inputs)
			{
				AssertInside(input.Bounds, viewRect, $"inflatable input {input.Label}");
			}

			for (var i = 0; i < inputs.Count; i++)
			{
				for (var j = i + 1; j < inputs.Count; j++)
				{
					AssertDisjoint(inputs[i].Bounds, inputs[j].Bounds, $"inflatable inputs {i} and {j}");
				}
			}
		}
		finally
		{
			window.Close();
		}
	}

	static Plugin2DatFile EmbeddedPlugin2Dat(int entryCount)
	{
		var file = new PluginDatFile
		{
			Header = PluginDatHeader.Create((uint)entryCount, totalFileSize: 12345, dateHash: 0xAC45F7FE),
		};
		for (var i = 0; i < entryCount; i++)
		{
			file.Entries.Add(new PluginDatEntry
			{
				Header = new OpenLocoObjectHeader { Flags = 23u | (2u << 6), Name = $"OBJ{i}", Checksum = 0x100 + (uint)i },
				Filename = $"OBJ{i}.DAT",
				DisplayName = $"Object {i + 1}",
				DecodedFileSize = 0x200,
				NumImages = 2,
			});
		}
		return Plugin2DatFile.Read(file.Write());
	}

	[AvaloniaTest]
	public void Plugin2DatView_Index_ContentFillsBelowSummaryToolbars()
	{
		var fileItem = new FileSystemItem("plugin2", @"C:\locomotion\plugin2.dat", null, null, null, FileLocation.Local);
		using var vm = new Plugin2DatViewModel(fileItem, null!, EmbeddedPlugin2Dat(3));
		var view = new Plugin2DatView { DataContext = vm };
		var window = ShowInWindow(view, 900, 600);
		try
		{
			var viewRect = new Rect(view.Bounds.Size);
			var list = view.GetVisualDescendants().OfType<ListBox>().First();
			Assert.That(list.IsVisible, Is.True);
			var listRect = BoundsIn(list, view);
			AssertInside(listRect, viewRect, "plugin2 index list");
			Assert.That(listRect.Width, Is.GreaterThan(300), "plugin2 index list should keep its column width");
			Assert.That(listRect.Height, Is.GreaterThan(300), "plugin2 index list should fill the available height");
		}
		finally
		{
			window.Close();
		}
	}
}
