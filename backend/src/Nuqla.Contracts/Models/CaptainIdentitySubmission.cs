// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record CaptainIdentitySubmission(
    [property: JsonPropertyName("nationalNumber"), JsonRequired] string NationalNumber,
    [property: JsonPropertyName("identityUploadId"), JsonRequired] Guid IdentityUploadId,
    [property: JsonPropertyName("drivingLicenseUploadId"), JsonRequired] Guid DrivingLicenseUploadId,
    [property: JsonPropertyName("identityExpiresAt"), JsonRequired] DateTimeOffset IdentityExpiresAt,
    [property: JsonPropertyName("drivingLicenseExpiresAt"), JsonRequired] DateTimeOffset DrivingLicenseExpiresAt);
