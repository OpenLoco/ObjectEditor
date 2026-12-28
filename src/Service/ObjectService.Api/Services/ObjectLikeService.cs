using Definitions.Database;
using Definitions.DTO;
using Definitions.DTO.Mappers;
using Microsoft.EntityFrameworkCore;
using ObjectService.RouteHandlers;

namespace ObjectService.Services;

public enum ObjectLikeOutcome
{
	Ok,
	NotFound,
}

public record ObjectLikeResult(ObjectLikeOutcome Outcome, int LikeCount = 0, string? ErrorMessage = null);

public interface IObjectLikeService
{
	Task<ObjectLikeResult> LikeAsync(UniqueObjectId userId, UniqueObjectId objectId, CancellationToken ct);
	Task<ObjectLikeResult> UnlikeAsync(UniqueObjectId userId, UniqueObjectId objectId, CancellationToken ct);
	Task<IEnumerable<DtoObjectEntry>> ListLikedAsync(UniqueObjectId userId, CancellationToken ct);
}

/// <summary>Shared batch lookups for like counts and a caller's liked object ids.</summary>
public static class ObjectLikeLookup
{
	public static async Task<Dictionary<UniqueObjectId, int>> GetCountsAsync(LocoDbContext db, IReadOnlyCollection<UniqueObjectId> objectIds, CancellationToken ct)
	{
		if (objectIds.Count == 0)
		{
			return [];
		}

		return await db.UserObjectLikes
			.AsNoTracking()
			.Where(l => objectIds.Contains(l.ObjectId))
			.GroupBy(l => l.ObjectId)
			.Select(g => new { g.Key, Count = g.Count() })
			.ToDictionaryAsync(x => x.Key, x => x.Count, ct);
	}

	public static async Task<HashSet<UniqueObjectId>> GetLikedIdsAsync(LocoDbContext db, UniqueObjectId userId, IReadOnlyCollection<UniqueObjectId> objectIds, CancellationToken ct)
	{
		if (objectIds.Count == 0)
		{
			return [];
		}

		return (await db.UserObjectLikes
			.AsNoTracking()
			.Where(l => l.UserId == userId && objectIds.Contains(l.ObjectId))
			.Select(l => l.ObjectId)
			.ToListAsync(ct)).ToHashSet();
	}
}

public class ObjectLikeService : IObjectLikeService
{
	private readonly LocoDbContext _db;
	private readonly ILogger<ObjectLikeService> _logger;

	public ObjectLikeService(LocoDbContext db, ILogger<ObjectLikeService> logger)
	{
		_db = db;
		_logger = logger;
	}

	public async Task<ObjectLikeResult> LikeAsync(UniqueObjectId userId, UniqueObjectId objectId, CancellationToken ct)
	{
		if (!await _db.Objects.AnyAsync(x => x.Id == objectId, ct))
		{
			return new(ObjectLikeOutcome.NotFound);
		}

		if (!await _db.UserObjectLikes.AnyAsync(l => l.UserId == userId && l.ObjectId == objectId, ct))
		{
			_ = _db.UserObjectLikes.Add(new TblUserObjectLike
			{
				UserId = userId,
				ObjectId = objectId,
				CreatedAtUtc = DateTime.UtcNow,
			});

			try
			{
				_ = await _db.SaveChangesAsync(ct);
			}
			catch (DbUpdateException ex) when (DbExceptionHelpers.IsUniqueConstraintViolation(ex))
			{
				// A concurrent request already recorded the like; liking is idempotent.
				_db.ChangeTracker.Clear();
				_logger.LogDebug(ex, "Concurrent like for object {ObjectId} by user {UserId} was already stored", objectId, userId);
			}
		}

		var count = await _db.UserObjectLikes.AsNoTracking().CountAsync(l => l.ObjectId == objectId, ct);
		return new(ObjectLikeOutcome.Ok, count);
	}

	public async Task<ObjectLikeResult> UnlikeAsync(UniqueObjectId userId, UniqueObjectId objectId, CancellationToken ct)
	{
		if (!await _db.Objects.AnyAsync(x => x.Id == objectId, ct))
		{
			return new(ObjectLikeOutcome.NotFound);
		}

		var existing = await _db.UserObjectLikes.FirstOrDefaultAsync(l => l.UserId == userId && l.ObjectId == objectId, ct);
		if (existing is not null)
		{
			_ = _db.UserObjectLikes.Remove(existing);
			_ = await _db.SaveChangesAsync(ct);
		}

		var count = await _db.UserObjectLikes.AsNoTracking().CountAsync(l => l.ObjectId == objectId, ct);
		return new(ObjectLikeOutcome.Ok, count);
	}

	public async Task<IEnumerable<DtoObjectEntry>> ListLikedAsync(UniqueObjectId userId, CancellationToken ct)
	{
		var ids = await _db.UserObjectLikes
			.AsNoTracking()
			.Where(l => l.UserId == userId)
			.OrderByDescending(l => l.CreatedAtUtc)
			.Select(l => l.ObjectId)
			.ToListAsync(ct);

		if (ids.Count == 0)
		{
			return [];
		}

		var objects = await _db.Objects
			.AsNoTracking()
			.Include(x => x.DatObjects)
			.Where(x => ids.Contains(x.Id))
			.ToListAsync(ct);

		var byId = objects.ToDictionary(x => x.Id);
		var counts = await ObjectLikeLookup.GetCountsAsync(_db, ids, ct);

		return [.. ids
			.Where(byId.ContainsKey)
			.Select(id => byId[id].ToDtoEntry() with { LikeCount = counts.GetValueOrDefault(id), LikedByMe = true })];
	}
}