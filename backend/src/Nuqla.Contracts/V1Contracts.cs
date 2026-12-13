// Generated from OpenAPI contract; not domain entities.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record Problem(
    [property: JsonPropertyName("type")] string Type,
    [property: JsonPropertyName("title")] string Title,
    [property: JsonPropertyName("status")] int Status,
    [property: JsonPropertyName("code")] string Code,
    [property: JsonPropertyName("traceId")] string TraceId,
    [property: JsonPropertyName("detail")] string? Detail = null,
    [property: JsonPropertyName("instance")] string? Instance = null);

public sealed record PageRequest(
    [property: JsonPropertyName("limit")] int Limit,
    [property: JsonPropertyName("cursor")] string? Cursor = null);

public sealed record Money(
    [property: JsonPropertyName("minorUnits")] long MinorUnits,
    [property: JsonPropertyName("currency")] string Currency);

public sealed record GeoPoint(
    [property: JsonPropertyName("latitude")] double Latitude,
    [property: JsonPropertyName("longitude")] double Longitude);

public sealed record LocationUpdate(
    [property: JsonPropertyName("point")] GeoPoint Point,
    [property: JsonPropertyName("recordedAt")] DateTimeOffset RecordedAt,
    [property: JsonPropertyName("accuracyMeters")] double AccuracyMeters,
    [property: JsonPropertyName("sequence")] long Sequence,
    [property: JsonPropertyName("headingDegrees")] double? HeadingDegrees = null,
    [property: JsonPropertyName("speedMetersPerSecond")] double? SpeedMetersPerSecond = null);

public sealed record Address(
    [property: JsonPropertyName("id")] Guid Id,
    [property: JsonPropertyName("label")] string Label,
    [property: JsonPropertyName("formattedAddress")] string FormattedAddress,
    [property: JsonPropertyName("point")] GeoPoint Point);

public sealed record PlaceQuery(
    [property: JsonPropertyName("query")] string Query,
    [property: JsonPropertyName("near")] GeoPoint? Near = null);

public sealed record SavePlace(
    [property: JsonPropertyName("label")] string Label,
    [property: JsonPropertyName("kind")] string Kind,
    [property: JsonPropertyName("address")] Address Address);

public sealed record SavedPlace(
    [property: JsonPropertyName("id")] Guid Id,
    [property: JsonPropertyName("kind")] string Kind,
    [property: JsonPropertyName("label")] string Label,
    [property: JsonPropertyName("address")] Address Address,
    [property: JsonPropertyName("version")] long Version);

public sealed record OtpRequest(
    [property: JsonPropertyName("phone")] string Phone,
    [property: JsonPropertyName("purpose")] string Purpose);

public sealed record OtpChallenge(
    [property: JsonPropertyName("challengeId")] Guid ChallengeId,
    [property: JsonPropertyName("expiresAt")] DateTimeOffset ExpiresAt,
    [property: JsonPropertyName("resendAfter")] DateTimeOffset ResendAfter);

public sealed record OtpVerify(
    [property: JsonPropertyName("challengeId")] Guid ChallengeId,
    [property: JsonPropertyName("code")] string Code);

public sealed record AdminLogin(
    [property: JsonPropertyName("username")] string Username,
    [property: JsonPropertyName("password")] string Password,
    [property: JsonPropertyName("otpCode")] string? OtpCode = null);

public sealed record RefreshRequest(
    [property: JsonPropertyName("refreshToken")] string RefreshToken);

public sealed record Session(
    [property: JsonPropertyName("accessToken")] string AccessToken,
    [property: JsonPropertyName("refreshToken")] string RefreshToken,
    [property: JsonPropertyName("expiresAt")] DateTimeOffset ExpiresAt,
    [property: JsonPropertyName("actorId")] Guid ActorId,
    [property: JsonPropertyName("role")] string Role,
    [property: JsonPropertyName("permissions")] IReadOnlyList<string> Permissions);

public sealed record Profile(
    [property: JsonPropertyName("id")] Guid Id,
    [property: JsonPropertyName("fullName")] string FullName,
    [property: JsonPropertyName("phone")] string Phone,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("version")] long Version,
    [property: JsonPropertyName("email")] string? Email = null,
    [property: JsonPropertyName("emergencyPhone")] string? EmergencyPhone = null);

public sealed record UpdateProfile(
    [property: JsonPropertyName("fullName")] string FullName,
    [property: JsonPropertyName("email")] string? Email = null,
    [property: JsonPropertyName("emergencyPhone")] string? EmergencyPhone = null);

public sealed record Preferences(
    [property: JsonPropertyName("language")] string Language,
    [property: JsonPropertyName("pushEnabled")] bool PushEnabled,
    [property: JsonPropertyName("marketingEnabled")] bool MarketingEnabled);

public sealed record Reason(
    [property: JsonPropertyName("reasonCode")] string ReasonCode,
    [property: JsonPropertyName("notes")] string? Notes = null);

