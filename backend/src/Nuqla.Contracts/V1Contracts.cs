// Generated from OpenAPI contract; not domain entities.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record Problem(
    [property: JsonPropertyName("type"), JsonRequired] string Type,
    [property: JsonPropertyName("title"), JsonRequired] string Title,
    [property: JsonPropertyName("status"), JsonRequired] int Status,
    [property: JsonPropertyName("code"), JsonRequired] string Code,
    [property: JsonPropertyName("traceId"), JsonRequired] string TraceId,
    [property: JsonPropertyName("detail"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Detail = null,
    [property: JsonPropertyName("instance"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Instance = null,
    [property: JsonPropertyName("fieldErrors"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<FieldError>? FieldErrors = null,
    [property: JsonPropertyName("retryAfterSeconds"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? RetryAfterSeconds = null);

public sealed record PageRequest(
    [property: JsonPropertyName("limit"), JsonRequired] int Limit,
    [property: JsonPropertyName("cursor"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Cursor = null);

public sealed record Money(
    [property: JsonPropertyName("minorUnits"), JsonRequired] long MinorUnits,
    [property: JsonPropertyName("currency"), JsonRequired] string Currency);

public sealed record GeoPoint(
    [property: JsonPropertyName("latitude"), JsonRequired] double Latitude,
    [property: JsonPropertyName("longitude"), JsonRequired] double Longitude);

public sealed record LocationUpdate(
    [property: JsonPropertyName("point"), JsonRequired] GeoPoint Point,
    [property: JsonPropertyName("recordedAt"), JsonRequired] DateTimeOffset RecordedAt,
    [property: JsonPropertyName("accuracyMeters"), JsonRequired] double AccuracyMeters,
    [property: JsonPropertyName("sequence"), JsonRequired] long Sequence,
    [property: JsonPropertyName("headingDegrees"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] double? HeadingDegrees = null,
    [property: JsonPropertyName("speedMetersPerSecond"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] double? SpeedMetersPerSecond = null);

public sealed record Address(
    [property: JsonPropertyName("id"), JsonRequired] Guid Id,
    [property: JsonPropertyName("label"), JsonRequired] string Label,
    [property: JsonPropertyName("formattedAddress"), JsonRequired] string FormattedAddress,
    [property: JsonPropertyName("point"), JsonRequired] GeoPoint Point);

public sealed record PlaceQuery(
    [property: JsonPropertyName("query"), JsonRequired] string Query,
    [property: JsonPropertyName("near"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] GeoPoint? Near = null);

public sealed record SavePlace(
    [property: JsonPropertyName("label"), JsonRequired] string Label,
    [property: JsonPropertyName("kind"), JsonRequired] string Kind,
    [property: JsonPropertyName("address"), JsonRequired] Address Address);

public sealed record SavedPlace(
    [property: JsonPropertyName("id"), JsonRequired] Guid Id,
    [property: JsonPropertyName("kind"), JsonRequired] string Kind,
    [property: JsonPropertyName("label"), JsonRequired] string Label,
    [property: JsonPropertyName("address"), JsonRequired] Address Address,
    [property: JsonPropertyName("version"), JsonRequired] long Version);

public sealed record OtpRequest(
    [property: JsonPropertyName("phone"), JsonRequired] string Phone,
    [property: JsonPropertyName("purpose"), JsonRequired] string Purpose,
    [property: JsonPropertyName("role"), JsonRequired] string Role);

public sealed record OtpChallenge(
    [property: JsonPropertyName("challengeId"), JsonRequired] Guid ChallengeId,
    [property: JsonPropertyName("expiresAt"), JsonRequired] DateTimeOffset ExpiresAt,
    [property: JsonPropertyName("resendAfter"), JsonRequired] DateTimeOffset ResendAfter);

public sealed record OtpVerify(
    [property: JsonPropertyName("challengeId"), JsonRequired] Guid ChallengeId,
    [property: JsonPropertyName("code"), JsonRequired] string Code);

public sealed record AdminLogin(
    [property: JsonPropertyName("email"), JsonRequired] string Email,
    [property: JsonPropertyName("password"), JsonRequired] string Password,
    [property: JsonPropertyName("otpCode"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? OtpCode = null);

public sealed record RefreshRequest(
    [property: JsonPropertyName("refreshToken"), JsonRequired] string RefreshToken);

public sealed record Session(
    [property: JsonPropertyName("accessToken"), JsonRequired] string AccessToken,
    [property: JsonPropertyName("refreshToken"), JsonRequired] string RefreshToken,
    [property: JsonPropertyName("expiresAt"), JsonRequired] DateTimeOffset ExpiresAt,
    [property: JsonPropertyName("actorId"), JsonRequired] Guid ActorId,
    [property: JsonPropertyName("role"), JsonRequired] string Role,
    [property: JsonPropertyName("permissions"), JsonRequired] IReadOnlyList<string> Permissions);

public sealed record Profile(
    [property: JsonPropertyName("id"), JsonRequired] Guid Id,
    [property: JsonPropertyName("fullName"), JsonRequired] string FullName,
    [property: JsonPropertyName("phone"), JsonRequired] string Phone,
    [property: JsonPropertyName("status"), JsonRequired] string Status,
    [property: JsonPropertyName("version"), JsonRequired] long Version,
    [property: JsonPropertyName("email"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Email = null,
    [property: JsonPropertyName("emergencyPhone"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? EmergencyPhone = null,
    [property: JsonPropertyName("cityId"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? CityId = null);

public sealed record UpdateProfile(
    [property: JsonPropertyName("fullName"), JsonRequired] string FullName,
    [property: JsonPropertyName("email"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Email = null,
    [property: JsonPropertyName("emergencyPhone"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? EmergencyPhone = null);

public sealed record Preferences(
    [property: JsonPropertyName("language"), JsonRequired] string Language,
    [property: JsonPropertyName("pushEnabled"), JsonRequired] bool PushEnabled,
    [property: JsonPropertyName("marketingEnabled"), JsonRequired] bool MarketingEnabled,
    [property: JsonPropertyName("autoTipBasisPoints"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? AutoTipBasisPoints = null);

public sealed record Reason(
    [property: JsonPropertyName("reasonCode"), JsonRequired] string ReasonCode,
    [property: JsonPropertyName("notes"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Notes = null);

public sealed record DeletionReceipt(
    [property: JsonPropertyName("requestId"), JsonRequired] Guid RequestId,
    [property: JsonPropertyName("status"), JsonRequired] string Status,
    [property: JsonPropertyName("requestedAt"), JsonRequired] DateTimeOffset RequestedAt);

public sealed record Vehicle(
    [property: JsonPropertyName("id"), JsonRequired] Guid Id,
    [property: JsonPropertyName("captainId"), JsonRequired] Guid CaptainId,
    [property: JsonPropertyName("categoryId"), JsonRequired] Guid CategoryId,
    [property: JsonPropertyName("make"), JsonRequired] string Make,
    [property: JsonPropertyName("model"), JsonRequired] string Model,
    [property: JsonPropertyName("plate"), JsonRequired] string Plate,
    [property: JsonPropertyName("color"), JsonRequired] string Color,
    [property: JsonPropertyName("seats"), JsonRequired] int Seats,
    [property: JsonPropertyName("status"), JsonRequired] string Status,
    [property: JsonPropertyName("version"), JsonRequired] long Version,
    [property: JsonPropertyName("manufactureYear"), JsonRequired] int ManufactureYear);

public sealed record VehicleInput(
    [property: JsonPropertyName("categoryId"), JsonRequired] Guid CategoryId,
    [property: JsonPropertyName("make"), JsonRequired] string Make,
    [property: JsonPropertyName("model"), JsonRequired] string Model,
    [property: JsonPropertyName("plate"), JsonRequired] string Plate,
    [property: JsonPropertyName("color"), JsonRequired] string Color,
    [property: JsonPropertyName("seats"), JsonRequired] int Seats,
    [property: JsonPropertyName("manufactureYear"), JsonRequired] int ManufactureYear);

public sealed record VehicleCategory(
    [property: JsonPropertyName("id"), JsonRequired] Guid Id,
    [property: JsonPropertyName("name"), JsonRequired] string Name,
    [property: JsonPropertyName("seats"), JsonRequired] int Seats,
    [property: JsonPropertyName("enabled"), JsonRequired] bool Enabled,
    [property: JsonPropertyName("version"), JsonRequired] long Version,
    [property: JsonPropertyName("vehicleRequirements"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? VehicleRequirements = null);

public sealed record Document(
    [property: JsonPropertyName("id"), JsonRequired] Guid Id,
    [property: JsonPropertyName("kind"), JsonRequired] string Kind,
    [property: JsonPropertyName("status"), JsonRequired] string Status,
    [property: JsonPropertyName("expiresAt"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateTimeOffset? ExpiresAt = null,
    [property: JsonPropertyName("rejectionReason"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? RejectionReason = null,
    [property: JsonPropertyName("file"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Attachment? File = null,
    [property: JsonPropertyName("reuploadInstructions"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ReuploadInstructions = null);

public sealed record UploadTicket(
    [property: JsonPropertyName("uploadId"), JsonRequired] Guid UploadId,
    [property: JsonPropertyName("uploadUrl"), JsonRequired] string UploadUrl,
    [property: JsonPropertyName("expiresAt"), JsonRequired] DateTimeOffset ExpiresAt,
    [property: JsonPropertyName("method"), JsonRequired] string Method,
    [property: JsonPropertyName("contentType"), JsonRequired] string ContentType,
    [property: JsonPropertyName("requiredHeaders"), JsonRequired] IReadOnlyList<UploadHeader> RequiredHeaders);

public sealed record DocumentInput(
    [property: JsonPropertyName("kind"), JsonRequired] string Kind,
    [property: JsonPropertyName("uploadId"), JsonRequired] Guid UploadId,
    [property: JsonPropertyName("expiresAt"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateTimeOffset? ExpiresAt = null);

public sealed record Captain(
    [property: JsonPropertyName("id"), JsonRequired] Guid Id,
    [property: JsonPropertyName("fullName"), JsonRequired] string FullName,
    [property: JsonPropertyName("phone"), JsonRequired] string Phone,
    [property: JsonPropertyName("status"), JsonRequired] string Status,
    [property: JsonPropertyName("availability"), JsonRequired] string Availability,
    [property: JsonPropertyName("version"), JsonRequired] long Version,
    [property: JsonPropertyName("vehicle"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Vehicle? Vehicle = null,
    [property: JsonPropertyName("rating"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] double? Rating = null,
    [property: JsonPropertyName("cityId"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? CityId = null,
    [property: JsonPropertyName("referenceNumber"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ReferenceNumber = null);

public sealed record Availability(
    [property: JsonPropertyName("state"), JsonRequired] string State,
    [property: JsonPropertyName("homeDestination"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] GeoPoint? HomeDestination = null,
    [property: JsonPropertyName("breakUntil"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateTimeOffset? BreakUntil = null,
    [property: JsonPropertyName("homewardUntil"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateTimeOffset? HomewardUntil = null,
    [property: JsonPropertyName("resumeMode"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ResumeMode = null);

public sealed record ZoneInput(
    [property: JsonPropertyName("name"), JsonRequired] string Name,
    [property: JsonPropertyName("polygon"), JsonRequired] IReadOnlyList<GeoPoint> Polygon,
    [property: JsonPropertyName("enabled"), JsonRequired] bool Enabled,
    [property: JsonPropertyName("cityId"), JsonRequired] Guid CityId,
    [property: JsonPropertyName("priceMultiplierBasisPoints"), JsonRequired] int PriceMultiplierBasisPoints);

public sealed record Zone(
    [property: JsonPropertyName("id"), JsonRequired] Guid Id,
    [property: JsonPropertyName("name"), JsonRequired] string Name,
    [property: JsonPropertyName("polygon"), JsonRequired] IReadOnlyList<GeoPoint> Polygon,
    [property: JsonPropertyName("enabled"), JsonRequired] bool Enabled,
    [property: JsonPropertyName("version"), JsonRequired] long Version,
    [property: JsonPropertyName("cityId"), JsonRequired] Guid CityId,
    [property: JsonPropertyName("priceMultiplierBasisPoints"), JsonRequired] int PriceMultiplierBasisPoints,
    [property: JsonPropertyName("demand"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Demand = null);

public sealed record FareRequest(
    [property: JsonPropertyName("pickup"), JsonRequired] Address Pickup,
    [property: JsonPropertyName("destination"), JsonRequired] Address Destination,
    [property: JsonPropertyName("categoryId"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? CategoryId = null,
    [property: JsonPropertyName("couponCode"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? CouponCode = null);

public sealed record FareQuote(
    [property: JsonPropertyName("id"), JsonRequired] Guid Id,
    [property: JsonPropertyName("categoryId"), JsonRequired] Guid CategoryId,
    [property: JsonPropertyName("categoryName"), JsonRequired] string CategoryName,
    [property: JsonPropertyName("seats"), JsonRequired] int Seats,
    [property: JsonPropertyName("amount"), JsonRequired] Money Amount,
    [property: JsonPropertyName("distanceMeters"), JsonRequired] long DistanceMeters,
    [property: JsonPropertyName("durationSeconds"), JsonRequired] int DurationSeconds,
    [property: JsonPropertyName("pickupEtaMinSeconds"), JsonRequired] int PickupEtaMinSeconds,
    [property: JsonPropertyName("pickupEtaMaxSeconds"), JsonRequired] int PickupEtaMaxSeconds,
    [property: JsonPropertyName("available"), JsonRequired] bool Available,
    [property: JsonPropertyName("expiresAt"), JsonRequired] DateTimeOffset ExpiresAt,
    [property: JsonPropertyName("tariffVersion"), JsonRequired] long TariffVersion);

public sealed record PricingRule(
    [property: JsonPropertyName("id"), JsonRequired] Guid Id,
    [property: JsonPropertyName("zoneId"), JsonRequired] Guid ZoneId,
    [property: JsonPropertyName("categoryId"), JsonRequired] Guid CategoryId,
    [property: JsonPropertyName("baseFare"), JsonRequired] Money BaseFare,
    [property: JsonPropertyName("perKm"), JsonRequired] Money PerKm,
    [property: JsonPropertyName("perMinute"), JsonRequired] Money PerMinute,
    [property: JsonPropertyName("minimumFare"), JsonRequired] Money MinimumFare,
    [property: JsonPropertyName("commissionBasisPoints"), JsonRequired] int CommissionBasisPoints,
    [property: JsonPropertyName("enabled"), JsonRequired] bool Enabled,
    [property: JsonPropertyName("version"), JsonRequired] long Version,
    [property: JsonPropertyName("waitingPerMinute"), JsonRequired] Money WaitingPerMinute,
    [property: JsonPropertyName("peakMultiplierBasisPoints"), JsonRequired] int PeakMultiplierBasisPoints,
    [property: JsonPropertyName("effectiveFrom"), JsonRequired] DateTimeOffset EffectiveFrom);

public sealed record DispatchRule(
    [property: JsonPropertyName("id"), JsonRequired] Guid Id,
    [property: JsonPropertyName("radiusMeters"), JsonRequired] int RadiusMeters,
    [property: JsonPropertyName("offerTimeoutSeconds"), JsonRequired] int OfferTimeoutSeconds,
    [property: JsonPropertyName("maxAttempts"), JsonRequired] int MaxAttempts,
    [property: JsonPropertyName("version"), JsonRequired] long Version,
    [property: JsonPropertyName("etaWeightBasisPoints"), JsonRequired] int EtaWeightBasisPoints,
    [property: JsonPropertyName("distanceWeightBasisPoints"), JsonRequired] int DistanceWeightBasisPoints,
    [property: JsonPropertyName("ratingWeightBasisPoints"), JsonRequired] int RatingWeightBasisPoints,
    [property: JsonPropertyName("fairnessWeightBasisPoints"), JsonRequired] int FairnessWeightBasisPoints);

public sealed record BookingRequest(
    [property: JsonPropertyName("quoteId"), JsonRequired] Guid QuoteId,
    [property: JsonPropertyName("paymentMethodId"), JsonRequired] Guid PaymentMethodId,
    [property: JsonPropertyName("pickup"), JsonRequired] Address Pickup,
    [property: JsonPropertyName("destination"), JsonRequired] Address Destination,
    [property: JsonPropertyName("couponCode"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? CouponCode = null);

public sealed record TripParty(
    [property: JsonPropertyName("id"), JsonRequired] Guid Id,
    [property: JsonPropertyName("displayName"), JsonRequired] string DisplayName,
    [property: JsonPropertyName("rating"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] double? Rating = null);

public sealed record TripVehicle(
    [property: JsonPropertyName("make"), JsonRequired] string Make,
    [property: JsonPropertyName("model"), JsonRequired] string Model,
    [property: JsonPropertyName("color"), JsonRequired] string Color,
    [property: JsonPropertyName("plate"), JsonRequired] string Plate,
    [property: JsonPropertyName("categoryName"), JsonRequired] string CategoryName,
    [property: JsonPropertyName("seats"), JsonRequired] int Seats);

public sealed record TripStatusEvent(
    [property: JsonPropertyName("status"), JsonRequired] string Status,
    [property: JsonPropertyName("occurredAt"), JsonRequired] DateTimeOffset OccurredAt,
    [property: JsonPropertyName("eventKind"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? EventKind = null);

public sealed record Trip(
    [property: JsonPropertyName("id"), JsonRequired] Guid Id,
    [property: JsonPropertyName("referenceNumber"), JsonRequired] string ReferenceNumber,
    [property: JsonPropertyName("riderId"), JsonRequired] Guid RiderId,
    [property: JsonPropertyName("rider"), JsonRequired] TripParty Rider,
    [property: JsonPropertyName("paymentMethod"), JsonRequired] PaymentMethod PaymentMethod,
    [property: JsonPropertyName("timeline"), JsonRequired] IReadOnlyList<TripStatusEvent> Timeline,
    [property: JsonPropertyName("bookedAt"), JsonRequired] DateTimeOffset BookedAt,
    [property: JsonPropertyName("status"), JsonRequired] string Status,
    [property: JsonPropertyName("pickup"), JsonRequired] Address Pickup,
    [property: JsonPropertyName("destination"), JsonRequired] Address Destination,
    [property: JsonPropertyName("quote"), JsonRequired] FareQuote Quote,
    [property: JsonPropertyName("paymentStatus"), JsonRequired] string PaymentStatus,
    [property: JsonPropertyName("version"), JsonRequired] long Version,
    [property: JsonPropertyName("updatedAt"), JsonRequired] DateTimeOffset UpdatedAt,
    [property: JsonPropertyName("captainId"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? CaptainId = null,
    [property: JsonPropertyName("captain"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] TripParty? Captain = null,
    [property: JsonPropertyName("vehicle"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] TripVehicle? Vehicle = null,
    [property: JsonPropertyName("pickupEtaSeconds"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? PickupEtaSeconds = null,
    [property: JsonPropertyName("dropoffEtaSeconds"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? DropoffEtaSeconds = null,
    [property: JsonPropertyName("completedAt"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateTimeOffset? CompletedAt = null,
    [property: JsonPropertyName("finalFare"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Money? FinalFare = null,
    [property: JsonPropertyName("actualDistanceMeters"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? ActualDistanceMeters = null,
    [property: JsonPropertyName("actualDurationSeconds"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? ActualDurationSeconds = null,
    [property: JsonPropertyName("arrivedAt"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateTimeOffset? ArrivedAt = null,
    [property: JsonPropertyName("startedAt"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateTimeOffset? StartedAt = null,
    [property: JsonPropertyName("waitStartedAt"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateTimeOffset? WaitStartedAt = null,
    [property: JsonPropertyName("cancellationReasonCode"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? CancellationReasonCode = null,
    [property: JsonPropertyName("pickupDistanceMeters"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? PickupDistanceMeters = null,
    [property: JsonPropertyName("remainingDistanceMeters"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? RemainingDistanceMeters = null);

public sealed record TripAction(
    [property: JsonPropertyName("action"), JsonRequired] string Action,
    [property: JsonPropertyName("reasonCode"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ReasonCode = null,
    [property: JsonPropertyName("startCode"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? StartCode = null,
    [property: JsonPropertyName("captainId"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? CaptainId = null,
    [property: JsonPropertyName("cancellationQuoteId"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? CancellationQuoteId = null);

public sealed record TripOffer(
    [property: JsonPropertyName("id"), JsonRequired] Guid Id,
    [property: JsonPropertyName("tripId"), JsonRequired] Guid TripId,
    [property: JsonPropertyName("pickup"), JsonRequired] Address Pickup,
    [property: JsonPropertyName("destination"), JsonRequired] Address Destination,
    [property: JsonPropertyName("categoryName"), JsonRequired] string CategoryName,
    [property: JsonPropertyName("pickupDistanceMeters"), JsonRequired] long PickupDistanceMeters,
    [property: JsonPropertyName("pickupEtaSeconds"), JsonRequired] int PickupEtaSeconds,
    [property: JsonPropertyName("estimatedEarnings"), JsonRequired] Money EstimatedEarnings,
    [property: JsonPropertyName("expiresAt"), JsonRequired] DateTimeOffset ExpiresAt,
    [property: JsonPropertyName("version"), JsonRequired] long Version);

public sealed record TripRating(
    [property: JsonPropertyName("score"), JsonRequired] int Score,
    [property: JsonPropertyName("comment"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Comment = null,
    [property: JsonPropertyName("tipBasisPoints"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? TipBasisPoints = null);

public sealed record TripReceipt(
    [property: JsonPropertyName("tripId"), JsonRequired] Guid TripId,
    [property: JsonPropertyName("receiptNumber"), JsonRequired] string ReceiptNumber,
    [property: JsonPropertyName("fare"), JsonRequired] Money Fare,
    [property: JsonPropertyName("waitingFee"), JsonRequired] Money WaitingFee,
    [property: JsonPropertyName("tip"), JsonRequired] Money Tip,
    [property: JsonPropertyName("discount"), JsonRequired] Money Discount,
    [property: JsonPropertyName("paid"), JsonRequired] Money Paid,
    [property: JsonPropertyName("paymentMethod"), JsonRequired] PaymentMethod PaymentMethod,
    [property: JsonPropertyName("issuedAt"), JsonRequired] DateTimeOffset IssuedAt);

public sealed record ShareLink(
    [property: JsonPropertyName("url"), JsonRequired] string Url,
    [property: JsonPropertyName("expiresAt"), JsonRequired] DateTimeOffset ExpiresAt);

public sealed record IncidentInput(
    [property: JsonPropertyName("category"), JsonRequired] string Category,
    [property: JsonPropertyName("description"), JsonRequired] string Description,
    [property: JsonPropertyName("tripId"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? TripId = null,
    [property: JsonPropertyName("location"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] GeoPoint? Location = null,
    [property: JsonPropertyName("attachmentIds"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<Guid>? AttachmentIds = null);

public sealed record Incident(
    [property: JsonPropertyName("id"), JsonRequired] Guid Id,
    [property: JsonPropertyName("status"), JsonRequired] string Status,
    [property: JsonPropertyName("category"), JsonRequired] string Category,
    [property: JsonPropertyName("createdAt"), JsonRequired] DateTimeOffset CreatedAt,
    [property: JsonPropertyName("version"), JsonRequired] long Version,
    [property: JsonPropertyName("referenceNumber"), JsonRequired] string ReferenceNumber,
    [property: JsonPropertyName("updatedAt"), JsonRequired] DateTimeOffset UpdatedAt,
    [property: JsonPropertyName("tripId"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? TripId = null,
    [property: JsonPropertyName("assignedStaffId"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? AssignedStaffId = null,
    [property: JsonPropertyName("tripReference"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? TripReference = null,
    [property: JsonPropertyName("assignedStaffName"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? AssignedStaffName = null);

public sealed record Wallet(
    [property: JsonPropertyName("id"), JsonRequired] Guid Id,
    [property: JsonPropertyName("available"), JsonRequired] Money Available,
    [property: JsonPropertyName("held"), JsonRequired] Money Held,
    [property: JsonPropertyName("version"), JsonRequired] long Version,
    [property: JsonPropertyName("updatedAt"), JsonRequired] DateTimeOffset UpdatedAt);

public sealed record LedgerEntry(
    [property: JsonPropertyName("id"), JsonRequired] Guid Id,
    [property: JsonPropertyName("amount"), JsonRequired] Money Amount,
    [property: JsonPropertyName("direction"), JsonRequired] string Direction,
    [property: JsonPropertyName("kind"), JsonRequired] string Kind,
    [property: JsonPropertyName("referenceId"), JsonRequired] Guid ReferenceId,
    [property: JsonPropertyName("occurredAt"), JsonRequired] DateTimeOffset OccurredAt,
    [property: JsonPropertyName("referenceNumber"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ReferenceNumber = null,
    [property: JsonPropertyName("description"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Description = null);

public sealed record TopUpRequest(
    [property: JsonPropertyName("quoteId"), JsonRequired] Guid QuoteId);

public sealed record TransferRequest(
    [property: JsonPropertyName("quoteId"), JsonRequired] Guid QuoteId);

public sealed record TransferReceipt(
    [property: JsonPropertyName("id"), JsonRequired] Guid Id,
    [property: JsonPropertyName("amount"), JsonRequired] Money Amount,
    [property: JsonPropertyName("status"), JsonRequired] string Status,
    [property: JsonPropertyName("createdAt"), JsonRequired] DateTimeOffset CreatedAt);

public sealed record PaymentMethod(
    [property: JsonPropertyName("id"), JsonRequired] Guid Id,
    [property: JsonPropertyName("kind"), JsonRequired] string Kind,
    [property: JsonPropertyName("label"), JsonRequired] string Label,
    [property: JsonPropertyName("enabled"), JsonRequired] bool Enabled,
    [property: JsonPropertyName("providerId"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? ProviderId = null,
    [property: JsonPropertyName("providerName"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ProviderName = null);

public sealed record PaymentIntent(
    [property: JsonPropertyName("id"), JsonRequired] Guid Id,
    [property: JsonPropertyName("reference"), JsonRequired] string Reference,
    [property: JsonPropertyName("amount"), JsonRequired] Money Amount,
    [property: JsonPropertyName("status"), JsonRequired] string Status,
    [property: JsonPropertyName("updatedAt"), JsonRequired] DateTimeOffset UpdatedAt,
    [property: JsonPropertyName("version"), JsonRequired] long Version,
    [property: JsonPropertyName("checkoutUrl"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? CheckoutUrl = null,
    [property: JsonPropertyName("failureCode"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? FailureCode = null,
    [property: JsonPropertyName("fee"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Money? Fee = null,
    [property: JsonPropertyName("total"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Money? Total = null,
    [property: JsonPropertyName("providerName"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ProviderName = null);

public sealed record PaymentRequest(
    [property: JsonPropertyName("tripId"), JsonRequired] Guid TripId,
    [property: JsonPropertyName("paymentMethodId"), JsonRequired] Guid PaymentMethodId,
    [property: JsonPropertyName("amount"), JsonRequired] Money Amount);

public sealed record TipRequest(
    [property: JsonPropertyName("tripId"), JsonRequired] Guid TripId,
    [property: JsonPropertyName("amount"), JsonRequired] Money Amount);

public sealed record RefundRequest(
    [property: JsonPropertyName("paymentId"), JsonRequired] Guid PaymentId,
    [property: JsonPropertyName("amount"), JsonRequired] Money Amount,
    [property: JsonPropertyName("reasonCode"), JsonRequired] string ReasonCode,
    [property: JsonPropertyName("refundMethod"), JsonRequired] string RefundMethod);

public sealed record Refund(
    [property: JsonPropertyName("id"), JsonRequired] Guid Id,
    [property: JsonPropertyName("paymentId"), JsonRequired] Guid PaymentId,
    [property: JsonPropertyName("amount"), JsonRequired] Money Amount,
    [property: JsonPropertyName("status"), JsonRequired] string Status,
    [property: JsonPropertyName("version"), JsonRequired] long Version,
    [property: JsonPropertyName("referenceNumber"), JsonRequired] string ReferenceNumber,
    [property: JsonPropertyName("reasonCode"), JsonRequired] string ReasonCode);

public sealed record DailyEarnings(
    [property: JsonPropertyName("day"), JsonRequired] string Day,
    [property: JsonPropertyName("amount"), JsonRequired] Money Amount,
    [property: JsonPropertyName("trips"), JsonRequired] int Trips,
    [property: JsonPropertyName("onlineMinutes"), JsonRequired] int OnlineMinutes);

public sealed record Earnings(
    [property: JsonPropertyName("gross"), JsonRequired] Money Gross,
    [property: JsonPropertyName("commission"), JsonRequired] Money Commission,
    [property: JsonPropertyName("net"), JsonRequired] Money Net,
    [property: JsonPropertyName("trips"), JsonRequired] int Trips,
    [property: JsonPropertyName("onlineMinutes"), JsonRequired] int OnlineMinutes,
    [property: JsonPropertyName("daily"), JsonRequired] IReadOnlyList<DailyEarnings> Daily,
    [property: JsonPropertyName("from"), JsonRequired] DateTimeOffset From,
    [property: JsonPropertyName("to"), JsonRequired] DateTimeOffset To,
    [property: JsonPropertyName("netChangeBasisPoints"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? NetChangeBasisPoints = null,
    [property: JsonPropertyName("tripsChangeBasisPoints"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? TripsChangeBasisPoints = null);

public sealed record CaptainPerformance(
    [property: JsonPropertyName("rating"), JsonRequired] double Rating,
    [property: JsonPropertyName("acceptanceBasisPoints"), JsonRequired] int AcceptanceBasisPoints,
    [property: JsonPropertyName("cancellationBasisPoints"), JsonRequired] int CancellationBasisPoints,
    [property: JsonPropertyName("completionBasisPoints"), JsonRequired] int CompletionBasisPoints,
    [property: JsonPropertyName("daily"), JsonRequired] IReadOnlyList<Metric> Daily,
    [property: JsonPropertyName("from"), JsonRequired] DateTimeOffset From,
    [property: JsonPropertyName("to"), JsonRequired] DateTimeOffset To,
    [property: JsonPropertyName("acceptanceChangeBasisPoints"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? AcceptanceChangeBasisPoints = null,
    [property: JsonPropertyName("cancellationChangeBasisPoints"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? CancellationChangeBasisPoints = null);

public sealed record ReceivedRating(
    [property: JsonPropertyName("id"), JsonRequired] Guid Id,
    [property: JsonPropertyName("tripId"), JsonRequired] Guid TripId,
    [property: JsonPropertyName("score"), JsonRequired] int Score,
    [property: JsonPropertyName("createdAt"), JsonRequired] DateTimeOffset CreatedAt,
    [property: JsonPropertyName("comment"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Comment = null);

public sealed record WithdrawalRequest(
    [property: JsonPropertyName("amount"), JsonRequired] Money Amount,
    [property: JsonPropertyName("payoutMethodId"), JsonRequired] Guid PayoutMethodId);

public sealed record Withdrawal(
    [property: JsonPropertyName("id"), JsonRequired] Guid Id,
    [property: JsonPropertyName("amount"), JsonRequired] Money Amount,
    [property: JsonPropertyName("status"), JsonRequired] string Status,
    [property: JsonPropertyName("version"), JsonRequired] long Version,
    [property: JsonPropertyName("referenceNumber"), JsonRequired] string ReferenceNumber,
    [property: JsonPropertyName("reasonCode"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ReasonCode = null);

public sealed record Settlement(
    [property: JsonPropertyName("id"), JsonRequired] Guid Id,
    [property: JsonPropertyName("captainId"), JsonRequired] Guid CaptainId,
    [property: JsonPropertyName("gross"), JsonRequired] Money Gross,
    [property: JsonPropertyName("commission"), JsonRequired] Money Commission,
    [property: JsonPropertyName("net"), JsonRequired] Money Net,
    [property: JsonPropertyName("status"), JsonRequired] string Status,
    [property: JsonPropertyName("version"), JsonRequired] long Version,
    [property: JsonPropertyName("cashCollected"), JsonRequired] Money CashCollected,
    [property: JsonPropertyName("periodFrom"), JsonRequired] DateTimeOffset PeriodFrom,
    [property: JsonPropertyName("periodTo"), JsonRequired] DateTimeOffset PeriodTo,
    [property: JsonPropertyName("referenceNumber"), JsonRequired] string ReferenceNumber);

public sealed record Expense(
    [property: JsonPropertyName("id"), JsonRequired] Guid Id,
    [property: JsonPropertyName("amount"), JsonRequired] Money Amount,
    [property: JsonPropertyName("category"), JsonRequired] string Category,
    [property: JsonPropertyName("incurredAt"), JsonRequired] DateTimeOffset IncurredAt,
    [property: JsonPropertyName("notes"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Notes = null);

public sealed record PromotionInput(
    [property: JsonPropertyName("code"), JsonRequired] string Code,
    [property: JsonPropertyName("title"), JsonRequired] string Title,
    [property: JsonPropertyName("validFrom"), JsonRequired] DateTimeOffset ValidFrom,
    [property: JsonPropertyName("validTo"), JsonRequired] DateTimeOffset ValidTo,
    [property: JsonPropertyName("enabled"), JsonRequired] bool Enabled,
    [property: JsonPropertyName("discountKind"), JsonRequired] string DiscountKind,
    [property: JsonPropertyName("eligibility"), JsonRequired] string Eligibility,
    [property: JsonPropertyName("discountBasisPoints"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? DiscountBasisPoints = null,
    [property: JsonPropertyName("discountAmount"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Money? DiscountAmount = null,
    [property: JsonPropertyName("maximumDiscount"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Money? MaximumDiscount = null);

public sealed record Promotion(
    [property: JsonPropertyName("id"), JsonRequired] Guid Id,
    [property: JsonPropertyName("code"), JsonRequired] string Code,
    [property: JsonPropertyName("title"), JsonRequired] string Title,
    [property: JsonPropertyName("validFrom"), JsonRequired] DateTimeOffset ValidFrom,
    [property: JsonPropertyName("validTo"), JsonRequired] DateTimeOffset ValidTo,
    [property: JsonPropertyName("enabled"), JsonRequired] bool Enabled,
    [property: JsonPropertyName("version"), JsonRequired] long Version,
    [property: JsonPropertyName("discountKind"), JsonRequired] string DiscountKind,
    [property: JsonPropertyName("eligibility"), JsonRequired] string Eligibility,
    [property: JsonPropertyName("discountBasisPoints"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? DiscountBasisPoints = null,
    [property: JsonPropertyName("discountAmount"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Money? DiscountAmount = null,
    [property: JsonPropertyName("maximumDiscount"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Money? MaximumDiscount = null);

public sealed record CouponCheck(
    [property: JsonPropertyName("code"), JsonRequired] string Code,
    [property: JsonPropertyName("quoteId"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? QuoteId = null);

public sealed record CouponResult(
    [property: JsonPropertyName("eligible"), JsonRequired] bool Eligible,
    [property: JsonPropertyName("discount"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Money? Discount = null,
    [property: JsonPropertyName("reasonCode"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ReasonCode = null);

public sealed record Referral(
    [property: JsonPropertyName("code"), JsonRequired] string Code,
    [property: JsonPropertyName("shareUrl"), JsonRequired] string ShareUrl);

public sealed record Incentive(
    [property: JsonPropertyName("id"), JsonRequired] Guid Id,
    [property: JsonPropertyName("title"), JsonRequired] string Title,
    [property: JsonPropertyName("reward"), JsonRequired] Money Reward,
    [property: JsonPropertyName("progress"), JsonRequired] int Progress,
    [property: JsonPropertyName("target"), JsonRequired] int Target,
    [property: JsonPropertyName("expiresAt"), JsonRequired] DateTimeOffset ExpiresAt,
    [property: JsonPropertyName("tier"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Tier = null);

public sealed record Notice(
    [property: JsonPropertyName("id"), JsonRequired] Guid Id,
    [property: JsonPropertyName("title"), JsonRequired] string Title,
    [property: JsonPropertyName("body"), JsonRequired] string Body,
    [property: JsonPropertyName("kind"), JsonRequired] string Kind,
    [property: JsonPropertyName("createdAt"), JsonRequired] DateTimeOffset CreatedAt,
    [property: JsonPropertyName("readAt"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateTimeOffset? ReadAt = null,
    [property: JsonPropertyName("resourceId"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? ResourceId = null,
    [property: JsonPropertyName("resourceKind"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ResourceKind = null);

public sealed record NoticeInput(
    [property: JsonPropertyName("title"), JsonRequired] string Title,
    [property: JsonPropertyName("body"), JsonRequired] string Body,
    [property: JsonPropertyName("audience"), JsonRequired] string Audience,
    [property: JsonPropertyName("cityId"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? CityId = null,
    [property: JsonPropertyName("scheduledAt"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateTimeOffset? ScheduledAt = null);

public sealed record TicketInput(
    [property: JsonPropertyName("subject"), JsonRequired] string Subject,
    [property: JsonPropertyName("category"), JsonRequired] string Category,
    [property: JsonPropertyName("message"), JsonRequired] string Message,
    [property: JsonPropertyName("tripId"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? TripId = null,
    [property: JsonPropertyName("attachmentIds"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<Guid>? AttachmentIds = null);

public sealed record TicketMessage(
    [property: JsonPropertyName("id"), JsonRequired] Guid Id,
    [property: JsonPropertyName("senderId"), JsonRequired] Guid SenderId,
    [property: JsonPropertyName("body"), JsonRequired] string Body,
    [property: JsonPropertyName("createdAt"), JsonRequired] DateTimeOffset CreatedAt,
    [property: JsonPropertyName("attachments"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<Attachment>? Attachments = null);

public sealed record MessageInput(
    [property: JsonPropertyName("body"), JsonRequired] string Body,
    [property: JsonPropertyName("attachmentIds"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<Guid>? AttachmentIds = null);

public sealed record Ticket(
    [property: JsonPropertyName("id"), JsonRequired] Guid Id,
    [property: JsonPropertyName("subject"), JsonRequired] string Subject,
    [property: JsonPropertyName("status"), JsonRequired] string Status,
    [property: JsonPropertyName("category"), JsonRequired] string Category,
    [property: JsonPropertyName("messages"), JsonRequired] IReadOnlyList<TicketMessage> Messages,
    [property: JsonPropertyName("version"), JsonRequired] long Version,
    [property: JsonPropertyName("referenceNumber"), JsonRequired] string ReferenceNumber,
    [property: JsonPropertyName("createdAt"), JsonRequired] DateTimeOffset CreatedAt,
    [property: JsonPropertyName("assignedStaffId"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? AssignedStaffId = null,
    [property: JsonPropertyName("tripId"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? TripId = null,
    [property: JsonPropertyName("priority"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Priority = null,
    [property: JsonPropertyName("requesterDisplayName"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? RequesterDisplayName = null,
    [property: JsonPropertyName("assignedStaffName"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? AssignedStaffName = null,
    [property: JsonPropertyName("tripReference"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? TripReference = null);

public sealed record Staff(
    [property: JsonPropertyName("id"), JsonRequired] Guid Id,
    [property: JsonPropertyName("name"), JsonRequired] string Name,
    [property: JsonPropertyName("username"), JsonRequired] string Username,
    [property: JsonPropertyName("permissions"), JsonRequired] IReadOnlyList<string> Permissions,
    [property: JsonPropertyName("active"), JsonRequired] bool Active,
    [property: JsonPropertyName("version"), JsonRequired] long Version,
    [property: JsonPropertyName("email"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Email = null,
    [property: JsonPropertyName("roleId"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? RoleId = null,
    [property: JsonPropertyName("cityId"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? CityId = null);

public sealed record StaffInput(
    [property: JsonPropertyName("name"), JsonRequired] string Name,
    [property: JsonPropertyName("email"), JsonRequired] string Email,
    [property: JsonPropertyName("roleId"), JsonRequired] Guid RoleId,
    [property: JsonPropertyName("cityId"), JsonRequired] Guid CityId);

public sealed record Approval(
    [property: JsonPropertyName("id"), JsonRequired] Guid Id,
    [property: JsonPropertyName("actionType"), JsonRequired] string ActionType,
    [property: JsonPropertyName("resourceId"), JsonRequired] Guid ResourceId,
    [property: JsonPropertyName("requesterId"), JsonRequired] Guid RequesterId,
    [property: JsonPropertyName("status"), JsonRequired] string Status,
    [property: JsonPropertyName("version"), JsonRequired] long Version,
    [property: JsonPropertyName("commandDigest"), JsonRequired] string CommandDigest,
    [property: JsonPropertyName("expiresAt"), JsonRequired] DateTimeOffset ExpiresAt,
    [property: JsonPropertyName("resourceVersion"), JsonRequired] long ResourceVersion,
    [property: JsonPropertyName("referenceNumber"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ReferenceNumber = null,
    [property: JsonPropertyName("amount"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Money? Amount = null);

public sealed record Decision(
    [property: JsonPropertyName("decision"), JsonRequired] string DecisionValue,
    [property: JsonPropertyName("reasonCode"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ReasonCode = null,
    [property: JsonPropertyName("notes"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Notes = null);

public sealed record Metric(
    [property: JsonPropertyName("key"), JsonRequired] string Key,
    [property: JsonPropertyName("value"), JsonRequired] double Value,
    [property: JsonPropertyName("unit"), JsonRequired] string Unit);

public sealed record Dashboard(
    [property: JsonPropertyName("metrics"), JsonRequired] IReadOnlyList<Metric> Metrics,
    [property: JsonPropertyName("generatedAt"), JsonRequired] DateTimeOffset GeneratedAt);

public sealed record ReportRequest(
    [property: JsonPropertyName("kind"), JsonRequired] string Kind,
    [property: JsonPropertyName("from"), JsonRequired] DateTimeOffset From,
    [property: JsonPropertyName("to"), JsonRequired] DateTimeOffset To,
    [property: JsonPropertyName("zoneId"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? ZoneId = null,
    [property: JsonPropertyName("status"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Status = null,
    [property: JsonPropertyName("cityId"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? CityId = null,
    [property: JsonPropertyName("categoryId"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? CategoryId = null,
    [property: JsonPropertyName("paymentMethodId"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? PaymentMethodId = null,
    [property: JsonPropertyName("exportFormat"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ExportFormat = null);

public sealed record ReportRow(
    [property: JsonPropertyName("id"), JsonRequired] Guid Id,
    [property: JsonPropertyName("label"), JsonRequired] string Label,
    [property: JsonPropertyName("metrics"), JsonRequired] IReadOnlyList<Metric> Metrics);

public sealed record ExportJob(
    [property: JsonPropertyName("id"), JsonRequired] Guid Id,
    [property: JsonPropertyName("status"), JsonRequired] string Status,
    [property: JsonPropertyName("downloadUrl"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? DownloadUrl = null,
    [property: JsonPropertyName("expiresAt"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateTimeOffset? ExpiresAt = null);

public sealed record Setting(
    [property: JsonPropertyName("key"), JsonRequired] string Key,
    [property: JsonPropertyName("value"), JsonRequired] string Value,
    [property: JsonPropertyName("version"), JsonRequired] long Version);

public sealed record SettingInput(
    [property: JsonPropertyName("value"), JsonRequired] string Value);

public sealed record AuditEvent(
    [property: JsonPropertyName("id"), JsonRequired] Guid Id,
    [property: JsonPropertyName("actorId"), JsonRequired] Guid ActorId,
    [property: JsonPropertyName("action"), JsonRequired] string Action,
    [property: JsonPropertyName("resourceType"), JsonRequired] string ResourceType,
    [property: JsonPropertyName("occurredAt"), JsonRequired] DateTimeOffset OccurredAt,
    [property: JsonPropertyName("correlationId"), JsonRequired] string CorrelationId,
    [property: JsonPropertyName("actorDisplayName"), JsonRequired] string ActorDisplayName,
    [property: JsonPropertyName("resourceId"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? ResourceId = null);

public sealed record SystemStatus(
    [property: JsonPropertyName("status"), JsonRequired] string Status,
    [property: JsonPropertyName("checkedAt"), JsonRequired] DateTimeOffset CheckedAt,
    [property: JsonPropertyName("services"), JsonRequired] IReadOnlyList<ServiceStatus> Services,
    [property: JsonPropertyName("pendingJobs"), JsonRequired] int PendingJobs,
    [property: JsonPropertyName("lastIncidentSummary"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? LastIncidentSummary = null);

public sealed record ZoneDemand(
    [property: JsonPropertyName("zoneId"), JsonRequired] Guid ZoneId,
    [property: JsonPropertyName("zoneName"), JsonRequired] string ZoneName,
    [property: JsonPropertyName("demand"), JsonRequired] string Demand,
    [property: JsonPropertyName("availableCaptains"), JsonRequired] int AvailableCaptains,
    [property: JsonPropertyName("pendingTrips"), JsonRequired] int PendingTrips);

public sealed record FleetSnapshot(
    [property: JsonPropertyName("available"), JsonRequired] int Available,
    [property: JsonPropertyName("busy"), JsonRequired] int Busy,
    [property: JsonPropertyName("offline"), JsonRequired] int Offline,
    [property: JsonPropertyName("zones"), JsonRequired] IReadOnlyList<ZoneDemand> Zones,
    [property: JsonPropertyName("observedAt"), JsonRequired] DateTimeOffset ObservedAt);

public sealed record FraudReview(
    [property: JsonPropertyName("id"), JsonRequired] Guid Id,
    [property: JsonPropertyName("reference"), JsonRequired] string Reference,
    [property: JsonPropertyName("alertType"), JsonRequired] string AlertType,
    [property: JsonPropertyName("paymentId"), JsonRequired] Guid PaymentId,
    [property: JsonPropertyName("amount"), JsonRequired] Money Amount,
    [property: JsonPropertyName("accountReference"), JsonRequired] string AccountReference,
    [property: JsonPropertyName("evidenceSummary"), JsonRequired] string EvidenceSummary,
    [property: JsonPropertyName("status"), JsonRequired] string Status,
    [property: JsonPropertyName("version"), JsonRequired] long Version);

public sealed record Reconciliation(
    [property: JsonPropertyName("id"), JsonRequired] Guid Id,
    [property: JsonPropertyName("providerName"), JsonRequired] string ProviderName,
    [property: JsonPropertyName("internalReference"), JsonRequired] string InternalReference,
    [property: JsonPropertyName("providerReference"), JsonRequired] string ProviderReference,
    [property: JsonPropertyName("internalAmount"), JsonRequired] Money InternalAmount,
    [property: JsonPropertyName("providerAmount"), JsonRequired] Money ProviderAmount,
    [property: JsonPropertyName("status"), JsonRequired] string Status,
    [property: JsonPropertyName("version"), JsonRequired] long Version);

public sealed record PaymentProviderStatus(
    [property: JsonPropertyName("id"), JsonRequired] Guid Id,
    [property: JsonPropertyName("name"), JsonRequired] string Name,
    [property: JsonPropertyName("status"), JsonRequired] string Status,
    [property: JsonPropertyName("mode"), JsonRequired] string Mode,
    [property: JsonPropertyName("successBasisPoints"), JsonRequired] int SuccessBasisPoints,
    [property: JsonPropertyName("version"), JsonRequired] long Version,
    [property: JsonPropertyName("enabled"), JsonRequired] bool Enabled,
    [property: JsonPropertyName("lastReconciledAt"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateTimeOffset? LastReconciledAt = null);

public sealed record ContactSession(
    [property: JsonPropertyName("contactUri"), JsonRequired] string ContactUri,
    [property: JsonPropertyName("expiresAt"), JsonRequired] DateTimeOffset ExpiresAt);

public sealed record LiveEvent(
    [property: JsonPropertyName("eventId"), JsonRequired] Guid EventId,
    [property: JsonPropertyName("sequence"), JsonRequired] long Sequence,
    [property: JsonPropertyName("occurredAt"), JsonRequired] DateTimeOffset OccurredAt,
    [property: JsonPropertyName("type"), JsonRequired] string Type,
    [property: JsonPropertyName("resourceId"), JsonRequired] Guid ResourceId,
    [property: JsonPropertyName("version"), JsonRequired] long Version);

public sealed record TripStartCode(
    [property: JsonPropertyName("code"), JsonRequired] string Code,
    [property: JsonPropertyName("expiresAt"), JsonRequired] DateTimeOffset ExpiresAt);

public sealed record FareOptions(
    [property: JsonPropertyName("quotes"), JsonRequired] IReadOnlyList<FareQuote> Quotes,
    [property: JsonPropertyName("route"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] RouteGeometry? Route = null);

public sealed record CaptainLocation(
    [property: JsonPropertyName("captainId"), JsonRequired] Guid CaptainId,
    [property: JsonPropertyName("location"), JsonRequired] LocationUpdate Location,
    [property: JsonPropertyName("availability"), JsonRequired] string Availability);

public sealed record StreamEventHeader(
    [property: JsonPropertyName("eventId"), JsonRequired] Guid EventId,
    [property: JsonPropertyName("streamId"), JsonRequired] string StreamId,
    [property: JsonPropertyName("sequence"), JsonRequired] long Sequence,
    [property: JsonPropertyName("occurredAt"), JsonRequired] DateTimeOffset OccurredAt,
    [property: JsonPropertyName("resourceVersion"), JsonRequired] long ResourceVersion);

public sealed record TripChangedEvent(
    [property: JsonPropertyName("header"), JsonRequired] StreamEventHeader Header,
    [property: JsonPropertyName("tripId"), JsonRequired] Guid TripId,
    [property: JsonPropertyName("status"), JsonRequired] string Status);

public sealed record OfferChangedEvent(
    [property: JsonPropertyName("header"), JsonRequired] StreamEventHeader Header,
    [property: JsonPropertyName("offerId"), JsonRequired] Guid OfferId,
    [property: JsonPropertyName("status"), JsonRequired] string Status,
    [property: JsonPropertyName("expiresAt"), JsonRequired] DateTimeOffset ExpiresAt);

public sealed record TripLocationEvent(
    [property: JsonPropertyName("header"), JsonRequired] StreamEventHeader Header,
    [property: JsonPropertyName("tripId"), JsonRequired] Guid TripId,
    [property: JsonPropertyName("location"), JsonRequired] LocationUpdate Location);

public sealed record PaymentChangedEvent(
    [property: JsonPropertyName("header"), JsonRequired] StreamEventHeader Header,
    [property: JsonPropertyName("paymentId"), JsonRequired] Guid PaymentId,
    [property: JsonPropertyName("status"), JsonRequired] string Status);

public sealed record WalletChangedEvent(
    [property: JsonPropertyName("header"), JsonRequired] StreamEventHeader Header,
    [property: JsonPropertyName("walletId"), JsonRequired] Guid WalletId);

public sealed record NoticeCreatedEvent(
    [property: JsonPropertyName("header"), JsonRequired] StreamEventHeader Header,
    [property: JsonPropertyName("noticeId"), JsonRequired] Guid NoticeId);

public sealed record CaptainAvailabilityEvent(
    [property: JsonPropertyName("header"), JsonRequired] StreamEventHeader Header,
    [property: JsonPropertyName("captainId"), JsonRequired] Guid CaptainId,
    [property: JsonPropertyName("availability"), JsonRequired] string Availability);

public sealed record Health(
    [property: JsonPropertyName("status"), JsonRequired] string Status);

public sealed record StaffPage(
    [property: JsonPropertyName("items"), JsonRequired] IReadOnlyList<Staff> Items,
    [property: JsonPropertyName("nextCursor"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? NextCursor = null);

public sealed record ApprovalPage(
    [property: JsonPropertyName("items"), JsonRequired] IReadOnlyList<Approval> Items,
    [property: JsonPropertyName("nextCursor"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? NextCursor = null);

public sealed record ProfilePage(
    [property: JsonPropertyName("items"), JsonRequired] IReadOnlyList<Profile> Items,
    [property: JsonPropertyName("nextCursor"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? NextCursor = null);

public sealed record SavedPlacePage(
    [property: JsonPropertyName("items"), JsonRequired] IReadOnlyList<SavedPlace> Items,
    [property: JsonPropertyName("nextCursor"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? NextCursor = null);

public sealed record AddressPage(
    [property: JsonPropertyName("items"), JsonRequired] IReadOnlyList<Address> Items,
    [property: JsonPropertyName("nextCursor"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? NextCursor = null);

public sealed record DocumentPage(
    [property: JsonPropertyName("items"), JsonRequired] IReadOnlyList<Document> Items,
    [property: JsonPropertyName("nextCursor"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? NextCursor = null);

public sealed record CaptainPage(
    [property: JsonPropertyName("items"), JsonRequired] IReadOnlyList<Captain> Items,
    [property: JsonPropertyName("nextCursor"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? NextCursor = null);

public sealed record VehiclePage(
    [property: JsonPropertyName("items"), JsonRequired] IReadOnlyList<Vehicle> Items,
    [property: JsonPropertyName("nextCursor"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? NextCursor = null);

public sealed record VehicleCategoryPage(
    [property: JsonPropertyName("items"), JsonRequired] IReadOnlyList<VehicleCategory> Items,
    [property: JsonPropertyName("nextCursor"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? NextCursor = null);

public sealed record ZonePage(
    [property: JsonPropertyName("items"), JsonRequired] IReadOnlyList<Zone> Items,
    [property: JsonPropertyName("nextCursor"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? NextCursor = null);

public sealed record PricingRulePage(
    [property: JsonPropertyName("items"), JsonRequired] IReadOnlyList<PricingRule> Items,
    [property: JsonPropertyName("nextCursor"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? NextCursor = null);

public sealed record TripOfferPage(
    [property: JsonPropertyName("items"), JsonRequired] IReadOnlyList<TripOffer> Items,
    [property: JsonPropertyName("nextCursor"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? NextCursor = null);

public sealed record DispatchRulePage(
    [property: JsonPropertyName("items"), JsonRequired] IReadOnlyList<DispatchRule> Items,
    [property: JsonPropertyName("nextCursor"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? NextCursor = null);

public sealed record TripPage(
    [property: JsonPropertyName("items"), JsonRequired] IReadOnlyList<Trip> Items,
    [property: JsonPropertyName("nextCursor"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? NextCursor = null);

public sealed record IncidentPage(
    [property: JsonPropertyName("items"), JsonRequired] IReadOnlyList<Incident> Items,
    [property: JsonPropertyName("nextCursor"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? NextCursor = null);

public sealed record LedgerEntryPage(
    [property: JsonPropertyName("items"), JsonRequired] IReadOnlyList<LedgerEntry> Items,
    [property: JsonPropertyName("nextCursor"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? NextCursor = null);

public sealed record PaymentMethodPage(
    [property: JsonPropertyName("items"), JsonRequired] IReadOnlyList<PaymentMethod> Items,
    [property: JsonPropertyName("nextCursor"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? NextCursor = null);

public sealed record PaymentIntentPage(
    [property: JsonPropertyName("items"), JsonRequired] IReadOnlyList<PaymentIntent> Items,
    [property: JsonPropertyName("nextCursor"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? NextCursor = null);

public sealed record RefundPage(
    [property: JsonPropertyName("items"), JsonRequired] IReadOnlyList<Refund> Items,
    [property: JsonPropertyName("nextCursor"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? NextCursor = null);

public sealed record WithdrawalPage(
    [property: JsonPropertyName("items"), JsonRequired] IReadOnlyList<Withdrawal> Items,
    [property: JsonPropertyName("nextCursor"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? NextCursor = null);

public sealed record SettlementPage(
    [property: JsonPropertyName("items"), JsonRequired] IReadOnlyList<Settlement> Items,
    [property: JsonPropertyName("nextCursor"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? NextCursor = null);

public sealed record ExpensePage(
    [property: JsonPropertyName("items"), JsonRequired] IReadOnlyList<Expense> Items,
    [property: JsonPropertyName("nextCursor"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? NextCursor = null);

public sealed record PromotionPage(
    [property: JsonPropertyName("items"), JsonRequired] IReadOnlyList<Promotion> Items,
    [property: JsonPropertyName("nextCursor"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? NextCursor = null);

public sealed record IncentivePage(
    [property: JsonPropertyName("items"), JsonRequired] IReadOnlyList<Incentive> Items,
    [property: JsonPropertyName("nextCursor"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? NextCursor = null);

public sealed record NoticePage(
    [property: JsonPropertyName("items"), JsonRequired] IReadOnlyList<Notice> Items,
    [property: JsonPropertyName("nextCursor"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? NextCursor = null);

public sealed record TicketPage(
    [property: JsonPropertyName("items"), JsonRequired] IReadOnlyList<Ticket> Items,
    [property: JsonPropertyName("nextCursor"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? NextCursor = null);

public sealed record ReportRowPage(
    [property: JsonPropertyName("items"), JsonRequired] IReadOnlyList<ReportRow> Items,
    [property: JsonPropertyName("nextCursor"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? NextCursor = null);

public sealed record LiveEventPage(
    [property: JsonPropertyName("items"), JsonRequired] IReadOnlyList<LiveEvent> Items,
    [property: JsonPropertyName("nextCursor"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? NextCursor = null);

public sealed record SettingPage(
    [property: JsonPropertyName("items"), JsonRequired] IReadOnlyList<Setting> Items,
    [property: JsonPropertyName("nextCursor"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? NextCursor = null);

public sealed record AuditEventPage(
    [property: JsonPropertyName("items"), JsonRequired] IReadOnlyList<AuditEvent> Items,
    [property: JsonPropertyName("nextCursor"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? NextCursor = null);

public sealed record CaptainLocationPage(
    [property: JsonPropertyName("items"), JsonRequired] IReadOnlyList<CaptainLocation> Items,
    [property: JsonPropertyName("nextCursor"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? NextCursor = null);

public sealed record ReceivedRatingPage(
    [property: JsonPropertyName("items"), JsonRequired] IReadOnlyList<ReceivedRating> Items,
    [property: JsonPropertyName("nextCursor"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? NextCursor = null);

public sealed record ReconciliationPage(
    [property: JsonPropertyName("items"), JsonRequired] IReadOnlyList<Reconciliation> Items,
    [property: JsonPropertyName("nextCursor"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? NextCursor = null);

public sealed record PaymentProviderStatusPage(
    [property: JsonPropertyName("items"), JsonRequired] IReadOnlyList<PaymentProviderStatus> Items,
    [property: JsonPropertyName("nextCursor"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? NextCursor = null);

public sealed record City(
    [property: JsonPropertyName("id"), JsonRequired] Guid Id,
    [property: JsonPropertyName("name"), JsonRequired] string Name,
    [property: JsonPropertyName("enabled"), JsonRequired] bool Enabled);

public sealed record PhoneChangeRequest(
    [property: JsonPropertyName("newPhone"), JsonRequired] string NewPhone);

public sealed record PhoneChangeConfirmation(
    [property: JsonPropertyName("challengeId"), JsonRequired] Guid ChallengeId,
    [property: JsonPropertyName("code"), JsonRequired] string Code);

public sealed record CaptainRegistration(
    [property: JsonPropertyName("fullName"), JsonRequired] string FullName,
    [property: JsonPropertyName("cityId"), JsonRequired] Guid CityId);

public sealed record CaptainIdentitySubmission(
    [property: JsonPropertyName("nationalNumber"), JsonRequired] string NationalNumber,
    [property: JsonPropertyName("identityUploadId"), JsonRequired] Guid IdentityUploadId,
    [property: JsonPropertyName("drivingLicenseUploadId"), JsonRequired] Guid DrivingLicenseUploadId);

public sealed record FileUploadRequest(
    [property: JsonPropertyName("fileName"), JsonRequired] string FileName,
    [property: JsonPropertyName("contentType"), JsonRequired] string ContentType,
    [property: JsonPropertyName("sizeBytes"), JsonRequired] long SizeBytes,
    [property: JsonPropertyName("sha256"), JsonRequired] string Sha256,
    [property: JsonPropertyName("purpose"), JsonRequired] string Purpose);

public sealed record Attachment(
    [property: JsonPropertyName("id"), JsonRequired] Guid Id,
    [property: JsonPropertyName("fileName"), JsonRequired] string FileName,
    [property: JsonPropertyName("contentType"), JsonRequired] string ContentType,
    [property: JsonPropertyName("sizeBytes"), JsonRequired] long SizeBytes);

public sealed record AttachmentAccess(
    [property: JsonPropertyName("url"), JsonRequired] string Url,
    [property: JsonPropertyName("expiresAt"), JsonRequired] DateTimeOffset ExpiresAt);

public sealed record DocumentDecision(
    [property: JsonPropertyName("decision"), JsonRequired] string Decision,
    [property: JsonPropertyName("reasonCode"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ReasonCode = null,
    [property: JsonPropertyName("reuploadInstructions"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ReuploadInstructions = null);

public sealed record AccountAction(
    [property: JsonPropertyName("action"), JsonRequired] string Action,
    [property: JsonPropertyName("reasonCode"), JsonRequired] string ReasonCode,
    [property: JsonPropertyName("until"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateTimeOffset? Until = null,
    [property: JsonPropertyName("notes"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Notes = null);

public sealed record AccountDeletionRequest(
    [property: JsonPropertyName("challengeId"), JsonRequired] Guid ChallengeId,
    [property: JsonPropertyName("code"), JsonRequired] string Code,
    [property: JsonPropertyName("reasonCode"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ReasonCode = null,
    [property: JsonPropertyName("notes"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Notes = null);

public sealed record RiderAdminSummary(
    [property: JsonPropertyName("profile"), JsonRequired] Profile Profile,
    [property: JsonPropertyName("wallet"), JsonRequired] Wallet Wallet,
    [property: JsonPropertyName("tripCount"), JsonRequired] int TripCount,
    [property: JsonPropertyName("cancelledTripCount"), JsonRequired] int CancelledTripCount,
    [property: JsonPropertyName("openTicketCount"), JsonRequired] int OpenTicketCount,
    [property: JsonPropertyName("referenceNumber"), JsonRequired] string ReferenceNumber,
    [property: JsonPropertyName("rating"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] double? Rating = null);

public sealed record CityPage(
    [property: JsonPropertyName("items"), JsonRequired] IReadOnlyList<City> Items,
    [property: JsonPropertyName("nextCursor"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? NextCursor = null);

public sealed record CancellationQuote(
    [property: JsonPropertyName("tripId"), JsonRequired] Guid TripId,
    [property: JsonPropertyName("reasonCode"), JsonRequired] string ReasonCode,
    [property: JsonPropertyName("fee"), JsonRequired] Money Fee,
    [property: JsonPropertyName("currency"), JsonRequired] string Currency,
    [property: JsonPropertyName("canCancel"), JsonRequired] bool CanCancel,
    [property: JsonPropertyName("expiresAt"), JsonRequired] DateTimeOffset ExpiresAt,
    [property: JsonPropertyName("tripVersion"), JsonRequired] long TripVersion,
    [property: JsonPropertyName("id"), JsonRequired] Guid Id,
    [property: JsonPropertyName("reason"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Reason = null);

public sealed record CancellationRequest(
    [property: JsonPropertyName("reasonCode"), JsonRequired] string ReasonCode);

public sealed record TripCashConfirmation(
    [property: JsonPropertyName("tripId"), JsonRequired] Guid TripId,
    [property: JsonPropertyName("amount"), JsonRequired] Money Amount,
    [property: JsonPropertyName("confirmedAt"), JsonRequired] DateTimeOffset ConfirmedAt);

public sealed record TripFinancialSummary(
    [property: JsonPropertyName("tripId"), JsonRequired] Guid TripId,
    [property: JsonPropertyName("fare"), JsonRequired] Money Fare,
    [property: JsonPropertyName("commission"), JsonRequired] Money Commission,
    [property: JsonPropertyName("netEarnings"), JsonRequired] Money NetEarnings,
    [property: JsonPropertyName("cashCollected"), JsonRequired] Money CashCollected,
    [property: JsonPropertyName("distanceMeters"), JsonRequired] long DistanceMeters,
    [property: JsonPropertyName("durationSeconds"), JsonRequired] int DurationSeconds);

public sealed record DispatchCandidate(
    [property: JsonPropertyName("captainId"), JsonRequired] Guid CaptainId,
    [property: JsonPropertyName("displayName"), JsonRequired] string DisplayName,
    [property: JsonPropertyName("pickupEtaSeconds"), JsonRequired] int PickupEtaSeconds,
    [property: JsonPropertyName("pickupDistanceMeters"), JsonRequired] long PickupDistanceMeters,
    [property: JsonPropertyName("available"), JsonRequired] bool Available,
    [property: JsonPropertyName("rating"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] double? Rating = null);

public sealed record TripReassignment(
    [property: JsonPropertyName("captainId"), JsonRequired] Guid CaptainId,
    [property: JsonPropertyName("reasonCode"), JsonRequired] string ReasonCode,
    [property: JsonPropertyName("notes"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Notes = null);

public sealed record ZoneDemandMap(
    [property: JsonPropertyName("zones"), JsonRequired] IReadOnlyList<ZoneDemand> Zones,
    [property: JsonPropertyName("generatedAt"), JsonRequired] DateTimeOffset GeneratedAt);

public sealed record HomewardMode(
    [property: JsonPropertyName("destination"), JsonRequired] GeoPoint Destination,
    [property: JsonPropertyName("until"), JsonRequired] DateTimeOffset Until,
    [property: JsonPropertyName("enabled"), JsonRequired] bool Enabled);

public sealed record ShiftSummary(
    [property: JsonPropertyName("tripCount"), JsonRequired] int TripCount,
    [property: JsonPropertyName("onlineMinutes"), JsonRequired] int OnlineMinutes,
    [property: JsonPropertyName("earnings"), JsonRequired] Money Earnings,
    [property: JsonPropertyName("from"), JsonRequired] DateTimeOffset From,
    [property: JsonPropertyName("to"), JsonRequired] DateTimeOffset To);

public sealed record VehicleCategoryInput(
    [property: JsonPropertyName("name"), JsonRequired] string Name,
    [property: JsonPropertyName("seats"), JsonRequired] int Seats,
    [property: JsonPropertyName("enabled"), JsonRequired] bool Enabled,
    [property: JsonPropertyName("vehicleRequirements"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? VehicleRequirements = null);

public sealed record DispatchCandidatePage(
    [property: JsonPropertyName("items"), JsonRequired] IReadOnlyList<DispatchCandidate> Items,
    [property: JsonPropertyName("nextCursor"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? NextCursor = null);

public sealed record TopUpQuote(
    [property: JsonPropertyName("id"), JsonRequired] Guid Id,
    [property: JsonPropertyName("amount"), JsonRequired] Money Amount,
    [property: JsonPropertyName("fee"), JsonRequired] Money Fee,
    [property: JsonPropertyName("total"), JsonRequired] Money Total,
    [property: JsonPropertyName("expiresAt"), JsonRequired] DateTimeOffset ExpiresAt);

public sealed record TransferQuote(
    [property: JsonPropertyName("id"), JsonRequired] Guid Id,
    [property: JsonPropertyName("recipientDisplayName"), JsonRequired] string RecipientDisplayName,
    [property: JsonPropertyName("maskedRecipient"), JsonRequired] string MaskedRecipient,
    [property: JsonPropertyName("amount"), JsonRequired] Money Amount,
    [property: JsonPropertyName("fee"), JsonRequired] Money Fee,
    [property: JsonPropertyName("total"), JsonRequired] Money Total,
    [property: JsonPropertyName("expiresAt"), JsonRequired] DateTimeOffset ExpiresAt);

public sealed record TransferQuoteRequest(
    [property: JsonPropertyName("recipientPhone"), JsonRequired] string RecipientPhone,
    [property: JsonPropertyName("amount"), JsonRequired] Money Amount,
    [property: JsonPropertyName("notes"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Notes = null);

public sealed record PayoutMethod(
    [property: JsonPropertyName("id"), JsonRequired] Guid Id,
    [property: JsonPropertyName("providerId"), JsonRequired] Guid ProviderId,
    [property: JsonPropertyName("label"), JsonRequired] string Label,
    [property: JsonPropertyName("maskedAccount"), JsonRequired] string MaskedAccount,
    [property: JsonPropertyName("active"), JsonRequired] bool Active);

public sealed record PayoutMethodInput(
    [property: JsonPropertyName("providerId"), JsonRequired] Guid ProviderId,
    [property: JsonPropertyName("accountPhone"), JsonRequired] string AccountPhone);

public sealed record PaymentReceipt(
    [property: JsonPropertyName("paymentId"), JsonRequired] Guid PaymentId,
    [property: JsonPropertyName("reference"), JsonRequired] string Reference,
    [property: JsonPropertyName("amount"), JsonRequired] Money Amount,
    [property: JsonPropertyName("fee"), JsonRequired] Money Fee,
    [property: JsonPropertyName("total"), JsonRequired] Money Total,
    [property: JsonPropertyName("status"), JsonRequired] string Status,
    [property: JsonPropertyName("occurredAt"), JsonRequired] DateTimeOffset OccurredAt,
    [property: JsonPropertyName("providerName"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ProviderName = null);

public sealed record SettlementDecision(
    [property: JsonPropertyName("decision"), JsonRequired] string Decision,
    [property: JsonPropertyName("reasonCode"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ReasonCode = null,
    [property: JsonPropertyName("payoutMethodId"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? PayoutMethodId = null,
    [property: JsonPropertyName("externalReference"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ExternalReference = null);

public sealed record ExpenseInput(
    [property: JsonPropertyName("amount"), JsonRequired] Money Amount,
    [property: JsonPropertyName("category"), JsonRequired] string Category,
    [property: JsonPropertyName("incurredAt"), JsonRequired] DateTimeOffset IncurredAt,
    [property: JsonPropertyName("notes"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Notes = null);

public sealed record ExpenseSummary(
    [property: JsonPropertyName("totalExpenses"), JsonRequired] Money TotalExpenses,
    [property: JsonPropertyName("netAfterExpenses"), JsonRequired] Money NetAfterExpenses,
    [property: JsonPropertyName("from"), JsonRequired] DateTimeOffset From,
    [property: JsonPropertyName("to"), JsonRequired] DateTimeOffset To);

public sealed record RiderPaymentProvider(
    [property: JsonPropertyName("id"), JsonRequired] Guid Id,
    [property: JsonPropertyName("name"), JsonRequired] string Name,
    [property: JsonPropertyName("enabled"), JsonRequired] bool Enabled);

public sealed record TopUpQuoteRequest(
    [property: JsonPropertyName("amount"), JsonRequired] Money Amount,
    [property: JsonPropertyName("paymentMethodId"), JsonRequired] Guid PaymentMethodId);

public sealed record RiderPaymentProviderPage(
    [property: JsonPropertyName("items"), JsonRequired] IReadOnlyList<RiderPaymentProvider> Items,
    [property: JsonPropertyName("nextCursor"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? NextCursor = null);

public sealed record PayoutMethodPage(
    [property: JsonPropertyName("items"), JsonRequired] IReadOnlyList<PayoutMethod> Items,
    [property: JsonPropertyName("nextCursor"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? NextCursor = null);

public sealed record TicketUpdate(
    [property: JsonPropertyName("status"), JsonRequired] string Status,
    [property: JsonPropertyName("assignedStaffId"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? AssignedStaffId = null,
    [property: JsonPropertyName("message"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Message = null,
    [property: JsonPropertyName("attachmentIds"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<Guid>? AttachmentIds = null);

public sealed record IncidentDecision(
    [property: JsonPropertyName("decision"), JsonRequired] string Decision,
    [property: JsonPropertyName("reasonCode"), JsonRequired] string ReasonCode,
    [property: JsonPropertyName("assignedStaffId"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? AssignedStaffId = null,
    [property: JsonPropertyName("notes"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Notes = null);

public sealed record IncidentAssignment(
    [property: JsonPropertyName("staffId"), JsonRequired] Guid StaffId,
    [property: JsonPropertyName("reasonCode"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ReasonCode = null);

public sealed record NoticePreview(
    [property: JsonPropertyName("recipientCount"), JsonRequired] int RecipientCount,
    [property: JsonPropertyName("audience"), JsonRequired] string Audience,
    [property: JsonPropertyName("id"), JsonRequired] Guid Id,
    [property: JsonPropertyName("expiresAt"), JsonRequired] DateTimeOffset ExpiresAt,
    [property: JsonPropertyName("cityId"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? CityId = null,
    [property: JsonPropertyName("scheduledAt"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateTimeOffset? ScheduledAt = null);

public sealed record StaffRole(
    [property: JsonPropertyName("id"), JsonRequired] Guid Id,
    [property: JsonPropertyName("name"), JsonRequired] string Name,
    [property: JsonPropertyName("permissions"), JsonRequired] IReadOnlyList<string> Permissions,
    [property: JsonPropertyName("version"), JsonRequired] long Version,
    [property: JsonPropertyName("description"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Description = null);

public sealed record StaffRoleInput(
    [property: JsonPropertyName("name"), JsonRequired] string Name,
    [property: JsonPropertyName("permissions"), JsonRequired] IReadOnlyList<string> Permissions);

public sealed record SecurityPolicy(
    [property: JsonPropertyName("staffMfaRequired"), JsonRequired] bool StaffMfaRequired,
    [property: JsonPropertyName("sessionMinutes"), JsonRequired] int SessionMinutes,
    [property: JsonPropertyName("maxLoginAttempts"), JsonRequired] int MaxLoginAttempts,
    [property: JsonPropertyName("financialApprovalRequired"), JsonRequired] bool FinancialApprovalRequired,
    [property: JsonPropertyName("version"), JsonRequired] long Version);

public sealed record SecurityPolicyInput(
    [property: JsonPropertyName("staffMfaRequired"), JsonRequired] bool StaffMfaRequired,
    [property: JsonPropertyName("sessionMinutes"), JsonRequired] int SessionMinutes,
    [property: JsonPropertyName("maxLoginAttempts"), JsonRequired] int MaxLoginAttempts,
    [property: JsonPropertyName("financialApprovalRequired"), JsonRequired] bool FinancialApprovalRequired);

public sealed record ReportSummary(
    [property: JsonPropertyName("kind"), JsonRequired] string Kind,
    [property: JsonPropertyName("metrics"), JsonRequired] IReadOnlyList<Metric> Metrics,
    [property: JsonPropertyName("series"), JsonRequired] IReadOnlyList<Metric> Series,
    [property: JsonPropertyName("from"), JsonRequired] DateTimeOffset From,
    [property: JsonPropertyName("to"), JsonRequired] DateTimeOffset To);

public sealed record DemandForecast(
    [property: JsonPropertyName("cityId"), JsonRequired] Guid CityId,
    [property: JsonPropertyName("zones"), JsonRequired] IReadOnlyList<ZoneDemand> Zones,
    [property: JsonPropertyName("recommendedCaptainCount"), JsonRequired] int RecommendedCaptainCount,
    [property: JsonPropertyName("generatedAt"), JsonRequired] DateTimeOffset GeneratedAt,
    [property: JsonPropertyName("forecastZones"), JsonRequired] IReadOnlyList<ForecastZone> ForecastZones,
    [property: JsonPropertyName("historicalDaily"), JsonRequired] IReadOnlyList<DailyEarnings> HistoricalDaily,
    [property: JsonPropertyName("peakFrom"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateTimeOffset? PeakFrom = null,
    [property: JsonPropertyName("peakTo"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateTimeOffset? PeakTo = null);

public sealed record ServiceStatus(
    [property: JsonPropertyName("serviceName"), JsonRequired] string ServiceName,
    [property: JsonPropertyName("status"), JsonRequired] string Status);

public sealed record AuditDetail(
    [property: JsonPropertyName("event"), JsonRequired] AuditEvent Event,
    [property: JsonPropertyName("actorDisplayName"), JsonRequired] string ActorDisplayName,
    [property: JsonPropertyName("previousValue"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? PreviousValue = null,
    [property: JsonPropertyName("newValue"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? NewValue = null);

public sealed record StaffRolePage(
    [property: JsonPropertyName("items"), JsonRequired] IReadOnlyList<StaffRole> Items,
    [property: JsonPropertyName("nextCursor"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? NextCursor = null);

public sealed record TripStatusEventPage(
    [property: JsonPropertyName("items"), JsonRequired] IReadOnlyList<TripStatusEvent> Items,
    [property: JsonPropertyName("nextCursor"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? NextCursor = null);

public sealed record OperationsDashboard(
    [property: JsonPropertyName("cityId"), JsonRequired] Guid CityId,
    [property: JsonPropertyName("cityName"), JsonRequired] string CityName,
    [property: JsonPropertyName("generatedAt"), JsonRequired] DateTimeOffset GeneratedAt,
    [property: JsonPropertyName("todayTrips"), JsonRequired] int TodayTrips,
    [property: JsonPropertyName("tripChangeBasisPoints"), JsonRequired] int TripChangeBasisPoints,
    [property: JsonPropertyName("todayRevenue"), JsonRequired] Money TodayRevenue,
    [property: JsonPropertyName("revenueChangeBasisPoints"), JsonRequired] int RevenueChangeBasisPoints,
    [property: JsonPropertyName("availableCaptains"), JsonRequired] int AvailableCaptains,
    [property: JsonPropertyName("pendingTrips"), JsonRequired] int PendingTrips,
    [property: JsonPropertyName("openAlerts"), JsonRequired] int OpenAlerts,
    [property: JsonPropertyName("pendingCaptainReviews"), JsonRequired] int PendingCaptainReviews,
    [property: JsonPropertyName("daily"), JsonRequired] IReadOnlyList<DailyEarnings> Daily);

public sealed record AnalyticsSummary(
    [property: JsonPropertyName("completionBasisPoints"), JsonRequired] int CompletionBasisPoints,
    [property: JsonPropertyName("completionChangeBasisPoints"), JsonRequired] int CompletionChangeBasisPoints,
    [property: JsonPropertyName("averageWaitSeconds"), JsonRequired] int AverageWaitSeconds,
    [property: JsonPropertyName("waitChangeSeconds"), JsonRequired] int WaitChangeSeconds,
    [property: JsonPropertyName("cancellationBasisPoints"), JsonRequired] int CancellationBasisPoints,
    [property: JsonPropertyName("cancellationChangeBasisPoints"), JsonRequired] int CancellationChangeBasisPoints,
    [property: JsonPropertyName("satisfactionRating"), JsonRequired] double SatisfactionRating,
    [property: JsonPropertyName("daily"), JsonRequired] IReadOnlyList<Metric> Daily,
    [property: JsonPropertyName("peakFrom"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateTimeOffset? PeakFrom = null,
    [property: JsonPropertyName("peakTo"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateTimeOffset? PeakTo = null);

public sealed record FinancialDashboard(
    [property: JsonPropertyName("revenue"), JsonRequired] Money Revenue,
    [property: JsonPropertyName("commission"), JsonRequired] Money Commission,
    [property: JsonPropertyName("cash"), JsonRequired] Money Cash,
    [property: JsonPropertyName("electronic"), JsonRequired] Money Electronic,
    [property: JsonPropertyName("cashBasisPoints"), JsonRequired] int CashBasisPoints,
    [property: JsonPropertyName("electronicBasisPoints"), JsonRequired] int ElectronicBasisPoints,
    [property: JsonPropertyName("daily"), JsonRequired] IReadOnlyList<DailyEarnings> Daily,
    [property: JsonPropertyName("pendingSettlement"), JsonRequired] Money PendingSettlement,
    [property: JsonPropertyName("paidSettlement"), JsonRequired] Money PaidSettlement,
    [property: JsonPropertyName("reconciliationMismatchCount"), JsonRequired] int ReconciliationMismatchCount,
    [property: JsonPropertyName("failedPayments"), JsonRequired] int FailedPayments,
    [property: JsonPropertyName("pendingRefunds"), JsonRequired] int PendingRefunds);

public sealed record TripReportSummary(
    [property: JsonPropertyName("totalTrips"), JsonRequired] int TotalTrips,
    [property: JsonPropertyName("completedTrips"), JsonRequired] int CompletedTrips,
    [property: JsonPropertyName("completedBasisPoints"), JsonRequired] int CompletedBasisPoints,
    [property: JsonPropertyName("cancelledTrips"), JsonRequired] int CancelledTrips,
    [property: JsonPropertyName("cancelledBasisPoints"), JsonRequired] int CancelledBasisPoints,
    [property: JsonPropertyName("averagePickupSeconds"), JsonRequired] int AveragePickupSeconds,
    [property: JsonPropertyName("averageFare"), JsonRequired] Money AverageFare,
    [property: JsonPropertyName("topCityName"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? TopCityName = null);

public sealed record RevenueReportSummary(
    [property: JsonPropertyName("grossRevenue"), JsonRequired] Money GrossRevenue,
    [property: JsonPropertyName("commission"), JsonRequired] Money Commission,
    [property: JsonPropertyName("captainPayable"), JsonRequired] Money CaptainPayable,
    [property: JsonPropertyName("electronicBasisPoints"), JsonRequired] int ElectronicBasisPoints,
    [property: JsonPropertyName("cashBasisPoints"), JsonRequired] int CashBasisPoints,
    [property: JsonPropertyName("refunds"), JsonRequired] Money Refunds);

public sealed record CaptainReportSummary(
    [property: JsonPropertyName("activeCaptains"), JsonRequired] int ActiveCaptains,
    [property: JsonPropertyName("averageAcceptanceBasisPoints"), JsonRequired] int AverageAcceptanceBasisPoints,
    [property: JsonPropertyName("averageCancellationBasisPoints"), JsonRequired] int AverageCancellationBasisPoints,
    [property: JsonPropertyName("averageRating"), JsonRequired] double AverageRating,
    [property: JsonPropertyName("averageOnlineMinutes"), JsonRequired] double AverageOnlineMinutes);

public sealed record RiderReportSummary(
    [property: JsonPropertyName("activeRiders"), JsonRequired] int ActiveRiders,
    [property: JsonPropertyName("newRiders"), JsonRequired] int NewRiders,
    [property: JsonPropertyName("retentionBasisPoints"), JsonRequired] int RetentionBasisPoints,
    [property: JsonPropertyName("averageTrips"), JsonRequired] double AverageTrips,
    [property: JsonPropertyName("complaints"), JsonRequired] int Complaints);

public sealed record PaymentReportSummary(
    [property: JsonPropertyName("successBasisPoints"), JsonRequired] int SuccessBasisPoints,
    [property: JsonPropertyName("pendingCount"), JsonRequired] int PendingCount,
    [property: JsonPropertyName("failedCount"), JsonRequired] int FailedCount,
    [property: JsonPropertyName("refunds"), JsonRequired] Money Refunds,
    [property: JsonPropertyName("reconciliationMismatchCount"), JsonRequired] int ReconciliationMismatchCount);

public sealed record FleetManagementSummary(
    [property: JsonPropertyName("availableCaptains"), JsonRequired] int AvailableCaptains,
    [property: JsonPropertyName("pendingCaptains"), JsonRequired] int PendingCaptains,
    [property: JsonPropertyName("suspendedCaptains"), JsonRequired] int SuspendedCaptains,
    [property: JsonPropertyName("averageRating"), JsonRequired] double AverageRating,
    [property: JsonPropertyName("expiredDocumentVehicles"), JsonRequired] int ExpiredDocumentVehicles);

public sealed record VehicleCategoryCount(
    [property: JsonPropertyName("categoryId"), JsonRequired] Guid CategoryId,
    [property: JsonPropertyName("categoryName"), JsonRequired] string CategoryName,
    [property: JsonPropertyName("vehicleCount"), JsonRequired] int VehicleCount);

public sealed record VehicleFleetSummary(
    [property: JsonPropertyName("categories"), JsonRequired] IReadOnlyList<VehicleCategoryCount> Categories,
    [property: JsonPropertyName("expiredDocumentVehicles"), JsonRequired] int ExpiredDocumentVehicles);

public sealed record SafetySummary(
    [property: JsonPropertyName("activeSos"), JsonRequired] int ActiveSos,
    [property: JsonPropertyName("routeDeviationAlerts"), JsonRequired] int RouteDeviationAlerts,
    [property: JsonPropertyName("suspectedFraud"), JsonRequired] int SuspectedFraud);

public sealed record SupportSummary(
    [property: JsonPropertyName("closedThisWeek"), JsonRequired] int ClosedThisWeek);

public sealed record ProviderPaymentSummary(
    [property: JsonPropertyName("providerName"), JsonRequired] string ProviderName,
    [property: JsonPropertyName("amount"), JsonRequired] Money Amount,
    [property: JsonPropertyName("status"), JsonRequired] string Status);

public sealed record PaymentOperationsSummary(
    [property: JsonPropertyName("providers"), JsonRequired] IReadOnlyList<ProviderPaymentSummary> Providers,
    [property: JsonPropertyName("failedCount"), JsonRequired] int FailedCount,
    [property: JsonPropertyName("refundCount"), JsonRequired] int RefundCount);

public sealed record ForecastZone(
    [property: JsonPropertyName("zoneId"), JsonRequired] Guid ZoneId,
    [property: JsonPropertyName("zoneName"), JsonRequired] string ZoneName,
    [property: JsonPropertyName("demand"), JsonRequired] string Demand,
    [property: JsonPropertyName("peakAt"), JsonRequired] DateTimeOffset PeakAt);

public sealed record CaptainAdminSummary(
    [property: JsonPropertyName("captain"), JsonRequired] Captain Captain,
    [property: JsonPropertyName("acceptanceBasisPoints"), JsonRequired] int AcceptanceBasisPoints,
    [property: JsonPropertyName("payable"), JsonRequired] Money Payable);

public sealed record ReportFilter(
    [property: JsonPropertyName("from"), JsonRequired] DateTimeOffset From,
    [property: JsonPropertyName("to"), JsonRequired] DateTimeOffset To,
    [property: JsonPropertyName("cityId"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? CityId = null,
    [property: JsonPropertyName("categoryId"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? CategoryId = null,
    [property: JsonPropertyName("paymentMethodId"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? PaymentMethodId = null,
    [property: JsonPropertyName("status"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Status = null);

public sealed record ContactTarget(
    [property: JsonPropertyName("party"), JsonRequired] string Party);

public sealed record MapContext(
    [property: JsonPropertyName("cityId"), JsonRequired] Guid CityId,
    [property: JsonPropertyName("cityName"), JsonRequired] string CityName,
    [property: JsonPropertyName("point"), JsonRequired] GeoPoint Point,
    [property: JsonPropertyName("streetName"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? StreetName = null,
    [property: JsonPropertyName("districtName"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? DistrictName = null);

public sealed record SupportContact(
    [property: JsonPropertyName("phone"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Phone = null,
    [property: JsonPropertyName("uri"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Uri = null);

public sealed record PaymentProviderUpdate(
    [property: JsonPropertyName("enabled"), JsonRequired] bool Enabled,
    [property: JsonPropertyName("mode"), JsonRequired] string Mode);

public sealed record PricingRuleInput(
    [property: JsonPropertyName("baseFare"), JsonRequired] Money BaseFare,
    [property: JsonPropertyName("perKm"), JsonRequired] Money PerKm,
    [property: JsonPropertyName("perMinute"), JsonRequired] Money PerMinute,
    [property: JsonPropertyName("minimumFare"), JsonRequired] Money MinimumFare,
    [property: JsonPropertyName("waitingPerMinute"), JsonRequired] Money WaitingPerMinute,
    [property: JsonPropertyName("peakMultiplierBasisPoints"), JsonRequired] int PeakMultiplierBasisPoints,
    [property: JsonPropertyName("commissionBasisPoints"), JsonRequired] int CommissionBasisPoints,
    [property: JsonPropertyName("effectiveFrom"), JsonRequired] DateTimeOffset EffectiveFrom,
    [property: JsonPropertyName("enabled"), JsonRequired] bool Enabled);

public sealed record DispatchRuleInput(
    [property: JsonPropertyName("radiusMeters"), JsonRequired] int RadiusMeters,
    [property: JsonPropertyName("offerTimeoutSeconds"), JsonRequired] int OfferTimeoutSeconds,
    [property: JsonPropertyName("maxAttempts"), JsonRequired] int MaxAttempts,
    [property: JsonPropertyName("etaWeightBasisPoints"), JsonRequired] int EtaWeightBasisPoints,
    [property: JsonPropertyName("distanceWeightBasisPoints"), JsonRequired] int DistanceWeightBasisPoints,
    [property: JsonPropertyName("ratingWeightBasisPoints"), JsonRequired] int RatingWeightBasisPoints,
    [property: JsonPropertyName("fairnessWeightBasisPoints"), JsonRequired] int FairnessWeightBasisPoints);

public sealed record RiderAdminSummaryPage(
    [property: JsonPropertyName("items"), JsonRequired] IReadOnlyList<RiderAdminSummary> Items,
    [property: JsonPropertyName("nextCursor"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? NextCursor = null);

public sealed record FieldError(
    [property: JsonPropertyName("field"), JsonRequired] string Field,
    [property: JsonPropertyName("code"), JsonRequired] string Code,
    [property: JsonPropertyName("message"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Message = null);

public sealed record RouteGeometry(
    [property: JsonPropertyName("points"), JsonRequired] IReadOnlyList<GeoPoint> Points,
    [property: JsonPropertyName("distanceMeters"), JsonRequired] long DistanceMeters,
    [property: JsonPropertyName("durationSeconds"), JsonRequired] int DurationSeconds,
    [property: JsonPropertyName("calculatedAt"), JsonRequired] DateTimeOffset CalculatedAt);

public sealed record TripRoute(
    [property: JsonPropertyName("tripId"), JsonRequired] Guid TripId,
    [property: JsonPropertyName("route"), JsonRequired] RouteGeometry Route,
    [property: JsonPropertyName("remainingDistanceMeters"), JsonRequired] long RemainingDistanceMeters,
    [property: JsonPropertyName("remainingSeconds"), JsonRequired] int RemainingSeconds,
    [property: JsonPropertyName("version"), JsonRequired] long Version);

public sealed record UploadHeader(
    [property: JsonPropertyName("name"), JsonRequired] string Name,
    [property: JsonPropertyName("value"), JsonRequired] string Value);

public sealed record UploadState(
    [property: JsonPropertyName("uploadId"), JsonRequired] Guid UploadId,
    [property: JsonPropertyName("status"), JsonRequired] string Status,
    [property: JsonPropertyName("attachmentId"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? AttachmentId = null,
    [property: JsonPropertyName("failureCode"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? FailureCode = null);

public sealed record SharedTripSnapshot(
    [property: JsonPropertyName("status"), JsonRequired] string Status,
    [property: JsonPropertyName("updatedAt"), JsonRequired] DateTimeOffset UpdatedAt,
    [property: JsonPropertyName("expiresAt"), JsonRequired] DateTimeOffset ExpiresAt,
    [property: JsonPropertyName("location"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] GeoPoint? Location = null,
    [property: JsonPropertyName("destination"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] GeoPoint? Destination = null,
    [property: JsonPropertyName("etaSeconds"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? EtaSeconds = null);

public sealed record ApprovalConfirmation(
    [property: JsonPropertyName("decision"), JsonRequired] string Decision,
    [property: JsonPropertyName("commandDigest"), JsonRequired] string CommandDigest,
    [property: JsonPropertyName("reasonCode"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ReasonCode = null,
    [property: JsonPropertyName("notes"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Notes = null);

public sealed record NoticeConfirmation(
    [property: JsonPropertyName("previewId"), JsonRequired] Guid PreviewId);

public sealed record RatingReceipt(
    [property: JsonPropertyName("tripId"), JsonRequired] Guid TripId,
    [property: JsonPropertyName("score"), JsonRequired] int Score,
    [property: JsonPropertyName("tipPayment"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] PaymentIntent? TipPayment = null);

public sealed record SubscriptionRequest(
    [property: JsonPropertyName("kind"), JsonRequired] string Kind,
    [property: JsonPropertyName("resourceId"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? ResourceId = null);

public sealed record SubscriptionReceipt(
    [property: JsonPropertyName("streamId"), JsonRequired] string StreamId,
    [property: JsonPropertyName("sequence"), JsonRequired] long Sequence,
    [property: JsonPropertyName("resourceVersion"), JsonRequired] long ResourceVersion);

public sealed record UnsubscribeRequest(
    [property: JsonPropertyName("streamId"), JsonRequired] string StreamId);

public sealed record SubscriptionRevokedEvent(
    [property: JsonPropertyName("header"), JsonRequired] StreamEventHeader Header,
    [property: JsonPropertyName("reasonCode"), JsonRequired] string ReasonCode);

