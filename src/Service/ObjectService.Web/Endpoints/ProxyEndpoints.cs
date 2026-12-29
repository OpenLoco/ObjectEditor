using System.Net;
using Definitions.Web;
using Microsoft.AspNetCore.Antiforgery;
using ObjectService.Web.Bff;

namespace ObjectService.Web.Endpoints;

public static class ProxyEndpoints
{
	public static void Map(WebApplication app)
	{
		MapBffEndpoints(app);
		BffAuthEndpoints.Map(app);
		MapApiDocumentationProxy(app);
		MapFileProxy(app);
	}

	private static void MapBffEndpoints(WebApplication app)
	{
		app.MapGet("/bff/health", async (ObjectServiceApiClient api, CancellationToken ct) =>
			Results.Ok(new HealthResponse(await api.IsHealthyAsync(ct)))).AllowAnonymous();

		app.MapGet("/bff/status", async (ObjectServiceApiClient api, CancellationToken ct) =>
		{
			try
			{
				return Results.Ok(await api.GetServerStatusAsync(ct));
			}
			catch (Exception ex)
			{
				return ToProblem(ex);
			}
		}).AllowAnonymous();

		if (app.Environment.IsDevelopment())
		{
			app.MapGet("/bff/diagnostics", async (ObjectServiceApiClient api, CancellationToken ct) =>
			{
				try
				{
					return Results.Ok(await api.GetServerDiagnosticsAsync(ct));
				}
				catch (Exception ex)
				{
					return ToProblem(ex);
				}
			}).RequireAuthorization("AdminOnly");

			app.MapPost("/bff/dev-login", async (HttpContext context, BffAccountService accounts, IAntiforgery antiforgery) =>
			{
				if (!await ValidateAntiforgeryAsync(context, antiforgery))
				{
					return Results.BadRequest();
				}

				try
				{
					var returnUrl = context.Request.HasFormContentType
						? (await context.Request.ReadFormAsync(context.RequestAborted))["returnUrl"].ToString()
						: null;
					_ = await accounts.DevLoginAsync(context.RequestAborted);
					return Results.LocalRedirect(GetLocalUrl(returnUrl, "/account/manage"));
				}
				catch (ApiException ex)
				{
					return Results.LocalRedirect($"/account/login?mode=login&error=dev_login_failed&devError={Uri.EscapeDataString(ex.Message)}");
				}
			}).AllowAnonymous();
		}

		app.MapPost("/bff/logout", async (HttpContext context, BffAccountService accounts, IAntiforgery antiforgery) =>
		{
			if (!await ValidateAntiforgeryAsync(context, antiforgery))
			{
				return Results.BadRequest();
			}

			accounts.SignOut();
			return Results.LocalRedirect("/");
		}).AllowAnonymous();
	}

	internal static void MapApiDocumentationProxy(WebApplication app)
	{
		app.MapGet("/api", async (HttpContext context, ObjectServiceApiClient api, CancellationToken ct) =>
		{
			// Scalar emits relative asset URLs, so the documentation page must be served from a
			// directory URL. Redirect /api to /api/ before proxying (the API does the same).
			if (!context.Request.Path.Value!.EndsWith('/'))
			{
				return Results.LocalRedirect($"/api/{context.Request.QueryString}");
			}

			return await ProxyRawAsync(context, api, ct);
		}).AllowAnonymous();
		app.MapGet("/api/{**path}", (HttpContext context, ObjectServiceApiClient api, CancellationToken ct) => ProxyRawAsync(context, api, ct)).AllowAnonymous();
		app.MapGet("/openapi/{**path}", (HttpContext context, ObjectServiceApiClient api, CancellationToken ct) => ProxyRawAsync(context, api, ct)).AllowAnonymous();
		// Raw read-only passthrough used by "Open JSON" links; authenticated API reads still require a bearer token.
		app.MapGet("/v2/{**path}", (HttpContext context, ObjectServiceApiClient api, CancellationToken ct) => ProxyRawAsync(context, api, ct)).AllowAnonymous();
	}

