namespace Dat.Types;

/// <summary>
/// A single 12x12 1-bpp glyph stored in a Locomotion language DAT file.
/// </summary>
public sealed class LanguageGlyph
{
	public const int Width = LanguageDatLayout.GlyphWidth;
	public const int Height = LanguageDatLayout.GlyphHeight;

	static readonly byte[] dotPlaceholder =
	[
		0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x06, 0x00,
		0x06, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
		0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
	];

	public LanguageGlyph(
		int index,
		ReadOnlyMemory<byte> data,
		string code,
		string? character = null,
		int? lead = null,
		int? trail = null,
		int? jisRow = null,
		int? jisColumn = null,
		bool isPadding = false,
		ReadOnlyMemory<byte> tail = default)
	{
		ArgumentOutOfRangeException.ThrowIfNegative(index);
		if (data.Length != LanguageDatLayout.GlyphSize)
		{
			throw new ArgumentException($"Glyph data must be exactly {LanguageDatLayout.GlyphSize} bytes.", nameof(data));
		}

		if (!tail.IsEmpty && tail.Length != LanguageDatLayout.KanjiTailSize)
		{
			throw new ArgumentException($"Glyph tail must be exactly {LanguageDatLayout.KanjiTailSize} bytes when present.", nameof(tail));
		}

		Index = index;
		Data = data;
		Code = code;
		Character = character;
		Lead = lead;
		Trail = trail;
		JisRow = jisRow;
		JisColumn = jisColumn;
		IsPadding = isPadding;
		Tail = tail;

		var blank = true;
		foreach (var value in data.Span)
		{
			if (value != 0)
			{
				blank = false;
				break;
			}
		}

		IsBlank = blank;
		IsDotPlaceholder = data.Span.SequenceEqual(dotPlaceholder);
	}

	internal static ReadOnlySpan<byte> DotPattern => dotPlaceholder;

	public int Index { get; }
	public ReadOnlyMemory<byte> Data { get; }
	public ReadOnlyMemory<byte> Tail { get; }
	public string? Character { get; }
	public string Code { get; }
	public int? Lead { get; }
	public int? Trail { get; }
	public int? JisRow { get; }
	public int? JisColumn { get; }
	public bool IsPadding { get; }
	public bool IsBlank { get; }
	public bool IsDotPlaceholder { get; }
	public bool IsPlaceholder => IsBlank || IsDotPlaceholder;
	public bool HasPixels => !IsBlank;
	public string Hex => Convert.ToHexString(Data.Span);
	public string? TailHex => Tail.IsEmpty ? null : Convert.ToHexString(Tail.Span);
	public string DisplayLabel => Character ?? (IsPadding ? string.Empty : Code);

	public string Description
	{
		get
		{
			var detail = IsPadding
				? (IsBlank ? "padding (blank)" : "padding (dot placeholder)")
				: Character is null ? "unmapped glyph" : Character;
			return $"{Code} · index {Index} · {detail}";
		}
	}

	public ushort GetRowWord(int y)
	{
		if ((uint)y >= Height)
		{
			throw new ArgumentOutOfRangeException(nameof(y));
		}

		var span = Data.Span;
		return (ushort)((span[y * 2] << 8) | span[(y * 2) + 1]);
	}

	public bool IsPixelSet(int x, int y)
	{
		if ((uint)x >= Width || (uint)y >= Height)
		{
			return false;
		}

		return ((GetRowWord(y) >> (15 - x)) & 1) != 0;
	}
}