public sealed record DeletionReceipt(
    [property: JsonPropertyName("requestId")] Guid RequestId,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("requestedAt")] DateTimeOffset RequestedAt);

public sealed record Vehicle(
    [property: JsonPropertyName("id")] Guid Id,
    [property: JsonPropertyName("captainId")] Guid CaptainId,
    [property: JsonPropertyName("categoryId")] Guid CategoryId,
    [property: JsonPropertyName("make")] string Make,
    [property: JsonPropertyName("model")] string Model,
    [property: JsonPropertyName("plate")] string Plate,
    [property: JsonPropertyName("color")] string Color,
    [property: JsonPropertyName("seats")] int Seats,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("version")] long Version);

public sealed record VehicleInput(
    [property: JsonPropertyName("categoryId")] Guid CategoryId,
    [property: JsonPropertyName("make")] string Make,
    [property: JsonPropertyName("model")] string Model,
    [property: JsonPropertyName("plate")] string Plate,
    [property: JsonPropertyName("color")] string Color,
    [property: JsonPropertyName("seats")] int Seats);

public sealed record VehicleCategory(
    [property: JsonPropertyName("id")] Guid Id,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("seats")] int Seats,
    [property: JsonPropertyName("enabled")] bool Enabled,
    [property: JsonPropertyName("version")] long Version);

public sealed record Document(
    [property: JsonPropertyName("id")] Guid Id,
    [property: JsonPropertyName("kind")] string Kind,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("expiresAt")] DateTimeOffset? ExpiresAt = null,
    [property: JsonPropertyName("rejectionReason")] string? RejectionReason = null);

public sealed record UploadTicket(
    [property: JsonPropertyName("uploadId")] Guid UploadId,
    [property: JsonPropertyName("uploadUrl")] string UploadUrl,
    [property: JsonPropertyName("expiresAt")] DateTimeOffset ExpiresAt);

public sealed record DocumentInput(
    [property: JsonPropertyName("kind")] string Kind,
    [property: JsonPropertyName("uploadId")] Guid UploadId,
    [property: JsonPropertyName("expiresAt")] DateTimeOffset? ExpiresAt = null);

public sealed record Captain(
    [property: JsonPropertyName("id")] Guid Id,
    [property: JsonPropertyName("fullName")] string FullName,
    [property: JsonPropertyName("phone")] string Phone,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("availability")] string Availability,
    [property: JsonPropertyName("version")] long Version,
    [property: JsonPropertyName("vehicle")] Vehicle? Vehicle = null,
    [property: JsonPropertyName("rating")] double? Rating = null);

public sealed record Availability(
    [property: JsonPropertyName("state")] string State,
    [property: JsonPropertyName("homeDestination")] GeoPoint? HomeDestination = null,
    [property: JsonPropertyName("breakUntil")] DateTimeOffset? BreakUntil = null);

public sealed record ZoneInput(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("polygon")] IReadOnlyList<GeoPoint> Polygon,
    [property: JsonPropertyName("enabled")] bool Enabled);

public sealed record Zone(
    [property: JsonPropertyName("id")] Guid Id,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("polygon")] IReadOnlyList<GeoPoint> Polygon,
    [property: JsonPropertyName("enabled")] bool Enabled,
    [property: JsonPropertyName("version")] long Version);

public sealed record FareRequest(
    [property: JsonPropertyName("pickup")] Address Pickup,
    [property: JsonPropertyName("destination")] Address Destination,
    [property: JsonPropertyName("categoryId")] Guid? CategoryId = null,
    [property: JsonPropertyName("couponCode")] string? CouponCode = null);

public sealed record FareQuote(
    [property: JsonPropertyName("id")] Guid Id,
    [property: JsonPropertyName("categoryId")] Guid CategoryId,
    [property: JsonPropertyName("categoryName")] string CategoryName,
    [property: JsonPropertyName("seats")] int Seats,
    [property: JsonPropertyName("amount")] Money Amount,
    [property: JsonPropertyName("distanceMeters")] long DistanceMeters,
    [property: JsonPropertyName("durationSeconds")] int DurationSeconds,
    [property: JsonPropertyName("pickupEtaMinSeconds")] int PickupEtaMinSeconds,
    [property: JsonPropertyName("pickupEtaMaxSeconds")] int PickupEtaMaxSeconds,
    [property: JsonPropertyName("available")] bool Available,
    [property: JsonPropertyName("expiresAt")] DateTimeOffset ExpiresAt,
    [property: JsonPropertyName("tariffVersion")] long TariffVersion);

public sealed record PricingRule(
    [property: JsonPropertyName("id")] Guid Id,
    [property: JsonPropertyName("zoneId")] Guid ZoneId,
    [property: JsonPropertyName("categoryId")] Guid CategoryId,
    [property: JsonPropertyName("baseFare")] Money BaseFare,
    [property: JsonPropertyName("perKm")] Money PerKm,
    [property: JsonPropertyName("perMinute")] Money PerMinute,
    [property: JsonPropertyName("minimumFare")] Money MinimumFare,
    [property: JsonPropertyName("commissionBasisPoints")] int CommissionBasisPoints,
    [property: JsonPropertyName("enabled")] bool Enabled,
    [property: JsonPropertyName("version")] long Version);

