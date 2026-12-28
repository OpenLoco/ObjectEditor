using Definitions.Database;
using Definitions.Identity;
using Definitions.ObjectModels.Types;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;

namespace ObjectService.Identity;

/// <summary>
/// Requirement that the authenticated user may modify the target object (collection-level routes,
/// such as object upload, are permitted for any authenticated caller).
/// </summary>
public class ObjectOwnershipRequirement : IAuthorizationRequirement
{
}

/// <summary>
/// Handles <see cref="ObjectOwnershipRequirement"/> by checking whether the current user owns the
/// object identified by the <c>{id}</c> route value, is linked to any author the object credits, or
/// is an Admin/Curator. Vanilla game objects (LocomotionSteam / LocomotionGoG) are never editable by
/// anyone, including Admins and Curators.
/// </summary>
public class ObjectOwnershipHandler : AuthorizationHandler<ObjectOwnershipRequirement>
{
	private readonly LocoDbContext _db;

	public ObjectOwnershipHandler(LocoDbContext db)
	{
		_db = db;
	}

	protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, ObjectOwnershipRequirement requirement)
	{
		if (context.Resource is not HttpContext httpContext)
		{
			return;
		}

		var routeId = httpContext.Request.RouteValues["id"]?.ToString();
		if (string.IsNullOrEmpty(routeId))
		{
			// Collection-level route (e.g. object upload). Any authenticated caller may create an
			// object; ownership is assigned from the authenticated principal, never from the request.
			context.Succeed(requirement);
			return;
		}

		if (!ulong.TryParse(routeId, out var objectId))
		{
			// Cannot determine the object — deny by default.
			return;
		}

		var obj = await _db.Objects
			.AsNoTracking()
			.Where(x => x.Id == objectId)
			.Select(x => new
			{
				x.OwnerUserId,
				x.ObjectSource,
				AuthorIds = x.Authors.Select(a => a.Id).ToList(),
			})
			.SingleOrDefaultAsync();

		if (obj is null)
		{
			return;
		}

		// Vanilla game objects (original Locomotion assets) can not be edited by anyone.
		if (obj.ObjectSource is ObjectSource.LocomotionSteam or ObjectSource.LocomotionGoG)
		{
			return;
		}

		if (context.User.IsInRole("Admin") || IsCurator(context.User))
		{
			context.Succeed(requirement);
			return;
		}

		var userIdClaim = context.User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
		if (string.IsNullOrEmpty(userIdClaim) || !ulong.TryParse(userIdClaim, out var userId))
		{
			return;
		}

		if (obj.OwnerUserId == userId)
		{
			context.Succeed(requirement);
			return;
		}

		if (obj.AuthorIds.Count == 0)
		{
			return;
		}

		// Any author pseudonym linked to the login user grants edit rights over every object crediting it.
		var linkedAuthorIds = await _db.UserAuthors
			.AsNoTracking()
			.Where(ua => ua.UserId == userId)
			.Select(ua => ua.AuthorId)
			.ToListAsync();

		if (linkedAuthorIds.Any(obj.AuthorIds.Contains))
		{
			context.Succeed(requirement);
		}
	}

	/// <summary>
	/// A Curator is a user holding at least one curation permission (Admin implicitly satisfies every policy).
	/// </summary>
	internal static bool IsCurator(ClaimsPrincipal user)
		=> user.IsInRole("Admin")
			|| user.HasClaim(LocoPermissions.ClaimType, LocoPermissions.TagsManage)
			|| user.HasClaim(LocoPermissions.ClaimType, LocoPermissions.LicenceManage)
			|| user.HasClaim(LocoPermissions.ClaimType, LocoPermissions.AuthorManage);
}