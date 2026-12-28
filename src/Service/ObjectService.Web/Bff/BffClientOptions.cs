namespace ObjectService.Web.Bff;

/// <summary>Confidential BFF client credentials used for the API sign-in handoff exchange.</summary>
public sealed class BffClientOptions
{
	public const string SectionName = "BffClient";

	public string Id { get; set; } = string.Empty;

	public string Secret { get; set; } = string.Empty;
}

/// <summary>Browser-facing BFF settings used for redirects to the public API origin.</summary>
public sealed class BffPublicOptions
{
	public const string SectionName = "Bff";

	public string ApiPublicBaseUrl { get; set; } = string.Empty;
}