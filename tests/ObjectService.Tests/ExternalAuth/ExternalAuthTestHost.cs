using Definitions.Database;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ObjectService.Identity.ExternalAuth;
using NUnit.Framework;

namespace Tests.ExternalAuth;

/// <summary>Builds a real Identity + EF Core (in-memory SQLite) host for external-auth unit tests.</summary>
internal sealed class ExternalAuthTestHost : IDisposable
{
	private readonly SqliteConnection _connection;
	private readonly ServiceProvider _provider;
	private readonly IServiceScope _scope;

	private ExternalAuthTestHost(SqliteConnection connection, ServiceProvider provider, IServiceScope scope)
	{
		_connection = connection;
		_provider = provider;
		_scope = scope;
		Db = scope.ServiceProvider.GetRequiredService<LocoDbContext>();
		UserManager = scope.ServiceProvider.GetRequiredService<UserManager<TblUser>>();
		LoginService = new ExternalLoginService(UserManager, scope.ServiceProvider.GetRequiredService<IExternalAuthProviderRegistry>());
	}

	public LocoDbContext Db { get; }

	public UserManager<TblUser> UserManager { get; }

	public ExternalLoginService LoginService { get; }

	public IServiceProvider Services => _scope.ServiceProvider;

	public static IReadOnlyList<IExternalIdentityProvider> DefaultProviders =>
	[
		DiscordExternalIdentityProvider.Instance,
		TestExternalIdentityProvider.Instance,
	];

	public static async Task<ExternalAuthTestHost> CreateAsync(IEnumerable<IExternalIdentityProvider>? providers = null)
	{
		var connection = new SqliteConnection("DataSource=:memory:");
		await connection.OpenAsync();
		var services = new ServiceCollection();
		_ = services.AddLogging(b => b.ClearProviders().SetMinimumLevel(LogLevel.Critical));
		_ = services.AddDbContext<LocoDbContext>(options => options.UseSqlite(connection));
		_ = services
			.AddIdentityCore<TblUser>()
			.AddRoles<TblUserRole>()
			.AddEntityFrameworkStores<LocoDbContext>();
		foreach (var provider in providers ?? DefaultProviders)
		{
			_ = services.AddSingleton(provider);
		}
		_ = services.AddSingleton<IExternalAuthProviderRegistry, ExternalAuthProviderRegistry>();

		var serviceProvider = services.BuildServiceProvider();
		var scope = serviceProvider.CreateScope();
		var db = scope.ServiceProvider.GetRequiredService<LocoDbContext>();
		_ = await db.Database.EnsureCreatedAsync();
		return new ExternalAuthTestHost(connection, serviceProvider, scope);
	}

	public async Task<TblUser> CreateLocalUserAsync(string userName, string? email = null, string? password = "TestPassword123!")
	{
		var user = new TblUser
		{
			UserName = userName,
			Email = email ?? $"{userName.ToLowerInvariant()}@example.com",
			EmailConfirmed = true,
		};
		var result = password is null
			? await UserManager.CreateAsync(user)
			: await UserManager.CreateAsync(user, password);
		Assert.That(result.Succeeded, Is.True, string.Join("; ", result.Errors.Select(e => e.Description)));
		return user;
	}

	public void Dispose()
	{
		_scope.Dispose();
		_provider.Dispose();
		_connection.Dispose();
	}
}