public sealed record DispatchRule(
    [property: JsonPropertyName("id")] Guid Id,
    [property: JsonPropertyName("radiusMeters")] int RadiusMeters,
    [property: JsonPropertyName("offerTimeoutSeconds")] int OfferTimeoutSeconds,
    [property: JsonPropertyName("maxAttempts")] int MaxAttempts,
    [property: JsonPropertyName("version")] long Version);

public sealed record BookingRequest(
    [property: JsonPropertyName("quoteId")] Guid QuoteId,
    [property: JsonPropertyName("paymentMethodId")] Guid PaymentMethodId,
    [property: JsonPropertyName("pickup")] Address Pickup,
    [property: JsonPropertyName("destination")] Address Destination,
    [property: JsonPropertyName("couponCode")] string? CouponCode = null);

public sealed record TripParty(
    [property: JsonPropertyName("id")] Guid Id,
    [property: JsonPropertyName("displayName")] string DisplayName,
    [property: JsonPropertyName("rating")] double? Rating = null);

public sealed record TripVehicle(
    [property: JsonPropertyName("make")] string Make,
    [property: JsonPropertyName("model")] string Model,
    [property: JsonPropertyName("color")] string Color,
    [property: JsonPropertyName("plate")] string Plate,
    [property: JsonPropertyName("categoryName")] string CategoryName,
    [property: JsonPropertyName("seats")] int Seats);

public sealed record TripStatusEvent(
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("occurredAt")] DateTimeOffset OccurredAt);

public sealed record Trip(
    [property: JsonPropertyName("id")] Guid Id,
    [property: JsonPropertyName("referenceNumber")] string ReferenceNumber,
    [property: JsonPropertyName("riderId")] Guid RiderId,
    [property: JsonPropertyName("rider")] TripParty Rider,
    [property: JsonPropertyName("paymentMethod")] PaymentMethod PaymentMethod,
    [property: JsonPropertyName("timeline")] IReadOnlyList<TripStatusEvent> Timeline,
    [property: JsonPropertyName("bookedAt")] DateTimeOffset BookedAt,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("pickup")] Address Pickup,
    [property: JsonPropertyName("destination")] Address Destination,
    [property: JsonPropertyName("quote")] FareQuote Quote,
    [property: JsonPropertyName("paymentStatus")] string PaymentStatus,
    [property: JsonPropertyName("version")] long Version,
    [property: JsonPropertyName("updatedAt")] DateTimeOffset UpdatedAt,
    [property: JsonPropertyName("captainId")] Guid? CaptainId = null,
    [property: JsonPropertyName("captain")] TripParty? Captain = null,
    [property: JsonPropertyName("vehicle")] TripVehicle? Vehicle = null,
    [property: JsonPropertyName("pickupEtaSeconds")] int? PickupEtaSeconds = null,
    [property: JsonPropertyName("dropoffEtaSeconds")] int? DropoffEtaSeconds = null,
    [property: JsonPropertyName("completedAt")] DateTimeOffset? CompletedAt = null,
    [property: JsonPropertyName("finalFare")] Money? FinalFare = null);

public sealed record TripAction(
    [property: JsonPropertyName("action")] string Action,
    [property: JsonPropertyName("reasonCode")] string? ReasonCode = null,
    [property: JsonPropertyName("startCode")] string? StartCode = null,
    [property: JsonPropertyName("captainId")] Guid? CaptainId = null);

public sealed record TripOffer(
    [property: JsonPropertyName("id")] Guid Id,
    [property: JsonPropertyName("tripId")] Guid TripId,
    [property: JsonPropertyName("pickup")] Address Pickup,
    [property: JsonPropertyName("destination")] Address Destination,
    [property: JsonPropertyName("categoryName")] string CategoryName,
    [property: JsonPropertyName("pickupDistanceMeters")] long PickupDistanceMeters,
    [property: JsonPropertyName("pickupEtaSeconds")] int PickupEtaSeconds,
    [property: JsonPropertyName("estimatedEarnings")] Money EstimatedEarnings,
    [property: JsonPropertyName("expiresAt")] DateTimeOffset ExpiresAt,
    [property: JsonPropertyName("version")] long Version);

public sealed record TripRating(
    [property: JsonPropertyName("score")] int Score,
    [property: JsonPropertyName("comment")] string? Comment = null);

