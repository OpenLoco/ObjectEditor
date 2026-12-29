using System;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Reactive;
using System.Text;
using Dat.Types;
using ReactiveUI;

namespace Gui.ViewModels.Loco.SCV5;

public abstract class GameStateItemViewModel : ReactiveObject
{
}

public sealed class GameStateFieldViewModel(string label, string value)
{
	public string Label { get; } = label;
	public string Value { get; } = value;
}

public sealed class GameStateScalarEntryViewModel(int index, string value) : GameStateItemViewModel
{
	public string Index { get; } = $"[{index}]";
	public string Value { get; } = value;
}

public sealed class GameStateBlobEntryViewModel : GameStateItemViewModel
{
	public const int PreviewByteCount = 12;
	public const int MaxDumpBytes = 512;
	const int BytesPerLine = 16;

	readonly byte[]? _bytes;
	bool _isExpanded;
	bool _dumpLoaded;
	string _loadedNotice = "";

	public GameStateBlobEntryViewModel(string title, byte[]? bytes)
	{
		Title = title;
		_bytes = bytes;
		LengthText = $"{GameStateFormat.Number(bytes?.Length ?? 0)} bytes";
		Preview = GameStateFormat.HexPreview(bytes, PreviewByteCount);
	}

	public string Title { get; }
	public string LengthText { get; }
	public string Preview { get; }
	public ObservableCollection<string> HexLines { get; } = [];

	public bool IsExpanded
	{
		get => _isExpanded;
		set
		{
			var changed = _isExpanded != value;
			_ = this.RaiseAndSetIfChanged(ref _isExpanded, value);
			if (changed && value)
				EnsureDumpLoaded();
		}
	}

	public string LoadedNotice
	{
		get => _loadedNotice;
		private set
		{
			if (_loadedNotice == value)
				return;

			_ = this.RaiseAndSetIfChanged(ref _loadedNotice, value);
			this.RaisePropertyChanged(nameof(HasNotice));
		}
	}

	public bool HasNotice => _loadedNotice.Length > 0;

	public bool IsDumpLoaded
	{
		get => _dumpLoaded;
		private set => this.RaiseAndSetIfChanged(ref _dumpLoaded, value);
	}

	void EnsureDumpLoaded()
	{
		if (_dumpLoaded)
			return;
		IsDumpLoaded = true;
		if (_bytes is null || _bytes.Length == 0)
		{
			LoadedNotice = "No data.";
			return;
		}

		var take = Math.Min(_bytes.Length, MaxDumpBytes);
		for (var offset = 0; offset < take; offset += BytesPerLine)
		{
			var count = Math.Min(BytesPerLine, take - offset);
			HexLines.Add(GameStateFormat.HexLine(_bytes, offset, count));
		}

		if (_bytes.Length > take)
			LoadedNotice = $"Showing first {GameStateFormat.Number(take)} of {GameStateFormat.Number(_bytes.Length)} bytes.";
	}
}

public sealed class GameStateArrayViewModel : GameStateItemViewModel, IDisposable
{
	public const int DefaultPageSize = 25;
	public const int DefaultMaxItems = 200;
	public const int SmallPageSize = 8;
	public const int SmallMaxItems = 40;
	public const int BlobPageSize = 20;
	public const int BlobMaxItems = 100;
	public const int LargeScalarPageSize = 50;
	public const int LargeScalarMaxItems = 200;
	public const int CompanyPageSize = 3;
	public const int CompanyMaxItems = 15;

	readonly Func<int, GameStateItemViewModel?> _itemFactory;
	readonly int _pageSize;
	readonly int _maxItems;
	int _nextIndex;
	bool _isExpanded;

	public GameStateArrayViewModel(
		string name,
		int count,
		string preview,
		Func<int, GameStateItemViewModel?> itemFactory,
		int pageSize = DefaultPageSize,
		int maxItems = DefaultMaxItems)
	{
		Name = name;
		Count = count;
		Preview = preview;
		_itemFactory = itemFactory;
		_pageSize = Math.Max(1, pageSize);
		_maxItems = Math.Max(_pageSize, Math.Min(maxItems, count));
		LoadMoreCommand = ReactiveCommand.Create(LoadNextPage);
	}

