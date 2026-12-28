using Microsoft.AspNetCore.Components;

namespace ObjectService.Web.Bff;

/// <summary>A one-time flash message persisted across a redirect, shown on the next page render.</summary>
public sealed record FlashMessage(string Message, bool IsError);

/// <summary>
/// Redirects safely after static SSR form posts, guarding against open redirects and optionally
/// persisting a one-time status message for the next page render.
/// </summary>
public sealed class IdentityRedirectManager(NavigationManager navigationManager)
{
	internal const string StatusCookieName = "ObjectService.Identity.StatusMessage";
	private const string ErrorPrefix = "e:";
	private const string SuccessPrefix = "s:";

	public void RedirectTo(string? uri)
	{
		navigationManager.NavigateTo(NormalizeLocalUri(uri), forceLoad: true);
	}

	public void RedirectTo(string uri, Dictionary<string, object?> queryParameters)
	{
		navigationManager.NavigateTo(navigationManager.GetUriWithQueryParameters(NormalizeLocalUri(uri), queryParameters), forceLoad: true);
	}

	private string NormalizeLocalUri(string? uri)
	{
		if (string.IsNullOrEmpty(uri))
		{
			return "/";
		}

		if (uri.StartsWith("//", StringComparison.Ordinal) || uri.StartsWith("/\\", StringComparison.Ordinal))
		{
			return "/";
		}

		if (uri.StartsWith('/'))
		{
			return uri;
		}

		if (Uri.TryCreate(uri, UriKind.Absolute, out var absolute)
			&& Uri.TryCreate(navigationManager.BaseUri, UriKind.Absolute, out var baseUri)
			&& baseUri.IsBaseOf(absolute))
		{
			return "/" + navigationManager.ToBaseRelativePath(uri);
		}

		if (Uri.TryCreate(uri, UriKind.Relative, out _) && !uri.Contains(':'))
		{
			return "/" + uri;
		}

		return "/";
	}

	public void RedirectToWithStatus(string uri, string message, HttpContext context, bool isError = false)
	{
		// Response.Cookies.Append URL-encodes the value, so store the raw payload.
		var payload = (isError ? ErrorPrefix : SuccessPrefix) + message;
		context.Response.Cookies.Append(StatusCookieName, payload, new CookieOptions
		{
			Path = "/",
			SameSite = SameSiteMode.Strict,
			HttpOnly = true,
			IsEssential = true,
			MaxAge = TimeSpan.FromSeconds(30),
			Secure = context.Request.IsHttps,
		});

		RedirectTo(uri);
	}

	public void RedirectToCurrentPage() => RedirectTo(navigationManager.Uri);

	public void RedirectToCurrentPageWithStatus(string message, HttpContext context, bool isError = false)
		=> RedirectToWithStatus(navigationManager.Uri, message, context, isError);

	public static FlashMessage? ReadStatus(HttpContext? context)
	{
		if (context is null || !context.Request.Cookies.TryGetValue(StatusCookieName, out var payload) || string.IsNullOrWhiteSpace(payload))
		{
			return null;
		}

		context.Response.Cookies.Delete(StatusCookieName, new CookieOptions { Path = "/" });
		var decoded = Uri.UnescapeDataString(payload);
		var isError = decoded.StartsWith(ErrorPrefix, StringComparison.Ordinal);
		var message = isError || decoded.StartsWith(SuccessPrefix, StringComparison.Ordinal)
			? decoded[2..]
			: decoded;

		return string.IsNullOrWhiteSpace(message) ? null : new FlashMessage(message, isError);
	}
}