public sealed record TripReceipt(
    [property: JsonPropertyName("tripId")] Guid TripId,
    [property: JsonPropertyName("receiptNumber")] string ReceiptNumber,
    [property: JsonPropertyName("fare")] Money Fare,
    [property: JsonPropertyName("waitingFee")] Money WaitingFee,
    [property: JsonPropertyName("tip")] Money Tip,
    [property: JsonPropertyName("discount")] Money Discount,
    [property: JsonPropertyName("paid")] Money Paid,
    [property: JsonPropertyName("paymentMethod")] PaymentMethod PaymentMethod,
    [property: JsonPropertyName("issuedAt")] DateTimeOffset IssuedAt);

public sealed record ShareLink(
    [property: JsonPropertyName("url")] string Url,
    [property: JsonPropertyName("expiresAt")] DateTimeOffset ExpiresAt);

public sealed record IncidentInput(
    [property: JsonPropertyName("category")] string Category,
    [property: JsonPropertyName("description")] string Description,
    [property: JsonPropertyName("tripId")] Guid? TripId = null,
    [property: JsonPropertyName("location")] GeoPoint? Location = null);

public sealed record Incident(
    [property: JsonPropertyName("id")] Guid Id,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("category")] string Category,
    [property: JsonPropertyName("createdAt")] DateTimeOffset CreatedAt,
    [property: JsonPropertyName("version")] long Version,
    [property: JsonPropertyName("tripId")] Guid? TripId = null);

public sealed record Wallet(
    [property: JsonPropertyName("id")] Guid Id,
    [property: JsonPropertyName("available")] Money Available,
    [property: JsonPropertyName("held")] Money Held,
    [property: JsonPropertyName("version")] long Version);

public sealed record LedgerEntry(
    [property: JsonPropertyName("id")] Guid Id,
    [property: JsonPropertyName("amount")] Money Amount,
    [property: JsonPropertyName("direction")] string Direction,
    [property: JsonPropertyName("kind")] string Kind,
    [property: JsonPropertyName("referenceId")] Guid ReferenceId,
    [property: JsonPropertyName("occurredAt")] DateTimeOffset OccurredAt);

public sealed record TopUpRequest(
    [property: JsonPropertyName("amount")] Money Amount,
    [property: JsonPropertyName("paymentMethodId")] Guid PaymentMethodId);

public sealed record TransferRequest(
    [property: JsonPropertyName("recipientPhone")] string RecipientPhone,
    [property: JsonPropertyName("amount")] Money Amount);

public sealed record TransferReceipt(
    [property: JsonPropertyName("id")] Guid Id,
    [property: JsonPropertyName("amount")] Money Amount,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("createdAt")] DateTimeOffset CreatedAt);

public sealed record PaymentMethod(
    [property: JsonPropertyName("id")] Guid Id,
    [property: JsonPropertyName("kind")] string Kind,
    [property: JsonPropertyName("label")] string Label,
    [property: JsonPropertyName("enabled")] bool Enabled);

public sealed record PaymentIntent(
    [property: JsonPropertyName("id")] Guid Id,
    [property: JsonPropertyName("reference")] string Reference,
    [property: JsonPropertyName("amount")] Money Amount,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("updatedAt")] DateTimeOffset UpdatedAt,
    [property: JsonPropertyName("version")] long Version,
    [property: JsonPropertyName("checkoutUrl")] string? CheckoutUrl = null,
    [property: JsonPropertyName("failureCode")] string? FailureCode = null);

public sealed record PaymentRequest(
    [property: JsonPropertyName("tripId")] Guid TripId,
    [property: JsonPropertyName("paymentMethodId")] Guid PaymentMethodId,
    [property: JsonPropertyName("amount")] Money Amount);

public sealed record TipRequest(
    [property: JsonPropertyName("tripId")] Guid TripId,
    [property: JsonPropertyName("amount")] Money Amount);

public sealed record RefundRequest(
    [property: JsonPropertyName("paymentId")] Guid PaymentId,
    [property: JsonPropertyName("amount")] Money Amount,
    [property: JsonPropertyName("reasonCode")] string ReasonCode);

public sealed record Refund(
    [property: JsonPropertyName("id")] Guid Id,
    [property: JsonPropertyName("paymentId")] Guid PaymentId,
    [property: JsonPropertyName("amount")] Money Amount,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("version")] long Version);

public sealed record DailyEarnings(
    [property: JsonPropertyName("day")] string Day,
    [property: JsonPropertyName("amount")] Money Amount,
    [property: JsonPropertyName("trips")] int Trips,
    [property: JsonPropertyName("onlineMinutes")] int OnlineMinutes);

public sealed record Earnings(
    [property: JsonPropertyName("gross")] Money Gross,
    [property: JsonPropertyName("commission")] Money Commission,
    [property: JsonPropertyName("net")] Money Net,
    [property: JsonPropertyName("trips")] int Trips,
    [property: JsonPropertyName("onlineMinutes")] int OnlineMinutes,
    [property: JsonPropertyName("daily")] IReadOnlyList<DailyEarnings> Daily,
    [property: JsonPropertyName("from")] DateTimeOffset From,
    [property: JsonPropertyName("to")] DateTimeOffset To,
    [property: JsonPropertyName("netChangeBasisPoints")] int? NetChangeBasisPoints = null,
    [property: JsonPropertyName("tripsChangeBasisPoints")] int? TripsChangeBasisPoints = null);