	public string Name { get; }
	public int Count { get; }
	public string Preview { get; }
	public ObservableCollection<GameStateItemViewModel> Items { get; } = [];
	public ReactiveCommand<Unit, Unit> LoadMoreCommand { get; }

	public bool IsEmpty => Count == 0;
	public string EmptyMessage => "No items.";
	public bool HasMore => _nextIndex < Math.Min(Count, _maxItems);

	public string Summary => Count == 0
		? "0 items"
		: string.IsNullOrEmpty(Preview)
			? $"{GameStateFormat.Number(Count)} items"
			: $"{GameStateFormat.Number(Count)} items \u00b7 {Preview}";

	public string LoadedStatus
	{
		get
		{
			if (Count == 0)
				return "No items";
			if (Items.Count == 0)
				return $"Expand to inspect up to {GameStateFormat.Number(Math.Min(Count, _maxItems))} of {GameStateFormat.Number(Count)} items";
			if (_nextIndex >= Count)
				return $"Showing all {GameStateFormat.Number(Items.Count)} items";
			if (_nextIndex >= _maxItems)
				return $"Showing {GameStateFormat.Number(Items.Count)} of {GameStateFormat.Number(Count)} items (viewer limit)";
			return $"Showing {GameStateFormat.Number(_nextIndex)} of {GameStateFormat.Number(Count)} items";
		}
	}

	public bool IsExpanded
	{
		get => _isExpanded;
		set
		{
			var changed = _isExpanded != value;
			_ = this.RaiseAndSetIfChanged(ref _isExpanded, value);
			if (changed && value && Items.Count == 0 && Count > 0)
				LoadNextPage();
		}
	}

	public void LoadNextPage()
	{
		var limit = Math.Min(Count, _maxItems);
		var target = Math.Min(_nextIndex + _pageSize, limit);
		while (_nextIndex < target)
		{
			var item = _itemFactory(_nextIndex);
			_nextIndex++;
			if (item is not null)
				Items.Add(item);
		}

		this.RaisePropertyChanged(nameof(HasMore));
		this.RaisePropertyChanged(nameof(LoadedStatus));
	}

	public void Dispose()
	{
		LoadMoreCommand.Dispose();
		foreach (var item in Items)
		{
			if (item is IDisposable disposable)
				disposable.Dispose();
		}
		Items.Clear();
	}
}

public sealed class GameStateGroupViewModel : GameStateItemViewModel, IDisposable
{
	bool _isExpanded;

	public GameStateGroupViewModel(string title, string? subtitle = null, bool isExpanded = true)
	{
		Title = title;
		Subtitle = subtitle ?? "";
		_isExpanded = isExpanded;
	}

	public string Title { get; }
	public string Subtitle { get; }
	public bool HasSubtitle => Subtitle.Length > 0;
	public ObservableCollection<GameStateFieldViewModel> Fields { get; } = [];
	public ObservableCollection<GameStateArrayViewModel> Arrays { get; } = [];

	public bool IsExpanded
	{
		get => _isExpanded;
		set => _ = this.RaiseAndSetIfChanged(ref _isExpanded, value);
	}

	public void AddField(string label, string? value)
		=> Fields.Add(new(label, string.IsNullOrWhiteSpace(value) ? "(empty)" : value));

	public void AddField(string label, bool value) => AddField(label, value ? "Yes" : "No");
	public void AddField(string label, byte value) => AddField(label, value.ToString(CultureInfo.InvariantCulture));
	public void AddField(string label, ushort value) => AddField(label, value.ToString(CultureInfo.InvariantCulture));
	public void AddField(string label, uint value) => AddField(label, value.ToString(CultureInfo.InvariantCulture));
	public void AddField(string label, short value) => AddField(label, value.ToString(CultureInfo.InvariantCulture));
	public void AddField(string label, int value) => AddField(label, value.ToString(CultureInfo.InvariantCulture));
	public void AddField(string label, long value) => AddField(label, value.ToString(CultureInfo.InvariantCulture));
	public void AddField(string label, Enum value) => AddField(label, value.ToString());
	public void AddField(string label, DatPos2 value) => AddField(label, $"X={value.X.ToString(CultureInfo.InvariantCulture)}, Y={value.Y.ToString(CultureInfo.InvariantCulture)}");

