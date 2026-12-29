using Common;
using Common.Logging;
using Definitions;
using Definitions.DTO;
using Definitions.DTO.Identity;
using Definitions.Database;
using Definitions.ObjectModels;
using Definitions.ObjectModels.Objects.Building;
using Definitions.ObjectModels.Objects.Common;
using Definitions.ObjectModels.Types;
using Definitions.Web;
using Gui.Services;
using Gui.ViewModels;
using Gui.ViewModels.Loco.Objects.Building;
using Index;
using Microsoft.Extensions.Logging;
using PropertyModels.Utils;
using Shared.Files;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Dat.FileParsing;

namespace Gui;

/// <summary>
/// Self-test executed by the trimmed release executable (via <c>--self-test</c>). It exercises the
/// reflection- and serialization-heavy paths that trimming can break, without starting the UI.
/// </summary>
internal static class TrimmingSmokeTest
{
	public static int Run()
	{
		try
		{
			return RunAsync().GetAwaiter().GetResult();
		}
		catch (Exception ex)
		{
			Console.Error.WriteLine($"FATAL {ex}");
			return 1;
		}
	}

	[UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "This smoke test deliberately exercises the reflection-based DataAnnotations, TypeDescriptor and view-model factory paths that the trimmed app relies on.")]
	[UnconditionalSuppressMessage("Trimming", "IL2075", Justification = "This smoke test deliberately resolves view-model constructors by reflection.")]
	[UnconditionalSuppressMessage("Trimming", "IL2057", Justification = "This smoke test verifies the view types resolved by ViewLocator's naming convention survive trimming.")]
	static async Task<int> RunAsync()
	{
		var logger = new Logger();
		var workDir = Path.Combine(Path.GetTempPath(), $"objecteditor-trim-smoke-{Guid.NewGuid():N}");
		_ = Directory.CreateDirectory(workDir);
		var failures = 0;

		void Check(string name, Action test)
		{
			try
			{
				test();
				Console.WriteLine($"PASS {name}");
			}
			catch (Exception ex)
			{
				failures++;
				Console.WriteLine($"FAIL {name}: {ex.GetType().Name}: {ex.Message}");
				Console.WriteLine(ex.StackTrace);
			}
		}

		async Task CheckAsync(string name, Func<Task> test)
		{
			try
			{
				await test().ConfigureAwait(false);
				Console.WriteLine($"PASS {name}");
			}
			catch (Exception ex)
			{
				failures++;
				Console.WriteLine($"FAIL {name}: {ex.GetType().Name}: {ex.Message}");
				Console.WriteLine(ex.StackTrace);
			}
		}

		Check("settings JSON roundtrip", () =>
		{
			var settingsPath = Path.Combine(workDir, "settings.json");
			var settings = EditorSettings.Load(settingsPath, logger);
			settings.ObjDataDirectory = Path.Combine(workDir, "objdata");
			settings.ColourThemes.CustomThemes.Add(new ColourTheme { Name = "trim-smoke", Background = "#FF123456" });
			settings.Save(settingsPath, logger);

			if (!File.Exists(settingsPath))
			{
				throw new InvalidOperationException("Settings file was not created.");
			}

			var reloaded = EditorSettings.Load(settingsPath, logger);
			if (reloaded.ObjDataDirectory != settings.ObjDataDirectory)
			{
				throw new InvalidOperationException("Settings directory did not roundtrip.");
			}

			if (reloaded.ColourThemes.CustomThemes.All(t => t.Name != "trim-smoke"))
			{
				throw new InvalidOperationException("Custom colour theme did not roundtrip.");
			}
		});

		Check("version resource", () =>
		{
			var version = VersionHelpers.GetCurrentAppVersion();
			Console.WriteLine($"  version={version}");
			if (version == VersionHelpers.UnknownVersion)
			{
				throw new InvalidOperationException("Application version resource is missing.");
			}
		});

		Check("protected session JSON roundtrip", () =>
		{
			var sessionPath = Path.Combine(workDir, "account.session");
			var store = new ProtectedSessionStore(sessionPath, logger: logger);
			var session = new StoredAccountSession(
				"https://example.test/",
				new DtoCurrentUser(7UL, "smoke_user", "smoke@example.test", EmailIsConfirmed: true, ["User"], ["perm"]),
				"Bearer",
				"access-token-value",
				"refresh-token-value",
				DateTimeOffset.UtcNow.AddHours(1));

			if (!store.Save(session))
			{
				throw new InvalidOperationException("Failed to save protected session.");
			}

			var loaded = store.Load() ?? throw new InvalidOperationException("Failed to load protected session.");
			if (loaded.AccessToken != session.AccessToken || loaded.User.UserName != session.User.UserName)
			{
				throw new InvalidOperationException("Protected session did not roundtrip.");
			}

			store.Clear();
		});

		await CheckAsync("web DTO JSON roundtrip", async () =>
		{
			var response = new DtoObjectPostResponse(
				Id: 42UL,
				Name: "BLDCTY28",
				DisplayName: "City Building",
				DatChecksum: 123456u,
				Description: "smoke",
				ObjectSource: ObjectSource.Custom,
				ObjectType: ObjectType.Building,
				VehicleType: null,
				Availability: ObjectAvailability.Available,
				CreatedDate: new DateOnly(2026, 1, 1),
				ModifiedDate: new DateOnly(2026, 1, 2),
				UploadedDate: new DateOnly(2026, 1, 3),
				Licence: null,
				Authors: [],
				Tags: [],
				ObjectPacks: [],
				DatObjects: [],
				StringTable: new DtoStringTableDescriptor(new() { ["Name"] = new() { [LanguageId.English_UK] = "City Building" } }, 42UL),
				SubObject: new DtoObjectBuilding { Id = 42UL, CostIndex = 3, ProducedQuantity = [1, 2] });

			var json = JsonSerializer.Serialize(response, WebJsonContext.Default.DtoObjectPostResponse);
			if (!json.Contains("\"$type\":\"building\"", StringComparison.Ordinal))
			{
				throw new InvalidOperationException("Polymorphic sub-object discriminator was not written.");
			}

			var roundTripped = JsonSerializer.Deserialize(json, WebJsonContext.Default.DtoObjectPostResponse)
				?? throw new InvalidOperationException("DTO deserialized to null.");
			if (roundTripped.SubObject is not DtoObjectBuilding || roundTripped.SubObject.Id != 42UL)
			{
				throw new InvalidOperationException("Polymorphic sub-object did not roundtrip.");
			}

			using var content = WebJson.CreateContent(response);
			var viaContent = await WebJson.ReadAsync<DtoObjectPostResponse>(content).ConfigureAwait(false);
			if (viaContent?.Name != response.Name)
			{
				throw new InvalidOperationException("HttpContent JSON roundtrip failed.");
			}
		});

		Check("object index JSON roundtrip", () =>
		{
			var indexFile = Path.Combine(workDir, "objectIndex.json");
			var index = new ObjectIndex([new ObjectIndexEntry("Test", "Test.dat", null, 123u, 456UL, ObjectType.Building, ObjectSource.Custom, new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 2))]);
			index.SaveIndexAsync(indexFile).GetAwaiter().GetResult();
			var loaded = ObjectIndex.LoadIndexAsync(indexFile).GetAwaiter().GetResult() ?? throw new InvalidOperationException("Index did not load.");
			if (loaded.Objects.Count != 1 || loaded.Objects[0].DisplayName != "Test")
			{
				throw new InvalidOperationException("Object index did not roundtrip.");
			}
		});

		var sampleDat = FindSampleDat();
		if (sampleDat != null)
		{
			await CheckAsync($"object load/save/JSON via {Path.GetFileName(sampleDat)}", async () =>
			{
				var loaded = ObjectFile.Load(sampleDat, logger) ?? throw new InvalidOperationException("Failed to load DAT.");
				if (loaded.LocoObject is null)
				{
					throw new InvalidOperationException("Loaded DAT has no LocoObject.");
				}

				var outDat = Path.Combine(workDir, "roundtrip.dat");
				if (!ObjectFile.SaveDat(loaded, outDat, logger, allowSavingAsVanillaObject: true))
				{
					throw new InvalidOperationException("Failed to save DAT.");
				}

				var reloaded = ObjectFile.Load(outDat, logger) ?? throw new InvalidOperationException("Failed to reload saved DAT.");
				if (reloaded.LocoObject is null
					|| reloaded.LocoObject.ObjectType != loaded.LocoObject.ObjectType
					|| reloaded.LocoObject.Object.GetType() != loaded.LocoObject.Object.GetType())
				{
					throw new InvalidOperationException("DAT roundtrip changed object identity.");
				}

				var originalJson = JsonSerializer.Serialize(loaded.LocoObject, DefinitionsJsonContext.Default.LocoObject);
				var reloadedJson = JsonSerializer.Serialize(reloaded.LocoObject, DefinitionsJsonContext.Default.LocoObject);
				if (originalJson != reloadedJson)
				{
					throw new InvalidOperationException("DAT roundtrip changed object JSON.");
				}

				var jsonPath = Path.Combine(workDir, "object.json");
				if (!ObjectFile.SaveJson(loaded, jsonPath, logger))
				{
					throw new InvalidOperationException("Failed to save object JSON.");
				}

				var jsonText = await File.ReadAllTextAsync(jsonPath).ConfigureAwait(false);
				if (!jsonText.Contains("\"ObjectClrType\"", StringComparison.Ordinal))
				{
					throw new InvalidOperationException("Saved object JSON is missing the CLR type discriminator.");
				}

				// ImageTable contains GraphicsElement instances without a parameterless constructor, so exercise
				// LocoObject JSON deserialization (and concrete model type resolution) without an image table.
				var noImageObject = new LocoObject(loaded.LocoObject.ObjectType, loaded.LocoObject.Object, loaded.LocoObject.StringTable, imageTable: null);
				var noImageJson = JsonSerializer.Serialize(noImageObject, DefinitionsJsonContext.Default.LocoObject);
				var fromJson = JsonSerializer.Deserialize(noImageJson, DefinitionsJsonContext.Default.LocoObject)
					?? throw new InvalidOperationException("Failed to deserialize object JSON.");
				if (fromJson.Object.GetType() != loaded.LocoObject.Object.GetType())
				{
					throw new InvalidOperationException("Object JSON deserialized to the wrong CLR type.");
				}
			});
		}
		else
		{
			Console.WriteLine("SKIP object load/save (no sample DAT found)");
		}

		Check("DataAnnotations validation metadata", () =>
		{
			var components = new BuildingComponents();
			var context = new ValidationContext(components, displayName: nameof(BuildingComponents), serviceProvider: null, items: null);
			var results = new List<ValidationResult>();
			var prop = TypeDescriptor.GetProperties(components)[nameof(BuildingComponents.BuildingHeights)]
				?? throw new InvalidOperationException("BuildingComponents property metadata missing.");
			if (prop.Attributes.OfType<LengthAttribute>().FirstOrDefault() is null)
			{
				throw new InvalidOperationException("LengthAttribute metadata was trimmed.");
			}

			_ = Validator.TryValidateObject(components, context, results, validateAllProperties: true);
		});

		Check("PropertyGrid/ViewModel reflection metadata", () =>
		{
			var buildingVm = new BuildingViewModel(new BuildingObject());
			var vmProps = TypeDescriptor.GetProperties(buildingVm);
			if (vmProps.Count < 10)
			{
				throw new InvalidOperationException($"Too few view-model properties survived trimming: {vmProps.Count}");
			}

			var heightsProp = vmProps[nameof(BuildingViewModel.BuildingHeights)]
				?? throw new InvalidOperationException("BuildingHeights property descriptor missing.");
			if (heightsProp.Attributes.OfType<LengthAttribute>().FirstOrDefault() is null)
			{
				throw new InvalidOperationException("View-model LengthAttribute metadata was trimmed.");
			}

			var propertyModelsDescriptors = new PropertyDescriptorBuilder(buildingVm).GetProperties();
			if (propertyModelsDescriptors[nameof(BuildingViewModel.BuildingHeights)] is null)
			{
				throw new InvalidOperationException("PropertyModels descriptor builder lost the BuildingHeights property.");
			}

			var referenceList = new ObjectReferenceList<CargoReferenceViewModel>(
				[new ObjectModelHeader("CARGO1", ObjectType.Cargo, ObjectSource.Custom, 1)],
				h => new CargoReferenceViewModel(h),
				_ => { });
			if (referenceList.Count != 1)
			{
				throw new InvalidOperationException("ObjectReferenceList did not create its items.");
			}

			if (TypeDescriptor.GetProperties(referenceList[0])[nameof(ObjectModelHeaderViewModel.Name)] is null)
			{
				throw new InvalidOperationException("Reference view-model property metadata missing.");
			}
		});

		Check("reflection factory and view locator metadata", () =>
		{
			var assembly = typeof(BuildingViewModel).Assembly;
			var vmTypes = assembly.GetTypes()
				.Where(t => t.IsClass && !t.IsAbstract
					&& t.BaseType?.IsGenericType == true
					&& t.BaseType.GetGenericTypeDefinition() == typeof(BaseViewModel<>)
					&& t.BaseType.GenericTypeArguments.Single() == typeof(BuildingObject))
				.ToList();
			if (vmTypes.Count == 0 || vmTypes[0].GetConstructor([typeof(BuildingObject)]) is null)
			{
				throw new InvalidOperationException("Object view-model types/constructors were trimmed.");
			}

			foreach (var viewName in new[] { "Gui.Views.FolderTreeView", "Gui.Views.ImageTableView", "Gui.Views.ObjectModelHeaderView" })
			{
				var viewType = Type.GetType(viewName) ?? throw new InvalidOperationException($"View type '{viewName}' was trimmed.");
				if (viewType.GetConstructor(Type.EmptyTypes) is null)
				{
					throw new InvalidOperationException($"View type '{viewName}' lost its parameterless constructor.");
				}
			}
		});

		try
		{
			if (Directory.Exists(workDir))
			{
				Directory.Delete(workDir, recursive: true);
			}
		}
		catch
		{
			// Best-effort cleanup
		}

		Console.WriteLine(failures == 0 ? "SELF-TEST PASSED" : $"SELF-TEST FAILED ({failures} failure(s))");
		return failures == 0 ? 0 : 1;
	}

	static string? FindSampleDat()
	{
		var candidates = new[]
		{
			@"Q:\Games\Locomotion\OriginalObjects\GoG\BLDCTY28.DAT",
			@"Q:\Steam\steamapps\common\Locomotion\ObjData\BLDCTY28.DAT",
			@"Q:\Games\Locomotion\OriginalObjects\GoG\AIRPORT1.DAT",
			@"Q:\Steam\steamapps\common\Locomotion\ObjData\AIRPORT1.DAT",
		};

		foreach (var candidate in candidates)
		{
			if (File.Exists(candidate))
			{
				return candidate;
			}
		}

		return null;
	}
}