public sealed record CaptainPerformance(
    [property: JsonPropertyName("rating")] double Rating,
    [property: JsonPropertyName("acceptanceBasisPoints")] int AcceptanceBasisPoints,
    [property: JsonPropertyName("cancellationBasisPoints")] int CancellationBasisPoints,
    [property: JsonPropertyName("completionBasisPoints")] int CompletionBasisPoints,
    [property: JsonPropertyName("daily")] IReadOnlyList<Metric> Daily,
    [property: JsonPropertyName("from")] DateTimeOffset From,
    [property: JsonPropertyName("to")] DateTimeOffset To,
    [property: JsonPropertyName("acceptanceChangeBasisPoints")] int? AcceptanceChangeBasisPoints = null,
    [property: JsonPropertyName("cancellationChangeBasisPoints")] int? CancellationChangeBasisPoints = null);

public sealed record ReceivedRating(
    [property: JsonPropertyName("id")] Guid Id,
    [property: JsonPropertyName("tripId")] Guid TripId,
    [property: JsonPropertyName("score")] int Score,
    [property: JsonPropertyName("createdAt")] DateTimeOffset CreatedAt,
    [property: JsonPropertyName("comment")] string? Comment = null);

public sealed record WithdrawalRequest(
    [property: JsonPropertyName("amount")] Money Amount,
    [property: JsonPropertyName("payoutMethodId")] Guid PayoutMethodId);

public sealed record Withdrawal(
    [property: JsonPropertyName("id")] Guid Id,
    [property: JsonPropertyName("amount")] Money Amount,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("version")] long Version,
    [property: JsonPropertyName("reasonCode")] string? ReasonCode = null);

public sealed record Settlement(
    [property: JsonPropertyName("id")] Guid Id,
    [property: JsonPropertyName("captainId")] Guid CaptainId,
    [property: JsonPropertyName("gross")] Money Gross,
    [property: JsonPropertyName("commission")] Money Commission,
    [property: JsonPropertyName("net")] Money Net,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("version")] long Version);

public sealed record Expense(
    [property: JsonPropertyName("id")] Guid Id,
    [property: JsonPropertyName("amount")] Money Amount,
    [property: JsonPropertyName("category")] string Category,
    [property: JsonPropertyName("incurredAt")] DateTimeOffset IncurredAt,
    [property: JsonPropertyName("notes")] string? Notes = null);

public sealed record PromotionInput(
    [property: JsonPropertyName("code")] string Code,
    [property: JsonPropertyName("title")] string Title,
    [property: JsonPropertyName("validFrom")] DateTimeOffset ValidFrom,
    [property: JsonPropertyName("validTo")] DateTimeOffset ValidTo,
    [property: JsonPropertyName("enabled")] bool Enabled,
    [property: JsonPropertyName("discountBasisPoints")] int? DiscountBasisPoints = null,
    [property: JsonPropertyName("discountAmount")] Money? DiscountAmount = null);

public sealed record Promotion(
    [property: JsonPropertyName("id")] Guid Id,
    [property: JsonPropertyName("code")] string Code,
    [property: JsonPropertyName("title")] string Title,
    [property: JsonPropertyName("validFrom")] DateTimeOffset ValidFrom,
    [property: JsonPropertyName("validTo")] DateTimeOffset ValidTo,
    [property: JsonPropertyName("enabled")] bool Enabled,
    [property: JsonPropertyName("version")] long Version,
    [property: JsonPropertyName("discountBasisPoints")] int? DiscountBasisPoints = null,
    [property: JsonPropertyName("discountAmount")] Money? DiscountAmount = null);

public sealed record CouponCheck(
    [property: JsonPropertyName("code")] string Code,
    [property: JsonPropertyName("quoteId")] Guid? QuoteId = null);

public sealed record CouponResult(
    [property: JsonPropertyName("eligible")] bool Eligible,
    [property: JsonPropertyName("discount")] Money? Discount = null,
    [property: JsonPropertyName("reasonCode")] string? ReasonCode = null);

public sealed record Referral(
    [property: JsonPropertyName("code")] string Code,
    [property: JsonPropertyName("shareUrl")] string ShareUrl);

public sealed record Incentive(
    [property: JsonPropertyName("id")] Guid Id,
    [property: JsonPropertyName("title")] string Title,
    [property: JsonPropertyName("reward")] Money Reward,
    [property: JsonPropertyName("progress")] int Progress,
    [property: JsonPropertyName("target")] int Target,
    [property: JsonPropertyName("expiresAt")] DateTimeOffset ExpiresAt);