	public GameStateArrayViewModel AddArray(GameStateArrayViewModel array)
	{
		Arrays.Add(array);
		return array;
	}

	public GameStateArrayViewModel AddObjectArray(
		string name,
		int count,
		string preview,
		Func<int, GameStateItemViewModel?> itemFactory,
		int pageSize = GameStateArrayViewModel.DefaultPageSize,
		int maxItems = GameStateArrayViewModel.DefaultMaxItems)
		=> AddArray(new GameStateArrayViewModel(name, count, preview, itemFactory, pageSize, maxItems));

	public GameStateArrayViewModel AddScalarArray<T>(
		string name,
		T[]? values,
		bool hex = false,
		int pageSize = GameStateArrayViewModel.DefaultPageSize,
		int maxItems = GameStateArrayViewModel.DefaultMaxItems)
		where T : struct, IFormattable
	{
		var items = values ?? [];
		string Format(T value) => FormatScalar(value, hex);
		return AddArray(new GameStateArrayViewModel(
			name,
			items.Length,
			BuildScalarPreview(items, Format),
			index => new GameStateScalarEntryViewModel(index, Format(items[index])),
			pageSize,
			maxItems));
	}

	public GameStateArrayViewModel AddByteArray(
		string name,
		byte[]? values,
		bool hex = true,
		int pageSize = GameStateArrayViewModel.DefaultPageSize,
		int maxItems = GameStateArrayViewModel.DefaultMaxItems)
		=> AddScalarArray(name, values, hex, pageSize, maxItems);

	public void Dispose()
	{
		foreach (var array in Arrays)
			array.Dispose();
		Arrays.Clear();
		Fields.Clear();
	}

	static string FormatScalar<T>(T value, bool hex)
		where T : struct, IFormattable
		=> hex && value is byte byteValue
			? $"0x{byteValue.ToString("X2", CultureInfo.InvariantCulture)}"
			: value.ToString(null, CultureInfo.InvariantCulture) ?? "";

	static string BuildScalarPreview<T>(T[] items, Func<T, string> format)
	{
		if (items.Length == 0)
			return "";

		var take = Math.Min(items.Length, 8);
		var builder = new StringBuilder();
		for (var i = 0; i < take; i++)
		{
			if (i > 0)
				builder.Append(", ");
			builder.Append(format(items[i]));
		}
		if (items.Length > take)
			builder.Append(", \u2026");
		return builder.ToString();
	}
}

internal static class GameStateFormat
{
	public static string Number(int value) => value.ToString("N0", CultureInfo.InvariantCulture);
	public static string Number(uint value) => value.ToString("N0", CultureInfo.InvariantCulture);
	public static string Number(long value) => value.ToString("N0", CultureInfo.InvariantCulture);

	public static string DecodeString(byte[]? bytes)
	{
		if (bytes is null || bytes.Length == 0)
			return "";
		var length = Array.IndexOf(bytes, (byte)0);
		if (length < 0)
			length = bytes.Length;
		if (length == 0)
			return "";
		return Encoding.ASCII.GetString(bytes, 0, length).Trim();
	}

	public static string HexPreview(byte[]? bytes, int maxBytes)
	{
		if (bytes is null || bytes.Length == 0)
			return "(empty)";
		var take = Math.Min(bytes.Length, maxBytes);
		var builder = new StringBuilder(take * 3 + 4);
		for (var i = 0; i < take; i++)
		{
			if (i > 0)
				builder.Append(' ');
			builder.Append(bytes[i].ToString("X2", CultureInfo.InvariantCulture));
		}
		if (bytes.Length > take)
			builder.Append(" \u2026");
		return builder.ToString();
	}

	public static string HexLine(byte[] bytes, int offset, int count)
	{
		var builder = new StringBuilder(offset.ToString("X4", CultureInfo.InvariantCulture)).Append("  ");
		for (var i = 0; i < 16; i++)
		{
			if (i == 8)
				builder.Append(' ');
			if (i < count)
				builder.Append(bytes[offset + i].ToString("X2", CultureInfo.InvariantCulture));
			else
				builder.Append("  ");
			if (i != 15)
				builder.Append(' ');
		}
		return builder.ToString();
	}
}