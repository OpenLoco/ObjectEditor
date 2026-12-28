using System.IO.Compression;
using Common;
using Definitions;
using Definitions.Database;
using Definitions.DTO;
using Definitions.DTO.Mappers;
using Definitions.ObjectModels.Types;
using Definitions.SourceData;
using Microsoft.EntityFrameworkCore;
using ObjectService.RouteHandlers;

namespace ObjectService.Services;

public interface IObjectPackService
{
	Task<IEnumerable<DtoItemPackEntry>> ListPacksAsync(CancellationToken ct);
	Task<IEnumerable<DtoObjectPackListEntry>> ListEntriesAsync(CancellationToken ct);
	Task<IEnumerable<DtoObjectPackListEntry>> ListEntriesForOwnerAsync(UniqueObjectId ownerUserId, CancellationToken ct);
	Task<DtoItemPackDescriptor<DtoObjectEntry>?> GetPackAsync(UniqueObjectId id, UniqueObjectId? callerUserId, CancellationToken ct);
	Task<DtoObjectPackDescriptor?> GetDescriptorAsync(UniqueObjectId id, CancellationToken ct);
	Task<(Stream? Stream, string FileName)> GetPackFileAsync(UniqueObjectId id, CancellationToken ct);
	Task<PackOperationResult<DtoItemPackEntry>> CreatePackAsync(DtoItemPackDescriptor<DtoObjectEntry> request, UniqueObjectId ownerUserId, bool canAssignAnyAuthor, CancellationToken ct);
	Task<PackOperationResult<DtoObjectPackDescriptor>> UpdateAsync(UniqueObjectId id, DtoObjectPackDescriptor request, UniqueObjectId callerUserId, bool canModifyAny, bool canAssignAnyAuthor, CancellationToken ct);
	Task<PackOperationResult<bool>> DeleteAsync(UniqueObjectId id, UniqueObjectId callerUserId, bool canModifyAny, CancellationToken ct);
}

public class ObjectPackService : IObjectPackService
{
	private readonly LocoDbContext _db;
	private readonly ServerFolderManager _sfm;

	public ObjectPackService(LocoDbContext db, ServerFolderManager sfm)
	{
		_db = db;
		_sfm = sfm;
	}

	public async Task<IEnumerable<DtoItemPackEntry>> ListPacksAsync(CancellationToken ct)
	{
		var packs = await _db.ObjectPacks.Include(l => l.Licence).ToListAsync(ct);
		return packs.Select(x => x.ToDtoEntry()).OrderBy(x => x.Name);
	}

	private IQueryable<TblObjectPack> PackListQuery()
		=> _db.ObjectPacks
			.Include(p => p.Licence)
			.Include(p => p.Authors)
			.Include(p => p.Tags)
			.Include(p => p.Objects)
			.AsSplitQuery();

	public async Task<IEnumerable<DtoObjectPackListEntry>> ListEntriesAsync(CancellationToken ct)
	{
		var packs = await PackListQuery().ToListAsync(ct);
		return ProjectListEntries(packs);
	}

	public async Task<IEnumerable<DtoObjectPackListEntry>> ListEntriesForOwnerAsync(UniqueObjectId ownerUserId, CancellationToken ct)
	{
		var packs = await PackListQuery().Where(p => p.OwnerUserId == ownerUserId).ToListAsync(ct);
		return ProjectListEntries(packs);
	}

	private static IEnumerable<DtoObjectPackListEntry> ProjectListEntries(IEnumerable<TblObjectPack> packs)
		=> packs
			.Select(p => new DtoObjectPackListEntry(
				p.Id,
				p.Name,
				p.Description,
				p.UploadedDate,
				p.Licence?.ToDtoEntry(),
				p.Authors.Count,
				p.Tags.Count,
				p.Objects.Count))
			.OrderBy(p => p.Name);

	public async Task<DtoItemPackDescriptor<DtoObjectEntry>?> GetPackAsync(UniqueObjectId id, UniqueObjectId? callerUserId, CancellationToken ct)
	{
		var pack = await _db.ObjectPacks
			.Where(x => x.Id == id)
			.Include(l => l.Licence)
			.Select(x => new ExpandedTblPack<TblObjectPack, TblObject>(x, x.Objects, x.Authors, x.Tags))
			.SingleOrDefaultAsync(ct);

		if (pack is null)
		{
			return null;
		}

		var descriptor = pack.ToDtoDescriptor();
		var ids = descriptor.Items.Select(i => i.Id).ToList();
		if (ids.Count == 0)
		{
			return descriptor;
		}

		var counts = await ObjectLikeLookup.GetCountsAsync(_db, ids, ct);
		var liked = callerUserId is { } uid ? await ObjectLikeLookup.GetLikedIdsAsync(_db, uid, ids, ct) : null;
		return descriptor with
		{
			Items = [.. descriptor.Items.Select(i => i with
			{
				LikeCount = counts.GetValueOrDefault(i.Id),
				LikedByMe = liked?.Contains(i.Id),
			})],
		};
	}

