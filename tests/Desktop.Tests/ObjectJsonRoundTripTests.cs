using Core.Graphics;
using Dat.Converters;
using Dat.Data;
using Dat.FileParsing;
using Dat.Templates;
using Definitions.ObjectModels;
using Definitions.ObjectModels.Graphics;
using Definitions.ObjectModels.Types;
using NUnit.Framework;
using Shared.Files;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using System.IO.Compression;
using System.Text.Json;
using Logger = Common.Logging.Logger;

namespace Dat.Tests;

[TestFixture]
public class ObjectJsonRoundTripTests
{
	static PaletteMap PaletteMap => PaletteMapLoader.Current;

	static IEnumerable<TestCaseData> AllTypes()
		=> NewObjectTemplateFactory.SupportedTypes.Select(t => new TestCaseData(t).SetName($"{{m}}({t})"));

	static ImageTable CreateImageTable()
	{
		var paletteMap = PaletteMap;
		byte[] indexedData =
		[
			paletteMap.PrimaryRemap[0].Index,
			paletteMap.PrimaryRemap[1].Index,
			paletteMap.SecondaryRemap[0].Index,
			0,
		];
		var frame = ImagePngCodec.CreateIndexedFrame(2, 2, indexedData, paletteMap);

		var indexed = GraphicsElement.FromIndexed(GraphicsElementFlags.HasTransparency, frame, -2, 3, 1, "derived-name", 0);

		var rgba = new Image<Rgba32>(2, 2);
		rgba[0, 0] = new Rgba32(10, 20, 30);
		rgba[1, 0] = new Rgba32(40, 50, 60);
		rgba[0, 1] = new Rgba32(70, 80, 90);
		rgba[1, 1] = new Rgba32(100, 110, 120);
		var bgr24 = GraphicsElement.FromRgba(GraphicsElementFlags.IsBgr24, rgba, 4, -5, 0, "derived-bgr-name", 1);

		return new ImageTable { Groups = [new ImageTableGroup("derived-group", [indexed, bgr24])] };
	}

