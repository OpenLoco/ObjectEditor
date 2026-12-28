#pragma warning disable ASPIRECONTAINERRUNTIME001
#pragma warning disable ASPIREPIPELINES003
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Publishing;
using Microsoft.Extensions.Logging;

namespace ObjectService.AppHost.Deployment;

/// <summary>
/// Deploys prebuilt container image archives to a remote Linux host over OpenSSH.
/// Aspire builds the images locally as archives, then this runtime streams them into the
/// remote Docker daemon and runs the generated Docker Compose file on the server.
/// </summary>
internal sealed partial class SshContainerRuntime(DeploymentOptions options, ILogger<SshContainerRuntime> logger) : IContainerRuntime
{
	private const string RemoteComposeFileName = "docker-compose.yaml";
	private const string DefaultEnvironmentFileName = ".env.Production";

	private static readonly JsonSerializerOptions JsonOptions = new()
	{
		PropertyNameCaseInsensitive = true,
	};

	public string Name => "ssh";

	public async Task<bool> CheckIfRunningAsync(CancellationToken cancellationToken)
	{
		try
		{
			options.Validate();
			var result = await RunPreflightScriptAsync(cancellationToken).ConfigureAwait(false);
			if (result.ExitCode != 0)
			{
				logger.LogError(
					"SSH deployment preflight failed for {Host}.\n{Details}",
					options.SshHost,
					FormatCommandResult(result));
				return false;
			}

			var preflight = ParsePreflight(result);
			LogPreflightWarnings(result);
			logger.LogInformation(
				"SSH deployment preflight passed for {Host}: docker mode '{DockerMode}', legacy unit active: {LegacyActive}.",
				options.SshHost,
				preflight.DockerMode,
				preflight.LegacyActive);
			return true;
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			throw;
		}
		catch (Exception ex)
		{
			logger.LogError(
				ex,
				"SSH deployment preflight failed for {Host}. Ensure the server is reachable with SSH key authentication and satisfies the deployment prerequisites.",
				options.SshHost);
			return false;
		}
	}

	public Task BuildImageAsync(
		string contextPath,
		string dockerfilePath,
		ContainerImageBuildOptions? options,
		Dictionary<string, string?> buildArguments,
		Dictionary<string, BuildImageSecretValue> buildSecrets,
		string? stage,
		CancellationToken cancellationToken)
		=> throw new DistributedApplicationException(
			"The 'ssh' container runtime does not build Dockerfiles. ObjectService image builds must use the .NET SDK archive destination configured by the AppHost.");

	public Task TagImageAsync(string localImageName, string targetImageName, CancellationToken cancellationToken)
		=> throw new DistributedApplicationException(
			"The 'ssh' container runtime does not tag local images. ObjectService deploys image archives directly to the remote Docker daemon.");

	public Task RemoveImageAsync(string imageName, CancellationToken cancellationToken)
		=> throw new DistributedApplicationException("The 'ssh' container runtime does not remove remote images during a deployment.");

	public Task PushImageAsync(IResource resource, CancellationToken cancellationToken)
		=> throw new DistributedApplicationException(
			"The 'ssh' container runtime deploys image archives over SSH and does not push to a container registry.");

	public Task LoginToRegistryAsync(string registryServer, string username, string password, CancellationToken cancellationToken)
		=> throw new DistributedApplicationException("The 'ssh' container runtime does not use a container registry.");

	public async Task ComposeUpAsync(ComposeOperationContext context, CancellationToken cancellationToken)
	{
		options.Validate();

		var localComposePath = context.ComposeFilePath
			?? throw new DistributedApplicationException("Aspire did not provide a Docker Compose file path for the deployment.");
		if (!File.Exists(localComposePath))
		{
			throw new DistributedApplicationException($"The generated Docker Compose file was not found: {localComposePath}");
		}

		var localEnvPath = context.EnvFilePath
			?? throw new DistributedApplicationException("Aspire did not provide an environment file path for the deployment.");

		string[] envLines;
		try
		{
			envLines = await File.ReadAllLinesAsync(localEnvPath, cancellationToken).ConfigureAwait(false);
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
			throw new DistributedApplicationException(
				$"Unable to read the Aspire-generated environment file '{localEnvPath}'. "
				+ "Ensure the jwt-key and admin-password parameters were resolved for the deployment.",
				ex);
		}
		finally
		{
			DeleteLocalEnvironmentFile(localEnvPath);
		}

		var envFileName = ResolveRemoteEnvFileName(localEnvPath);
		var remoteEnvPath = CombineRemotePath(options.RemoteDirectory, envFileName);
		var remoteComposePath = CombineRemotePath(options.RemoteDirectory, RemoteComposeFileName);

		var (remoteEnvContent, secrets) = BuildRemoteEnvironmentFile(envLines);
		var composeYaml = await File.ReadAllTextAsync(localComposePath, cancellationToken).ConfigureAwait(false);
		EnsureComposeFileDoesNotContainSecrets(composeYaml, secrets);

		var preflight = await EnsurePreflightAsync(secrets, cancellationToken).ConfigureAwait(false);
		if (preflight.LegacyActive && !options.CutoverConfirmed)
		{
			throw new DistributedApplicationException(
				$"The legacy systemd unit '{options.LegacySystemdUnit}' is active on {options.SshHost}. "
				+ "Stopping it will briefly interrupt the live service. "
				+ "Confirm the cutover by setting Deployment:CutoverConfirmed=true (or run scripts/deploy.ps1 with -ConfirmCutover), "
				+ "which stops and disables the legacy unit after the container passes health checks and restarts it automatically if the deployment fails.");
		}

		await EnsureRemoteDirectoryAsync(secrets, cancellationToken).ConfigureAwait(false);

		try
		{
			await UploadRemoteFileAsync(remoteComposePath + ".next", composeYaml, secrets, cancellationToken).ConfigureAwait(false);
			await UploadRemoteFileAsync(remoteEnvPath + ".next", remoteEnvContent, secrets, cancellationToken).ConfigureAwait(false);
			await LoadAndVerifyImagesAsync(preflight, secrets, cancellationToken).ConfigureAwait(false);
			await FinalizeRemoteFilesAsync(remoteComposePath, remoteEnvPath, secrets, cancellationToken).ConfigureAwait(false);
			await RunCutoverAsync(preflight, remoteComposePath, remoteEnvPath, secrets, cancellationToken).ConfigureAwait(false);
		}
		catch
		{
			await CleanupRemoteUploadsAsync(remoteComposePath, remoteEnvPath, cancellationToken).ConfigureAwait(false);
			throw;
		}
	}

	public async Task ComposeDownAsync(ComposeOperationContext context, CancellationToken cancellationToken)
	{
		options.Validate();
		var envFileName = ResolveRemoteEnvFileName(context.EnvFilePath);
		var remoteEnvPath = CombineRemotePath(options.RemoteDirectory, envFileName);
		var remoteComposePath = CombineRemotePath(options.RemoteDirectory, RemoteComposeFileName);

		var args = new[]
		{
			options.RemoteComposeProjectName,
			remoteComposePath,
			remoteEnvPath,
			options.UseSudo ? "1" : "0",
		};

		var result = await RunRemoteScriptAsync(ComposeDownScript, args, cancellationToken).ConfigureAwait(false);
		if (result.ExitCode != 0)
		{
			throw RemoteFailure("Docker Compose down", result, []);
		}

		if (result.StandardOutput.Contains("NOT_DEPLOYED=1", StringComparison.Ordinal))
		{
			logger.LogInformation("No remote deployment files were found at {Directory}; nothing to stop.", options.RemoteDirectory);
		}
		else
		{
			logger.LogInformation(
				"Docker Compose project '{Project}' stopped on {Host}. The legacy systemd unit (if any) is not restarted automatically.",
				options.RemoteComposeProjectName,
				options.SshHost);
		}
	}

