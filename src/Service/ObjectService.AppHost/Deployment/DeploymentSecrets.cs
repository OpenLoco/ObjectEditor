using System.Text.RegularExpressions;

namespace ObjectService.AppHost.Deployment;

internal static partial class DeploymentSecrets
{
	public const string JwtKeyParameterName = "jwt-key";
	public const string AdminPasswordParameterName = "admin-password";
	public const string JwtKeyEnvironmentName = "JWT_KEY";
	public const string AdminPasswordEnvironmentName = "ADMIN_PASSWORD";

	private const int MinimumJwtKeyLength = 32;
	private const int MinimumAdminPasswordLength = 12;

	public static void Validate(string jwtKey, string adminPassword)
	{
		var errors = new List<string>();

		if (string.IsNullOrEmpty(jwtKey) || jwtKey.Length < MinimumJwtKeyLength)
		{
			errors.Add($"JwtSettings:Key must be at least {MinimumJwtKeyLength} characters long (generate with: openssl rand -base64 48).");
		}
		else if (jwtKey.Length > 4096)
		{
			errors.Add("JwtSettings:Key must be at most 4096 characters long.");
		}

		if (string.IsNullOrEmpty(adminPassword) || adminPassword.Length < MinimumAdminPasswordLength)
		{
			errors.Add($"AdminUser:Password must be at least {MinimumAdminPasswordLength} characters long.");
		}
		else
		{
			if (!adminPassword.Any(char.IsDigit))
			{
				errors.Add("AdminUser:Password must contain at least one digit.");
			}

			if (!adminPassword.Any(char.IsLower))
			{
				errors.Add("AdminUser:Password must contain at least one lowercase letter.");
			}

			if (!adminPassword.Any(char.IsUpper))
			{
				errors.Add("AdminUser:Password must contain at least one uppercase letter.");
			}

			if (!adminPassword.Any(ch => !char.IsLetterOrDigit(ch)))
			{
				errors.Add("AdminUser:Password must contain at least one non-alphanumeric character.");
			}
		}

		if (errors.Count > 0)
		{
			throw new InvalidOperationException(
				"Invalid deployment secrets:" + Environment.NewLine
				+ string.Join(Environment.NewLine, errors.Select(error => $" - {error}")));
		}

		_ = QuoteEnvFileValue(jwtKey, "JwtSettings:Key");
		_ = QuoteEnvFileValue(adminPassword, "AdminUser:Password");
	}

	/// <summary>
	/// Formats a value for Aspire's generated environment file so Docker Compose reads it
	/// literally. Single-quoted values are not interpolated by Compose; values that contain
	/// characters Compose treats specially are therefore quoted.
	/// </summary>
	public static string QuoteEnvFileValue(string value, string name)
	{
		if (value.IndexOfAny(['\r', '\n', '\0']) >= 0)
		{
			throw new InvalidOperationException($"{name} must not contain line breaks or NUL characters.");
		}

		if (SafeUnquotedValueRegex().IsMatch(value))
		{
			return value;
		}

		if (!value.Contains('\'') && !value.Contains('\\'))
		{
			return $"'{value}'";
		}

		throw new InvalidOperationException(
			$"{name} contains characters that cannot be safely placed in the deployment environment file. "
			+ "Use only letters, digits, and '@%+=:,./_-' (quotes and backslashes are not supported).");
	}

	public static string ShellQuote(string value) => "'" + value.Replace("'", "'\"'\"'") + "'";

	[GeneratedRegex("^[A-Za-z0-9@%+=:,./_-]+$")]
	private static partial Regex SafeUnquotedValueRegex();
}