public sealed record Notice(
    [property: JsonPropertyName("id")] Guid Id,
    [property: JsonPropertyName("title")] string Title,
    [property: JsonPropertyName("body")] string Body,
    [property: JsonPropertyName("kind")] string Kind,
    [property: JsonPropertyName("createdAt")] DateTimeOffset CreatedAt,
    [property: JsonPropertyName("readAt")] DateTimeOffset? ReadAt = null);

public sealed record NoticeInput(
    [property: JsonPropertyName("title")] string Title,
    [property: JsonPropertyName("body")] string Body,
    [property: JsonPropertyName("audience")] string Audience);

public sealed record TicketInput(
    [property: JsonPropertyName("subject")] string Subject,
    [property: JsonPropertyName("category")] string Category,
    [property: JsonPropertyName("message")] string Message,
    [property: JsonPropertyName("tripId")] Guid? TripId = null);

public sealed record TicketMessage(
    [property: JsonPropertyName("id")] Guid Id,
    [property: JsonPropertyName("senderId")] Guid SenderId,
    [property: JsonPropertyName("body")] string Body,
    [property: JsonPropertyName("createdAt")] DateTimeOffset CreatedAt);

public sealed record MessageInput(
    [property: JsonPropertyName("body")] string Body);

public sealed record Ticket(
    [property: JsonPropertyName("id")] Guid Id,
    [property: JsonPropertyName("subject")] string Subject,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("category")] string Category,
    [property: JsonPropertyName("messages")] IReadOnlyList<TicketMessage> Messages,
    [property: JsonPropertyName("version")] long Version);

public sealed record Staff(
    [property: JsonPropertyName("id")] Guid Id,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("username")] string Username,
    [property: JsonPropertyName("permissions")] IReadOnlyList<string> Permissions,
    [property: JsonPropertyName("active")] bool Active,
    [property: JsonPropertyName("version")] long Version);

public sealed record StaffInput(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("username")] string Username,
    [property: JsonPropertyName("permissions")] IReadOnlyList<string> Permissions);

public sealed record Approval(
    [property: JsonPropertyName("id")] Guid Id,
    [property: JsonPropertyName("actionType")] string ActionType,
    [property: JsonPropertyName("resourceId")] Guid ResourceId,
    [property: JsonPropertyName("requesterId")] Guid RequesterId,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("version")] long Version);

public sealed record Decision(
    [property: JsonPropertyName("decision")] string DecisionValue,
    [property: JsonPropertyName("reasonCode")] string? ReasonCode = null);

public sealed record Metric(
    [property: JsonPropertyName("key")] string Key,
    [property: JsonPropertyName("value")] double Value,
    [property: JsonPropertyName("unit")] string Unit);

public sealed record Dashboard(
    [property: JsonPropertyName("metrics")] IReadOnlyList<Metric> Metrics,
    [property: JsonPropertyName("generatedAt")] DateTimeOffset GeneratedAt);

public sealed record ReportRequest(
    [property: JsonPropertyName("kind")] string Kind,
    [property: JsonPropertyName("from")] DateTimeOffset From,
    [property: JsonPropertyName("to")] DateTimeOffset To,
    [property: JsonPropertyName("zoneId")] Guid? ZoneId = null,
    [property: JsonPropertyName("status")] string? Status = null);

public sealed record ReportRow(
    [property: JsonPropertyName("id")] Guid Id,
    [property: JsonPropertyName("label")] string Label,
    [property: JsonPropertyName("metrics")] IReadOnlyList<Metric> Metrics);

public sealed record ExportJob(
    [property: JsonPropertyName("id")] Guid Id,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("downloadUrl")] string? DownloadUrl = null,
    [property: JsonPropertyName("expiresAt")] DateTimeOffset? ExpiresAt = null);

public sealed record Setting(
    [property: JsonPropertyName("key")] string Key,
    [property: JsonPropertyName("value")] string Value,
    [property: JsonPropertyName("version")] long Version);

public sealed record SettingInput(
    [property: JsonPropertyName("value")] string Value);

public sealed record AuditEvent(
    [property: JsonPropertyName("id")] Guid Id,
    [property: JsonPropertyName("actorId")] Guid ActorId,
    [property: JsonPropertyName("action")] string Action,
    [property: JsonPropertyName("resourceType")] string ResourceType,
    [property: JsonPropertyName("occurredAt")] DateTimeOffset OccurredAt,
    [property: JsonPropertyName("correlationId")] string CorrelationId,
    [property: JsonPropertyName("resourceId")] Guid? ResourceId = null);

public sealed record SystemStatus(
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("checkedAt")] DateTimeOffset CheckedAt);

public sealed record ZoneDemand(
    [property: JsonPropertyName("zoneId")] Guid ZoneId,
    [property: JsonPropertyName("zoneName")] string ZoneName,
    [property: JsonPropertyName("demand")] string Demand,
    [property: JsonPropertyName("availableCaptains")] int AvailableCaptains,
    [property: JsonPropertyName("pendingTrips")] int PendingTrips);

