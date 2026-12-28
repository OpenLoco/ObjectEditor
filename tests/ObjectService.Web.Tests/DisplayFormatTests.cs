using Definitions;
using Definitions.DTO;
using Definitions.ObjectModels.Types;
using ObjectService.Web.Services;
using NUnit.Framework;

namespace ObjectService.Web.Tests;

[TestFixture]
public sealed class DisplayFormatTests
{
	[Test]
	public void Date_FormatsIsoOrDash()
	{
		Assert.That(DisplayFormat.Date(new DateOnly(2024, 3, 9)), Is.EqualTo("2024-03-09"));
		Assert.That(DisplayFormat.Date((DateOnly?)null), Is.EqualTo("-"));
	}

	[Test]
	public void LanguageLabel_MapsKnownLanguages()
	{
		Assert.That(DisplayFormat.LanguageLabel(LanguageId.English_UK), Is.EqualTo("English (UK)"));
		Assert.That(DisplayFormat.LanguageLabel(LanguageId.English_US), Is.EqualTo("English (US)"));
		Assert.That(DisplayFormat.LanguageLabel(LanguageId.id_12), Is.EqualTo("Other"));
		Assert.That(DisplayFormat.LanguageLabel(LanguageId.Chinese_Simplified), Is.EqualTo("Chinese Simplified"));
	}

	[Test]
	public void EnumLabel_ReplacesUnderscoresWithSpaces()
	{
		Assert.That(DisplayFormat.EnumLabel(LanguageId.Chinese_Simplified), Is.EqualTo("Chinese Simplified"));
		Assert.That(DisplayFormat.EnumLabel(ObjectAvailability.Available), Is.EqualTo("Available"));
	}

	[Test]
	public void ChecksumAndHash_AreZeroPaddedHex()
	{
		Assert.That(DisplayFormat.Checksum(0x1A2B), Is.EqualTo("0x00001A2B"));
		Assert.That(DisplayFormat.Hash(0x1A2B), Is.EqualTo("0x0000000000001A2B"));
	}

	[Test]
	public void AvailabilityClass_MapsToStatusPillClasses()
	{
		Assert.That(DisplayFormat.AvailabilityClass(ObjectAvailability.Available), Is.EqualTo("status-pill status-pill--available"));
		Assert.That(DisplayFormat.AvailabilityClass(ObjectAvailability.Missing), Is.EqualTo("status-pill status-pill--missing"));
		Assert.That(DisplayFormat.AvailabilityClass(ObjectAvailability.Unavailable), Is.EqualTo("status-pill status-pill--unavailable"));
	}

	[Test]
	public void LicenceName_UsesNameOrDash()
	{
		Assert.That(DisplayFormat.LicenceName(null), Is.EqualTo("-"));
		Assert.That(DisplayFormat.LicenceName(new DtoLicenceEntry(1, "MIT", "MIT License")), Is.EqualTo("MIT"));
	}
}