using Definitions.Database;
using Definitions.ObjectModels.Objects.Cargo;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Logging.Abstractions;
using NUnit.Framework;
using ObjectService.Identity;
using System.Data;

namespace ObjectService.Tests.Integration;

/// <summary>
/// Verifies the migration baseline behaves correctly for the three database states we care about:
/// brand new, created before migrations were adopted (no <c>__EFMigrationsHistory</c>), and already
/// migration-managed.
/// </summary>
[TestFixture]
public class DatabaseMigrationTests
{
	static string CreateTempDbPath()
	{
		var dir = Path.Combine(Path.GetTempPath(), $"migration-test-{Guid.NewGuid():N}");
		_ = Directory.CreateDirectory(dir);
		return Path.Combine(dir, "loco.db");
	}

	static void CleanUp(string dbPath)
	{
		SqliteConnection.ClearAllPools();
		var dir = Path.GetDirectoryName(dbPath);
		if (dir is not null && Directory.Exists(dir))
		{
			Directory.Delete(dir, recursive: true);
		}
	}

	static LocoDbContext CreateContext(string dbPath)
		=> new(new DbContextOptionsBuilder<LocoDbContext>()
			.UseSqlite($"Data Source={dbPath}")
			.Options);

	/// <summary>
	/// Reproduces a database created before migrations were adopted: the schema exactly as of the
	/// baseline migration, but with no <c>__EFMigrationsHistory</c> table. (Using
	/// <c>EnsureCreated</c> here would build the <em>current</em> model, which diverges from the
	/// baseline as soon as a later migration changes a column.)
	/// </summary>
	static async Task CreateLegacyDatabaseAsync(string dbPath)
	{
		await using var legacy = CreateContext(dbPath);

		await legacy.Database
			.GetService<IMigrator>()
			.MigrateAsync(MigrationInitializer.GetBaselineMigrationId(legacy));

		await legacy.Database.ExecuteSqlRawAsync($"DROP TABLE \"{MigrationInitializer.HistoryTableName}\"");
	}

	static async Task<HashSet<string>> GetTableNamesAsync(LocoDbContext db)
	{
		var names = await db.Database
			.SqlQueryRaw<string>("SELECT name AS \"Value\" FROM sqlite_master WHERE type = 'table'")
			.ToListAsync();

		return new HashSet<string>(names, StringComparer.OrdinalIgnoreCase);
	}

	static async Task<List<string>> GetHistoryRowsAsync(LocoDbContext db)
		=> await db.Database
			.SqlQueryRaw<string>($"SELECT \"MigrationId\" AS \"Value\" FROM \"{MigrationInitializer.HistoryTableName}\"")
			.ToListAsync();