	public async Task<DtoObjectPackDescriptor?> GetDescriptorAsync(UniqueObjectId id, CancellationToken ct)
	{
		var pack = await _db.ObjectPacks
			.Where(x => x.Id == id)
			.Include(x => x.Licence)
			.Include(x => x.Authors)
			.Include(x => x.Tags)
			.Include(x => x.Objects)
			.AsSplitQuery()
			.FirstOrDefaultAsync(ct);

		return pack is null ? null : ToDescriptor(pack);
	}

	public async Task<PackOperationResult<DtoObjectPackDescriptor>> UpdateAsync(
		UniqueObjectId id,
		DtoObjectPackDescriptor request,
		UniqueObjectId callerUserId,
		bool canModifyAny,
		bool canAssignAnyAuthor,
		CancellationToken ct)
	{
		var pack = await _db.ObjectPacks
			.Where(x => x.Id == id)
			.Include(x => x.Licence)
			.Include(x => x.Authors)
			.Include(x => x.Tags)
			.Include(x => x.Objects)
			.AsSplitQuery()
			.FirstOrDefaultAsync(ct);

		if (pack is null)
		{
			return PackOperationResult<DtoObjectPackDescriptor>.NotFound();
		}

		if (!canModifyAny && pack.OwnerUserId != callerUserId)
		{
			return PackOperationResult<DtoObjectPackDescriptor>.Forbidden();
		}

		// Existing author links may be retained by the owner; new links require the author to be linked to the caller.
		var (authorsOk, authors, authorsError) = await ResolveAuthorsAsync(
			request.Authors,
			callerUserId,
			canAssignAnyAuthor,
			[.. pack.Authors.Select(a => a.Id)],
			ct);
		if (!authorsOk)
		{
			return PackOperationResult<DtoObjectPackDescriptor>.InvalidRequest(authorsError!);
		}

		pack.Name = request.Name;
		pack.Description = request.Description;
		pack.CreatedDate = request.CreatedDate;
		pack.ModifiedDate = request.ModifiedDate;

		pack.Licence = request.Licence is null ? null : await _db.Licences.FindAsync([request.Licence.Id], ct);

		pack.Authors.Clear();
		foreach (var author in authors)
		{
			pack.Authors.Add(author);
		}

		pack.Tags.Clear();
		var tagIds = request.Tags.Select(t => t.Id).ToList();
		if (tagIds.Count > 0)
		{
			var tags = await _db.Tags.Where(t => tagIds.Contains(t.Id)).ToListAsync(ct);
			foreach (var tag in tags)
			{
				pack.Tags.Add(tag);
			}
		}

		pack.Objects.Clear();
		var objectIds = request.Objects.Select(o => o.Id).ToList();
		if (objectIds.Count > 0)
		{
			var objects = await _db.Objects.Where(o => objectIds.Contains(o.Id)).ToListAsync(ct);
			foreach (var obj in objects)
			{
				pack.Objects.Add(obj);
			}
		}

		_ = await _db.SaveChangesAsync(ct);
		return PackOperationResult<DtoObjectPackDescriptor>.Ok(ToDescriptor(pack));
	}

	public async Task<PackOperationResult<bool>> DeleteAsync(UniqueObjectId id, UniqueObjectId callerUserId, bool canModifyAny, CancellationToken ct)
	{
		var pack = await _db.ObjectPacks.FindAsync([id], ct);
		if (pack is null)
		{
			return PackOperationResult<bool>.NotFound();
		}

		if (!canModifyAny && pack.OwnerUserId != callerUserId)
		{
			return PackOperationResult<bool>.Forbidden();
		}

		_ = _db.ObjectPacks.Remove(pack);
		_ = await _db.SaveChangesAsync(ct);
		return PackOperationResult<bool>.Ok(true);
	}

