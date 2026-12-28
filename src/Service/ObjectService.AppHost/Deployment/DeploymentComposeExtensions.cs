#pragma warning disable ASPIREPIPELINES003
using System.Globalization;
using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Docker;
using Aspire.Hosting.Docker.Resources.ComposeNodes;
using Aspire.Hosting.Docker.Resources.ServiceNodes;
using Aspire.Hosting.Dotnet;
using Aspire.Hosting.Publishing;

namespace ObjectService.AppHost.Deployment;

internal static class DeploymentComposeExtensions
{
	public const string ApiImageEnvironmentName = "OBJECTSERVICE_API_IMAGE";
	public const string WebImageEnvironmentName = "OBJECTSERVICE_WEB_IMAGE";
	public const string ApiPortEnvironmentName = "OBJECTSERVICE_API_PORT";
	public const string WebPortEnvironmentName = "OBJECTSERVICE_WEB_PORT";

	private const string ApiResourceName = "objectservice-api";
	private const string WebResourceName = "objectservice-web";
	private const string LoopbackAddress = "127.0.0.1";

	public static (IResourceBuilder<ParameterResource> JwtKey, IResourceBuilder<ParameterResource> AdminPassword) AddDeploymentParameters(
		IDistributedApplicationBuilder builder)
	{
		var jwtKey = builder.AddParameter(DeploymentSecrets.JwtKeyParameterName, secret: true);
		var adminPassword = builder.AddParameter(DeploymentSecrets.AdminPasswordParameterName, secret: true);
		return (jwtKey, adminPassword);
	}

	public static void ConfigureObjectServiceDeployment(
		IResourceBuilder<DockerComposeEnvironmentResource> compose,
		IResourceBuilder<DotnetProjectResource> api,
		IResourceBuilder<DotnetProjectResource> web,
		IResourceBuilder<ParameterResource> jwtKey,
		IResourceBuilder<ParameterResource> adminPassword,
		DeploymentOptions options)
	{
		var apiEnvironment = new Dictionary<string, string>(StringComparer.Ordinal)
		{
			["ASPNETCORE_ENVIRONMENT"] = "Production",
			["ASPNETCORE_FORWARDEDHEADERS_ENABLED"] = "false",
			["ASPNETCORE_HTTP_PORTS"] = options.ApiContainerPort.ToString(CultureInfo.InvariantCulture),
			["ConnectionStrings__SQLiteConnection"] = options.ApiConnectionString,
			["ObjectService__RootFolder"] = "/data",
			["ObjectService__PaletteMapFile"] = "/config/palette.png",
			["ObjectService__ShowScalar"] = options.ShowScalar ? "true" : "false",
			["ObjectService__EnableFileWatcher"] = options.EnableFileWatcher ? "true" : "false",
		};
		if (!string.IsNullOrWhiteSpace(options.AdminEmail))
		{
			apiEnvironment["AdminUser__Email"] = options.AdminEmail;
		}

		if (!string.IsNullOrWhiteSpace(options.AdminUsername))
		{
			apiEnvironment["AdminUser__Username"] = options.AdminUsername;
		}

		api.PublishAsDockerComposeService((_, service) =>
		{
			ConfigureService(service, options.RestartPolicy, options.ApiHostPort, options.ApiContainerPort, options.ContainerUser);
			foreach (var (name, value) in apiEnvironment)
			{
				service.Environment[name] = value;
			}

			service.Volumes.Add(new Volume
			{
				Name = "data",
				Type = "bind",
				Source = options.HostDataDirectory,
				Target = "/data",
			});
			service.Volumes.Add(new Volume
			{
				Name = "palette",
				Type = "bind",
				Source = options.HostPaletteFile,
				Target = "/config/palette.png",
				ReadOnly = true,
			});
		});

		// Materialize the parameter references so Aspire captures and resolves their values.
		// The values are validated and quoted by SshContainerRuntime before upload; keeping
		// the actual dangling ParameterResource sources avoids duplicating parameter resolution.
		_ = api.WithEnvironment("JwtSettings__Key", jwtKey);
		_ = api.WithEnvironment("AdminUser__Password", adminPassword);

		web.PublishAsDockerComposeService((_, service) =>
		{
			ConfigureService(service, options.RestartPolicy, options.WebHostPort, options.WebContainerPort, options.ContainerUser);
			service.Environment["ASPNETCORE_ENVIRONMENT"] = "Production";
			service.Environment["ASPNETCORE_FORWARDEDHEADERS_ENABLED"] = "false";
			service.Environment["ASPNETCORE_HTTP_PORTS"] = options.WebContainerPort.ToString(CultureInfo.InvariantCulture);
		});

		ConfigureArchiveBuild(api, options.ApiArchivePath, ApiResourceName, options.ResolvedImageTag);
		ConfigureArchiveBuild(web, options.WebArchivePath, WebResourceName, options.ResolvedImageTag);

		compose.ConfigureEnvFile(environment =>
		{
			SetStatic(environment, ApiImageEnvironmentName, options.ApiImageName, "API container image");
			SetStatic(environment, WebImageEnvironmentName, options.WebImageName, "Web container image");
			SetStatic(environment, ApiPortEnvironmentName, options.ApiContainerPort.ToString(CultureInfo.InvariantCulture), "API container port");
			SetStatic(environment, WebPortEnvironmentName, options.WebContainerPort.ToString(CultureInfo.InvariantCulture), "Web container port");

			EnsureParameterCaptured(environment, DeploymentSecrets.JwtKeyEnvironmentName, "JwtSettings:Key");
			EnsureParameterCaptured(environment, DeploymentSecrets.AdminPasswordEnvironmentName, "AdminUser:Password");
		});
	}

	private static void ConfigureService(
		Service service,
		string restartPolicy,
		int hostPort,
		int containerPort,
		string containerUser)
	{
		service.Restart = restartPolicy;
		service.PullPolicy = "never";
		service.Ports.Clear();
		service.Ports.Add($"{LoopbackAddress}:{hostPort}:{containerPort}");
		if (!string.IsNullOrWhiteSpace(containerUser))
		{
			service.User = containerUser;
		}
	}

	private static void ConfigureArchiveBuild(
		IResourceBuilder<DotnetProjectResource> resource,
		string archivePath,
		string imageName,
		string imageTag)
	{
		resource.WithContainerBuildOptions(context =>
		{
			if (!context.ExecutionContext.IsPublishMode)
			{
				return;
			}

			context.Destination = ContainerImageDestination.Archive;
			context.OutputPath = archivePath;
			context.ImageFormat = ContainerImageFormat.Docker;
			context.TargetPlatform = ContainerTargetPlatform.LinuxAmd64;
			context.LocalImageName = imageName;
			context.LocalImageTag = imageTag;
		});
	}

	private static void SetStatic(
		IDictionary<string, CapturedEnvironmentVariable> environment,
		string name,
		string value,
		string description)
	{
		environment[name] = new CapturedEnvironmentVariable
		{
			Name = name,
			Description = description,
			DefaultValue = value,
			Source = null,
		};
	}

	private static void EnsureParameterCaptured(
		IDictionary<string, CapturedEnvironmentVariable> environment,
		string name,
		string parameterName)
	{
		if (!environment.TryGetValue(name, out var captured) || captured.Source is not ParameterResource)
		{
			throw new InvalidOperationException(
				$"The deployment parameter for {parameterName} was not captured by Aspire as environment variable '{name}'. "
				+ "Check the parameter reference wiring in AppHost.");
		}
	}
}
