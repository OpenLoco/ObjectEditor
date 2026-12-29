using System.Globalization;
using System.Text.RegularExpressions;

namespace ObjectService.AppHost.Deployment;

public sealed partial class DeploymentOptions
{
	public const string SectionName = "Deployment";

	public string SshHost { get; set; } = "192.168.1.155";

	public string SshUser { get; set; } = string.Empty;

	public int SshPort { get; set; } = 22;

	public string SshKeyPath { get; set; } = string.Empty;

	public string SshHostKeyChecking { get; set; } = "accept-new";

	public bool UseSudo { get; set; } = true;

	public string RemoteDirectory { get; set; } = "/opt/objectservice";

	public string RemoteComposeProjectName { get; set; } = "objectservice";

	public int WebHostPort { get; set; }

	public int ApiHostPort { get; set; } = 8081;

	public int WebContainerPort { get; set; } = 8080;

	public int ApiContainerPort { get; set; } = 8080;

	public string LocalOutputPath { get; set; } = "artifacts/aspire-deploy";

	public string ImageTag { get; set; } = string.Empty;

	public string HostDataDirectory { get; set; } = "/opt/objectservice/data";

	public string HostPaletteFile { get; set; } = "/opt/objectservice/config/palette.png";

	public string ContainerUser { get; set; } = "1654:1654";

	public string LegacySystemdUnit { get; set; } = "objectservice.service";

	public bool CutoverConfirmed { get; set; }

	public bool CloudflaredRequired { get; set; } = true;

	public string CloudflaredProcessName { get; set; } = "cloudflared";

	public string CloudflaredConfigPath { get; set; } = string.Empty;

	public string PublicHealthUrl { get; set; } = string.Empty;

	public int HealthTimeoutSeconds { get; set; } = 120;

	public int ConnectTimeoutSeconds { get; set; } = 15;

	public int MinimumFreeDiskMegabytes { get; set; } = 1024;

	public string WebHealthPath { get; set; } = "/health";

	public string ApiHealthPath { get; set; } = "/health";

	public bool EnableFileWatcher { get; set; } = true;

	public bool ShowScalar { get; set; } = true;

	public string AdminEmail { get; set; } = string.Empty;

	public string AdminUsername { get; set; } = string.Empty;

	public string RestartPolicy { get; set; } = "unless-stopped";

	public string ResolvedArtifactsDirectory { get; private set; } = string.Empty;

	public string ResolvedImageTag { get; private set; } = string.Empty;

	public string ResolvedImagesDirectory => Path.Combine(ResolvedArtifactsDirectory, "images");

	public string ApiArchivePath => Path.Combine(ResolvedImagesDirectory, $"objectservice-api-{ResolvedImageTag}.tar");

	public string WebArchivePath => Path.Combine(ResolvedImagesDirectory, $"objectservice-web-{ResolvedImageTag}.tar");

	public string ApiImageName => $"objectservice-api:{ResolvedImageTag}";

	public string WebImageName => $"objectservice-web:{ResolvedImageTag}";

	public string ApiConnectionString => "Data Source=/data/loco.db";

