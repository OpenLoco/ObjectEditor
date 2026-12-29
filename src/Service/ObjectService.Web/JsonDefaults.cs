using System.Text.Json;

namespace ObjectService.Web;

/// <summary>Shared JSON options matching the API's web defaults (camelCase, case-insensitive, integer enums).</summary>
public static class JsonDefaults
{
	public static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);
}