public sealed record FleetSnapshot(
    [property: JsonPropertyName("available")] int Available,
    [property: JsonPropertyName("busy")] int Busy,
    [property: JsonPropertyName("offline")] int Offline,
    [property: JsonPropertyName("zones")] IReadOnlyList<ZoneDemand> Zones,
    [property: JsonPropertyName("observedAt")] DateTimeOffset ObservedAt);

public sealed record FraudReview(
    [property: JsonPropertyName("id")] Guid Id,
    [property: JsonPropertyName("reference")] string Reference,
    [property: JsonPropertyName("alertType")] string AlertType,
    [property: JsonPropertyName("paymentId")] Guid PaymentId,
    [property: JsonPropertyName("amount")] Money Amount,
    [property: JsonPropertyName("accountReference")] string AccountReference,
    [property: JsonPropertyName("evidenceSummary")] string EvidenceSummary,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("version")] long Version);

public sealed record Reconciliation(
    [property: JsonPropertyName("id")] Guid Id,
    [property: JsonPropertyName("providerName")] string ProviderName,
    [property: JsonPropertyName("internalReference")] string InternalReference,
    [property: JsonPropertyName("providerReference")] string ProviderReference,
    [property: JsonPropertyName("internalAmount")] Money InternalAmount,
    [property: JsonPropertyName("providerAmount")] Money ProviderAmount,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("version")] long Version);

public sealed record PaymentProviderStatus(
    [property: JsonPropertyName("id")] Guid Id,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("mode")] string Mode,
    [property: JsonPropertyName("successBasisPoints")] int SuccessBasisPoints,
    [property: JsonPropertyName("version")] long Version,
    [property: JsonPropertyName("lastReconciledAt")] DateTimeOffset? LastReconciledAt = null);

public sealed record ContactSession(
    [property: JsonPropertyName("contactUri")] string ContactUri,
    [property: JsonPropertyName("expiresAt")] DateTimeOffset ExpiresAt);

public sealed record LiveEvent(
    [property: JsonPropertyName("eventId")] Guid EventId,
    [property: JsonPropertyName("sequence")] long Sequence,
    [property: JsonPropertyName("occurredAt")] DateTimeOffset OccurredAt,
    [property: JsonPropertyName("type")] string Type,
    [property: JsonPropertyName("resourceId")] Guid ResourceId,
    [property: JsonPropertyName("version")] long Version);

public sealed record TripStartCode(
    [property: JsonPropertyName("code")] string Code,
    [property: JsonPropertyName("expiresAt")] DateTimeOffset ExpiresAt);

public sealed record FareOptions(
    [property: JsonPropertyName("quotes")] IReadOnlyList<FareQuote> Quotes);

public sealed record CaptainLocation(
    [property: JsonPropertyName("captainId")] Guid CaptainId,
    [property: JsonPropertyName("location")] LocationUpdate Location,
    [property: JsonPropertyName("availability")] string Availability);

public sealed record Health(
    [property: JsonPropertyName("status")] string Status);

public sealed record StaffPage(
    [property: JsonPropertyName("items")] IReadOnlyList<Staff> Items,
    [property: JsonPropertyName("nextCursor")] string? NextCursor = null);

public sealed record ApprovalPage(
    [property: JsonPropertyName("items")] IReadOnlyList<Approval> Items,
    [property: JsonPropertyName("nextCursor")] string? NextCursor = null);

public sealed record ProfilePage(
    [property: JsonPropertyName("items")] IReadOnlyList<Profile> Items,
    [property: JsonPropertyName("nextCursor")] string? NextCursor = null);

public sealed record SavedPlacePage(
    [property: JsonPropertyName("items")] IReadOnlyList<SavedPlace> Items,
    [property: JsonPropertyName("nextCursor")] string? NextCursor = null);

public sealed record AddressPage(
    [property: JsonPropertyName("items")] IReadOnlyList<Address> Items,
    [property: JsonPropertyName("nextCursor")] string? NextCursor = null);

public sealed record DocumentPage(
    [property: JsonPropertyName("items")] IReadOnlyList<Document> Items,
    [property: JsonPropertyName("nextCursor")] string? NextCursor = null);

public sealed record CaptainPage(
    [property: JsonPropertyName("items")] IReadOnlyList<Captain> Items,
    [property: JsonPropertyName("nextCursor")] string? NextCursor = null);

public sealed record VehiclePage(
    [property: JsonPropertyName("items")] IReadOnlyList<Vehicle> Items,
    [property: JsonPropertyName("nextCursor")] string? NextCursor = null);

public sealed record VehicleCategoryPage(
    [property: JsonPropertyName("items")] IReadOnlyList<VehicleCategory> Items,
    [property: JsonPropertyName("nextCursor")] string? NextCursor = null);

public sealed record ZonePage(
    [property: JsonPropertyName("items")] IReadOnlyList<Zone> Items,
    [property: JsonPropertyName("nextCursor")] string? NextCursor = null);