	public void Initialize(string repositoryRoot)
	{
		var localOutputPath = LocalOutputPath?.Trim() ?? string.Empty;
		var normalized = localOutputPath.Replace('\\', '/');
		if (string.IsNullOrWhiteSpace(normalized)
			|| Path.IsPathRooted(localOutputPath)
			|| normalized.StartsWith('/')
			|| normalized.Split('/', StringSplitOptions.RemoveEmptyEntries).Any(segment => segment == ".."))
		{
			throw new InvalidOperationException(
				$"Deployment:{nameof(LocalOutputPath)} must be a relative path inside the repository (for example 'artifacts/aspire-deploy').");
		}

		ResolvedArtifactsDirectory = Path.GetFullPath(Path.Combine(repositoryRoot, localOutputPath));
		ResolvedImageTag = string.IsNullOrWhiteSpace(ImageTag)
			? DateTime.UtcNow.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture)
			: ImageTag.Trim();
	}

	public void Validate()
	{
		var errors = new List<string>();

		if (string.IsNullOrWhiteSpace(SshHost) || !SafeHostRegex().IsMatch(SshHost))
		{
			errors.Add("Deployment:SshHost must be an IP address or hostname without spaces or shell characters.");
		}

		if (string.IsNullOrWhiteSpace(SshUser) || !SafeUserRegex().IsMatch(SshUser))
		{
			errors.Add("Deployment:SshUser is required and must be a valid Linux user name (it cannot start with '-').");
		}

		if (SshPort is < 1 or > 65535)
		{
			errors.Add("Deployment:SshPort must be between 1 and 65535.");
		}

		if (!string.IsNullOrWhiteSpace(SshKeyPath))
		{
			if (SshKeyPath.IndexOfAny(['\r', '\n']) >= 0 || !File.Exists(SshKeyPath))
			{
				errors.Add($"Deployment:SshKeyPath does not exist: {SshKeyPath}");
			}
		}

		var hostKeyChecking = SshHostKeyChecking?.Trim().ToLowerInvariant();
		if (hostKeyChecking is not ("accept-new" or "yes"))
		{
			errors.Add("Deployment:SshHostKeyChecking must be 'accept-new' or 'yes'.");
		}

		ValidateRemotePath(errors, nameof(RemoteDirectory), RemoteDirectory);
		ValidateRemotePath(errors, nameof(HostDataDirectory), HostDataDirectory);
		ValidateRemotePath(errors, nameof(HostPaletteFile), HostPaletteFile);
		if (!string.IsNullOrWhiteSpace(CloudflaredConfigPath))
		{
			ValidateRemotePath(errors, nameof(CloudflaredConfigPath), CloudflaredConfigPath);
		}

		if (!SafeProjectNameRegex().IsMatch(RemoteComposeProjectName ?? string.Empty))
		{
			errors.Add("Deployment:RemoteComposeProjectName must contain only lowercase letters, digits, '-' or '_'.");
		}

		ValidatePort(errors, nameof(WebHostPort), WebHostPort);
		ValidatePort(errors, nameof(ApiHostPort), ApiHostPort);
		ValidatePort(errors, nameof(WebContainerPort), WebContainerPort);
		ValidatePort(errors, nameof(ApiContainerPort), ApiContainerPort);
		if (WebHostPort > 0 && WebHostPort == ApiHostPort)
		{
			errors.Add("Deployment:WebHostPort and Deployment:ApiHostPort must be different.");
		}

		if (string.IsNullOrWhiteSpace(ResolvedImageTag) || !SafeImageTagRegex().IsMatch(ResolvedImageTag))
		{
			errors.Add("Deployment:ImageTag must contain only letters, digits, '.', '_' or '-' and must be at most 128 characters.");
		}

		if (string.IsNullOrWhiteSpace(ContainerUser) || !SafeContainerUserRegex().IsMatch(ContainerUser))
		{
			errors.Add("Deployment:ContainerUser must be a numeric uid, uid:gid, or a valid user/group name (for example '1654:1654').");
		}

		if (!string.IsNullOrWhiteSpace(LegacySystemdUnit) && !SafeSystemdUnitRegex().IsMatch(LegacySystemdUnit))
		{
			errors.Add("Deployment:LegacySystemdUnit must be a valid systemd unit name (set it to empty to skip legacy service management).");
		}

		if (!SafeProcessNameRegex().IsMatch(CloudflaredProcessName ?? string.Empty))
		{
			errors.Add("Deployment:CloudflaredProcessName must be a valid process name.");
		}

		if (!string.IsNullOrWhiteSpace(PublicHealthUrl)
			&& (!Uri.TryCreate(PublicHealthUrl, UriKind.Absolute, out var publicUri)
				|| publicUri.Scheme is not ("http" or "https")))
		{
			errors.Add("Deployment:PublicHealthUrl must be an absolute http(s) URL or empty.");
		}

		if (HealthTimeoutSeconds is < 10 or > 3600)
		{
			errors.Add("Deployment:HealthTimeoutSeconds must be between 10 and 3600.");
		}

		if (ConnectTimeoutSeconds is < 5 or > 300)
		{
			errors.Add("Deployment:ConnectTimeoutSeconds must be between 5 and 300.");
		}

		if (MinimumFreeDiskMegabytes < 128)
		{
			errors.Add("Deployment:MinimumFreeDiskMegabytes must be at least 128.");
		}

		ValidateHealthPath(errors, nameof(WebHealthPath), WebHealthPath);
		ValidateHealthPath(errors, nameof(ApiHealthPath), ApiHealthPath);

		if (!string.IsNullOrWhiteSpace(AdminEmail)
			&& (!AdminEmail.Contains('@') || AdminEmail.IndexOfAny(['\r', '\n']) >= 0))
		{
			errors.Add("Deployment:AdminEmail must be a valid email address or empty.");
		}

		if (AdminUsername.IndexOfAny(['\r', '\n']) >= 0)
		{
			errors.Add("Deployment:AdminUsername must not contain line breaks.");
		}

		if (!SafeRestartPolicyRegex().IsMatch(RestartPolicy ?? string.Empty))
		{
			errors.Add("Deployment:RestartPolicy must be one of 'no', 'always', 'on-failure' or 'unless-stopped'.");
		}

		if (errors.Count > 0)
		{
			throw new InvalidOperationException(
				"Invalid deployment configuration:" + Environment.NewLine
				+ string.Join(Environment.NewLine, errors.Select(error => $" - {error}")));
		}
	}

	private static void ValidatePort(List<string> errors, string name, int value)
	{
		if (value is < 1 or > 65535)
		{
			errors.Add($"Deployment:{name} must be between 1 and 65535 (configure it from the server's cloudflared ingress target port).");
		}
	}

	private static void ValidateRemotePath(List<string> errors, string name, string? value)
	{
		if (string.IsNullOrWhiteSpace(value)
			|| value == "/"
			|| !SafeRemotePathRegex().IsMatch(value)
			|| value.Split('/').Any(segment => segment is "." or ".."))
		{
			errors.Add($"Deployment:{name} must be an absolute Linux path using only letters, digits, '.', '_', '-' and '/' (no spaces).");
		}
	}

	private static void ValidateHealthPath(List<string> errors, string name, string? value)
	{
		if (string.IsNullOrWhiteSpace(value) || !SafeHealthPathRegex().IsMatch(value))
		{
			errors.Add($"Deployment:{name} must start with '/' and contain only URL path characters.");
		}
	}

	[GeneratedRegex("^[A-Za-z0-9](?:[A-Za-z0-9.-]*[A-Za-z0-9])?$")]
	private static partial Regex SafeHostRegex();

	[GeneratedRegex("^[A-Za-z_][A-Za-z0-9_.-]{0,63}$")]
	private static partial Regex SafeUserRegex();

	[GeneratedRegex("^[A-Za-z0-9_][A-Za-z0-9_.-]{0,127}$")]
	private static partial Regex SafeImageTagRegex();

	[GeneratedRegex("^[A-Za-z0-9_][A-Za-z0-9_.-]*(?::[A-Za-z0-9_][A-Za-z0-9_.-]*)?$")]
	private static partial Regex SafeContainerUserRegex();

	[GeneratedRegex("^[A-Za-z0-9@_.:-]+$")]
	private static partial Regex SafeSystemdUnitRegex();

	[GeneratedRegex("^[A-Za-z0-9_.-]+$")]
	private static partial Regex SafeProcessNameRegex();

	[GeneratedRegex("^/(?:[A-Za-z0-9._-]+)(?:/[A-Za-z0-9._-]+)*$")]
	private static partial Regex SafeRemotePathRegex();

	[GeneratedRegex("^[a-z0-9][a-z0-9_-]{0,62}$")]
	private static partial Regex SafeProjectNameRegex();

	[GeneratedRegex("^/[A-Za-z0-9._~!$&'()*+,;=:@%/-]*$")]
	private static partial Regex SafeHealthPathRegex();

	[GeneratedRegex("^(?:no|always|on-failure(?::[0-9]+)?|unless-stopped)$")]
	private static partial Regex SafeRestartPolicyRegex();
}
