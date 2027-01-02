using Definitions.DTO;
using Definitions.Web;
using Microsoft.AspNetCore.Mvc;
using ObjectService.RouteHandlers.TableHandlers;
using ObjectService.Services;

namespace ObjectService.RouteHandlers;

public static class RouteBuilderExtensions
{
	public static IEndpointConventionBuilder MapApiRoutes(this IEndpointRouteBuilder endpoints)
	{
		var v2 = endpoints.MapGroup(Routes.Prefix);
		var config = endpoints.ServiceProvider.GetRequiredService<IConfiguration>();

		// Public read-only routes (guest + authenticated can read)
		var publicGroup = v2.MapGroup(string.Empty);
		MapHandler(new AuthorRouteHandler(), publicGroup, config);
		MapHandler(new TagRouteHandler(), publicGroup, config);
		MapHandler(new LicenceRouteHandler(), publicGroup, config);
		MapHandler(new ObjectRouteHandler(), publicGroup, config);
		MapHandler(new ObjectMissingRouteHandler(), publicGroup, config);
		MapHandler(new ScenarioRouteHandler(), publicGroup, config);
		MapHandler(new ScenarioPackRouteHandler(), publicGroup, config);
		MapHandler(new MusicRouteHandler(), publicGroup, config);
		MapHandler(new SoundEffectsRouteHandler(), publicGroup, config);
		MapHandler(new TutorialsRouteHandler(), publicGroup, config);
		MapHandler(new GraphicsRouteHandler(), publicGroup, config);
		MapHandler(new ObjectPackRouteHandler(), publicGroup, config);

		// Public capability route. Clients (e.g. the Object Editor) query this to discover whether
		// the server is in read-only mode before attempting writes that would otherwise be rejected.
		_ = publicGroup.MapGet(Routes.Server + Routes.Status, async ([FromServices] IServerSettingsService settings, CancellationToken ct) =>
			Results.Ok(await settings.GetStatusAsync(ct)));

		// Authenticated write routes for general data (any authenticated user)
		var authGroup = v2.MapGroup(string.Empty).RequireAuthorization();
		MapWriteHandler(new ObjectMissingRouteHandler(), authGroup, config);
		MapWriteHandler(new ScenarioRouteHandler(), authGroup, config);
		MapWriteHandler(new MusicRouteHandler(), authGroup, config);
		MapWriteHandler(new SoundEffectsRouteHandler(), authGroup, config);
		MapWriteHandler(new TutorialsRouteHandler(), authGroup, config);
		MapWriteHandler(new GraphicsRouteHandler(), authGroup, config);
		// Pack writes: any authenticated user may create a pack (ownership is assigned from the caller);
		// update/delete enforce owner-or-modify-permission inside the pack services.
		MapWriteHandler(new ScenarioPackRouteHandler(), authGroup, config);
		MapWriteHandler(new ObjectPackRouteHandler(), authGroup, config);

		// Authenticated listings of the caller's own packs and liked objects.
		_ = authGroup.MapGet(Routes.MeObjectPacks, ObjectPackRouteHandler.ListMineAsync).WithTags("ObjectPacks");
		_ = authGroup.MapGet(Routes.MeScenarioPacks, ScenarioPackRouteHandler.ListMineAsync).WithTags("ScenarioPacks");
		_ = authGroup.MapGet(Routes.MeLikes, ObjectRouteHandler.ListLikedAsync).WithTags("Objects");
		// Curator write routes for metadata (requires Curator policy or Admin)
		var curatorGroup = v2.MapGroup(string.Empty).RequireAuthorization("Curator");
		MapWriteHandler(new AuthorRouteHandler(), curatorGroup, config);
		MapWriteHandler(new TagRouteHandler(), curatorGroup, config);
		MapWriteHandler(new LicenceRouteHandler(), curatorGroup, config);

		// Object write routes (create/edit/delete require ownership or admin)
		var ownerGroup = v2.MapGroup(string.Empty).RequireAuthorization("CanEditObject");
		MapWriteHandler(new ObjectRouteHandler(), ownerGroup, config);

		// Identity routes: reads need any authenticated user, writes are admin-only. Identity/role
		// maintenance is explicitly allowed even when BackendReadOnly is enabled.
		MapHandler(new UserRouteHandler(), authGroup, config);
		MapHandler(new RoleRouteHandler(), authGroup, config);
		var adminGroup = v2.MapGroup(string.Empty).RequireAuthorization("AdminOnly");
		MapWriteHandler(new UserRouteHandler(), adminGroup, config, allowWhenReadOnly: true);
		MapWriteHandler(new RoleRouteHandler(), adminGroup, config, allowWhenReadOnly: true);

		// Admin-only runtime server settings, always reachable so read-only mode can be turned back off.
		ServerSettingsRouteHandler.MapRoutes(v2);

		return v2;
	}

	private static void MapHandler(ITableRouteHandler handler, IEndpointRouteBuilder group, IConfiguration config)
		=> BaseTableRouteHandler.MapRoutes(handler, group, config);

	private static void MapWriteHandler(ITableRouteHandler handler, IEndpointRouteBuilder group, IConfiguration config, string? createPolicy = null, string? modifyPolicy = null, bool allowWhenReadOnly = false)
		=> BaseTableRouteHandler.MapWriteRoutes(handler, group, config, createPolicy, modifyPolicy, allowWhenReadOnly);
}
