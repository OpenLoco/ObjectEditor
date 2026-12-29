namespace ObjectService.Web.Bff;

/// <summary>Names and lifetimes shared by the BFF cookie authentication pieces.</summary>
public static class BffAuthenticationDefaults
{
	public const string SchemeName = "BffSession";
	public const string SessionCookieName = "objectservice.session";
	public static readonly TimeSpan SessionLifetime = TimeSpan.FromDays(7);
}