	/// <summary>
	/// Inserts a row using the schema currently in the database. Required columns without a supplied value
	/// receive a harmless fallback so tests only need to specify the columns relevant to the assertion.
	/// </summary>
	static async Task InsertRowAsync(LocoDbContext db, string table, Dictionary<string, object?> values)
	{
		var connection = db.Database.GetDbConnection();
		var closeConnection = connection.State != ConnectionState.Open;
		if (closeConnection)
		{
			await connection.OpenAsync();
		}

		try
		{
			var columns = new List<(string Name, string Type, bool NotNull, bool IsPrimaryKey, string? DefaultValue)>();
			using (var info = connection.CreateCommand())
			{
				info.CommandText = $"PRAGMA table_info(\"{table}\")";
				using var reader = await info.ExecuteReaderAsync();
				while (await reader.ReadAsync())
				{
					columns.Add((
						reader.GetString(1),
						reader.GetString(2),
						reader.GetInt64(3) != 0,
						reader.GetInt64(5) != 0,
						reader.IsDBNull(4) ? null : reader.GetString(4)));
				}
			}

			var names = new List<string>();
			var parameters = new List<SqliteParameter>();
			foreach (var column in columns)
			{
				if (values.TryGetValue(column.Name, out var supplied))
				{
					names.Add(column.Name);
					parameters.Add(new SqliteParameter($"@p{parameters.Count}", supplied ?? DBNull.Value));
					continue;
				}

				if (column.IsPrimaryKey || column.DefaultValue is not null || !column.NotNull)
				{
					continue;
				}

				object fallback = column.Type.Contains("INT", StringComparison.OrdinalIgnoreCase) ? 0L
					: column.Type.Contains("BLOB", StringComparison.OrdinalIgnoreCase) ? Array.Empty<byte>()
					: column.Type.Contains("json", StringComparison.OrdinalIgnoreCase) ? "{}"
					: "test";

				names.Add(column.Name);
				parameters.Add(new SqliteParameter($"@p{parameters.Count}", fallback));
			}

			using var command = connection.CreateCommand();
			command.CommandText = $"INSERT INTO \"{table}\" ({string.Join(", ", names.Select(n => $"\"{n}\""))}) VALUES ({string.Join(", ", names.Select((_, i) => $"@p{i}"))})";
			command.Parameters.AddRange(parameters.ToArray());
			await command.ExecuteNonQueryAsync();
		}
		finally
		{
			if (closeConnection)
			{
				await connection.CloseAsync();
			}
		}
	}

	[Test]
	public async Task CleanModelTerminologyMigration_PreservesLegacyObjectData()
	{
		const string previousMigration = "20261228125618_ObjectTypeCompleteness";
		const string buildingComponents = """{"BuildingHeights":[1,2],"BuildingAnimations":[{"NumFrames":4,"AnimationSpeed":1},{"NumFrames":8,"AnimationSpeed":2}],"BuildingVariations":[[0,1],[0,1,1]]}""";
		const string cargoPassengers = """{"Name":"PASS","ObjectType":17,"ObjectSource":0,"DatChecksum":1}""";
		const string cargoMail = """{"Name":"MAIL","ObjectType":18,"ObjectSource":0,"DatChecksum":2}""";
		const string cargoCoal = """{"Name":"COAL","ObjectType":15,"ObjectSource":0,"DatChecksum":3}""";

		var dbPath = CreateTempDbPath();
		try
		{
			await using (var db = CreateContext(dbPath))
			{
				await db.Database.GetService<IMigrator>().MigrateAsync(previousMigration);

				await InsertRowAsync(db, "Objects", new() { ["Id"] = 1L, ["Name"] = "TESTBLDG" });
				await InsertRowAsync(db, "Objects", new() { ["Id"] = 2L, ["Name"] = "TESTIND" });
				await InsertRowAsync(db, "Objects", new() { ["Id"] = 3L, ["Name"] = "TESTSND" });
				await InsertRowAsync(db, "Objects", new() { ["Id"] = 4L, ["Name"] = "TESTVEH" });

				await InsertRowAsync(db, "ObjBuilding", new()
				{
					["ParentId"] = 1L,
					["BuildingComponents"] = buildingComponents,
					["ProducedQuantity"] = "[12,34]",
					["ProducedCargoType"] = $"[{cargoPassengers},{cargoMail}]",
					["ConsumedCargoType"] = $"[{cargoCoal}]",
					["ProducedCargoQuantity"] = "[5,6]",
					["ConsumedCargoQuantity"] = "[7,8]",
					["ElevatorHeightSequences"] = """["AQID","BAU="]""",
				});

				await InsertRowAsync(db, "ObjIndustry", new()
				{
					["ParentId"] = 2L,
					["Buildings"] = "[3,1]",
					["AnimationSequences"] = "[[1,2],[3],[4,5,6],[]]",
					["BuildingComponents"] = buildingComponents,
					["RandomAnimations"] = "[]",
					["InitialProductionRate"] = "[]",
					["ProducedCargo"] = "[]",
					["RequiredCargo"] = "[]",
					["WallTypes"] = "[]",
				});

				await InsertRowAsync(db, "ObjSound", new()
				{
					["ParentId"] = 3L,
					["ShouldLoop"] = 1L,
					["Volume"] = 12345L,
					["SoundObjectData"] = """{"Var00":1,"Offset":8,"Length":6,"PcmHeader":{"WaveFormatTag":1,"Channels":2,"SampleRate":22050,"AverageBytesPerSecond":44100,"BlockAlign":2,"BitsPerSample":16,"ExtraSize":0}}""",
					["NumUnkStructs"] = 1L,
					["UnkData"] = new byte[16],
					["PcmData"] = new byte[] { 1, 2, 3, 4, 5, 6 },
				});

				await InsertRowAsync(db, "ObjVehicle", new()
				{
					["ParentId"] = 4L,
					["MaxCargo"] = "[100,0]",
					["CompatibleCargoCategories"] = "[[1,2],[]]",
					["NumCarComponents"] = 0L,
					["NumSimultaneousCargoTypes"] = 1L,
					["CompatibleVehicles"] = "[]",
					["RequiredTrackExtras"] = "[]",
					["CarComponents"] = "[]",
					["BodySprites"] = "[]",
					["BogieSprites"] = "[]",
					["CargoTypeSpriteOffsets"] = "{}",
					["ParticleEmitters"] = "[]",
					["StartSounds"] = "[]",
					["CrossingSounds"] = "[]",
				});

				await db.Database.MigrateAsync();
			}

			SqliteConnection.ClearAllPools();
			await using var migrated = CreateContext(dbPath);

			var building = await migrated.Set<TblObjectBuilding>().SingleAsync();
			var industry = await migrated.Set<TblObjectIndustry>().SingleAsync();
			var sound = await migrated.Set<TblObjectSound>().SingleAsync();
			var vehicle = await migrated.Set<TblObjectVehicle>().SingleAsync();

			using (Assert.EnterMultipleScope())
			{
				Assert.That(building.ProducedCargo, Has.Count.EqualTo(2));
				Assert.That(building.ProducedCargo[0].Cargo.Name, Is.EqualTo("PASS"));
				Assert.That(building.ProducedCargo[0].Cargo.DatChecksum, Is.EqualTo(1u));
				Assert.That(building.ProducedCargo[0].ProductionThreshold, Is.EqualTo(12));
				Assert.That(building.ProducedCargo[0].Quantity, Is.EqualTo(5));
				Assert.That(building.ProducedCargo[1].Cargo.Name, Is.EqualTo("MAIL"));
				Assert.That(building.ProducedCargo[1].Cargo.DatChecksum, Is.EqualTo(2u));
				Assert.That(building.ProducedCargo[1].ProductionThreshold, Is.EqualTo(34));
				Assert.That(building.ProducedCargo[1].Quantity, Is.EqualTo(6));

				Assert.That(building.ConsumedCargo, Has.Count.EqualTo(1));
				Assert.That(building.ConsumedCargo[0].Cargo.Name, Is.EqualTo("COAL"));
				Assert.That(building.ConsumedCargo[0].Cargo.DatChecksum, Is.EqualTo(3u));
				Assert.That(building.ConsumedCargo[0].Quantity, Is.EqualTo(7));

				Assert.That(building.ElevatorHeightSequences, Has.Count.EqualTo(2));
				Assert.That(building.ElevatorHeightSequences[0].Heights, Is.EqualTo(new byte[] { 1, 2, 3 }));
				Assert.That(building.ElevatorHeightSequences[1].Heights, Is.EqualTo(new byte[] { 4, 5 }));

				Assert.That(building.BuildingComponents.BuildingHeights, Is.EqualTo(new byte[] { 1, 2 }));
				Assert.That(building.BuildingComponents.BuildingVariations, Has.Count.EqualTo(2));
				Assert.That(building.BuildingComponents.BuildingVariations[0].PartIndices, Is.EqualTo(new byte[] { 0, 1 }));
				Assert.That(building.BuildingComponents.BuildingVariations[1].PartIndices, Is.EqualTo(new byte[] { 0, 1, 1 }));

				Assert.That(industry.BuildingTypes, Is.EqualTo(new byte[] { 3, 1 }));
				Assert.That(industry.AnimationSequences, Has.Count.EqualTo(4));
				Assert.That(industry.AnimationSequences[0].Frames, Is.EqualTo(new byte[] { 1, 2 }));
				Assert.That(industry.AnimationSequences[2].Frames, Is.EqualTo(new byte[] { 4, 5, 6 }));
				Assert.That(industry.AnimationSequences[3].Frames, Is.Empty);
				Assert.That(industry.BuildingComponents.BuildingVariations[1].PartIndices, Is.EqualTo(new byte[] { 0, 1, 1 }));

				Assert.That(sound.Loop, Is.True);
				Assert.That(sound.Volume, Is.EqualTo(12345u));
				Assert.That(sound.Format.WaveFormatTag, Is.EqualTo(1));
				Assert.That(sound.Format.Channels, Is.EqualTo(2));
				Assert.That(sound.Format.SampleRate, Is.EqualTo(22050));
				Assert.That(sound.Format.AverageBytesPerSecond, Is.EqualTo(44100));
				Assert.That(sound.Format.BlockAlign, Is.EqualTo(2));
				Assert.That(sound.Format.BitsPerSample, Is.EqualTo(16));
				Assert.That(sound.PcmData, Is.EqualTo(new byte[] { 1, 2, 3, 4, 5, 6 }));

				Assert.That(vehicle.CargoSlots, Has.Count.EqualTo(1));
				Assert.That(vehicle.CargoSlots[0].MaxCargo, Is.EqualTo(100));
				Assert.That(vehicle.CargoSlots[0].Categories, Is.EqualTo(new[] { (CargoCategory)1, (CargoCategory)2 }));
			}
		}
		finally
		{
			CleanUp(dbPath);
		}
	}

	[Test]
	public void ModelHasNoPendingModelChanges()
	{
		var dbPath = CreateTempDbPath();
		try
		{
			using var db = CreateContext(dbPath);

			Assert.That(db.Database.HasPendingModelChanges(), Is.False, "The EF model changed without a matching migration; add a migration and update the model snapshot.");
		}
		finally
		{
			CleanUp(dbPath);
		}
	}

	[Test]
	public async Task Migrate_CreatesFullSchemaForFreshDatabase()
	{
		var dbPath = CreateTempDbPath();
		try
		{
			await using var db = CreateContext(dbPath);

			await MigrationInitializer.EnsureBaselineHistoryAsync(db, NullLogger.Instance);
			await db.Database.MigrateAsync();

			var tables = await GetTableNamesAsync(db);

			using (Assert.EnterMultipleScope())
			{
				Assert.That(tables, Does.Contain("Objects"));
				Assert.That(tables, Does.Contain("ScenarioPacks"));
				Assert.That(tables, Does.Contain("Music"));
				Assert.That(tables, Does.Contain("SoundEffects"));
				Assert.That(tables, Does.Contain("Tutorials"));
				Assert.That(tables, Does.Contain("Graphics"));
				Assert.That(tables, Does.Contain("UserAuthors"));
				Assert.That(tables, Does.Contain("UserObjectLikes"));
				Assert.That(tables, Does.Contain("IdentityHandoffCodes"));
				Assert.That(tables, Does.Contain(MigrationInitializer.HistoryTableName));
				Assert.That(await db.Database.GetPendingMigrationsAsync(), Is.Empty);
			}
		}
		finally
		{
			CleanUp(dbPath);
		}
	}

	[Test]
	public async Task EnsureBaselineHistoryAsync_DoesNotTouchBrandNewDatabase()
	{
		var dbPath = CreateTempDbPath();
		try
		{
			await using var db = CreateContext(dbPath);
			await db.Database.OpenConnectionAsync();

			await MigrationInitializer.EnsureBaselineHistoryAsync(db, NullLogger.Instance);

			// Nothing to seed - Migrate() will create the schema from the baseline.
			Assert.That(await GetTableNamesAsync(db), Does.Not.Contain(MigrationInitializer.HistoryTableName));
		}
		finally
		{
			CleanUp(dbPath);
		}
	}

	[Test]
	public async Task EnsureBaselineHistoryAsync_SeedsBaselineForLegacyDatabase()
	{
		var dbPath = CreateTempDbPath();
		try
		{
			await CreateLegacyDatabaseAsync(dbPath);

			await using (var legacy = CreateContext(dbPath))
			{
				Assert.That(await GetTableNamesAsync(legacy), Does.Not.Contain(MigrationInitializer.HistoryTableName));
			}

			await using var db = CreateContext(dbPath);
			var baseline = MigrationInitializer.GetBaselineMigrationId(db);
			Assert.That(baseline, Is.Not.Null);

			await MigrationInitializer.EnsureBaselineHistoryAsync(db, NullLogger.Instance);

			using (Assert.EnterMultipleScope())
			{
				Assert.That(await GetHistoryRowsAsync(db), Is.EqualTo(new[] { baseline }));
			}

			// Migrate() must now be a no-op that leaves the existing schema in place.
			await db.Database.MigrateAsync();

			var tables = await GetTableNamesAsync(db);
			using (Assert.EnterMultipleScope())
			{
				Assert.That(tables, Does.Contain("Objects"));
				Assert.That(tables, Does.Contain("ScenarioPacks"));
				Assert.That(await db.Database.GetPendingMigrationsAsync(), Is.Empty);
			}
		}
		finally
		{
			CleanUp(dbPath);
		}
	}

	[Test]
	public async Task EnsureBaselineHistoryAsync_IsIdempotent()
	{
		var dbPath = CreateTempDbPath();
		try
		{
			await CreateLegacyDatabaseAsync(dbPath);

			await using var db = CreateContext(dbPath);

			await MigrationInitializer.EnsureBaselineHistoryAsync(db, NullLogger.Instance);
			await MigrationInitializer.EnsureBaselineHistoryAsync(db, NullLogger.Instance);

			Assert.That(await GetHistoryRowsAsync(db), Has.Count.EqualTo(1));
		}
		finally
		{
			CleanUp(dbPath);
		}
	}

	[Test]
	public async Task EnsureBaselineHistoryAsync_IsNoOpWhenAlreadyMigrated()
	{
		var dbPath = CreateTempDbPath();
		try
		{
			await using var db = CreateContext(dbPath);
			await db.Database.MigrateAsync();

			var before = await GetHistoryRowsAsync(db);

			await MigrationInitializer.EnsureBaselineHistoryAsync(db, NullLogger.Instance);

			Assert.That(await GetHistoryRowsAsync(db), Is.EqualTo(before));
		}
		finally
		{
			CleanUp(dbPath);
		}
	}

	[Test]
	public async Task Migrate_CopiesAssociatedAuthorIdIntoUserAuthors_AndDropsOldColumn()
	{
		var dbPath = CreateTempDbPath();
		try
		{
			const string preMigration = "20261005013708_GameDataFileAvailability";
			await using (var pre = CreateContext(dbPath))
			{
				await pre.Database.GetService<IMigrator>().MigrateAsync(preMigration);
				await pre.Database.ExecuteSqlRawAsync("INSERT INTO \"Authors\" (\"Id\", \"Name\") VALUES (42, 'Old Author')");
				await pre.Database.ExecuteSqlRawAsync(
					"""
					INSERT INTO "AspNetUsers"
						("Id", "UserName", "NormalizedUserName", "Email", "NormalizedEmail", "EmailConfirmed",
						 "PasswordHash", "SecurityStamp", "ConcurrencyStamp", "PhoneNumber", "PhoneNumberConfirmed",
						 "TwoFactorEnabled", "LockoutEnd", "LockoutEnabled", "AccessFailedCount", "AssociatedAuthorId")
					VALUES (7, 'olduser', 'OLDUSER', NULL, NULL, 0, NULL, 'stamp', 'concurrency', NULL, 0, 0, NULL, 0, 0, 42)
					""");
			}

			await using var db = CreateContext(dbPath);
			await db.Database.MigrateAsync();

			var linkedAuthors = await db.Database
				.SqlQueryRaw<ulong>("SELECT \"AuthorId\" AS \"Value\" FROM \"UserAuthors\" WHERE \"UserId\" = 7")
				.ToListAsync();
			var linkedUsers = await db.Database
				.SqlQueryRaw<ulong>("SELECT \"UserId\" AS \"Value\" FROM \"UserAuthors\" WHERE \"AuthorId\" = 42")
				.ToListAsync();
			var columns = await db.Database
				.SqlQueryRaw<string>("SELECT name AS \"Value\" FROM pragma_table_info('AspNetUsers')")
				.ToListAsync();

			using (Assert.EnterMultipleScope())
			{
				Assert.That(linkedAuthors, Is.EqualTo(new ulong[] { 42 }));
				Assert.That(linkedUsers, Is.EqualTo(new ulong[] { 7 }));
				Assert.That(columns, Does.Not.Contain("AssociatedAuthorId"));
				Assert.That(await db.UserAuthors.CountAsync(), Is.EqualTo(1));
				Assert.That(await db.Database.GetPendingMigrationsAsync(), Is.Empty);
			}
		}
		finally
		{
			CleanUp(dbPath);
		}
	}
}
