using Definitions.DTO.Identity;

namespace ObjectService.Web.Bff;

/// <summary>Bearer token response returned by the API's Identity endpoints.</summary>
public sealed record TokenResponse(
	string? TokenType,
	string AccessToken,
	long ExpiresIn,
	string? RefreshToken);

public sealed record LoginRequest(
	string Email,
	string Password,
	string? TwoFactorCode = null,
	string? TwoFactorRecoveryCode = null);

public sealed record RegisterRequest(string Email, string UserName, string Password);

public sealed record RefreshRequest(string RefreshToken);

public sealed record ForgotPasswordRequest(string Email);

public sealed record ResetPasswordRequest(string Email, string ResetCode, string NewPassword);

public sealed record ResendConfirmationEmailRequest(string Email);

public sealed record InfoRequest(string? NewEmail, string? OldPassword, string? NewPassword);

public sealed record InfoResponse(string Email, bool IsEmailConfirmed);