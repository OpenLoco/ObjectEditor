using Dat.FileParsing;
using Dat.Types.Tutorial;
using Gui.Models;
using Microsoft.Extensions.Logging;
using ReactiveUI;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Reactive;
using System.Threading.Tasks;

namespace Gui.ViewModels.Loco.Tutorial;

public class TutorialViewModel : BaseFileViewModel<DummyModel>
{
	public const int FramePageSize = 25;
	public const int FrameMaxItems = 100;

	TutorialFile? _parsedFile;
	string _errorMessage = "";
	int _nextFrameIndex;
	int _frameLimit;

	public TutorialViewModel(FileSystemItem currentFile, ObjectEditorContext editorContext)
		: base(currentFile, editorContext)
	{
		SaveIsVisible = false;
		SaveAsIsVisible = false;
		LoadMoreFramesCommand = ReactiveCommand.Create(LoadNextFramePage);
		Load();
	}

	public TutorialFile? ParsedFile => _parsedFile;
	public ObservableCollection<TutorialStatViewModel> Stats { get; } = [];
	public ObservableCollection<TutorialDiagnosticViewModel> Diagnostics { get; } = [];
	public ObservableCollection<TutorialFrameViewModel> Frames { get; } = [];
	public ReactiveCommand<Unit, Unit> LoadMoreFramesCommand { get; }

	public string Title => _parsedFile?.TutorialNumber is int number ? $"Tutorial {number}" : "Tutorial File";
	public string Summary => BuildSummary();
	public bool HasLoadError => _errorMessage.Length > 0;
	public string ErrorMessage => _errorMessage;
	public bool HasDiagnostics => Diagnostics.Count > 0;
	public bool ShowEmptyState => !HasLoadError && _parsedFile is not null && !_parsedFile.HasFrames;
	public string EmptyTitle => _parsedFile?.HasErrors == true ? "No complete frames" : "No tutorial frames";
	public string EmptyMessage => _parsedFile?.HasErrors == true
		? "No complete tutorial frames could be decoded. See the diagnostics above for details."
		: "This tutorial file does not contain any recorded input frames.";
	public bool ShowTimeline => !HasLoadError && _parsedFile?.HasFrames == true;
	public bool HasMoreFrames => _parsedFile is not null && _nextFrameIndex < _frameLimit;
	public string LoadedFramesStatus => BuildLoadedFramesStatus();

	public override void Load()
	{
		var fileName = CurrentFile?.FileName;
		if (EditorContext is not null)
		{
			Logger.LogInformation("Loading tutorial from {FileName}", fileName);
		}

		_parsedFile = null;
		_errorMessage = "";
		_nextFrameIndex = 0;
		_frameLimit = 0;
		Stats.Clear();
		Diagnostics.Clear();
		Frames.Clear();

		if (string.IsNullOrWhiteSpace(fileName))
		{
			_errorMessage = "No file name is available for this tutorial file.";
			if (EditorContext is not null)
			{
				Logger.LogError("Tutorial file name was null");
			}

			RaiseStateChanged();
			return;
		}

		try
		{
			_parsedFile = TutorialFileParser.ParseFile(fileName);
		}
		catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
		{
			_errorMessage = ex.Message;
			if (EditorContext is not null)
			{
				Logger.LogError(ex, "Failed to load tutorial from {FileName}", fileName);
			}

			RaiseStateChanged();
			return;
		}

		BuildFileState(_parsedFile);
		RaiseStateChanged();
	}

	public override void Save()
	{
		if (EditorContext is not null)
		{
			Logger.LogWarning("Save is not currently implemented");
		}
	}

	public override Task<string?> SaveAsAsync(SaveParameters saveParameters)
	{
		if (EditorContext is not null)
		{
			Logger.LogWarning("SaveAs is not currently implemented");
		}

		return Task.FromResult<string?>(null);
	}

