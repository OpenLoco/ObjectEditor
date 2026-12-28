using System.Globalization;
using Definitions;
using Definitions.DTO;
using Definitions.ObjectModels.Types;

namespace ObjectService.Web.Services;

/// <summary>Formatting helpers shared by the list, detail and admin pages.</summary>
public static class DisplayFormat
{
	public static string Date(DateOnly? value) => value?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "-";

	public static string Date(DateOnly value) => value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

	public static string AvailabilityClass(ObjectAvailability availability) => availability switch
	{
		ObjectAvailability.Available => "status-pill status-pill--available",
		ObjectAvailability.Missing => "status-pill status-pill--missing",
		_ => "status-pill status-pill--unavailable",
	};

	public static string LanguageLabel(LanguageId language) => language switch
	{
		LanguageId.English_UK => "English (UK)",
		LanguageId.English_US => "English (US)",
		LanguageId.id_12 => "Other",
		_ => language.ToString().Replace('_', ' '),
	};

	public static string EnumLabel<TEnum>(TEnum value) where TEnum : struct, Enum
		=> value.ToString().Replace('_', ' ');

	public static string Checksum(uint value) => $"0x{value:X8}";

	public static string Hash(ulong value) => $"0x{value:X16}";

	public static string LicenceName(DtoLicenceEntry? licence) => licence?.Name ?? "-";
}