	public async Task<IReadOnlyList<ComposeServiceInfo>?> ComposeListServicesAsync(ComposeOperationContext context, CancellationToken cancellationToken)
	{
		try
		{
			options.Validate();
			var envFileName = ResolveRemoteEnvFileName(context.EnvFilePath);
			var remoteEnvPath = CombineRemotePath(options.RemoteDirectory, envFileName);
			var remoteComposePath = CombineRemotePath(options.RemoteDirectory, RemoteComposeFileName);

			var args = new[]
			{
				options.RemoteComposeProjectName,
				remoteComposePath,
				remoteEnvPath,
				options.UseSudo ? "1" : "0",
			};

			var result = await RunRemoteScriptAsync(ComposeListScript, args, cancellationToken).ConfigureAwait(false);
			if (result.ExitCode != 0)
			{
				logger.LogDebug("Unable to list remote compose services.\n{Details}", FormatCommandResult(result));
				return null;
			}

			return ParseComposePsOutput(result.StandardOutput);
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			throw;
		}
		catch (Exception ex)
		{
			logger.LogDebug(ex, "Unable to list remote compose services on {Host}.", options.SshHost);
			return null;
		}
	}

	private async Task<PreflightInfo> EnsurePreflightAsync(IReadOnlyList<string> secrets, CancellationToken cancellationToken)
	{
		var result = await RunPreflightScriptAsync(cancellationToken).ConfigureAwait(false);
		if (result.ExitCode != 0)
		{
			throw RemoteFailure("Deployment preflight", result, secrets);
		}

		var preflight = ParsePreflight(result);
		if (!preflight.PreflightOk)
		{
			throw new DistributedApplicationException(
				"Deployment preflight did not report success:\n" + Redact(FormatCommandResult(result), secrets));
		}

		LogPreflightWarnings(result);
		return preflight;
	}

	private Task<ProcessResult> RunPreflightScriptAsync(CancellationToken cancellationToken)
	{
		var args = new[]
		{
			options.RemoteDirectory,
			options.HostDataDirectory,
			options.HostPaletteFile,
			options.LegacySystemdUnit,
			options.CloudflaredRequired ? "1" : "0",
			options.CloudflaredProcessName,
			options.CloudflaredConfigPath,
			options.WebHostPort.ToString(CultureInfo.InvariantCulture),
			options.ApiHostPort.ToString(CultureInfo.InvariantCulture),
			options.MinimumFreeDiskMegabytes.ToString(CultureInfo.InvariantCulture),
			options.UseSudo ? "1" : "0",
			options.CutoverConfirmed ? "1" : "0",
			options.ContainerUser,
		};
		return RunRemoteScriptAsync(PreflightScript, args, cancellationToken);
	}

	private async Task EnsureRemoteDirectoryAsync(IReadOnlyList<string> secrets, CancellationToken cancellationToken)
	{
		var args = new[]
		{
			options.RemoteDirectory,
			options.UseSudo ? "1" : "0",
		};
		var result = await RunRemoteScriptAsync(EnsureRemoteDirectoryScript, args, cancellationToken).ConfigureAwait(false);
		if (result.ExitCode != 0)
		{
			throw RemoteFailure("Creating the remote deployment directory", result, secrets);
		}
	}

	private async Task UploadRemoteFileAsync(string remotePath, string content, IReadOnlyList<string> secrets, CancellationToken cancellationToken)
	{
		var args = new[]
		{
			remotePath,
			options.UseSudo ? "1" : "0",
		};
		var bytes = Encoding.UTF8.GetBytes(content);
		Func<Stream, CancellationToken, Task> stdinWriter = async (stream, token) =>
			await stream.WriteAsync(bytes, token).ConfigureAwait(false);

		var result = await RunRemoteFileScriptAsync(UploadFileScript, args, stdinWriter, cancellationToken).ConfigureAwait(false);
		if (result.ExitCode != 0)
		{
			throw RemoteFailure($"Uploading '{Path.GetFileName(remotePath)}' to {options.SshHost}", result, secrets);
		}
	}

	private async Task LoadAndVerifyImagesAsync(PreflightInfo preflight, IReadOnlyList<string> secrets, CancellationToken cancellationToken)
	{
		await LoadImageArchiveAsync(options.ApiArchivePath, options.ApiImageName, preflight.DockerMode, secrets, cancellationToken).ConfigureAwait(false);
		await LoadImageArchiveAsync(options.WebArchivePath, options.WebImageName, preflight.DockerMode, secrets, cancellationToken).ConfigureAwait(false);

		var args = new[]
		{
			preflight.DockerMode,
			options.ApiImageName,
			options.WebImageName,
		};
		var result = await RunRemoteScriptAsync(VerifyImagesScript, args, cancellationToken).ConfigureAwait(false);
		if (result.ExitCode != 0)
		{
			throw RemoteFailure("Verifying container images on the server", result, secrets);
		}
	}

	private async Task LoadImageArchiveAsync(string archivePath, string imageName, string dockerMode, IReadOnlyList<string> secrets, CancellationToken cancellationToken)
	{
		if (!File.Exists(archivePath))
		{
			throw new DistributedApplicationException(
				$"Container image archive '{archivePath}' was not produced by the Aspire build. "
				+ "Ensure both ObjectService projects publish to the configured archive output paths.");
		}

		var fileInfo = new FileInfo(archivePath);
		if (fileInfo.Length == 0)
		{
			throw new DistributedApplicationException($"Container image archive '{archivePath}' is empty. The container image build did not produce a usable archive.");
		}

		var remoteCommand = string.Equals(dockerMode, "sudo", StringComparison.Ordinal)
			? "sudo -n docker load -i -"
			: "docker load -i -";

		logger.LogInformation(
			"Streaming image archive {Archive} ({Megabytes:F1} MB) to {Host} as {Image}...",
			Path.GetFileName(archivePath),
			fileInfo.Length / (1024d * 1024d),
			options.SshHost,
			imageName);

		var result = await RunSshAsync(remoteCommand, WriteFileStream(archivePath), cancellationToken).ConfigureAwait(false);
		if (result.ExitCode != 0)
		{
			throw RemoteFailure($"Loading container image archive '{Path.GetFileName(archivePath)}'", result, secrets);
		}

		var output = Redact(result.StandardOutput.Trim(), secrets);
		if (!string.IsNullOrWhiteSpace(output))
		{
			logger.LogInformation("Remote docker load output:\n{Output}", output);
		}
	}

	private async Task FinalizeRemoteFilesAsync(string remoteComposePath, string remoteEnvPath, IReadOnlyList<string> secrets, CancellationToken cancellationToken)
	{
		var args = new[]
		{
			remoteComposePath,
			remoteEnvPath,
			options.UseSudo ? "1" : "0",
		};
		var result = await RunRemoteScriptAsync(FinalizeFilesScript, args, cancellationToken).ConfigureAwait(false);
		if (result.ExitCode != 0)
		{
			throw RemoteFailure("Finalizing the remote Docker Compose configuration", result, secrets);
		}
	}