	void BuildFileState(TutorialFile file)
	{
		_frameLimit = Math.Min(file.FrameCount, FrameMaxItems);

		Stats.Add(new("Tutorial", file.TutorialNumber?.ToString(CultureInfo.InvariantCulture) ?? "Unknown"));
		Stats.Add(new("Start string", file.StartStringId?.ToString(CultureInfo.InvariantCulture) ?? "Unknown"));
		Stats.Add(new("Frames", TutorialFormat.Number(file.FrameCount)));
		Stats.Add(new("Words", TutorialFormat.Number(file.RawWordCount)));
		Stats.Add(new("Bytes", TutorialFormat.Number(file.RawByteLength)));
		Stats.Add(new("Tooltips", TutorialFormat.Number(file.TooltipCount)));
		Stats.Add(new("Mouse events", TutorialFormat.Number(file.MouseEventCount)));
		Stats.Add(new("Diagnostics", TutorialFormat.Number(file.Diagnostics.Count)));
		if (file.HasUnparsedWords)
		{
			Stats.Add(new("Unparsed words", TutorialFormat.Number(file.UnparsedWordCount)));
		}

		foreach (var diagnostic in file.Diagnostics)
		{
			Diagnostics.Add(new TutorialDiagnosticViewModel(diagnostic));
		}

		LoadNextFramePage();
	}

	void LoadNextFramePage()
	{
		if (_parsedFile is null)
		{
			return;
		}

		var target = Math.Min(_nextFrameIndex + FramePageSize, _frameLimit);
		while (_nextFrameIndex < target)
		{
			Frames.Add(new TutorialFrameViewModel(_parsedFile.Frames[_nextFrameIndex]));
			_nextFrameIndex++;
		}

		this.RaisePropertyChanged(nameof(HasMoreFrames));
		this.RaisePropertyChanged(nameof(LoadedFramesStatus));
	}

	string BuildSummary()
	{
		if (HasLoadError)
		{
			return "Could not parse this tutorial file.";
		}

		if (_parsedFile is null)
		{
			return "No tutorial data is loaded.";
		}

		var file = _parsedFile;
		var parts = new List<string>();
		if (!string.IsNullOrWhiteSpace(file.FileName))
		{
			parts.Add(file.FileName);
		}

		parts.Add(TutorialFormat.Count(file.FrameCount, "frame"));
		parts.Add($"{TutorialFormat.Number(file.RawWordCount)} words ({TutorialFormat.Number(file.RawByteLength)} bytes)");
		parts.Add(TutorialFormat.Count(file.TooltipCount, "tooltip"));
		parts.Add(TutorialFormat.Count(file.MouseEventCount, "mouse event"));
		if (file.HasDiagnostics)
		{
			parts.Add(TutorialFormat.Count(file.Diagnostics.Count, "diagnostic"));
		}

		if (file.HasUnparsedWords)
		{
			parts.Add($"{TutorialFormat.Number(file.UnparsedWordCount)} unparsed words");
		}

		return string.Join(" \u00b7 ", parts);
	}

	string BuildLoadedFramesStatus()
	{
		if (_parsedFile is null)
		{
			return "";
		}

		var total = _parsedFile.FrameCount;
		if (total == 0)
		{
			return "No frames";
		}

		if (_nextFrameIndex >= total)
		{
			return $"Showing all {TutorialFormat.Count(total, "frame")}";
		}

		if (_nextFrameIndex >= _frameLimit)
		{
			return $"Showing {TutorialFormat.Number(_nextFrameIndex)} of {TutorialFormat.Number(total)} frames (viewer limit)";
		}

		return $"Showing {TutorialFormat.Number(_nextFrameIndex)} of {TutorialFormat.Number(total)} frames";
	}

	void RaiseStateChanged()
	{
		this.RaisePropertyChanged(nameof(ParsedFile));
		this.RaisePropertyChanged(nameof(Title));
		this.RaisePropertyChanged(nameof(Summary));
		this.RaisePropertyChanged(nameof(HasLoadError));
		this.RaisePropertyChanged(nameof(ErrorMessage));
		this.RaisePropertyChanged(nameof(HasDiagnostics));
		this.RaisePropertyChanged(nameof(ShowEmptyState));
		this.RaisePropertyChanged(nameof(EmptyTitle));
		this.RaisePropertyChanged(nameof(EmptyMessage));
		this.RaisePropertyChanged(nameof(ShowTimeline));
		this.RaisePropertyChanged(nameof(HasMoreFrames));
		this.RaisePropertyChanged(nameof(LoadedFramesStatus));
	}
}