public sealed record PricingRulePage(
    [property: JsonPropertyName("items")] IReadOnlyList<PricingRule> Items,
    [property: JsonPropertyName("nextCursor")] string? NextCursor = null);

public sealed record TripOfferPage(
    [property: JsonPropertyName("items")] IReadOnlyList<TripOffer> Items,
    [property: JsonPropertyName("nextCursor")] string? NextCursor = null);

public sealed record DispatchRulePage(
    [property: JsonPropertyName("items")] IReadOnlyList<DispatchRule> Items,
    [property: JsonPropertyName("nextCursor")] string? NextCursor = null);

public sealed record TripPage(
    [property: JsonPropertyName("items")] IReadOnlyList<Trip> Items,
    [property: JsonPropertyName("nextCursor")] string? NextCursor = null);

public sealed record IncidentPage(
    [property: JsonPropertyName("items")] IReadOnlyList<Incident> Items,
    [property: JsonPropertyName("nextCursor")] string? NextCursor = null);

public sealed record LedgerEntryPage(
    [property: JsonPropertyName("items")] IReadOnlyList<LedgerEntry> Items,
    [property: JsonPropertyName("nextCursor")] string? NextCursor = null);

public sealed record PaymentMethodPage(
    [property: JsonPropertyName("items")] IReadOnlyList<PaymentMethod> Items,
    [property: JsonPropertyName("nextCursor")] string? NextCursor = null);

public sealed record PaymentIntentPage(
    [property: JsonPropertyName("items")] IReadOnlyList<PaymentIntent> Items,
    [property: JsonPropertyName("nextCursor")] string? NextCursor = null);

public sealed record RefundPage(
    [property: JsonPropertyName("items")] IReadOnlyList<Refund> Items,
    [property: JsonPropertyName("nextCursor")] string? NextCursor = null);

public sealed record WithdrawalPage(
    [property: JsonPropertyName("items")] IReadOnlyList<Withdrawal> Items,
    [property: JsonPropertyName("nextCursor")] string? NextCursor = null);

public sealed record SettlementPage(
    [property: JsonPropertyName("items")] IReadOnlyList<Settlement> Items,
    [property: JsonPropertyName("nextCursor")] string? NextCursor = null);

public sealed record ExpensePage(
    [property: JsonPropertyName("items")] IReadOnlyList<Expense> Items,
    [property: JsonPropertyName("nextCursor")] string? NextCursor = null);

public sealed record PromotionPage(
    [property: JsonPropertyName("items")] IReadOnlyList<Promotion> Items,
    [property: JsonPropertyName("nextCursor")] string? NextCursor = null);

public sealed record IncentivePage(
    [property: JsonPropertyName("items")] IReadOnlyList<Incentive> Items,
    [property: JsonPropertyName("nextCursor")] string? NextCursor = null);

public sealed record NoticePage(
    [property: JsonPropertyName("items")] IReadOnlyList<Notice> Items,
    [property: JsonPropertyName("nextCursor")] string? NextCursor = null);

public sealed record TicketPage(
    [property: JsonPropertyName("items")] IReadOnlyList<Ticket> Items,
    [property: JsonPropertyName("nextCursor")] string? NextCursor = null);

public sealed record ReportRowPage(
    [property: JsonPropertyName("items")] IReadOnlyList<ReportRow> Items,
    [property: JsonPropertyName("nextCursor")] string? NextCursor = null);

public sealed record LiveEventPage(
    [property: JsonPropertyName("items")] IReadOnlyList<LiveEvent> Items,
    [property: JsonPropertyName("nextCursor")] string? NextCursor = null);

public sealed record SettingPage(
    [property: JsonPropertyName("items")] IReadOnlyList<Setting> Items,
    [property: JsonPropertyName("nextCursor")] string? NextCursor = null);

public sealed record AuditEventPage(
    [property: JsonPropertyName("items")] IReadOnlyList<AuditEvent> Items,
    [property: JsonPropertyName("nextCursor")] string? NextCursor = null);

public sealed record CaptainLocationPage(
    [property: JsonPropertyName("items")] IReadOnlyList<CaptainLocation> Items,
    [property: JsonPropertyName("nextCursor")] string? NextCursor = null);

public sealed record ReceivedRatingPage(
    [property: JsonPropertyName("items")] IReadOnlyList<ReceivedRating> Items,
    [property: JsonPropertyName("nextCursor")] string? NextCursor = null);

public sealed record ReconciliationPage(
    [property: JsonPropertyName("items")] IReadOnlyList<Reconciliation> Items,
    [property: JsonPropertyName("nextCursor")] string? NextCursor = null);

public sealed record PaymentProviderStatusPage(
    [property: JsonPropertyName("items")] IReadOnlyList<PaymentProviderStatus> Items,
    [property: JsonPropertyName("nextCursor")] string? NextCursor = null);