	private async Task CleanupRemoteUploadsAsync(string remoteComposePath, string remoteEnvPath, CancellationToken cancellationToken)
	{
		try
		{
			var args = new[]
			{
				remoteComposePath + ".next",
				remoteEnvPath + ".next",
				options.UseSudo ? "1" : "0",
			};
			_ = await RunRemoteScriptAsync(CleanupUploadsScript, args, cancellationToken).ConfigureAwait(false);
		}
		catch (Exception ex) when (ex is not OperationCanceledException)
		{
			logger.LogDebug(ex, "Failed to remove temporary remote upload files.");
		}
	}

	private async Task RunCutoverAsync(PreflightInfo preflight, string remoteComposePath, string remoteEnvPath, IReadOnlyList<string> secrets, CancellationToken cancellationToken)
	{
		var args = new[]
		{
			options.RemoteComposeProjectName,
			remoteComposePath,
			remoteEnvPath,
			options.WebHostPort.ToString(CultureInfo.InvariantCulture),
			options.ApiHostPort.ToString(CultureInfo.InvariantCulture),
			options.WebHealthPath,
			options.ApiHealthPath,
			options.LegacySystemdUnit,
			options.UseSudo ? "1" : "0",
			options.WebImageName,
			options.ApiImageName,
			options.HealthTimeoutSeconds.ToString(CultureInfo.InvariantCulture),
			options.PublicHealthUrl,
			options.CloudflaredRequired ? "1" : "0",
			options.CloudflaredProcessName,
			options.CutoverConfirmed ? "1" : "0",
		};

		logger.LogInformation(
			"Starting remote cutover on {Host} (web port {WebPort}, API port {ApiPort}, legacy unit active: {LegacyActive})...",
			options.SshHost,
			options.WebHostPort,
			options.ApiHostPort,
			preflight.LegacyActive);

		var result = await RunRemoteScriptAsync(CutoverScript, args, cancellationToken).ConfigureAwait(false);
		if (result.ExitCode != 0)
		{
			throw RemoteFailure("Remote deployment cutover", result, secrets);
		}

		if (!result.StandardOutput.Contains("DEPLOY_OK=1", StringComparison.Ordinal))
		{
			throw new DistributedApplicationException(
				"Remote deployment did not report success:\n" + Redact(FormatCommandResult(result), secrets));
		}

		if (!string.IsNullOrWhiteSpace(result.StandardError))
		{
			logger.LogWarning("Deployment warnings:\n{Warnings}", Redact(result.StandardError.Trim(), secrets));
		}

		logger.LogInformation(
			"Object Service deployed to {Host} and passed health checks.\n{Output}",
			options.SshHost,
			Redact(result.StandardOutput.Trim(), secrets));
	}

	private (string Content, IReadOnlyList<string> Secrets) BuildRemoteEnvironmentFile(string[] envLines)
	{
		var values = new Dictionary<string, string>(StringComparer.Ordinal);
		foreach (var line in envLines)
		{
			if (string.IsNullOrWhiteSpace(line) || line.TrimStart().StartsWith('#'))
			{
				continue;
			}

			var separatorIndex = line.IndexOf('=');
			if (separatorIndex <= 0)
			{
				throw new DistributedApplicationException("The Aspire-generated environment file contains an invalid line. Refusing to deploy.");
			}

			var key = line[..separatorIndex].Trim();
			if (!EnvironmentKeyRegex().IsMatch(key))
			{
				throw new DistributedApplicationException($"The Aspire-generated environment file contains an unsupported variable name '{key}'. Refusing to deploy.");
			}

			values[key] = line[(separatorIndex + 1)..];
		}

		if (!values.TryGetValue(DeploymentSecrets.JwtKeyEnvironmentName, out var jwtKey) || string.IsNullOrEmpty(jwtKey))
		{
			throw new DistributedApplicationException(
				"Aspire did not resolve the 'jwt-key' deployment parameter. Set Parameters__jwt-key (or use the deploy skill script) and retry.");
		}

		if (!values.TryGetValue(DeploymentSecrets.AdminPasswordEnvironmentName, out var adminPassword) || string.IsNullOrEmpty(adminPassword))
		{
			throw new DistributedApplicationException(
				"Aspire did not resolve the 'admin-password' deployment parameter. Set Parameters__admin-password (or use the deploy skill script) and retry.");
		}

		DeploymentSecrets.Validate(jwtKey, adminPassword);

		ValidateCapturedValue(values, DeploymentComposeExtensions.ApiImageEnvironmentName, options.ApiImageName);
		ValidateCapturedValue(values, DeploymentComposeExtensions.WebImageEnvironmentName, options.WebImageName);

		var builder = new StringBuilder();
		foreach (var (key, rawValue) in values.OrderBy(pair => pair.Key, StringComparer.Ordinal))
		{
			var value = DeploymentSecrets.QuoteEnvFileValue(rawValue, $"environment variable '{key}'");
			_ = builder.Append(key).Append('=').Append(value).Append('\n');
		}

		return (builder.ToString(), [jwtKey, adminPassword]);
	}

	private static void ValidateCapturedValue(Dictionary<string, string> values, string key, string expected)
	{
		if (!values.TryGetValue(key, out var actual) || !string.Equals(actual, expected, StringComparison.Ordinal))
		{
			throw new DistributedApplicationException(
				$"The generated Aspire environment file has an unexpected value for '{key}'. Expected '{expected}'. Refusing to deploy.");
		}
	}

	private static void EnsureComposeFileDoesNotContainSecrets(string composeYaml, IReadOnlyList<string> secrets)
	{
		foreach (var secret in secrets)
		{
			if (!string.IsNullOrEmpty(secret) && composeYaml.Contains(secret, StringComparison.Ordinal))
			{
				throw new DistributedApplicationException(
					"The generated Docker Compose file unexpectedly contains a secret value. Refusing to upload it. Check the AppHost environment wiring.");
			}
		}

		var jwtPlaceholder = $"${{{DeploymentSecrets.JwtKeyEnvironmentName}}}";
		var adminPasswordPlaceholder = $"${{{DeploymentSecrets.AdminPasswordEnvironmentName}}}";
		if (!composeYaml.Contains(jwtPlaceholder, StringComparison.Ordinal)
			|| !composeYaml.Contains(adminPasswordPlaceholder, StringComparison.Ordinal))
		{
			throw new DistributedApplicationException(
				$"The generated Docker Compose file does not reference the expected secret placeholders ({jwtPlaceholder}, {adminPasswordPlaceholder}). Refusing to deploy.");
		}
	}

	private void DeleteLocalEnvironmentFile(string localEnvPath)
	{
		try
		{
			if (File.Exists(localEnvPath))
			{
				File.Delete(localEnvPath);
			}
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
			logger.LogWarning(ex, "Failed to delete the local Aspire environment file '{EnvFilePath}'. Delete it manually.", localEnvPath);
		}
	}

	private static string ResolveRemoteEnvFileName(string? localEnvFilePath)
	{
		var name = string.IsNullOrWhiteSpace(localEnvFilePath)
			? DefaultEnvironmentFileName
			: Path.GetFileName(localEnvFilePath);
		if (string.IsNullOrWhiteSpace(name)
			|| name is "." or ".."
			|| !RemoteFileNameRegex().IsMatch(name))
		{
			throw new DistributedApplicationException($"Invalid environment file name '{name}' for remote deployment.");
		}

		return name;
	}

	private static string CombineRemotePath(string directory, string fileName)
		=> $"{directory.TrimEnd('/')}/{fileName}";

