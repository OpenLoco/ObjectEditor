namespace ObjectService.Web.Bff;

/// <summary>Claim types added by the web BFF on top of the identity claims from the API.</summary>
public static class BffClaimTypes
{
	/// <summary>Identifies the server-side BFF session backing the cookie.</summary>
	public const string SessionId = "sid";

	/// <summary>Present when the signed-in user has confirmed their email address.</summary>
	public const string EmailConfirmed = "email_confirmed";
}