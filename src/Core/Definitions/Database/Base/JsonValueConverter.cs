using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace Definitions.Database;

/// <summary>
/// Serialises a complex object-model property (list, nested object, dictionary, jagged array, ...)
/// to a JSON string so it can be persisted in a single SQLite <c>json</c> column.
/// </summary>
/// <typeparam name="T">The complex CLR type of the property.</typeparam>
public class JsonValueConverter<T> : ValueConverter<T, string>
	where T : notnull
{
	public static readonly JsonSerializerOptions SerializerOptions = new()
	{
		DefaultIgnoreCondition = JsonIgnoreCondition.Never,
		WriteIndented = false,
	};

	public JsonValueConverter()
		: base(
			value => Serialize(value),
			value => Deserialize(value))
	{ }

	static JsonTypeInfo<T> TypeInfo
		=> DefinitionsJsonContext.Default.GetTypeInfo(typeof(T)) as JsonTypeInfo<T>
			?? throw new InvalidOperationException($"Type '{typeof(T).FullName}' is not registered in {nameof(DefinitionsJsonContext)}.");

	public static string Serialize(T value)
		=> value is null ? string.Empty : JsonSerializer.Serialize(value, TypeInfo);

	public static T Deserialize(string value)
		=> string.IsNullOrEmpty(value)
			? CreateDefault()
			: JsonSerializer.Deserialize(value, TypeInfo)!;

	/// <summary>
	/// Creates an empty instance for a value that was stored as an empty string (the default used by the
	/// SQLite provider when adding non-nullable columns to an existing table), so pre-existing rows read back as
	/// empty collections/objects rather than <see langword="null"/>.
	/// </summary>
	[UnconditionalSuppressMessage("Trimming", "IL2087", Justification = "Every T type mapped by JsonColumnConvention is an object-model record or collection with a public parameterless constructor; these types are preserved by the ILLink descriptor.")]
	private static T CreateDefault()
	{
		var type = typeof(T);

		if (type == typeof(string))
		{
			return (T)(object)string.Empty;
		}

		if (type.IsArray)
		{
			return (T)(object)Array.CreateInstance(type.GetElementType()!, 0);
		}

		try
		{
			return (T?)Activator.CreateInstance(type) ?? default!;
		}
		catch (MissingMethodException)
		{
			return default!;
		}
	}
}

/// <summary>
/// Change-tracking comparer used for properties persisted through <see cref="JsonValueConverter{T}"/>.
/// Compares (and snapshots) the values by their JSON representation so collection/nested mutations are detected.
/// </summary>
/// <typeparam name="T">The complex CLR type of the property.</typeparam>
public class JsonValueComparer<T> : ValueComparer<T>
	where T : notnull
{
	[UnconditionalSuppressMessage("Trimming", "IL2091", Justification = "All T types serialized by JsonValueConverter are object-model types whose public properties/methods are preserved by the Definitions trimmer root.")]
	public JsonValueComparer()
		: base(
			(a, b) => JsonValueConverter<T>.Serialize(a!) == JsonValueConverter<T>.Serialize(b!),
			v => v == null ? 0 : JsonValueConverter<T>.Serialize(v).GetHashCode(StringComparison.Ordinal),
			v => JsonValueConverter<T>.Deserialize(JsonValueConverter<T>.Serialize(v)))
	{ }
}
