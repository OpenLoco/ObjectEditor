using Definitions;
using Definitions.Database;
using Definitions.ObjectModels.Types;
using Microsoft.AspNetCore.OutputCaching;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using NUnit.Framework;
using ObjectService;
using ObjectService.Services;

namespace ObjectService.Tests;

/// <summary>
/// Unit coverage for the availability override service, including eviction of the output-cached
/// object image responses whenever effective availability changes.
/// </summary>
[TestFixture]
public class ObjectAvailabilityServiceTests
{
	private sealed class RecordingOutputCacheStore : IOutputCacheStore
	{
		public List<string> EvictedTags { get; } = [];

		public ValueTask<byte[]?> GetAsync(string key, CancellationToken cancellationToken)
			=> ValueTask.FromResult<byte[]?>(null);

		public ValueTask SetAsync(string key, byte[] value, string[]? tags, TimeSpan validFor, CancellationToken cancellationToken)
			=> ValueTask.CompletedTask;

		public ValueTask EvictByTagAsync(string tag, CancellationToken cancellationToken)
		{
			EvictedTags.Add(tag);
			return ValueTask.CompletedTask;
		}
	}

	static async Task<(LocoDbContext Db, SqliteConnection Connection, ServerFolderManager Sfm, string Root)> CreateContextAsync()
	{
		var root = Directory.CreateTempSubdirectory("availability-service-test").FullName;
		var sfm = await ServerFolderManager.CreateAsync(root);
		var connection = new SqliteConnection("DataSource=:memory:");
		await connection.OpenAsync();
		var options = new DbContextOptionsBuilder<LocoDbContext>()
			.UseSqlite(connection)
			.Options;
		var db = new LocoDbContext(options);
		_ = await db.Database.EnsureCreatedAsync();
		db.Objects.AddRange(
			new TblObject { Id = 1, Name = "custom-one", ObjectType = ObjectType.Vehicle, ObjectSource = ObjectSource.Custom, Availability = ObjectAvailability.Available },
			new TblObject { Id = 2, Name = "custom-two", ObjectType = ObjectType.Vehicle, ObjectSource = ObjectSource.Custom, Availability = ObjectAvailability.Available });
		_ = await db.SaveChangesAsync();
		return (db, connection, sfm, root);
	}

	[Test]
	public async Task SetOverride_EvictsObjectImageOutputCacheTag()
	{
		var (db, connection, sfm, root) = await CreateContextAsync();
		try
		{
			await using (db)
			await using (connection)
			{
				var store = new RecordingOutputCacheStore();
				var service = new ObjectAvailabilityService(db, sfm, store);

				var result = await service.SetOverrideAsync(1, false, CancellationToken.None);

				Assert.That(result.Success, Is.True);
				Assert.That(store.EvictedTags, Is.EqualTo(new[] { ObjectImageOutputCache.Tag }));
			}
		}
		finally
		{
			Directory.Delete(root, recursive: true);
		}
	}

	[Test]
	public async Task BulkSetOverride_EvictsObjectImageOutputCacheTagOnce()
	{
		var (db, connection, sfm, root) = await CreateContextAsync();
		try
		{
			await using (db)
			await using (connection)
			{
				var store = new RecordingOutputCacheStore();
				var service = new ObjectAvailabilityService(db, sfm, store);

				var result = await service.BulkSetOverrideAsync([1, 2], true, CancellationToken.None);

				Assert.That(result.Success, Is.True);
				Assert.That(store.EvictedTags, Is.EqualTo(new[] { ObjectImageOutputCache.Tag }));
			}
		}
		finally
		{
			Directory.Delete(root, recursive: true);
		}
	}
}
