namespace Definitions.DTO;

/// <summary>
/// Effective server settings, the configuration defaults they fall back to, and any persisted
/// administrator overrides. Read-only flags may be forced on or off at runtime without a restart;
/// clearing an override restores the configured default.
/// </summary>
public record DtoServerSettings(
	bool FrontendReadOnly,
	bool BackendReadOnly,
	string? MaintenanceMessage,
	bool FrontendReadOnlyDefault,
	bool BackendReadOnlyDefault,
	bool? FrontendReadOnlyOverride,
	bool? BackendReadOnlyOverride);

/// <summary>
/// Update request for <see cref="DtoServerSettings"/>. A <see langword="null"/> read-only value removes
/// that setting's persisted override so the startup configuration default applies again. For
/// <see cref="MaintenanceMessage"/>, <see langword="null"/> removes the persisted override so the
/// configured fallback applies, while an empty or whitespace value explicitly clears the message
/// (including any configured fallback).
/// </summary>
public record DtoServerSettingsUpdate(
	bool? FrontendReadOnly,
	bool? BackendReadOnly,
	string? MaintenanceMessage);