	[TestCaseSource(nameof(AllTypes))]
	public void JsonFileRoundTripsEveryObjectType(ObjectType objectType)
	{
		var logger = new Logger();
		var template = NewObjectTemplateFactory.Create("JSONTEST", objectType, ObjectSource.Custom, SawyerEncoding.Uncompressed);
		var originalImageTable = CreateImageTable();
		template.LocoObject.ImageTable = originalImageTable;

		var tempDir = Path.Combine(Path.GetTempPath(), $"ObjectEditor-JsonRoundTrip-{Guid.NewGuid():N}");
		Directory.CreateDirectory(tempDir);
		try
		{
			var jsonFile = Path.Combine(tempDir, $"{objectType}.json");
			var datFile = Path.Combine(tempDir, "OUT.DAT");

			Assert.That(ObjectFile.SaveJson(new LocoObjectFile(jsonFile, template.DatInfo, template.LocoObject), jsonFile, logger), Is.True, "SaveJson failed");

			var json = File.ReadAllText(jsonFile);
			Assert.That(json, Does.Not.Contain("AssemblyQualifiedName"));
			Assert.That(json, Does.Not.Contain("ObjectClrType"));

			using (var doc = JsonDocument.Parse(json))
			{
				var root = doc.RootElement;
				Assert.That(root.GetProperty("ObjectType").GetInt32(), Is.EqualTo((int)objectType));

				var imageTableEl = root.GetProperty("ImageTable");
				Assert.That(imageTableEl.EnumerateObject().Select(p => p.Name), Is.EqualTo(new[] { "Images" }), "Image table must only persist the flat images list");

				var images = imageTableEl.GetProperty("Images").EnumerateArray().ToList();
				Assert.That(images, Has.Count.EqualTo(2));
				string[] expectedImageProperties =
				[
					"Flags",
					"Width",
					"Height",
					"XOffset",
					"YOffset",
					"ZoomOffset",
					"ImageTableIndex",
					"Image",
				];
				foreach (var image in images)
				{
					Assert.That(image.EnumerateObject().Select(p => p.Name), Is.EqualTo(expectedImageProperties), "Image names/groups and derived storage must not be serialized");
				}
			}

			var loadedFile = ObjectFile.LoadJson(jsonFile, logger);
			Assert.That(loadedFile, Is.Not.Null, () => $"LoadJson failed: {string.Join(Environment.NewLine, logger.Logs.Select(l => l.Message))}");
			var loaded = loadedFile!.LocoObject;

			using (Assert.EnterMultipleScope())
			{
				Assert.That(loaded.ObjectType, Is.EqualTo(objectType));
				Assert.That(loaded.Object.GetType(), Is.EqualTo(ObjectTypeMapping.ObjectTypeToStructType(objectType)));
				Assert.That(loadedFile.DatInfo.S5Header.Name, Is.EqualTo(objectType.ToString()[..Math.Min(8, objectType.ToString().Length)]));
				Assert.That(loadedFile.DatInfo.S5Header.ObjectSource, Is.EqualTo(DatObjectSource.Custom));
				Assert.That(loadedFile.DatInfo.S5Header.ObjectType, Is.EqualTo((DatObjectType)(byte)objectType));
				Assert.That(loadedFile.DatInfo.ObjectHeader.Encoding, Is.EqualTo(SawyerEncoding.Uncompressed));

				Assert.That(JsonSerializer.Serialize((object)loaded.Object), Is.EqualTo(JsonSerializer.Serialize((object)template.LocoObject.Object)), "Object model changed through JSON");
				Assert.That(JsonSerializer.Serialize(loaded.StringTable), Is.EqualTo(JsonSerializer.Serialize(template.LocoObject.StringTable)), "String table changed through JSON");

				Assert.That(loaded.ImageTable, Is.Not.Null);
				var loadedImages = loaded.ImageTable!.GraphicsElements;
				var originalImages = originalImageTable.GraphicsElements;
				Assert.That(loadedImages, Has.Count.EqualTo(originalImages.Count));

				for (var i = 0; i < originalImages.Count; ++i)
				{
					var expected = originalImages[i];
					var actual = loadedImages[i];
					Assert.That(actual.Flags, Is.EqualTo(expected.Flags), $"Image {i} flags");
					Assert.That(actual.Width, Is.EqualTo(expected.Width), $"Image {i} width");
					Assert.That(actual.Height, Is.EqualTo(expected.Height), $"Image {i} height");
					Assert.That(actual.XOffset, Is.EqualTo(expected.XOffset), $"Image {i} xOffset");
					Assert.That(actual.YOffset, Is.EqualTo(expected.YOffset), $"Image {i} yOffset");
					Assert.That(actual.ZoomOffset, Is.EqualTo(expected.ZoomOffset), $"Image {i} zoomOffset");
					Assert.That(actual.ImageTableIndex, Is.EqualTo(expected.ImageTableIndex), $"Image {i} index");
					Assert.That(GraphicsElementConverter.GetPixelData(actual, PaletteMap), Is.EqualTo(GraphicsElementConverter.GetPixelData(expected, PaletteMap)), $"Image {i} pixel data");
				}
			}

			// The imported JSON object must be saveable back to DAT format.
			Assert.That(ObjectFile.SaveDat(loadedFile, datFile, logger), Is.True, "SaveDat from imported JSON failed");
			var reloadedFile = ObjectFile.Load(datFile, logger);
			Assert.That(reloadedFile, Is.Not.Null, "DAT saved from JSON could not be loaded");
			Assert.That(reloadedFile!.LocoObject.ObjectType, Is.EqualTo(objectType));
			Assert.That(reloadedFile.LocoObject.Object.GetType(), Is.EqualTo(ObjectTypeMapping.ObjectTypeToStructType(objectType)));
		}
		finally
		{
			Directory.Delete(tempDir, recursive: true);
		}
	}

	[Test]
	public async Task ImageTableZip_ContainsOnlyIndexedPngImages()
	{
		var imageTable = CreateImageTable();
		var zipBytes = await ImageTableIo.CreateZipAsync(imageTable, PaletteMap);

		using var stream = new MemoryStream(zipBytes);
		using var archive = new ZipArchive(stream, ZipArchiveMode.Read);

		var entries = archive.Entries.OrderBy(e => e.FullName).ToList();
		Assert.That(entries.Select(e => e.FullName), Is.EqualTo(new[] { "0.png", "1.png" }), "Zip must contain only {ImageTableIndex}.png entries - no names or groups");

		foreach (var entry in entries)
		{
			await using var entryStream = entry.Open();
			using var ms = new MemoryStream();
			await entryStream.CopyToAsync(ms);
			var png = ms.ToArray();
			using var image = Image.Load<Rgba32>(png);
			Assert.That(image.Width, Is.EqualTo(2));
			Assert.That(image.Height, Is.EqualTo(2));

			var index = int.Parse(Path.GetFileNameWithoutExtension(entry.FullName));
			var expected = imageTable.GraphicsElements.Single(x => x.ImageTableIndex == index);
			if (expected.Indexed != null)
			{
				Assert.That(ImagePngCodec.TryDecodeIndexedPng(png, out var width, out var height, out var indices), Is.True, "palette image must be stored as an indexed PNG");
				Assert.That(width, Is.EqualTo(expected.Width));
				Assert.That(height, Is.EqualTo(expected.Height));
				Assert.That(indices, Is.EqualTo(GraphicsElementConverter.GetPixelData(expected, PaletteMap)), "indexed PNG must preserve palette indices");
			}
		}
	}
}