	private PreflightInfo ParsePreflight(ProcessResult result)
	{
		var values = new Dictionary<string, string>(StringComparer.Ordinal);
		foreach (var rawLine in result.StandardOutput.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
		{
			var separatorIndex = rawLine.IndexOf('=');
			if (separatorIndex > 0)
			{
				values[rawLine[..separatorIndex]] = rawLine[(separatorIndex + 1)..];
			}
		}

		static bool Flag(Dictionary<string, string> values, string key)
			=> values.TryGetValue(key, out var value) && value == "1";

		return new PreflightInfo(
			Flag(values, "PREFLIGHT_OK"),
			Flag(values, "LEGACY_PRESENT"),
			Flag(values, "LEGACY_ACTIVE"),
			Flag(values, "LEGACY_ENABLED"),
			values.GetValueOrDefault("DOCKER_MODE", "none"));
	}

	private void LogPreflightWarnings(ProcessResult result)
	{
		if (!string.IsNullOrWhiteSpace(result.StandardError))
		{
			logger.LogWarning("Deployment preflight warnings:\n{Warnings}", result.StandardError.Trim());
		}
	}

	private async Task<ProcessResult> RunRemoteScriptAsync(string script, IReadOnlyList<string> args, CancellationToken cancellationToken)
	{
		var remoteCommand = "bash -s --";
		if (args.Count > 0)
		{
			remoteCommand += " " + string.Join(' ', args.Select(DeploymentSecrets.ShellQuote));
		}

		var scriptBytes = Encoding.UTF8.GetBytes(NormalizeScript(script));
		return await RunSshAsync(remoteCommand, WriteBytes(scriptBytes), cancellationToken).ConfigureAwait(false);
	}

	private async Task<ProcessResult> RunRemoteFileScriptAsync(
		string script,
		IReadOnlyList<string> args,
		Func<Stream, CancellationToken, Task> stdinWriter,
		CancellationToken cancellationToken)
	{
		var normalizedScript = NormalizeScript(script);
		var encodedScript = Convert.ToBase64String(Encoding.UTF8.GetBytes(normalizedScript));
		var remoteScriptPath = $"/tmp/objectservice-script-{Guid.NewGuid():N}.sh";
		var remoteCommand = $"echo {encodedScript} | base64 -d > {remoteScriptPath} && bash {remoteScriptPath}";
		if (args.Count > 0)
		{
			remoteCommand += " " + string.Join(' ', args.Select(DeploymentSecrets.ShellQuote));
		}

		remoteCommand += $"; rc=$?; rm -f {remoteScriptPath}; exit $rc";
		return await RunSshAsync(remoteCommand, stdinWriter, cancellationToken).ConfigureAwait(false);
	}

	private Task<ProcessResult> RunSshAsync(
		string remoteCommand,
		Func<Stream, CancellationToken, Task>? stdinWriter,
		CancellationToken cancellationToken)
	{
		var arguments = new List<string>();
		if (!string.IsNullOrWhiteSpace(options.SshKeyPath))
		{
			arguments.Add("-i");
			arguments.Add(options.SshKeyPath.Trim());
			arguments.Add("-o");
			arguments.Add("IdentitiesOnly=yes");
		}

		arguments.Add("-p");
		arguments.Add(options.SshPort.ToString(CultureInfo.InvariantCulture));
		arguments.Add("-o");
		arguments.Add("BatchMode=yes");
		arguments.Add("-o");
		arguments.Add($"ConnectTimeout={options.ConnectTimeoutSeconds}");
		arguments.Add("-o");
		arguments.Add($"StrictHostKeyChecking={options.SshHostKeyChecking.Trim().ToLowerInvariant()}");
		arguments.Add("-o");
		arguments.Add("ServerAliveInterval=15");
		arguments.Add("-o");
		arguments.Add("ServerAliveCountMax=4");
		arguments.Add($"{options.SshUser.Trim()}@{options.SshHost.Trim()}");
		arguments.Add(remoteCommand);
		return RunProcessAsync("ssh", arguments, stdinWriter, cancellationToken);
	}

	private static async Task<ProcessResult> RunProcessAsync(
		string fileName,
		IReadOnlyList<string> arguments,
		Func<Stream, CancellationToken, Task>? stdinWriter,
		CancellationToken cancellationToken)
	{
		var startInfo = new ProcessStartInfo
		{
			FileName = fileName,
			RedirectStandardInput = true,
			RedirectStandardOutput = true,
			RedirectStandardError = true,
			UseShellExecute = false,
			CreateNoWindow = true,
		};
		foreach (var argument in arguments)
		{
			startInfo.ArgumentList.Add(argument);
		}

		using var process = new Process { StartInfo = startInfo };
		try
		{
			if (!process.Start())
			{
				throw new DistributedApplicationException($"Failed to start '{fileName}'.");
			}
		}
		catch (Win32Exception ex)
		{
			throw new DistributedApplicationException(
				$"Unable to start '{fileName}'. Install the OpenSSH client (ssh) and ensure it is on PATH.",
				ex);
		}

		var stdoutTask = process.StandardOutput.ReadToEndAsync(cancellationToken);
		var stderrTask = process.StandardError.ReadToEndAsync(cancellationToken);
		try
		{
			try
			{
				if (stdinWriter is not null)
				{
					await stdinWriter(process.StandardInput.BaseStream, cancellationToken).ConfigureAwait(false);
				}

				await process.StandardInput.BaseStream.FlushAsync(cancellationToken).ConfigureAwait(false);
				process.StandardInput.Close();
			}
			catch (IOException ex) when (IsBrokenPipe(ex, process))
			{
				// The remote command closed stdin or exited (for example, SSH authentication or
				// connection failure). Return its exit code and stderr instead of masking them.
				TryCloseStandardInput(process);
			}

			await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
			return new ProcessResult(
				process.ExitCode,
				await stdoutTask.ConfigureAwait(false),
				await stderrTask.ConfigureAwait(false));
		}
		catch (OperationCanceledException)
		{
			TryKill(process);
			throw;
		}
		catch
		{
			TryKill(process);
			throw;
		}
	}

	private static bool IsBrokenPipe(IOException ex, Process process)
		=> process.HasExited
			|| ex.Message.Contains("pipe", StringComparison.OrdinalIgnoreCase)
			|| ex.Message.Contains("broken pipe", StringComparison.OrdinalIgnoreCase);

	private static void TryCloseStandardInput(Process process)
	{
		try
		{
			process.StandardInput.Close();
		}
		catch (IOException)
		{
		}
	}

	private static void TryKill(Process process)
	{
		try
		{
			if (!process.HasExited)
			{
				process.Kill(entireProcessTree: true);
			}
		}
		catch (InvalidOperationException)
		{
		}
		catch (Win32Exception)
		{
		}
	}

	private static Func<Stream, CancellationToken, Task> WriteBytes(byte[] bytes) =>
		async (stream, token) => await stream.WriteAsync(bytes, token).ConfigureAwait(false);

	private static Func<Stream, CancellationToken, Task> WriteFileStream(string path) =>
		async (stream, token) =>
		{
			await using var file = new FileStream(
				path,
				FileMode.Open,
				FileAccess.Read,
				FileShare.Read,
				bufferSize: 1024 * 1024,
				FileOptions.Asynchronous | FileOptions.SequentialScan);
			await file.CopyToAsync(stream, token).ConfigureAwait(false);
		};

	private static IReadOnlyList<ComposeServiceInfo>? ParseComposePsOutput(string output)
	{
		var trimmed = output.Trim();
		if (trimmed.Length == 0)
		{
			return [];
		}

		var entries = new List<ComposePsEntry>();
		try
		{
			if (trimmed.StartsWith('['))
			{
				var parsed = JsonSerializer.Deserialize<List<ComposePsEntry>>(trimmed, JsonOptions);
				if (parsed is not null)
				{
					entries.AddRange(parsed);
				}
			}
			else
			{
				foreach (var line in trimmed.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
				{
					var parsed = JsonSerializer.Deserialize<ComposePsEntry>(line, JsonOptions);
					if (parsed is not null)
					{
						entries.Add(parsed);
					}
				}
			}
		}
		catch (JsonException)
		{
			return null;
		}

		return entries
			.Where(entry => !string.IsNullOrWhiteSpace(entry.Service))
			.Select(entry => new ComposeServiceInfo
			{
				Service = entry.Service,
				Publishers = entry.Publishers?
					.Select(publisher => new ComposeServicePort
					{
						PublishedPort = publisher.PublishedPort,
						TargetPort = publisher.TargetPort,
					})
					.ToList(),
			})
			.ToList();
	}

	private DistributedApplicationException RemoteFailure(string action, ProcessResult result, IReadOnlyList<string> secrets)
	{
		var builder = new StringBuilder();
		_ = builder.Append(action).Append(" failed (ssh exit code ").Append(result.ExitCode).Append(").");
		var details = Redact(FormatCommandResult(result), secrets);
		if (!string.IsNullOrWhiteSpace(details))
		{
			_ = builder.AppendLine().Append(details);
		}

		return new DistributedApplicationException(builder.ToString());
	}

	private static string FormatCommandResult(ProcessResult result)
	{
		var builder = new StringBuilder();
		if (!string.IsNullOrWhiteSpace(result.StandardError))
		{
			_ = builder.AppendLine(result.StandardError.Trim());
		}

		if (!string.IsNullOrWhiteSpace(result.StandardOutput))
		{
			_ = builder.AppendLine(result.StandardOutput.Trim());
		}

		if (builder.Length == 0)
		{
			_ = builder.Append("(no output)");
		}

		var text = builder.ToString().Trim();
		const int maxLength = 8000;
		return text.Length <= maxLength ? text : text[..maxLength] + "\n... (truncated)";
	}

	private static string Redact(string text, IReadOnlyList<string> secrets)
	{
		foreach (var secret in secrets)
		{
			if (!string.IsNullOrEmpty(secret))
			{
				text = text.Replace(secret, "***", StringComparison.Ordinal);
			}
		}

		return text;
	}

	private static string NormalizeScript(string script)
		=> script.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');

	private sealed record ProcessResult(int ExitCode, string StandardOutput, string StandardError);

	private sealed record PreflightInfo(
		bool PreflightOk,
		bool LegacyPresent,
		bool LegacyActive,
		bool LegacyEnabled,
		string DockerMode);

	private sealed record ComposePsEntry(string? Service, List<ComposePsPublisher>? Publishers);

	private sealed record ComposePsPublisher(int? PublishedPort, int? TargetPort);

	[GeneratedRegex("^[A-Za-z_][A-Za-z0-9_.-]*$")]
	private static partial Regex EnvironmentKeyRegex();

	[GeneratedRegex("^[A-Za-z0-9.][A-Za-z0-9_.-]*$")]
	private static partial Regex RemoteFileNameRegex();

	private const string PreflightScript = """
		set -uo pipefail

		REMOTE_DIR="$1"
		DATA_DIR="$2"
		PALETTE_FILE="$3"
		LEGACY_UNIT="$4"
		CLOUDFLARED_REQUIRED="$5"
		CLOUDFLARED_PROCESS="$6"
		CLOUDFLARED_CONFIG="$7"
		WEB_PORT="$8"
		API_PORT="$9"
		MIN_FREE_MB="${10}"
		USE_SUDO="${11}"
		CUTOVER_CONFIRMED="${12}"
		CONTAINER_USER="${13:-1654:1654}"

		errors=()
		warn() { echo "WARNING: $*"; }
		fail() { errors+=("$*"); }

		as_root() {
			if [ "$USE_SUDO" = "1" ]; then
				sudo -n "$@"
			else
				"$@"
			fi
		}

		if [ "$USE_SUDO" = "1" ]; then
			if ! command -v sudo >/dev/null 2>&1; then
				fail "Deployment:UseSudo=true but 'sudo' is not installed on the server."
			elif ! sudo -n true >/dev/null 2>&1; then
				fail "Passwordless sudo ('sudo -n') is required for Deployment:UseSudo=true. Configure NOPASSWD for the SSH user or set Deployment:UseSudo=false."
			fi
		fi

		DOCKER_MODE="none"
		if ! command -v docker >/dev/null 2>&1; then
			fail "Docker is not installed on the server (docker command not found)."
		else
			if docker info >/dev/null 2>&1; then
				DOCKER_MODE="user"
			elif [ "$USE_SUDO" = "1" ] && sudo -n true >/dev/null 2>&1 && sudo -n docker info >/dev/null 2>&1; then
				DOCKER_MODE="sudo"
			else
				fail "Docker daemon is not reachable as $(id -un) and 'sudo -n docker info' failed. Add the SSH user to the docker group or configure passwordless sudo."
			fi
		fi

		if [ "$DOCKER_MODE" = "user" ]; then
			if ! docker compose version >/dev/null 2>&1; then
				fail "Docker Compose v2 plugin ('docker compose') is not installed."
			fi
		elif [ "$DOCKER_MODE" = "sudo" ]; then
			if ! sudo -n docker compose version >/dev/null 2>&1; then
				fail "Docker Compose v2 plugin ('docker compose') is not installed for root/sudo."
			fi
		fi

		for tool in curl base64 mktemp install pgrep stat df awk dirname id grep sleep; do
			if ! command -v "$tool" >/dev/null 2>&1; then
				fail "Required remote command '$tool' is not installed."
			fi
		done

		if [ -n "$LEGACY_UNIT" ] && ! command -v systemctl >/dev/null 2>&1; then
			fail "systemctl is required to manage legacy unit '$LEGACY_UNIT' (set Deployment:LegacySystemdUnit empty to skip legacy service management)."
		fi

		if ! as_root test -d "$DATA_DIR"; then
			fail "HostDataDirectory '$DATA_DIR' does not exist or is not accessible."
		else
			if ! as_root test -f "$DATA_DIR/loco.db"; then
				fail "HostDataDirectory '$DATA_DIR' does not contain loco.db. Copy the legacy SQLite database to '$DATA_DIR/loco.db' (or create an empty file there for a fresh installation)."
			fi
			if ! as_root test -r "$DATA_DIR" || ! as_root test -x "$DATA_DIR"; then
				fail "HostDataDirectory '$DATA_DIR' is not readable/accessible."
			fi
		fi

		if ! as_root test -f "$PALETTE_FILE"; then
			fail "HostPaletteFile '$PALETTE_FILE' does not exist. Copy the legacy palette file to this path."
		elif ! as_root test -r "$PALETTE_FILE"; then
			fail "HostPaletteFile '$PALETTE_FILE' is not readable."
		fi

		has_perm() {
			local path="$1" uid="$2" gid="$3" need="$4"
			local statout owner group mode perm bits
			statout="$(as_root stat -Lc '%u %g %a' "$path" 2>/dev/null || true)"
			if [ -z "$statout" ]; then return 1; fi
			read -r owner group mode <<<"$statout"
			if [ "$uid" = "0" ]; then return 0; fi
			perm=$((8#$mode))
			if [ "$owner" = "$uid" ]; then
				bits=$(( (perm >> 6) & 7 ))
			elif [ "$group" = "$gid" ]; then
				bits=$(( (perm >> 3) & 7 ))
			else
				bits=$(( perm & 7 ))
			fi
			[ $((bits & need)) -ne 0 ]
		}

		path_access() {
			local path="$1" uid="$2" gid="$3"
			local dir
			dir="$(dirname "$path")"
			while true; do
				if ! has_perm "$dir" "$uid" "$gid" 1; then return 1; fi
				if [ "$dir" = "/" ]; then break; fi
				dir="$(dirname "$dir")"
			done
			return 0
		}

		CONTAINER_UID=""
		CONTAINER_GID=""
		container_user="${CONTAINER_USER:-1654:1654}"
		case "$container_user" in
			root|0|0:0) CONTAINER_UID="0"; CONTAINER_GID="0" ;;
		esac
		if [ -z "$CONTAINER_UID" ]; then
			uid_part="${container_user%%:*}"
			gid_part="${container_user#*:}"
			if [ "$gid_part" = "$container_user" ]; then gid_part="$uid_part"; fi
			if [[ "$uid_part" =~ ^[0-9]+$ ]] && [[ "$gid_part" =~ ^[0-9]+$ ]]; then
				CONTAINER_UID="$uid_part"
				CONTAINER_GID="$gid_part"
			fi
		fi
		echo "CONTAINER_UID=${CONTAINER_UID}"
		echo "CONTAINER_GID=${CONTAINER_GID}"

		if as_root test -d "$DATA_DIR"; then
			data_stat="$(as_root stat -Lc '%u:%g %a' "$DATA_DIR" 2>/dev/null || true)"
			echo "DATA_STAT=${data_stat}"
		fi

		if [ -n "$CONTAINER_UID" ]; then
			if as_root test -d "$DATA_DIR"; then
				if ! path_access "$DATA_DIR" "$CONTAINER_UID" "$CONTAINER_GID" || ! has_perm "$DATA_DIR" "$CONTAINER_UID" "$CONTAINER_GID" 3; then
					fail "HostDataDirectory '$DATA_DIR' is not writable by container user '$container_user'. Run 'sudo chown -R ${CONTAINER_UID}:${CONTAINER_GID} $DATA_DIR' (or set Deployment:ContainerUser to a user/UID that can write it)."
				fi
				if as_root test -f "$DATA_DIR/loco.db" && ! has_perm "$DATA_DIR/loco.db" "$CONTAINER_UID" "$CONTAINER_GID" 6; then
					fail "HostDataDirectory '$DATA_DIR/loco.db' is not readable and writable by container user '$container_user'. Run 'sudo chown ${CONTAINER_UID}:${CONTAINER_GID} $DATA_DIR/loco.db'."
				fi
			fi
			if as_root test -f "$PALETTE_FILE"; then
				if ! path_access "$PALETTE_FILE" "$CONTAINER_UID" "$CONTAINER_GID" || ! has_perm "$PALETTE_FILE" "$CONTAINER_UID" "$CONTAINER_GID" 4; then
					fail "HostPaletteFile '$PALETTE_FILE' is not readable by container user '$container_user'. Adjust its ownership/mode or Deployment:ContainerUser."
				fi
			fi
		else
			warn "Deployment:ContainerUser='$container_user' is not numeric; verify that '$DATA_DIR' is writable and '$PALETTE_FILE' is readable by that user inside the container image."
		fi

		DF_TARGET=""
		if as_root test -d "$REMOTE_DIR"; then
			if ! as_root test -w "$REMOTE_DIR"; then
				fail "RemoteDirectory '$REMOTE_DIR' is not writable by the deployment user/root."
			fi
			DF_TARGET="$REMOTE_DIR"
		else
			ancestor="$REMOTE_DIR"
			while [ "$ancestor" != "/" ] && ! as_root test -e "$ancestor"; do
				ancestor="$(dirname "$ancestor")"
			done
			DF_TARGET="$ancestor"
			if ! as_root test -d "$ancestor" || ! as_root test -w "$ancestor"; then
				fail "Cannot create RemoteDirectory '$REMOTE_DIR' (nearest existing ancestor '$ancestor' is not writable by the deployment user/root)."
			fi
		fi

		if [ -n "$DF_TARGET" ]; then
			free_mb="$(as_root df -Pm "$DF_TARGET" 2>/dev/null | awk 'NR==2 {print $4}' || true)"
			if [[ "$free_mb" =~ ^[0-9]+$ ]]; then
				echo "FREE_DISK_MB=$free_mb"
				if [ "$free_mb" -lt "$MIN_FREE_MB" ]; then
					fail "Only ${free_mb} MB free on $DF_TARGET; at least ${MIN_FREE_MB} MB is required for image archives and deployment files."
				fi
			fi
		fi

		if [ "$CLOUDFLARED_REQUIRED" = "1" ]; then
			if ! command -v pgrep >/dev/null 2>&1; then
				fail "pgrep is required to verify the existing cloudflared process."
			elif ! pgrep -x "$CLOUDFLARED_PROCESS" >/dev/null 2>&1; then
				fail "Required cloudflared process '$CLOUDFLARED_PROCESS' is not running. Start the existing tunnel before deploying; this deployment reuses it and does not create or modify it."
			fi
		fi

		if [ -n "$CLOUDFLARED_CONFIG" ]; then
			if ! as_root test -f "$CLOUDFLARED_CONFIG"; then
				fail "Deployment:CloudflaredConfigPath '$CLOUDFLARED_CONFIG' does not exist."
			elif ! as_root grep -Eq "(localhost|127[.]0[.]0[.]1):${WEB_PORT}([^0-9]|$)" "$CLOUDFLARED_CONFIG"; then
				warn "Cloudflared config '$CLOUDFLARED_CONFIG' does not reference localhost:${WEB_PORT} or 127.0.0.1:${WEB_PORT}; verify ingress points at Deployment:WebHostPort=$WEB_PORT."
			elif as_root grep -Eq "https://(localhost|127[.]0[.]0[.]1):${WEB_PORT}([^0-9]|$)" "$CLOUDFLARED_CONFIG"; then
				warn "Cloudflared config '$CLOUDFLARED_CONFIG' points at https://localhost:${WEB_PORT}, but the web container serves HTTP only. Update the ingress service to http://127.0.0.1:${WEB_PORT} and reload/restart the existing cloudflared tunnel."
			fi
		fi

		LEGACY_PRESENT=0
		LEGACY_ACTIVE=0
		LEGACY_ENABLED=0
		if [ -n "$LEGACY_UNIT" ] && command -v systemctl >/dev/null 2>&1; then
			load_state="$(as_root systemctl show -p LoadState --value "$LEGACY_UNIT" 2>/dev/null || echo unknown)"
			active_state="$(as_root systemctl is-active "$LEGACY_UNIT" 2>/dev/null || true)"
			enabled_state="$(as_root systemctl is-enabled "$LEGACY_UNIT" 2>/dev/null || true)"
			case "$load_state" in
				not-found|unknown|"") ;;
				*) LEGACY_PRESENT=1 ;;
			esac
			case "$active_state" in
				active|activating|reloading) LEGACY_ACTIVE=1 ;;
			esac
			if [ "$enabled_state" = "enabled" ]; then
				LEGACY_ENABLED=1
			fi
			if [ "$LEGACY_PRESENT" = "1" ]; then
				echo "LEGACY_LOAD_STATE=$load_state"
				echo "LEGACY_ACTIVE_STATE=$active_state"
				echo "LEGACY_ENABLED_STATE=$enabled_state"
			fi
			if [ "$LEGACY_ACTIVE" = "1" ] && [ "$CUTOVER_CONFIRMED" != "1" ]; then
				warn "Legacy unit '$LEGACY_UNIT' is active. Deployment will stop it for cutover; confirm with Deployment:CutoverConfirmed=true (scripts/deploy.ps1 -ConfirmCutover)."
			fi
		fi

		echo "LEGACY_PRESENT=$LEGACY_PRESENT"
		echo "LEGACY_ACTIVE=$LEGACY_ACTIVE"
		echo "LEGACY_ENABLED=$LEGACY_ENABLED"
		echo "DOCKER_MODE=$DOCKER_MODE"

		if [ "${#errors[@]}" -gt 0 ]; then
			for error in "${errors[@]}"; do
				echo "ERROR: $error" >&2
			done
			exit 1
		fi

		echo "PREFLIGHT_OK=1"
		""";

	private const string EnsureRemoteDirectoryScript = """
		set -euo pipefail
		REMOTE_DIR="$1"
		USE_SUDO="$2"
		if [ "$USE_SUDO" = "1" ]; then
			sudo -n mkdir -p "$REMOTE_DIR"
		else
			mkdir -p "$REMOTE_DIR"
		fi
		echo "REMOTE_DIR_READY=1"
		""";

	private const string UploadFileScript = """
		set -euo pipefail
		TARGET="$1"
		USE_SUDO="$2"
		tmp="$(mktemp "${TMPDIR:-/tmp}/objectservice-upload.XXXXXX")"
		trap 'rm -f "$tmp"' EXIT
		cat > "$tmp"
		if [ "$USE_SUDO" = "1" ]; then
			sudo -n install -m 600 -o "$(id -un)" -g "$(id -gn)" -D "$tmp" "$TARGET"
		else
			install -m 600 -D "$tmp" "$TARGET"
		fi
		""";

	private const string VerifyImagesScript = """
		set -euo pipefail
		DOCKER_MODE="$1"
		API_IMAGE="$2"
		WEB_IMAGE="$3"
		if [ "$DOCKER_MODE" = "sudo" ]; then
			DOCKER=(sudo -n docker)
		else
			DOCKER=(docker)
		fi
		"${DOCKER[@]}" image inspect "$API_IMAGE" >/dev/null
		"${DOCKER[@]}" image inspect "$WEB_IMAGE" >/dev/null
		echo "IMAGES_READY=1"
		""";

	private const string FinalizeFilesScript = """
		set -euo pipefail
		COMPOSE="$1"
		ENV_FILE="$2"
		USE_SUDO="$3"
		as_root() {
			if [ "$USE_SUDO" = "1" ]; then
				sudo -n "$@"
			else
				"$@"
			fi
		}
		install_owned() {
			if [ "$USE_SUDO" = "1" ]; then
				sudo -n install -m 600 -o "$(id -un)" -g "$(id -gn)" -D "$1" "$2"
			else
				install -m 600 -D "$1" "$2"
			fi
		}
		if [ ! -f "${COMPOSE}.next" ] || [ ! -f "${ENV_FILE}.next" ]; then
			echo "Missing uploaded deployment files (${COMPOSE}.next / ${ENV_FILE}.next)." >&2
			exit 51
		fi
		if as_root test -f "$COMPOSE"; then
			as_root cp -p "$COMPOSE" "${COMPOSE}.previous"
		fi
		if as_root test -f "$ENV_FILE"; then
			as_root cp -p "$ENV_FILE" "${ENV_FILE}.previous"
		fi
		install_owned "${COMPOSE}.next" "$COMPOSE"
		install_owned "${ENV_FILE}.next" "$ENV_FILE"
		rm -f "${COMPOSE}.next" "${ENV_FILE}.next" || as_root rm -f "${COMPOSE}.next" "${ENV_FILE}.next"
		echo "FILES_FINALIZED=1"
		""";

	private const string CleanupUploadsScript = """
		set -uo pipefail
		FILE_ONE="$1"
		FILE_TWO="$2"
		USE_SUDO="$3"
		as_root() {
			if [ "$USE_SUDO" = "1" ]; then
				sudo -n "$@"
			else
				"$@"
			fi
		}
		rm -f "$FILE_ONE" "$FILE_TWO" 2>/dev/null || as_root rm -f "$FILE_ONE" "$FILE_TWO" 2>/dev/null || true
		""";

	private const string ComposeDownScript = """
		set -euo pipefail
		PROJECT="$1"
		COMPOSE="$2"
		ENV_FILE="$3"
		USE_SUDO="$4"
		as_root() {
			if [ "$USE_SUDO" = "1" ]; then
				sudo -n "$@"
			else
				"$@"
			fi
		}
		if ! as_root test -f "$COMPOSE"; then
			echo "NOT_DEPLOYED=1"
			exit 0
		fi
		if docker info >/dev/null 2>&1; then
			DOCKER=(docker)
		elif [ "$USE_SUDO" = "1" ] && sudo -n docker info >/dev/null 2>&1; then
			DOCKER=(sudo -n docker)
		else
			echo "Docker daemon is not reachable." >&2
			exit 20
		fi
		if as_root test -f "$ENV_FILE"; then
			"${DOCKER[@]}" compose -p "$PROJECT" -f "$COMPOSE" --env-file "$ENV_FILE" down --remove-orphans
		else
			"${DOCKER[@]}" compose -p "$PROJECT" -f "$COMPOSE" down --remove-orphans
		fi
		""";

	private const string ComposeListScript = """
		set -euo pipefail
		PROJECT="$1"
		COMPOSE="$2"
		ENV_FILE="$3"
		USE_SUDO="$4"
		as_root() {
			if [ "$USE_SUDO" = "1" ]; then
				sudo -n "$@"
			else
				"$@"
			fi
		}
		if ! as_root test -f "$COMPOSE"; then
			exit 0
		fi
		if docker info >/dev/null 2>&1; then
			DOCKER=(docker)
		elif [ "$USE_SUDO" = "1" ] && sudo -n docker info >/dev/null 2>&1; then
			DOCKER=(sudo -n docker)
		else
			exit 20
		fi
		if as_root test -f "$ENV_FILE"; then
			"${DOCKER[@]}" compose -p "$PROJECT" -f "$COMPOSE" --env-file "$ENV_FILE" ps --format json
		else
			"${DOCKER[@]}" compose -p "$PROJECT" -f "$COMPOSE" ps --format json
		fi
		""";

	private const string CutoverScript = """
		set -euo pipefail
		PROJECT="$1"
		COMPOSE="$2"
		ENV_FILE="$3"
		WEB_PORT="$4"
		API_PORT="$5"
		WEB_HEALTH="$6"
		API_HEALTH="$7"
		LEGACY_UNIT="$8"
		USE_SUDO="$9"
		WEB_IMAGE="${10}"
		API_IMAGE="${11}"
		HEALTH_TIMEOUT="${12}"
		PUBLIC_URL="${13}"
		CLOUDFLARED_REQUIRED="${14}"
		CLOUDFLARED_PROCESS="${15}"
		CUTOVER_CONFIRMED="${16}"

		as_root() {
			if [ "$USE_SUDO" = "1" ]; then
				sudo -n "$@"
			else
				"$@"
			fi
		}

		if docker info >/dev/null 2>&1; then
			DOCKER=(docker)
		elif [ "$USE_SUDO" = "1" ] && sudo -n docker info >/dev/null 2>&1; then
			DOCKER=(sudo -n docker)
		else
			echo "Docker daemon is not reachable." >&2
			exit 20
		fi

		compose_cmd() {
			"${DOCKER[@]}" compose -p "$PROJECT" -f "$COMPOSE" --env-file "$ENV_FILE" "$@"
		}

		if ! as_root test -f "$COMPOSE" || ! as_root test -f "$ENV_FILE"; then
			echo "Deployment files are missing on the server ($COMPOSE / $ENV_FILE)." >&2
			exit 30
		fi

		if ! "${DOCKER[@]}" image inspect "$API_IMAGE" >/dev/null 2>&1; then
			echo "Required API image '$API_IMAGE' is not loaded on the server." >&2
			exit 30
		fi
		if ! "${DOCKER[@]}" image inspect "$WEB_IMAGE" >/dev/null 2>&1; then
			echo "Required web image '$WEB_IMAGE' is not loaded on the server." >&2
			exit 30
		fi

		if ! compose_cmd config --quiet >/dev/null 2>&1; then
			echo "Docker Compose configuration validation failed (check file permissions and env-file syntax)." >&2
			exit 30
		fi

		LEGACY_WAS_ACTIVE=0
		LEGACY_WAS_ENABLED=0
		if [ -n "$LEGACY_UNIT" ]; then
			load_state="$(as_root systemctl show -p LoadState --value "$LEGACY_UNIT" 2>/dev/null || echo unknown)"
			active_state="$(as_root systemctl is-active "$LEGACY_UNIT" 2>/dev/null || true)"
			enabled_state="$(as_root systemctl is-enabled "$LEGACY_UNIT" 2>/dev/null || true)"
			if [ "$load_state" != "not-found" ] && [ "$load_state" != "unknown" ] && [ -n "$load_state" ]; then
				case "$active_state" in
					active|activating|reloading) LEGACY_WAS_ACTIVE=1 ;;
				esac
				if [ "$enabled_state" = "enabled" ]; then
					LEGACY_WAS_ENABLED=1
				fi
			fi
		fi

		restore_legacy() {
			if [ "$LEGACY_WAS_ACTIVE" = "1" ] && [ -n "$LEGACY_UNIT" ]; then
				echo "Restarting legacy systemd unit '$LEGACY_UNIT'..." >&2
				if as_root systemctl start "$LEGACY_UNIT"; then
					echo "ROLLBACK=legacy-started" >&2
				else
					echo "ROLLBACK=legacy-start-failed" >&2
				fi
			fi
		}

		rollback_cutover() {
			echo "Rolling back deployment..." >&2
			compose_cmd logs --tail=100 >&2 || true
			compose_cmd down --remove-orphans >/dev/null 2>&1 || true
			if [ "$LEGACY_WAS_ACTIVE" = "1" ]; then
				restore_legacy
			elif as_root test -f "${COMPOSE}.previous" && as_root test -f "${ENV_FILE}.previous"; then
				if [ "$USE_SUDO" = "1" ]; then
					sudo -n install -m 600 -o "$(id -un)" -g "$(id -gn)" -D "${COMPOSE}.previous" "$COMPOSE" || true
					sudo -n install -m 600 -o "$(id -un)" -g "$(id -gn)" -D "${ENV_FILE}.previous" "$ENV_FILE" || true
				else
					install -m 600 -D "${COMPOSE}.previous" "$COMPOSE" || true
					install -m 600 -D "${ENV_FILE}.previous" "$ENV_FILE" || true
				fi
				if compose_cmd up -d --remove-orphans >/dev/null 2>&1; then
					echo "ROLLBACK=previous-compose" >&2
				else
					echo "ROLLBACK=previous-compose-failed" >&2
				fi
			else
				echo "ROLLBACK=compose-stopped" >&2
			fi
		}

		fail_and_rollback() {
			local code="$1"
			shift
			echo "$*" >&2
			rollback_cutover
			exit "$code"
		}

		if [ "$LEGACY_WAS_ACTIVE" = "1" ] && [ "$CUTOVER_CONFIRMED" != "1" ]; then
			echo "Legacy systemd unit '$LEGACY_UNIT' is active; cutover confirmation is required (Deployment:CutoverConfirmed=true)." >&2
			exit 40
		fi

		if [ "$LEGACY_WAS_ACTIVE" = "1" ]; then
			echo "Stopping legacy systemd unit '$LEGACY_UNIT'..."
			if ! as_root systemctl stop "$LEGACY_UNIT"; then
				restore_legacy
				echo "Failed to stop legacy systemd unit '$LEGACY_UNIT'; the existing service was left running." >&2
				exit 41
			fi
		fi

		echo "Starting Docker Compose project '$PROJECT'..."
		if ! compose_cmd up -d --remove-orphans --force-recreate; then
			fail_and_rollback 31 "Docker Compose up failed on the server."
		fi

		HEALTH_DEADLINE=$((SECONDS + HEALTH_TIMEOUT))
		wait_http() {
			local url="$1"
			while [ "$SECONDS" -lt "$HEALTH_DEADLINE" ]; do
				if curl -fsS --max-time 5 "$url" >/dev/null 2>&1; then
					return 0
				fi
				sleep 2
			done
			return 1
		}

		if ! wait_http "http://127.0.0.1:${API_PORT}${API_HEALTH}"; then
			fail_and_rollback 32 "API health check did not pass at http://127.0.0.1:${API_PORT}${API_HEALTH} within ${HEALTH_TIMEOUT}s."
		fi

		if ! wait_http "http://127.0.0.1:${WEB_PORT}${WEB_HEALTH}"; then
			fail_and_rollback 33 "Web health check did not pass at http://127.0.0.1:${WEB_PORT}${WEB_HEALTH} within ${HEALTH_TIMEOUT}s."
		fi

		if [ "$CLOUDFLARED_REQUIRED" = "1" ]; then
			if ! pgrep -x "$CLOUDFLARED_PROCESS" >/dev/null 2>&1; then
				fail_and_rollback 34 "The existing cloudflared process '$CLOUDFLARED_PROCESS' is not running after cutover."
			fi
		fi

		if [ -n "$PUBLIC_URL" ]; then
			if ! wait_http "$PUBLIC_URL"; then
				fail_and_rollback 35 "Public health check '$PUBLIC_URL' did not pass within ${HEALTH_TIMEOUT}s. Verify that cloudflared ingress targets 127.0.0.1:${WEB_PORT} and that Cloudflare DNS/TLS/access settings allow the health path."
			fi
		fi

		DISABLE_WARNING=0
		if [ "$LEGACY_WAS_ENABLED" = "1" ] && [ -n "$LEGACY_UNIT" ]; then
			echo "Disabling legacy systemd unit '$LEGACY_UNIT' so it does not start at boot..."
			if ! as_root systemctl disable "$LEGACY_UNIT" >/dev/null 2>&1; then
				DISABLE_WARNING=1
				echo "WARNING: Could not disable legacy unit '$LEGACY_UNIT'; disable it manually so it does not conflict after reboot." >&2
			fi
		fi

		echo "DEPLOY_OK=1"
		echo "LEGACY_WAS_ACTIVE=$LEGACY_WAS_ACTIVE"
		echo "LEGACY_WAS_ENABLED=$LEGACY_WAS_ENABLED"
		echo "LEGACY_DISABLE_WARNING=$DISABLE_WARNING"
		echo "--- docker compose ps ---"
		compose_cmd ps || true
		""";
}
