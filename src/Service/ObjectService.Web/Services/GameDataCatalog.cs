using Definitions;
using Definitions.DTO;
using Definitions.ObjectModels.Types;

namespace ObjectService.Web.Services;

public sealed record GameDataRow(
    ulong Id,
    string Name,
    string? Description,
    DateOnly UploadedDate,
    ObjectSource ObjectSource,
    ObjectAvailability Availability,
    DtoLicenceEntry? Licence,
    int AuthorCount,
    int TagCount);

public sealed record GameDataDescriptor(
    ulong Id,
    string Name,
    string? Description,
    ObjectSource ObjectSource,
    ObjectAvailability Availability,
    DateOnly? CreatedDate,
    DateOnly? ModifiedDate,
    DateOnly UploadedDate,
    DtoLicenceEntry? Licence,
    ICollection<DtoAuthorEntry> Authors,
    ICollection<DtoTagEntry> Tags);

public sealed record GameDataUpdate(
    string Name,
    string? Description,
    ObjectSource ObjectSource,
    DateOnly? CreatedDate,
    DateOnly? ModifiedDate,
    DtoLicenceEntry? Licence,
    ICollection<DtoAuthorEntry> Authors,
    ICollection<DtoTagEntry> Tags);

public sealed class GameDataCategory
{
    public required string Key { get; init; }
    public required string Title { get; init; }
    public required string Singular { get; init; }
    public required string Route { get; init; }
    public required string FileSegment { get; init; }
    public required Func<ObjectServiceApiClient, CancellationToken, Task<IReadOnlyList<GameDataRow>>> ListAsync { get; init; }
    public required Func<ObjectServiceApiClient, ulong, CancellationToken, Task<GameDataDescriptor?>> GetAsync { get; init; }
    public required Func<ObjectServiceApiClient, ulong, GameDataUpdate, CancellationToken, Task<bool>> UpdateAsync { get; init; }
    public required Func<ObjectServiceApiClient, ulong, CancellationToken, Task<bool>> DeleteAsync { get; init; }
}

public static class GameDataCatalog
{
    public static GameDataCategory Music { get; } = new()
    {
        Key = "music",
        Title = "Music",
        Singular = "Music",
        Route = "/music",
        FileSegment = "music",
        ListAsync = async (client, ct) => (await client.ListMusicAsync(ct))
            .Select(m => new GameDataRow(m.Id, m.Name, m.Description, m.UploadedDate, m.ObjectSource, m.Availability, m.Licence, m.AuthorCount, m.TagCount))
            .ToList(),
        GetAsync = async (client, id, ct) =>
        {
            var d = await client.GetMusicAsync(id, ct);
            return d is null ? null : new GameDataDescriptor(d.Id, d.Name, d.Description, d.ObjectSource, d.Availability, d.CreatedDate, d.ModifiedDate, d.UploadedDate, d.Licence, d.Authors, d.Tags);
        },
        UpdateAsync = async (client, id, update, ct) =>
        {
            var existing = await client.GetMusicAsync(id, ct);
            if (existing is null)
            {
                return false;
            }

            var result = await client.UpdateMusicAsync(id, new DtoMusicDescriptor(id, update.Name, update.Description, update.ObjectSource, existing.Availability, update.CreatedDate, update.ModifiedDate, existing.UploadedDate, update.Licence, update.Authors, update.Tags), ct);
            return result is not null;
        },
        DeleteAsync = (client, id, ct) => client.DeleteMusicAsync(id, ct),
    };