	private async Task<(bool Ok, List<TblAuthor> Authors, string? Error)> ResolveAuthorsAsync(
		IEnumerable<DtoAuthorEntry>? requested,
		UniqueObjectId callerUserId,
		bool canAssignAnyAuthor,
		IReadOnlyCollection<UniqueObjectId> existingAuthorIds,
		CancellationToken ct)
	{
		var requestedIds = requested?.Select(a => a.Id).Distinct().ToList() ?? [];
		if (requestedIds.Count == 0)
		{
			return (true, [], null);
		}

		if (!canAssignAnyAuthor)
		{
			var linkedAuthorIds = await _db.UserAuthors
				.AsNoTracking()
				.Where(ua => ua.UserId == callerUserId)
				.Select(ua => ua.AuthorId)
				.ToListAsync(ct);

			if (requestedIds.Any(id => !linkedAuthorIds.Contains(id) && !existingAuthorIds.Contains(id)))
			{
				return (false, [], "You can only assign author pseudonyms linked to your own account.");
			}
		}

		var authors = await _db.Authors.Where(a => requestedIds.Contains(a.Id)).ToListAsync(ct);
		if (authors.Count != requestedIds.Count)
		{
			return (false, [], "One or more selected authors do not exist.");
		}

		return (true, authors, null);
	}

	static DtoObjectPackDescriptor ToDescriptor(TblObjectPack pack)
		=> new(
			pack.Id,
			pack.Name,
			pack.Description,
			pack.CreatedDate,
			pack.ModifiedDate,
			pack.UploadedDate,
			pack.Licence?.ToDtoEntry(),
			[.. pack.Authors.OrderBy(a => a.Name).Select(a => a.ToDtoEntry())],
			[.. pack.Tags.OrderBy(t => t.Name).Select(t => t.ToDtoEntry())],
			[.. pack.Objects.OrderBy(o => o.Name).Select(o => new DtoItemRef(o.Id, o.Name))]);

	public async Task<(Stream? Stream, string FileName)> GetPackFileAsync(UniqueObjectId id, CancellationToken ct)
	{
		var pack = await _db.ObjectPacks.Where(x => x.Id == id).Include(x => x.Objects).ThenInclude(o => o.DatObjects).SingleOrDefaultAsync(ct);
		if (pack == null)
		{
			return (null, string.Empty);
		}

		var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.zip");
		var zipStream = new FileStream(path, FileMode.Create, FileAccess.ReadWrite, FileShare.None, 4096, FileOptions.Asynchronous | FileOptions.DeleteOnClose);
		using (var archive = new ZipArchive(zipStream, ZipArchiveMode.Create, leaveOpen: true))
		{
			foreach (var obj in pack.Objects)
			{
				if (!ObjectAvailabilityRules.IsDownloadable(obj.ObjectSource, obj.Availability))
				{
					continue;
				}

				foreach (var dat in obj.DatObjects)
				{
					if (!_sfm.ObjectIndex.TryFind((dat.DatName, dat.DatChecksum), out var entry) || entry == null)
					{
						continue;
					}

					if (!RouteHelpers.TryGetSafePathUnderRoot(_sfm.ObjectsFolder, entry.FileName, out var fullPath, out var entryName))
					{
						continue;
					}

					if (!File.Exists(fullPath))
					{
						continue;
					}

					await using var fs = File.OpenRead(fullPath);
					var ze = archive.CreateEntry(entryName, CompressionLevel.Optimal);
					await using var es = ze.Open();
					await fs.CopyToAsync(es, ct);
				}
			}
		}
		zipStream.Position = 0;
		var dn = DownloadNameHelper.MakeSafeDownloadFileName(pack.Name, ".zip", "object-pack");
		return (zipStream, dn);
	}

	public async Task<PackOperationResult<DtoItemPackEntry>> CreatePackAsync(
		DtoItemPackDescriptor<DtoObjectEntry> request,
		UniqueObjectId ownerUserId,
		bool canAssignAnyAuthor,
		CancellationToken ct)
	{
		var (authorsOk, authors, authorsError) = await ResolveAuthorsAsync(request.Authors, ownerUserId, canAssignAnyAuthor, [], ct);
		if (!authorsOk)
		{
			return PackOperationResult<DtoItemPackEntry>.InvalidRequest(authorsError!);
		}

		var pack = new TblObjectPack
		{
			Name = request.Name,
			Description = request.Description,
			OwnerUserId = ownerUserId,
		};

		foreach (var author in authors)
		{
			pack.Authors.Add(author);
		}

		if (request.Items?.Count > 0)
		{
			var objectIds = request.Items.Select(i => i.Id).ToList();
			var objects = await _db.Objects.Where(o => objectIds.Contains(o.Id)).ToListAsync(ct);
			foreach (var obj in objects)
			{
				pack.Objects.Add(obj);
			}
		}

		_ = await _db.ObjectPacks.AddAsync(pack, ct);
		_ = await _db.SaveChangesAsync(ct);

		// Reload to get computed columns like UploadedDate
		var created = await _db.ObjectPacks.Include(p => p.Licence).FirstAsync(p => p.Id == pack.Id, ct);
		return PackOperationResult<DtoItemPackEntry>.Ok(created.ToDtoEntry());
	}
}