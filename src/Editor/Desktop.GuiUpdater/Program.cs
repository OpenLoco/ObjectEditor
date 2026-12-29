using Common;
using NuGet.Versioning;
using System.CommandLine;
using System.Diagnostics;
using System.Formats.Tar;
using System.IO.Compression;
using System.Runtime.InteropServices;

var pidOption = new Option<int>("--pid") { Description = "The process ID of the main application to wait for it to exit." };
var appPathOption = new Option<string>("--app-path") { Description = "The path to the main application executable to restart." };
var currentVersionOption = new Option<string>("--current-version") { Description = "The current version of the application in SemVer format." };

var rootCommand = new RootCommand("GUI Updater for OpenLoco Object Editor")
{
	pidOption,
	appPathOption,
	currentVersionOption,
};

// taken from ObjectEditorModel.cs
const string ApplicationName = "OpenLoco Object Editor";
const string LoggingFileName = "objectEditorUpdater.log";

rootCommand.SetAction(UpdateEditor);
return await rootCommand.Parse(args).InvokeAsync();

async Task UpdateEditor(ParseResult parseResult, CancellationToken cancellationToken)
{
	var programDataPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), ApplicationName);
	_ = Directory.CreateDirectory(programDataPath);
	var loggingFile = Path.Combine(programDataPath, LoggingFileName);
	// FileMode.Create truncates the log; File.OpenWrite would leave stale trailing text from a
	// previous, longer run appended after the new (shorter) contents.
	using var logStream = new StreamWriter(File.Create(loggingFile));
	Console.SetOut(logStream);
	Console.SetError(logStream);

	Console.WriteLine($"=== OpenLoco Object Editor Updater started ===");
	Console.WriteLine($"Logs can be found in {loggingFile}");

	// parsing arguments
	var pid = parseResult.GetValue(pidOption);
	var appPath = parseResult.GetValue(appPathOption);
	var currentVersionString = parseResult.GetValue(currentVersionOption);
	var platform = PlatformSpecific.GetPlatform;

	if (string.IsNullOrEmpty(appPath))
	{
		Console.WriteLine("Current editor path is empty; using the running bundle or current directory.");

		if (platform == OSPlatform.OSX)
		{
			// The updater lives in ObjectEditor.app/Contents/MacOS alongside the editor.
			var processBundlePath = PlatformSpecific.GetMacAppBundlePath(Environment.ProcessPath);
			if (processBundlePath != null)
			{
				appPath = Path.Combine(processBundlePath, "Contents", "MacOS", PlatformSpecific.EditorPlatformBinaryName(platform));
			}
		}

		if (string.IsNullOrEmpty(appPath))
		{
			var appDir = Directory.GetCurrentDirectory();
			var appName = PlatformSpecific.EditorPlatformBinaryName(platform);
			appPath = Path.Combine(appDir, appName);
		}

		Console.WriteLine($"Current editor path is \"{appPath}\"");
	}

	if (string.IsNullOrEmpty(currentVersionString))
	{
		Console.WriteLine("Current version is empty");
	}

	// latest version
	var latestVersion = await GetLatestVersionAsync(cancellationToken);

	if (latestVersion == null)
	{
		Console.Error.WriteLine("Unable to determine the latest version. Cannot automatically update.");
		return;
	}

	// current version
	if (currentVersionString == null || !SemanticVersion.TryParse(currentVersionString, out var currentVersion) || currentVersion == null || currentVersion == VersionHelpers.UnknownVersion)
	{
		Console.WriteLine("Unable to parse current version - will attempt to download the latest version");
		currentVersion = null;
	}
	else
	{
		Console.WriteLine($"Current version: {currentVersion}");
	}

	// compare versions
	if (currentVersion != null && latestVersion <= currentVersion)
	{
		Console.WriteLine("Current version is the latest version - no update needed");
		return;
	}

	// kill existing editor processes
	if (pid > 0)
	{
		try
		{
			var mainProcess = Process.GetProcessById(pid);
			Console.WriteLine($"Waiting for main application (PID: {pid}) to exit...");
			await mainProcess.WaitForExitAsync(cancellationToken);
			Console.WriteLine("Main application has exited.");
		}
		catch (ArgumentException)
		{
			// Process with an invalid PID or one that has already exited.
			Console.WriteLine($"Process with PID {pid} not found. It might have already exited (which is a good thing)");
		}
	}

	// actually download
	var url = VersionHelpers.UrlForDownload(latestVersion, platform);
	var filename = Path.GetFileName(url);
	var tempArchivePath = Path.Combine(Path.GetTempPath(), filename);
	var extractionPath = GetInstallRoot(appPath, platform);

	if (string.IsNullOrEmpty(extractionPath))
	{
		Console.WriteLine("Invalid application path");
		return;
	}

	string? stagingPath = null;
	try
	{
		Console.WriteLine($"Downloading update from {url}...");
		using (var httpClient = new HttpClient())
		{
			var response = await httpClient.GetAsync(url, cancellationToken);
			_ = response.EnsureSuccessStatusCode();
			await using (var fs = new FileStream(tempArchivePath, FileMode.Create, FileAccess.Write, FileShare.None))
			{
				await response.Content.CopyToAsync(fs, cancellationToken);
			}
		}

		Console.WriteLine($"Update downloaded to {tempArchivePath}.");

		Console.WriteLine($"Installing update to {extractionPath}...");
		if (platform == OSPlatform.OSX)
		{
			var bundlePath = PlatformSpecific.GetMacAppBundlePath(appPath);
			if (bundlePath == null)
			{
				throw new InvalidOperationException($"Unable to locate the .app bundle for \"{appPath}\".");
			}

			// Extract beside the installed bundle so the swap is a same-volume rename and a failed
			// extraction can never leave a half-written application behind.
			stagingPath = Path.Combine(extractionPath, $".ObjectEditorUpdate-{Guid.NewGuid():N}");
			_ = Directory.CreateDirectory(stagingPath);
			ExtractArchive(tempArchivePath, stagingPath);

			var newBundlePath = Path.Combine(stagingPath, PlatformSpecific.MacAppBundleName);
			var newExecutablePath = Path.Combine(newBundlePath, "Contents", "MacOS", PlatformSpecific.EditorPlatformBinaryName(OSPlatform.OSX));
			if (!File.Exists(newExecutablePath))
			{
				throw new InvalidOperationException("The downloaded update does not contain a valid ObjectEditor.app bundle.");
			}

			RestoreExecutablePermissions(newBundlePath, platform);
			InstallMacBundle(newBundlePath, bundlePath);
		}
		else
		{
			ExtractArchive(tempArchivePath, extractionPath);
			RestoreExecutablePermissions(extractionPath, platform);
		}
		Console.WriteLine("Installation complete");
	}
	catch (Exception ex)
	{
		Console.WriteLine($"An error occurred during the update process: {ex.Message}");
		// Restart the original app even if the update fails
	}
	finally
	{
		if (File.Exists(tempArchivePath))
		{
			File.Delete(tempArchivePath);
		}
		if (stagingPath != null && Directory.Exists(stagingPath))
		{
			TryDeleteDirectory(stagingPath);
		}
	}

	Console.WriteLine($"Restarting editor at: {appPath}");
	try
	{
		if (platform == OSPlatform.OSX)
		{
			// Relaunch through `open` so macOS launches the bundle rather than the raw inner binary.
			var bundlePath = PlatformSpecific.GetMacAppBundlePath(appPath) ?? appPath;
			_ = Process.Start(new ProcessStartInfo("open", ["-n", bundlePath]) { UseShellExecute = false, CreateNoWindow = true, });
		}
		else
		{
			_ = Process.Start(new ProcessStartInfo(appPath) { UseShellExecute = false, CreateNoWindow = true, });
		}
	}
	catch (Exception ex)
	{
		Console.WriteLine($"Failed to restart the editor: {ex.Message}");
	}
}

