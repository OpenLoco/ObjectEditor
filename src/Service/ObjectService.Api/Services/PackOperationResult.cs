namespace ObjectService.Services;

public enum PackOperationOutcome
{
	Ok,
	NotFound,
	Forbidden,
	InvalidRequest,
}

public sealed record PackOperationResult<T>(PackOperationOutcome Outcome, T? Value, string? ErrorMessage)
{
	public static PackOperationResult<T> Ok(T value) => new(PackOperationOutcome.Ok, value, null);
	public static PackOperationResult<T> NotFound() => new(PackOperationOutcome.NotFound, default, null);
	public static PackOperationResult<T> Forbidden() => new(PackOperationOutcome.Forbidden, default, "You do not have permission to modify this pack.");
	public static PackOperationResult<T> InvalidRequest(string message) => new(PackOperationOutcome.InvalidRequest, default, message);
}