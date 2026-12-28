using Definitions.Database;
using Definitions.DTO.Identity;
using Definitions.Identity;
using Definitions.Web;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using ObjectService.Identity.ExternalAuth;
using ObjectService.Services;
using System.Security.Claims;
using System.Text;
using System.Text.Json;

namespace ObjectService.RouteHandlers;

/// <summary>
/// Self-service account routes for the signed-in user, mounted under <c>/v2/identity/manage</c>
/// alongside ASP.NET Identity's own manage endpoints (<c>manage/info</c>, <c>manage/2fa</c>).
/// These act on the caller's own account, so they are identity concerns and deliberately live here
/// rather than in the admin-only <c>/v2/users</c> database-administration area.
/// </summary>
public static class IdentityManageRouteHandler
{
	/// <summary>
	/// Maps the self-service account routes onto the identity route group (which is already mounted
	/// under <c>/v2/identity</c> and carries the "Identity" tag).
	/// </summary>
	public static void MapRoutes(IEndpointRouteBuilder identityGroup)
	{
		// Always require an authenticated user: these routes act on the caller's own account.
		var manage = identityGroup
			.MapGroup(Routes.Manage)
			.RequireAuthorization();

		_ = manage.MapGet(Routes.Me, GetCurrentUserAsync);
		_ = manage.MapPut(Routes.Profile, UpdateDisplayNameAsync);
		_ = manage.MapDelete(Routes.Account, DeleteAccountAsync);
		// The identity route group already carries the auth rate-limit policy.
		_ = manage.MapGet(Routes.Export, ExportAccountAsync);
	}

	static async Task<IResult> GetCurrentUserAsync(
		HttpContext httpContext,
		[FromServices] UserManager<TblUser> userManager,
		[FromServices] LocoDbContext db,
		CancellationToken ct)
	{
		var userId = GetCurrentUserId(httpContext);
		if (!userId.HasValue)
		{
			return Results.Unauthorized();
		}

		var user = await userManager.FindByIdAsync(userId.Value.ToString());
		if (user is null)
		{
			return Results.NotFound();
		}

		var currentUser = await CurrentUserMapper.ToCurrentUserAsync(user, userManager, db, ct);
		httpContext.Response.Headers.CacheControl = "no-store";
		return Results.Ok(currentUser);
	}

	static async Task<IResult> UpdateDisplayNameAsync(HttpContext httpContext, [FromBody] DtoUserEntry request, [FromServices] IUserService svc, CancellationToken ct)
	{
		var userId = GetCurrentUserId(httpContext);
		return userId.HasValue
			? ToResult(await svc.UpdateDisplayNameAsync(userId.Value, request.UserName, ct))
			: Results.Unauthorized();
	}

	static async Task<IResult> DeleteAccountAsync(HttpContext httpContext, [FromServices] IUserService svc, CancellationToken ct)
	{
		var userId = GetCurrentUserId(httpContext);
		return userId.HasValue
			? ToResult(await svc.DeleteAsync(userId.Value, ct))
			: Results.Unauthorized();
	}

	static async Task<IResult> ExportAccountAsync(HttpContext httpContext, [FromServices] IAccountExportService svc, CancellationToken ct)
	{
		var userId = GetCurrentUserId(httpContext);
		if (!userId.HasValue)
		{
			return Results.Unauthorized();
		}

		var export = await svc.ExportAsync(userId.Value, ct);
		if (export is null)
		{
			return Results.NotFound();
		}

		httpContext.Response.Headers.CacheControl = "no-store";
		var json = JsonSerializer.Serialize(export, JsonSerializerOptions.Web);
		return Results.File(
			Encoding.UTF8.GetBytes(json),
			"application/json",
			$"openloco-account-export-{DateTime.UtcNow:yyyyMMdd}.json");
	}

	static UniqueObjectId? GetCurrentUserId(HttpContext context)
		=> ulong.TryParse(context.User.FindFirst(ClaimTypes.NameIdentifier)?.Value, out var id) ? id : null;

	static IResult ToResult<T>(UserOperationResult<T> result)
	{
		if (result.Success)
		{
			return Results.Ok(result.Value);
		}

		return result.StatusCode == StatusCodes.Status404NotFound
			? Results.NotFound()
			: Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
	}
}