// The directory the archive should be extracted into, ie the folder that holds the app/bundle.
static string? GetInstallRoot(string appPath, OSPlatform platform)
{
	var fullAppPath = Path.GetFullPath(appPath);
	if (platform == OSPlatform.OSX)
	{
		// appPath is <root>/ObjectEditor.app/Contents/MacOS/ObjectEditor and the archive contains
		// ObjectEditor.app/..., so extract into <root>.
		var bundlePath = PlatformSpecific.GetMacAppBundlePath(fullAppPath);
		return bundlePath == null ? null : Path.GetDirectoryName(bundlePath);
	}

	return Path.GetDirectoryName(fullAppPath);
}

static void InstallMacBundle(string newBundlePath, string targetBundlePath)
{
	var backupPath = $"{targetBundlePath}.old-{Guid.NewGuid():N}";
	var movedOldBundle = false;
	try
	{
		if (Directory.Exists(targetBundlePath))
		{
			Directory.Move(targetBundlePath, backupPath);
			movedOldBundle = true;
		}

		Directory.Move(newBundlePath, targetBundlePath);

		if (movedOldBundle)
		{
			TryDeleteDirectory(backupPath);
		}
	}
	catch
	{
		if (movedOldBundle && !Directory.Exists(targetBundlePath) && Directory.Exists(backupPath))
		{
			try
			{
				Directory.Move(backupPath, targetBundlePath);
			}
			catch (Exception restoreEx)
			{
				Console.WriteLine($"Failed to restore the previous application bundle: {restoreEx.Message}");
			}
		}

		throw;
	}
}

