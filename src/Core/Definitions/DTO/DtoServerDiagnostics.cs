namespace Definitions.DTO;

/// <summary>One entry of the server health report, exposed to development diagnostics.</summary>
public record DtoHealthCheckEntry(string Name, string Status, string? Description);

/// <summary>
/// Development-only, admin-only diagnostics for the Blazor developer panel. Deliberately excludes
/// connection strings and secrets; only the SQLite data source is reported.
/// </summary>
public record DtoServerDiagnostics(
	string Environment,
	string DatabaseProvider,
	string? DatabaseDataSource,
	string HealthStatus,
	string? HealthDescription,
	ICollection<DtoHealthCheckEntry> Checks);
