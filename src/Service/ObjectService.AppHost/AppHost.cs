#pragma warning disable ASPIRECONTAINERRUNTIME001
using Aspire.Hosting.Publishing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ObjectService.AppHost.Deployment;

var builder = DistributedApplication.CreateBuilder(args);

var api = builder.AddDotnetProject("objectservice-api", "../ObjectService.Api/ObjectService.Api.csproj")
	.WithExternalHttpEndpoints()
	.WithHttpHealthCheck("/health");

var web = builder.AddDotnetProject("objectservice-web", "../ObjectService.Web/ObjectService.Web.csproj")
	.WithExternalHttpEndpoints()
	.WithHttpHealthCheck("/health")
	.WithEnvironment("Bff__ApiPublicBaseUrl", "https://localhost:7230")
	.WithReference(api)
	.WaitFor(api);

if (builder.ExecutionContext.IsPublishMode)
{
	var options = new DeploymentOptions();
	builder.Configuration.GetSection(DeploymentOptions.SectionName).Bind(options);
	options.Initialize(FindRepositoryRoot(builder.Environment.ContentRootPath));
	options.Validate();
	Directory.CreateDirectory(options.ResolvedImagesDirectory);

	builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
	{
		["ASPIRE_CONTAINER_RUNTIME"] = "ssh",
	});
	builder.Services.AddKeyedSingleton<IContainerRuntime>("ssh", (services, _) =>
		new SshContainerRuntime(options, services.GetRequiredService<ILogger<SshContainerRuntime>>()));

	var compose = builder.AddDockerComposeEnvironment("env").WithDashboard(false);
	var (jwtKey, adminPassword) = DeploymentComposeExtensions.AddDeploymentParameters(builder);
	DeploymentComposeExtensions.ConfigureObjectServiceDeployment(compose, api, web, jwtKey, adminPassword, options);
}

builder.Build().Run();

static string FindRepositoryRoot(string contentRootPath)
{
	foreach (var startPath in new[] { contentRootPath, AppContext.BaseDirectory })
	{
		var directory = new DirectoryInfo(Path.GetFullPath(startPath));
		while (directory is not null)
		{
			if (File.Exists(Path.Combine(directory.FullName, "ObjectEditor.slnx"))
				|| Directory.Exists(Path.Combine(directory.FullName, ".git"))
				|| File.Exists(Path.Combine(directory.FullName, ".git")))
			{
				return directory.FullName;
			}

			directory = directory.Parent;
		}
	}

	throw new InvalidOperationException(
		"Unable to locate the repository root from the AppHost content root or base directory. "
		+ "Run 'aspire deploy' from a checkout of the ObjectEditor repository.");
}