static void ExtractArchive(string archivePath, string destination)
{
	if (archivePath.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
	{
		ZipFile.ExtractToDirectory(archivePath, destination, true);
	}
	else if (archivePath.EndsWith(".tar.gz", StringComparison.OrdinalIgnoreCase) || archivePath.EndsWith(".tgz", StringComparison.OrdinalIgnoreCase))
	{
		using var fileStream = File.OpenRead(archivePath);
		using var gzipStream = new GZipStream(fileStream, CompressionMode.Decompress);
		TarFile.ExtractToDirectory(gzipStream, destination, true);
	}
	else if (archivePath.EndsWith(".tar", StringComparison.OrdinalIgnoreCase))
	{
		if (OperatingSystem.IsWindows())
		{
			throw new NotSupportedException($"Unsupported archive type on Windows: \"{Path.GetFileName(archivePath)}\"");
		}

		// Linux release archives are bzip2-compressed tar files; System.Formats.Tar has no bzip2 decoder.
		using var tarProcess = Process.Start(new ProcessStartInfo("tar", ["-xjf", archivePath, "-C", destination, "--no-same-owner"])
		{
			UseShellExecute = false,
			RedirectStandardError = true,
		}) ?? throw new InvalidOperationException("Unable to start tar.");

		var stderr = tarProcess.StandardError.ReadToEnd();
		tarProcess.WaitForExit();
		if (tarProcess.ExitCode != 0)
		{
			throw new InvalidOperationException($"tar exited with code {tarProcess.ExitCode}: {stderr}");
		}
	}
	else
	{
		throw new NotSupportedException($"Unsupported archive type: \"{Path.GetFileName(archivePath)}\"");
	}
}

// Zip archives do not reliably carry unix file modes, so the extracted binaries need their exec bits set.
static void RestoreExecutablePermissions(string installRoot, OSPlatform platform)
{
	if (OperatingSystem.IsWindows())
	{
		return;
	}

	const UnixFileMode executableMode = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
		| UnixFileMode.GroupRead | UnixFileMode.GroupExecute
		| UnixFileMode.OtherRead | UnixFileMode.OtherExecute;

	string[] executablePaths = platform == OSPlatform.OSX
		?
		[
			Path.Combine(installRoot, "Contents", "MacOS", VersionHelpers.ObjectEditorName),
			Path.Combine(installRoot, "Contents", "MacOS", VersionHelpers.ObjectEditorUpdaterName),
		]
		:
		[
			Path.Combine(installRoot, VersionHelpers.ObjectEditorName),
			Path.Combine(installRoot, VersionHelpers.ObjectEditorUpdaterName),
		];

	foreach (var path in executablePaths)
	{
		if (File.Exists(path))
		{
			File.SetUnixFileMode(path, executableMode);
			Console.WriteLine($"Restored executable permissions on \"{path}\"");
		}
	}
}

static void TryDeleteDirectory(string path)
{
	try
	{
		if (Directory.Exists(path))
		{
			Directory.Delete(path, true);
		}
	}
	catch (Exception ex)
	{
		Console.WriteLine($"Failed to delete temporary directory \"{path}\": {ex.Message}");
	}
}

static async Task<SemanticVersion?> GetLatestVersionAsync(CancellationToken cancellationToken)
{
	try
	{
		Console.WriteLine("Checking for the latest version...");
		var latestVersion = await VersionHelpers.GetLatestAppVersionAsync(VersionHelpers.ObjectEditorName, cancellationToken: cancellationToken);
		Console.WriteLine($"Latest version available: {latestVersion}");
		return latestVersion;
	}
	catch (Exception ex)
	{
		Console.Error.WriteLine($"An error occurred while checking for the latest version: {ex.Message}");
		return null;
	}
}
