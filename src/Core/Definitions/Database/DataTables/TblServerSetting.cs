namespace Definitions.Database;

/// <summary>
/// Persisted, admin-managed runtime server setting. Only settings an administrator has explicitly
/// overridden from the web frontend are stored here; anything absent falls back to configuration.
/// </summary>
public class TblServerSetting
{
	public required string Key { get; set; }

	public required string Value { get; set; }
}
