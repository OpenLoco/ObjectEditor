using Definitions.Database;
using Definitions.DTO;
using Microsoft.EntityFrameworkCore;

namespace ObjectService.Services;

/// <summary>
/// Runtime server settings with persisted administrator overrides on top of configured defaults.
/// A missing override always falls back to configuration; this is what lets an administrator change
/// read-only state immediately without a restart while keeping appsettings as the deployment default.
/// </summary>
public interface IServerSettingsService
{
	Task<DtoServerSettings> GetAsync(CancellationToken ct = default);
	Task<DtoServerSettings> UpdateAsync(DtoServerSettingsUpdate request, CancellationToken ct = default);
	Task<DtoServerStatus> GetStatusAsync(CancellationToken ct = default);
	Task<bool> IsBackendReadOnlyAsync(CancellationToken ct = default);
}

public sealed class ServerSettingsService(LocoDbContext db, IConfiguration configuration) : IServerSettingsService
{
	public const string FrontendReadOnlyKey = "FrontendReadOnly";
	public const string BackendReadOnlyKey = "BackendReadOnly";
	public const string MaintenanceMessageKey = "MaintenanceMessage";

	private const string FrontendReadOnlyConfigKey = "ObjectService:FrontendReadOnly";
	private const string BackendReadOnlyConfigKey = "ObjectService:BackendReadOnly";
	private const string MaintenanceMessageConfigKey = "ObjectService:MaintenanceMessage";

	public async Task<DtoServerSettings> GetAsync(CancellationToken ct = default)
	{
		var rows = await db.ServerSettings
			.AsNoTracking()
			.ToDictionaryAsync(x => x.Key, x => x.Value, StringComparer.Ordinal, ct);

		var frontendDefault = configuration.GetValue<bool?>(FrontendReadOnlyConfigKey) ?? false;
		var backendDefault = configuration.GetValue<bool?>(BackendReadOnlyConfigKey) ?? false;
		var frontendOverride = ReadBoolOverride(rows, FrontendReadOnlyKey);
		var backendOverride = ReadBoolOverride(rows, BackendReadOnlyKey);
		// A stored row is authoritative even when empty: an empty value represents an explicit
		// administrator clear, while an absent row falls back to the configured maintenance message.
		var maintenance = rows.TryGetValue(MaintenanceMessageKey, out var stored)
			? (string.IsNullOrWhiteSpace(stored) ? null : stored.Trim())
			: string.IsNullOrWhiteSpace(configuration[MaintenanceMessageConfigKey])
				? null
				: configuration[MaintenanceMessageConfigKey]!.Trim();

		return new DtoServerSettings(
			FrontendReadOnly: frontendOverride ?? frontendDefault,
			BackendReadOnly: backendOverride ?? backendDefault,
			MaintenanceMessage: maintenance,
			FrontendReadOnlyDefault: frontendDefault,
			BackendReadOnlyDefault: backendDefault,
			FrontendReadOnlyOverride: frontendOverride,
			BackendReadOnlyOverride: backendOverride);
	}

	public async Task<DtoServerSettings> UpdateAsync(DtoServerSettingsUpdate request, CancellationToken ct = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		await SetBoolOverrideAsync(FrontendReadOnlyKey, request.FrontendReadOnly, ct);
		await SetBoolOverrideAsync(BackendReadOnlyKey, request.BackendReadOnly, ct);

		var existingMaintenance = await db.ServerSettings.FindAsync([MaintenanceMessageKey], ct);
		if (request.MaintenanceMessage is null)
		{
			// Null removes the persisted override so the configured fallback applies again.
			if (existingMaintenance is not null)
			{
				_ = db.ServerSettings.Remove(existingMaintenance);
			}
		}
		else
		{
			// A non-null (possibly empty) value is an explicit override; empty stores an explicit clear.
			var maintenance = request.MaintenanceMessage.Trim();
			if (existingMaintenance is not null)
			{
				existingMaintenance.Value = maintenance;
			}
			else
			{
				_ = db.ServerSettings.Add(new TblServerSetting { Key = MaintenanceMessageKey, Value = maintenance });
			}
		}

		_ = await db.SaveChangesAsync(ct);
		return await GetAsync(ct);
	}

	public async Task<DtoServerStatus> GetStatusAsync(CancellationToken ct = default)
	{
		var settings = await GetAsync(ct);
		return new DtoServerStatus(settings.FrontendReadOnly, settings.BackendReadOnly, settings.MaintenanceMessage);
	}

	public async Task<bool> IsBackendReadOnlyAsync(CancellationToken ct = default)
	{
		var stored = await db.ServerSettings
			.AsNoTracking()
			.Where(x => x.Key == BackendReadOnlyKey)
			.Select(x => x.Value)
			.FirstOrDefaultAsync(ct);

		return bool.TryParse(stored, out var value)
			? value
			: configuration.GetValue<bool?>(BackendReadOnlyConfigKey) ?? false;
	}

	async Task SetBoolOverrideAsync(string key, bool? value, CancellationToken ct)
	{
		var existing = await db.ServerSettings.FindAsync([key], ct);
		if (value is { } forced)
		{
			if (existing is not null)
			{
				existing.Value = forced ? "true" : "false";
			}
			else
			{
				_ = db.ServerSettings.Add(new TblServerSetting { Key = key, Value = forced ? "true" : "false" });
			}
		}
		else if (existing is not null)
		{
			_ = db.ServerSettings.Remove(existing);
		}
	}

	static bool? ReadBoolOverride(IReadOnlyDictionary<string, string> rows, string key)
		=> rows.TryGetValue(key, out var stored) && bool.TryParse(stored, out var value) ? value : null;
}