    public static GameDataCategory SoundEffects { get; } = new()
    {
        Key = "soundeffects",
        Title = "Sound Effects",
        Singular = "Sound effect",
        Route = "/soundeffects",
        FileSegment = "soundeffects",
        ListAsync = async (client, ct) => (await client.ListSoundEffectsAsync(ct))
            .Select(s => new GameDataRow(s.Id, s.Name, s.Description, s.UploadedDate, s.ObjectSource, s.Availability, s.Licence, s.AuthorCount, s.TagCount))
            .ToList(),
        GetAsync = async (client, id, ct) =>
        {
            var d = await client.GetSoundEffectAsync(id, ct);
            return d is null ? null : new GameDataDescriptor(d.Id, d.Name, d.Description, d.ObjectSource, d.Availability, d.CreatedDate, d.ModifiedDate, d.UploadedDate, d.Licence, d.Authors, d.Tags);
        },
        UpdateAsync = async (client, id, update, ct) =>
        {
            var existing = await client.GetSoundEffectAsync(id, ct);
            if (existing is null)
            {
                return false;
            }

            var result = await client.UpdateSoundEffectAsync(id, new DtoSoundEffectDescriptor(id, update.Name, update.Description, update.ObjectSource, existing.Availability, update.CreatedDate, update.ModifiedDate, existing.UploadedDate, update.Licence, update.Authors, update.Tags), ct);
            return result is not null;
        },
        DeleteAsync = (client, id, ct) => client.DeleteSoundEffectAsync(id, ct),
    };

    public static GameDataCategory Tutorials { get; } = new()
    {
        Key = "tutorials",
        Title = "Tutorials",
        Singular = "Tutorial",
        Route = "/tutorials",
        FileSegment = "tutorials",
        ListAsync = async (client, ct) => (await client.ListTutorialsAsync(ct))
            .Select(t => new GameDataRow(t.Id, t.Name, t.Description, t.UploadedDate, t.ObjectSource, t.Availability, t.Licence, t.AuthorCount, t.TagCount))
            .ToList(),
        GetAsync = async (client, id, ct) =>
        {
            var d = await client.GetTutorialAsync(id, ct);
            return d is null ? null : new GameDataDescriptor(d.Id, d.Name, d.Description, d.ObjectSource, d.Availability, d.CreatedDate, d.ModifiedDate, d.UploadedDate, d.Licence, d.Authors, d.Tags);
        },
        UpdateAsync = async (client, id, update, ct) =>
        {
            var existing = await client.GetTutorialAsync(id, ct);
            if (existing is null)
            {
                return false;
            }

            var result = await client.UpdateTutorialAsync(id, new DtoTutorialDescriptor(id, update.Name, update.Description, update.ObjectSource, existing.Availability, update.CreatedDate, update.ModifiedDate, existing.UploadedDate, update.Licence, update.Authors, update.Tags), ct);
            return result is not null;
        },
        DeleteAsync = (client, id, ct) => client.DeleteTutorialAsync(id, ct),
    };

    public static GameDataCategory Graphics { get; } = new()
    {
        Key = "graphics",
        Title = "Graphics",
        Singular = "Graphics",
        Route = "/graphics",
        FileSegment = "graphics",
        ListAsync = async (client, ct) => (await client.ListGraphicsAsync(ct))
            .Select(g => new GameDataRow(g.Id, g.Name, g.Description, g.UploadedDate, g.ObjectSource, g.Availability, g.Licence, g.AuthorCount, g.TagCount))
            .ToList(),
        GetAsync = async (client, id, ct) =>
        {
            var d = await client.GetGraphicsAsync(id, ct);
            return d is null ? null : new GameDataDescriptor(d.Id, d.Name, d.Description, d.ObjectSource, d.Availability, d.CreatedDate, d.ModifiedDate, d.UploadedDate, d.Licence, d.Authors, d.Tags);
        },
        UpdateAsync = async (client, id, update, ct) =>
        {
            var existing = await client.GetGraphicsAsync(id, ct);
            if (existing is null)
            {
                return false;
            }

            var result = await client.UpdateGraphicsAsync(id, new DtoGraphicsDescriptor(id, update.Name, update.Description, update.ObjectSource, existing.Availability, update.CreatedDate, update.ModifiedDate, existing.UploadedDate, update.Licence, update.Authors, update.Tags), ct);
            return result is not null;
        },
        DeleteAsync = (client, id, ct) => client.DeleteGraphicsAsync(id, ct),
    };

    public static IReadOnlyList<GameDataCategory> All { get; } = [Music, SoundEffects, Tutorials, Graphics];
}