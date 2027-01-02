namespace Definitions.Web;

public static class Routes
{
	// game data
	public const string Objects = "/objects";
	public const string Scenarios = "/scenarios";
	public const string Music = "/music";
	public const string SoundEffects = "/soundeffects";
	public const string Tutorials = "/tutorials";
	public const string Graphics = "/graphics";

	// reference data
	public const string Authors = "/authors";
	public const string Tags = "/tags";
	public const string Licences = "/licences";

	// extra sub-routes
	public const string File = "/file";
	public const string Images = "/images";
	public const string ImageId = "/{imageId:int}";
	public const string ImageMetadata = "/metadata";
	public const string Missing = "/missing";
	public const string Mine = "/mine";
	public const string Availability = "/availability";
	public const string Bulk = "/bulk";

	// packs
	public const string ObjectPacks = "/objectpacks";
	public const string ScenarioPacks = "/scenariopacks";

	// Users (database administration of user records)
	public const string Users = "/users";
	public const string Roles = "/roles";
	public const string Detail = "/detail";
	public const string ClaimsSubRoute = "/claims";
	public const string Lockout = "/lockout";
	public const string EmailConfirmed = "/email-confirmed";
	public const string PasswordReset = "/password-reset";

	// ASP.NET Identity's built-in API plus the self-service account routes for the signed-in user,
	// mounted under Routes.Prefix + Routes.Identity.
	public const string Identity = "/identity";
	public const string IdentityRegister = Identity + "/register";
	public const string IdentityLogin = Identity + "/login";
	public const string IdentityLogout = Identity + "/logout";
	public const string IdentityRefresh = Identity + "/refresh";
	public const string IdentityConfirmEmail = Identity + "/confirmEmail";
	public const string IdentityResendConfirmationEmail = Identity + "/resendConfirmationEmail";
	public const string IdentityForgotPassword = Identity + "/forgotPassword";
	public const string IdentityResetPassword = Identity + "/resetPassword";
	public const string Manage = "/manage";
	public const string Profile = "/profile";
	public const string Account = "/account";
	public const string Export = "/export";
	public const string IdentityManage = Identity + Manage;
	public const string IdentityManageInfo = IdentityManage + "/info";
	public const string IdentityManageMe = IdentityManage + "/me";
	public const string IdentityManageProfile = IdentityManage + Profile;
	public const string IdentityManageAccount = IdentityManage + Account;
	public const string IdentityDevLogin = Identity + "/dev-login";
	public const string Me = "/me";

	// External (OAuth2) sign-in providers and the BFF handoff flow, under /v2/identity/external.
	public const string External = "/external";
	public const string Providers = "/providers";
	public const string Challenge = "/challenge";
	public const string Callback = "/callback";
	public const string Link = "/link";
	public const string Exchange = "/exchange";
	public const string IdentityExternal = Identity + External;
	public const string IdentityExternalProviders = IdentityExternal + Providers;
	public const string IdentityExternalExchange = IdentityExternal + Exchange;
	public const string IdentityManageProviders = IdentityManage + Providers;
	public const string IdentityManageExport = IdentityManage + Export;

	// Likes and the signed-in user's own packs.
	public const string Like = "/like";
	public const string MeLikes = Me + "/likes";
	public const string MeObjectPacks = Me + ObjectPacks;
	public const string MeScenarioPacks = Me + ScenarioPacks;
	public const string UserAuthors = Authors;
	public const string UserAuthorRoute = Authors + "/{authorId:int}";

	// system
	public const string Prefix = "/v2";
	public const string ResourceRoute = "/{id:int}";
	public const string Descriptor = "/descriptor";
	public const string Server = "/server";
	public const string Status = "/status";
	public const string Settings = "/settings";
	public const string ServerSettings = Server + Settings;
	public const string Diagnostics = "/diagnostics";
	public const string ServerDiagnostics = Server + Diagnostics;

}
