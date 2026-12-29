using Definitions.DTO.Identity;
using Microsoft.Extensions.Logging;
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Gui.Services;

/// <summary>
/// Persists the desktop account session outside <c>settings.json</c> so tokens are never written to
/// the plain settings file. On Windows the payload is encrypted with DPAPI for the current user; on
/// other platforms the file is restricted to the current user where the OS supports it.
/// </summary>
public sealed class ProtectedSessionStore(string filePath, ISecretProtector? protector = null, ILogger? logger = null)
{
	static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

	readonly ISecretProtector secretProtector = protector ?? new OperatingSystemSecretProtector(logger);
	readonly ILogger? log = logger;

	public string FilePath { get; } = filePath;

	public StoredAccountSession? Load()
	{
		if (!File.Exists(FilePath))
		{
			return null;
		}

		try
		{
			var protectedBytes = File.ReadAllBytes(FilePath);
			var plaintext = secretProtector.Unprotect(protectedBytes);
			var session = JsonSerializer.Deserialize<StoredAccountSession>(plaintext, JsonOptions);
			if (session is null
				|| string.IsNullOrWhiteSpace(session.ServerAddress)
				|| string.IsNullOrWhiteSpace(session.AccessToken)
				|| session.User is null)
			{
				log?.LogWarning("Ignoring an invalid stored account session.");
				Clear();
				return null;
			}

			return session;
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException or JsonException or NotSupportedException)
		{
			log?.LogWarning("Unable to read the stored account session; clearing it. Reason: {Reason}", ex.GetType().Name);
			Clear();
			return null;
		}
	}

	public bool Save(StoredAccountSession session)
	{
		try
		{
			var directory = Path.GetDirectoryName(FilePath);
			if (!string.IsNullOrEmpty(directory))
			{
				_ = Directory.CreateDirectory(directory);
			}

			var plaintext = JsonSerializer.SerializeToUtf8Bytes(session, JsonOptions);
			var protectedBytes = secretProtector.Protect(plaintext);
			var tempPath = FilePath + ".tmp";
			File.WriteAllBytes(tempPath, protectedBytes);
			File.Move(tempPath, FilePath, overwrite: true);
			RestrictFilePermissions();
			return true;
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException or NotSupportedException)
		{
			log?.LogWarning("Unable to save the account session securely. Reason: {Reason}", ex.GetType().Name);
			return false;
		}
	}

	public void Clear()
	{
		try
		{
			if (File.Exists(FilePath))
			{
				File.Delete(FilePath);
			}
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
			log?.LogWarning("Unable to delete the stored account session. Reason: {Reason}", ex.GetType().Name);
		}
	}

	void RestrictFilePermissions()
	{
		if (OperatingSystem.IsWindows())
		{
			return;
		}

		try
		{
			File.SetUnixFileMode(FilePath, UnixFileMode.UserRead | UnixFileMode.UserWrite);
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
		{
			log?.LogWarning("Unable to restrict account session file permissions. Reason: {Reason}", ex.GetType().Name);
		}
	}
}

public sealed record StoredAccountSession(
	string ServerAddress,
	DtoCurrentUser User,
	string TokenType,
	string AccessToken,
	string? RefreshToken,
	DateTimeOffset AccessTokenExpiresAt);

public interface ISecretProtector
{
	byte[] Protect(byte[] plaintext);
	byte[] Unprotect(byte[] ciphertext);
}

/// <summary>Uses Windows DPAPI (current-user scope) when available; otherwise leaves the payload for user-only file permissions.</summary>
public sealed class OperatingSystemSecretProtector(ILogger? logger = null) : ISecretProtector
{
	static readonly byte[] Entropy = Encoding.UTF8.GetBytes("OpenLoco.ObjectEditor.AccountSession.v1");
	bool warned;

	public byte[] Protect(byte[] plaintext)
	{
		if (OperatingSystem.IsWindows())
		{
			return Dpapi.Protect(plaintext, Entropy);
		}

		WarnFallback();
		return plaintext;
	}

	public byte[] Unprotect(byte[] ciphertext)
	{
		if (OperatingSystem.IsWindows())
		{
			return Dpapi.Unprotect(ciphertext, Entropy);
		}

		WarnFallback();
		return ciphertext;
	}

	void WarnFallback()
	{
		if (warned)
		{
			return;
		}

		warned = true;
		logger?.LogWarning("DPAPI is not available on this platform; the account session file is protected only by user file permissions.");
	}
}

static class Dpapi
{
	const int CryptProtectUiForbidden = 0x1;

	[StructLayout(LayoutKind.Sequential)]
	struct DataBlob
	{
		public int Size;
		public IntPtr Data;
	}

	[DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
	[return: MarshalAs(UnmanagedType.Bool)]
	static extern bool CryptProtectData(
		ref DataBlob dataIn,
		string? description,
		ref DataBlob optionalEntropy,
		IntPtr reserved,
		IntPtr promptStruct,
		int flags,
		out DataBlob dataOut);

	[DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
	[return: MarshalAs(UnmanagedType.Bool)]
	static extern bool CryptUnprotectData(
		ref DataBlob dataIn,
		IntPtr description,
		ref DataBlob optionalEntropy,
		IntPtr reserved,
		IntPtr promptStruct,
		int flags,
		out DataBlob dataOut);

	[DllImport("kernel32.dll", SetLastError = true)]
	static extern IntPtr LocalFree(IntPtr memory);

	public static byte[] Protect(byte[] plaintext, byte[] entropy)
		=> Transform(plaintext, entropy, protect: true);

	public static byte[] Unprotect(byte[] ciphertext, byte[] entropy)
		=> Transform(ciphertext, entropy, protect: false);

	static byte[] Transform(byte[] input, byte[] entropy, bool protect)
	{
		var inputBlob = new DataBlob { Size = input.Length, Data = Marshal.AllocHGlobal(Math.Max(1, input.Length)) };
		var entropyBuffer = Marshal.AllocHGlobal(Math.Max(1, entropy.Length));
		try
		{
			if (input.Length > 0)
			{
				Marshal.Copy(input, 0, inputBlob.Data, input.Length);
			}

			if (entropy.Length > 0)
			{
				Marshal.Copy(entropy, 0, entropyBuffer, entropy.Length);
			}

			DataBlob outputBlob;
			var entropyBlob = new DataBlob { Size = entropy.Length, Data = entropyBuffer };
			var succeeded = protect
				? CryptProtectData(ref inputBlob, null, ref entropyBlob, IntPtr.Zero, IntPtr.Zero, CryptProtectUiForbidden, out outputBlob)
				: CryptUnprotectData(ref inputBlob, IntPtr.Zero, ref entropyBlob, IntPtr.Zero, IntPtr.Zero, CryptProtectUiForbidden, out outputBlob);
			if (!succeeded)
			{
				throw new CryptographicException(Marshal.GetLastWin32Error());
			}

			try
			{
				var result = new byte[outputBlob.Size];
				if (outputBlob.Size > 0)
				{
					Marshal.Copy(outputBlob.Data, result, 0, outputBlob.Size);
				}

				return result;
			}
			finally
			{
				if (outputBlob.Data != IntPtr.Zero)
				{
					_ = LocalFree(outputBlob.Data);
				}
			}
		}
		finally
		{
			Marshal.FreeHGlobal(inputBlob.Data);
			Marshal.FreeHGlobal(entropyBuffer);
		}
	}
}