	private static void MapFileProxy(WebApplication app)
	{
		MapFile(app, "/files/objects/{id}/file", id => $"{Routes.Prefix}{Routes.Objects}/{id}{Routes.File}");
		MapFile(app, "/files/objects/{id}/images.zip", id => $"{Routes.Prefix}{Routes.Objects}/{id}{Routes.Images}");
		MapFile(app, "/files/objectpacks/{id}/file", id => $"{Routes.Prefix}{Routes.ObjectPacks}/{id}{Routes.File}");
		MapFile(app, "/files/scenariopacks/{id}/file", id => $"{Routes.Prefix}{Routes.ScenarioPacks}/{id}{Routes.File}");
		MapFile(app, "/files/scenarios/{id}/file", id => $"{Routes.Prefix}{Routes.Scenarios}/{id}{Routes.File}");
		MapFile(app, "/files/music/{id}/file", id => $"{Routes.Prefix}{Routes.Music}/{id}{Routes.File}");
		MapFile(app, "/files/soundeffects/{id}/file", id => $"{Routes.Prefix}{Routes.SoundEffects}/{id}{Routes.File}");
		MapFile(app, "/files/tutorials/{id}/file", id => $"{Routes.Prefix}{Routes.Tutorials}/{id}{Routes.File}");
		MapFile(app, "/files/graphics/{id}/file", id => $"{Routes.Prefix}{Routes.Graphics}/{id}{Routes.File}");
		app.MapGet("/files/objects/{id}/images/{imageId:int}", (string id, int imageId, HttpContext context, ObjectServiceApiClient api, CancellationToken ct) =>
		{
			if (!ulong.TryParse(id, out var objectId))
			{
				return Task.FromResult<IResult>(Results.NotFound());
			}

			return ProxyFileAsync(context, api, $"{Routes.Prefix}{Routes.Objects}/{objectId}{Routes.Images}/{imageId}", ct);
		}).AllowAnonymous();

		static void MapFile(WebApplication app, string pattern, Func<ulong, string> apiPath)
			=> app.MapGet(pattern, (string id, HttpContext context, ObjectServiceApiClient api, CancellationToken ct) =>
			{
				if (!ulong.TryParse(id, out var entityId))
				{
					return Task.FromResult<IResult>(Results.NotFound());
				}

				return ProxyFileAsync(context, api, apiPath(entityId), ct);
			}).AllowAnonymous();
	}

	private static async Task<IResult> ProxyRawAsync(HttpContext context, ObjectServiceApiClient api, CancellationToken ct)
	{
		try
		{
			return new ProxyResponseResult(await api.GetRawAsync($"{context.Request.Path}{context.Request.QueryString}", null, ct));
		}
		catch (Exception ex)
		{
			return ToProblem(ex);
		}
	}

	private static async Task<IResult> ProxyFileAsync(HttpContext context, ObjectServiceApiClient api, string apiPath, CancellationToken ct)
	{
		var ifNoneMatch = context.Request.Headers.IfNoneMatch.ToString();
		try
		{
			return new ProxyResponseResult(await api.GetRawAsync(apiPath, string.IsNullOrEmpty(ifNoneMatch) ? null : ifNoneMatch, ct));
		}
		catch (Exception ex)
		{
			return ToProblem(ex);
		}
	}

	internal static async Task<bool> ValidateAntiforgeryAsync(HttpContext context, IAntiforgery antiforgery)
	{
		try
		{
			await antiforgery.ValidateRequestAsync(context);
			return true;
		}
		catch (AntiforgeryValidationException)
		{
			return false;
		}
	}

	internal static string GetLocalUrl(string? candidate, string fallback)
		=> !string.IsNullOrEmpty(candidate)
			&& candidate.StartsWith('/')
			&& !candidate.StartsWith("//", StringComparison.Ordinal)
			&& !candidate.StartsWith("/\\", StringComparison.Ordinal)
				? candidate
				: fallback;

	internal static IResult ToProblem(Exception ex) => ex switch
	{
		ApiException api => Results.Problem(api.Message, statusCode: (int)api.StatusCode),
		HttpRequestException => Results.Problem("The Object Service API is unavailable.", statusCode: StatusCodes.Status502BadGateway),
		TaskCanceledException => Results.Problem("The Object Service API request timed out.", statusCode: StatusCodes.Status504GatewayTimeout),
		_ => Results.Problem("An unexpected error occurred.", statusCode: StatusCodes.Status500InternalServerError),
	};

	private sealed record HealthResponse(bool Healthy);

	private sealed class ProxyResponseResult(HttpResponseMessage response) : IResult
	{
		public async Task ExecuteAsync(HttpContext httpContext)
		{
			using (response)
			{
				httpContext.Response.StatusCode = (int)response.StatusCode;
				if (response.Headers.ETag is { } etag)
				{
					httpContext.Response.Headers.ETag = etag.ToString();
				}

				if (response.Headers.CacheControl is { } cacheControl)
				{
					httpContext.Response.Headers.CacheControl = cacheControl.ToString();
				}

				if (response.StatusCode == HttpStatusCode.NotModified)
				{
					return;
				}

				if (response.Content.Headers.ContentType is { } contentType)
				{
					httpContext.Response.ContentType = contentType.ToString();
				}

				if (response.Content.Headers.ContentDisposition is { } disposition)
				{
					httpContext.Response.Headers.ContentDisposition = disposition.ToString();
				}

				if (response.Content.Headers.ContentLength is { } contentLength)
				{
					httpContext.Response.ContentLength = contentLength;
				}

				if (response.Content.Headers.LastModified is { } lastModified)
				{
					httpContext.Response.Headers.LastModified = lastModified.ToString("R");
				}

				await using var stream = await response.Content.ReadAsStreamAsync(httpContext.RequestAborted);
				await stream.CopyToAsync(httpContext.Response.Body, httpContext.RequestAborted);
			}
		}
	}
}