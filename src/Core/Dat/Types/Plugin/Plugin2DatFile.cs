using System.IO;
using System.Text;

namespace Dat.Types.Plugin;

public enum Plugin2DatKind
{
	Empty,
	Text,
	ObjectIndex,
	Unknown,
}

/// <summary>
/// Reader for Locomotion's plugin2.dat. Vanilla Locomotion ships a tiny text marker ("1 \r\n")
/// and its loading code treats the file the same way as plugin.dat's object index; OpenLoco
/// never reads it. This reader never throws on malformed content: it classifies the file as
/// empty, printable text, a parseable vanilla object index, or unknown, while preserving the raw
/// bytes for display and saving.
/// </summary>
public sealed class Plugin2DatFile
{
	public const int MaxHexDumpBytes = 4096;

	static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

	public byte[] RawData { get; set; } = [];
	public Plugin2DatKind Kind { get; private set; } = Plugin2DatKind.Empty;

	/// <summary>The parsed vanilla object index, when the file uses the plugin.dat layout.</summary>
	public PluginDatFile? Index { get; private set; }

	/// <summary>The reason a binary index could not be parsed, when the content is not text.</summary>
	public string? ParseError { get; private set; }

	/// <summary>The decoded file contents, truncated for display.</summary>
	public string TextPreview { get; private set; } = string.Empty;

	public bool IsEmpty => RawData.Length == 0;
	public bool HasIndex => Index != null;
	public int ByteCount => RawData.Length;

	public static Plugin2DatFile Read(ReadOnlySpan<byte> data)
	{
		var raw = data.ToArray();
		var result = new Plugin2DatFile
		{
			RawData = raw,
			TextPreview = DecodeTextPreview(raw),
		};

		if (raw.Length == 0)
		{
			result.Kind = Plugin2DatKind.Empty;
			return result;
		}

		var isText = IsLikelyText(raw);
		if (raw.Length >= PluginDatHeader.StructLength)
		{
			try
			{
				result.Index = PluginDatFile.Read(raw);
				result.Kind = Plugin2DatKind.ObjectIndex;
				return result;
			}
			catch (InvalidDataException ex)
			{
				if (!isText)
				{
					result.ParseError = ex.Message;
				}
			}
		}

		result.Kind = isText ? Plugin2DatKind.Text : Plugin2DatKind.Unknown;
		return result;
	}

	public static Plugin2DatFile ReadFile(string path)
		=> Read(File.ReadAllBytes(path));

	public byte[] Write()
		=> Index?.Write() ?? RawData.ToArray();

	public void WriteFile(string path)
		=> File.WriteAllBytes(path, Write());

	public string BuildHexDump(int maxBytes = MaxHexDumpBytes)
	{
		var length = Math.Min(RawData.Length, Math.Max(0, maxBytes));
		var builder = new StringBuilder();
		for (var i = 0; i < length; i += 16)
		{
			var lineEnd = Math.Min(i + 16, length);
			builder.Append(i.ToString("X4")).Append("  ");
			for (var j = i; j < i + 16; j++)
			{
				if (j < lineEnd)
				{
					builder.Append(RawData[j].ToString("X2")).Append(' ');
				}
				else
				{
					builder.Append("   ");
				}

				if (j == i + 7)
				{
					builder.Append(' ');
				}
			}

			builder.Append(" |");
			for (var j = i; j < lineEnd; j++)
			{
				var value = RawData[j];
				builder.Append(value is >= 0x20 and <= 0x7E ? (char)value : '.');
			}

			builder.Append('|');
			if (lineEnd < length)
			{
				builder.AppendLine();
			}
		}

		if (RawData.Length > length)
		{
			builder.AppendLine();
			builder.Append($"... {RawData.Length - length} more byte(s) not shown");
		}

		return builder.ToString();
	}

	static bool IsLikelyText(byte[] raw)
	{
		string text;
		try
		{
			text = StrictUtf8.GetString(raw);
		}
		catch (DecoderFallbackException)
		{
			return false;
		}

		foreach (var ch in text)
		{
			if (!char.IsControl(ch) && !char.IsWhiteSpace(ch) && !char.IsLetterOrDigit(ch) && !char.IsPunctuation(ch) && !char.IsSymbol(ch) && ch != ' ')
			{
				return false;
			}

			if (char.IsControl(ch) && ch is not ('\r' or '\n' or '\t'))
			{
				return false;
			}
		}

		return true;
	}

	static string DecodeTextPreview(byte[] raw)
	{
		if (raw.Length == 0)
		{
			return string.Empty;
		}

		string text;
		try
		{
			text = StrictUtf8.GetString(raw);
		}
		catch (DecoderFallbackException)
		{
			text = Encoding.Latin1.GetString(raw);
		}

		const int maxPreviewLength = 4096;
		return text.Length <= maxPreviewLength
			? text
			: string.Concat(text.AsSpan(0, maxPreviewLength), "\u2026");
	}
}