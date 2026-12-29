using System.Runtime.InteropServices;
using System.Security.Principal;

namespace Common;

public static class PlatformSpecific
{
	// For Unix-like systems (Linux, macOS)
	static class UnixUserChecker
	{
		// Imports the geteuid() function from libc (the standard C library)
		// geteuid() returns the effective user ID of the calling process.
		// A value of 0 typically indicates the root user.
		[DllImport("libc", EntryPoint = "geteuid")]
		internal static extern uint geteuid();

		public static bool IsRoot()
			=> geteuid() == 0;
	}

	public static bool RunningAsAdmin()
	{
		if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
		{
			var identity = WindowsIdentity.GetCurrent();
			var principal = new WindowsPrincipal(identity);
			return principal.IsInRole(WindowsBuiltInRole.Administrator);
		}
		else if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux) || RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
		{
			return UnixUserChecker.IsRoot();
		}

		return false;
	}

	public const string MacAppBundleName = "ObjectEditor.app";

	public static string EditorPlatformZipName(OSPlatform platform) =>
		EditorPlatformZipName(platform, RuntimeInformation.ProcessArchitecture);

	// win:   object-editor-5.3.5-win-x64.zip
	// osx:   object-editor-5.3.5-osx-arm64.zip / object-editor-5.3.5-osx-x64.zip
	// linux: object-editor-5.3.5-linux-x64.tar
	public static string EditorPlatformZipName(OSPlatform platform, Architecture architecture)
	{
		var rid = RuntimeIdentifierFor(platform, architecture);

		return platform == OSPlatform.Windows ? $"{rid}.zip"
			: platform == OSPlatform.OSX ? $"{rid}.zip"
			: platform == OSPlatform.Linux ? $"{rid}.tar"
			: throw new PlatformNotSupportedException();
	}

	public static string EditorPlatformBinaryName(OSPlatform platform) =>
		platform == OSPlatform.Windows ? $"{VersionHelpers.ObjectEditorName}.exe" :
		platform == OSPlatform.OSX ? VersionHelpers.ObjectEditorName :
		platform == OSPlatform.Linux ? VersionHelpers.ObjectEditorName :
		throw new PlatformNotSupportedException();

	public static string EditorPlatformUpdaterName(OSPlatform platform) =>
		platform == OSPlatform.Windows ? $"{VersionHelpers.ObjectEditorUpdaterName}.exe" :
		platform == OSPlatform.OSX ? VersionHelpers.ObjectEditorUpdaterName :
		platform == OSPlatform.Linux ? VersionHelpers.ObjectEditorUpdaterName :
		throw new PlatformNotSupportedException();

	// the runtime identifier used by build.sh, eg win-x64, osx-arm64, linux-x64
	public static string RuntimeIdentifierFor(OSPlatform platform, Architecture architecture)
	{
		var arch = architecture switch
		{
			Architecture.X64 => "x64",
			Architecture.Arm64 => "arm64",
			_ => throw new PlatformNotSupportedException($"Architecture {architecture} is not supported."),
		};

		return platform == OSPlatform.Windows ? $"win-{arch}"
			: platform == OSPlatform.OSX ? $"osx-{arch}"
			: platform == OSPlatform.Linux ? $"linux-{arch}"
			: throw new PlatformNotSupportedException();
	}

	// eg /Applications/ObjectEditor.app/Contents/MacOS/ObjectEditor -> /Applications/ObjectEditor.app
	public static string? GetMacAppBundlePath(string? appPath)
	{
		if (string.IsNullOrWhiteSpace(appPath))
		{
			return null;
		}

		var fullPath = Path.GetFullPath(appPath).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
		if (string.Equals(Path.GetExtension(fullPath), ".app", StringComparison.OrdinalIgnoreCase))
		{
			return fullPath;
		}

		// if the path is the executable (or a file that does not exist yet), start from its directory
		if (!Directory.Exists(fullPath) || File.Exists(fullPath))
		{
			fullPath = Path.GetDirectoryName(fullPath) ?? string.Empty;
		}

		if (string.IsNullOrEmpty(fullPath))
		{
			return null;
		}

		for (var directory = new DirectoryInfo(fullPath); directory != null; directory = directory.Parent)
		{
			if (string.Equals(directory.Extension, ".app", StringComparison.OrdinalIgnoreCase))
			{
				return directory.FullName;
			}
		}

		return null;
	}

	public static OSPlatform GetPlatform =>
		RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? OSPlatform.Windows :
		RuntimeInformation.IsOSPlatform(OSPlatform.OSX) ? OSPlatform.OSX :
		RuntimeInformation.IsOSPlatform(OSPlatform.Linux) ? OSPlatform.Linux :
		throw new PlatformNotSupportedException();
}
