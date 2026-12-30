using Dat.Converters;
using Dat.Data;
using Dat.FileParsing;
using Dat.Types;
using Definitions.ObjectModels;
using Definitions.ObjectModels.Graphics;
using Definitions.ObjectModels.Types;
using Microsoft.Extensions.Logging;
using System.Text.Json;

namespace Shared.Files;

public static class ObjectFile
{
	static readonly JsonSerializerOptions jsonOptions = new()
	{
		WriteIndented = true,
	};

	public static LocoObjectFile? Load(string fileName, ILogger logger, PaletteMap? paletteMap = null, bool loadExtra = true)
	{
		ArgumentNullException.ThrowIfNull(logger);

		if (string.IsNullOrEmpty(fileName) || !File.Exists(fileName))
		{
			logger.LogError("File does not exist: \"{FileName}\"", fileName);
			return null;
		}

		var (datInfo, locoObject) = SawyerStreamReader.LoadFullObject(fileName, logger, loadExtra);

		if (locoObject == null)
		{
			logger.LogError("Unable to load a LocoObject from \"{FileName}\"", fileName);
			return null;
		}

		return new LocoObjectFile(fileName, datInfo, locoObject);
	}

	public static bool SaveDat(LocoObjectFile file, string fileName, ILogger logger, SawyerEncoding? encoding = null, string? objectName = null, ObjectSource? objectSource = null, bool allowSavingAsVanillaObject = false)
	{
		ArgumentNullException.ThrowIfNull(file);
		ArgumentNullException.ThrowIfNull(logger);

		if (!TryPrepareDirectory(fileName, logger))
		{
			return false;
		}

		var header = file.DatInfo.S5Header;
		var effectiveName = objectName ?? header.Name;
		var effectiveSource = objectSource ?? header.ObjectSource.Convert(header.Name, header.Checksum);
		var effectiveEncoding = encoding ?? file.DatInfo.ObjectHeader.Encoding;

		try
		{
			logger.LogInformation("Writing \"{ObjName}\" to {Filename}", effectiveName, fileName);
			var bytes = SawyerStreamWriter.WriteLocoObject(
				effectiveName,
				file.LocoObject.ObjectType,
				effectiveSource,
				effectiveEncoding,
				logger,
				file.LocoObject,
				allowSavingAsVanillaObject).ToArray();
			File.WriteAllBytes(fileName, bytes);
			logger.LogInformation("{ObjName} successfully saved to {Filename}", effectiveName, fileName);
			return true;
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
			logger.LogError(ex, "An error occurred while saving {ObjName}", effectiveName);
			return false;
		}
	}

	public static LocoObjectFile? LoadJson(string fileName, ILogger logger)
	{
		ArgumentNullException.ThrowIfNull(logger);

		if (string.IsNullOrEmpty(fileName) || !File.Exists(fileName))
		{
			logger.LogError("File does not exist: \"{FileName}\"", fileName);
			return null;
		}

		try
		{
			using var stream = File.OpenRead(fileName);
			var locoObject = JsonSerializer.Deserialize<LocoObject>(stream, jsonOptions);

			if (locoObject == null)
			{
				logger.LogError("Unable to load a LocoObject from \"{FileName}\"", fileName);
				return null;
			}

			var name = Path.GetFileNameWithoutExtension(fileName);
			if (name.Length > 8)
			{
				name = name[..8];
			}

			var s5Header = new S5Header(name, 0)
			{
				ObjectType = locoObject.ObjectType.Convert(),
				ObjectSource = DatObjectSource.Custom,
			};
			var datInfo = new DatHeaderInfo(s5Header, new ObjectHeader(SawyerEncoding.Uncompressed, 0));

			return new LocoObjectFile(fileName, datInfo, locoObject);
		}
		catch (Exception ex) when (ex is IOException or JsonException)
		{
			logger.LogError(ex, "An error occurred while loading \"{FileName}\"", fileName);
			return null;
		}
	}

	public static bool SaveJson(LocoObjectFile file, string fileName, ILogger logger)
	{
		ArgumentNullException.ThrowIfNull(file);
		ArgumentNullException.ThrowIfNull(logger);

		if (!TryPrepareDirectory(fileName, logger))
		{
			return false;
		}

		using var stream = new FileStream(fileName, FileMode.Create, FileAccess.Write);
		JsonSerializer.Serialize(stream, file.LocoObject, jsonOptions);

		logger.LogInformation("{ObjName} successfully saved to {Filename}", file.DatInfo.S5Header.Name, fileName);
		return true;
	}

	public static IReadOnlyList<string> EnumerateDatFiles(string path, bool recursive = true)
	{
		if (File.Exists(path))
		{
			return [path];
		}

		if (!Directory.Exists(path))
		{
			return [];
		}

		return [.. Directory
			.EnumerateFiles(path, "*", recursive ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly)
			.Where(x => Path.GetExtension(x).Equals(".dat", StringComparison.OrdinalIgnoreCase))
			.Order()];
	}

	static bool TryPrepareDirectory(string fileName, ILogger logger)
	{
		if (string.IsNullOrEmpty(fileName))
		{
			logger.LogError("Cannot save - filename was empty");
			return false;
		}

		var saveDir = Path.GetDirectoryName(fileName);

		if (string.IsNullOrEmpty(saveDir))
		{
			logger.LogError("Cannot save - directory is null or empty");
			return false;
		}

		if (!Directory.Exists(saveDir))
		{
			logger.LogError("Cannot save - directory does not exist: \"{SaveDir}\"", saveDir);
			return false;
		}

		return true;
	}
}
