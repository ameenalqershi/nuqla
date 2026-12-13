// Generated from docs/contracts/openapi.v1.json. Do not hand-edit.
import 'dart:convert';
import 'package:http/http.dart' as http;
import 'models.dart';
import 'wire_validator.dart';

final class ApiException implements Exception {
  const ApiException(this.statusCode, this.problem);
  final int statusCode;
  final Problem? problem;
  @override String toString() => 'NUQLA API error $statusCode (${problem?.code ?? "unknown"})';
}

final class NuqlaClient {
  NuqlaClient({required this.baseUri, required http.Client transport, this.accessToken}) : _transport = transport;
  final Uri baseUri;
  final http.Client _transport;
  final Future<String?> Function()? accessToken;
  Future<Map<String, dynamic>?> _send(String method, String path, {Map<String, String>? query, Map<String, String>? headers, Map<String, dynamic>? body, required bool authenticated}) async {
    final uri = baseUri.resolve(path).replace(queryParameters: query == null || query.isEmpty ? null : query);
    final token = authenticated ? await accessToken?.call() : null;
    if (authenticated && (token == null || token.isEmpty)) { throw StateError('Authentication required'); }
    final request = http.Request(method, uri)..headers.addAll({'Accept':'application/json, application/problem+json', if (body != null) 'Content-Type':'application/json', if (token != null) 'Authorization':'Bearer $token', ...?headers});
    if (body != null) request.body = jsonEncode(body);
    final response = await http.Response.fromStream(await _transport.send(request));
    if (response.statusCode < 200 || response.statusCode >= 300) {
      Problem? problem;
      try { problem = Problem.fromJson(jsonDecode(response.body) as Map<String, dynamic>); } catch (_) { /* non-contract error response */ }
      throw ApiException(response.statusCode, problem);
    }
    if (response.body.isEmpty) return null;
    return jsonDecode(response.body) as Map<String, dynamic>;
  }
  Future<OtpChallenge> requestOtp({required OtpRequest body}) async {
    final result = await _send('POST', '/api/v1/auth/otp', authenticated: false, body: body.toJson());
    return OtpChallenge.fromJson(result!);
  }
  Future<Session> verifyOtp({required OtpVerify body}) async {
    final result = await _send('POST', '/api/v1/auth/otp/verify', authenticated: false, body: body.toJson());
    return Session.fromJson(result!);
  }
  Future<Session> adminLogin({required AdminLogin body}) async {
    final result = await _send('POST', '/api/v1/auth/admin', authenticated: false, body: body.toJson());
    return Session.fromJson(result!);
  }
  Future<Session> refreshSession({required RefreshRequest body}) async {
    final result = await _send('POST', '/api/v1/auth/refresh', authenticated: false, body: body.toJson());
    return Session.fromJson(result!);
  }
  Future<void> logout() async {
    await _send('POST', '/api/v1/auth/logout', authenticated: true);
  }
  Future<StaffPage> listStaff({String? cursor, int? limit}) async {
    if (cursor != null) WireValidator.requireParameter({"type":"string"}, cursor, "cursor");
    if (limit != null) WireValidator.requireParameter({"type":"integer","minimum":1,"maximum":100,"default":25}, limit, "limit");
    final result = await _send('GET', '/api/v1/staff', authenticated: true, query: {if (cursor != null) "cursor": cursor.toString(), if (limit != null) "limit": limit.toString()});
    return StaffPage.fromJson(result!);
  }
  Future<Staff> createStaff({required StaffInput body, required String idempotencyKey}) async {
    WireValidator.requireParameter({"type":"string","minLength":16,"maxLength":128}, idempotencyKey, "Idempotency-Key");
    final result = await _send('POST', '/api/v1/staff', authenticated: true, body: body.toJson(), headers: {"Idempotency-Key": idempotencyKey});
    return Staff.fromJson(result!);
  }
  Future<Staff> updateStaff({required StaffInput body, required String id, required String ifMatch}) async {
    WireValidator.requireParameter({"type":"string","format":"uuid"}, id, "id");
    WireValidator.requireParameter({"type":"string","minLength":1,"maxLength":128}, ifMatch, "If-Match");
    final result = await _send('PUT', '/api/v1/staff/${Uri.encodeComponent(id)}', authenticated: true, body: body.toJson(), headers: {"If-Match": ifMatch});
    return Staff.fromJson(result!);
  }
  Future<ApprovalPage> listApprovals({String? cursor, int? limit}) async {
    if (cursor != null) WireValidator.requireParameter({"type":"string"}, cursor, "cursor");
    if (limit != null) WireValidator.requireParameter({"type":"integer","minimum":1,"maximum":100,"default":25}, limit, "limit");
    final result = await _send('GET', '/api/v1/approvals', authenticated: true, query: {if (cursor != null) "cursor": cursor.toString(), if (limit != null) "limit": limit.toString()});
    return ApprovalPage.fromJson(result!);
  }
  Future<Approval> decideApproval({required Decision body, required String id, required String idempotencyKey, required String ifMatch}) async {
    WireValidator.requireParameter({"type":"string","format":"uuid"}, id, "id");
    WireValidator.requireParameter({"type":"string","minLength":16,"maxLength":128}, idempotencyKey, "Idempotency-Key");
    WireValidator.requireParameter({"type":"string","minLength":1,"maxLength":128}, ifMatch, "If-Match");
    final result = await _send('POST', '/api/v1/approvals/${Uri.encodeComponent(id)}/decision', authenticated: true, body: body.toJson(), headers: {"Idempotency-Key": idempotencyKey, "If-Match": ifMatch});
    return Approval.fromJson(result!);
  }
  Future<Profile> getProfile() async {
    final result = await _send('GET', '/api/v1/me', authenticated: true);
    return Profile.fromJson(result!);
  }
  Future<Profile> updateProfile({required UpdateProfile body, required String ifMatch}) async {
    WireValidator.requireParameter({"type":"string","minLength":1,"maxLength":128}, ifMatch, "If-Match");
    final result = await _send('PUT', '/api/v1/me', authenticated: true, body: body.toJson(), headers: {"If-Match": ifMatch});
    return Profile.fromJson(result!);
  }
  Future<Preferences> getPreferences() async {
    final result = await _send('GET', '/api/v1/me/preferences', authenticated: true);
    return Preferences.fromJson(result!);
  }
  Future<Preferences> updatePreferences({required Preferences body}) async {
    final result = await _send('PUT', '/api/v1/me/preferences', authenticated: true, body: body.toJson());
    return Preferences.fromJson(result!);
  }
  Future<DeletionReceipt> requestDeletion({required Reason body, required String idempotencyKey}) async {
    WireValidator.requireParameter({"type":"string","minLength":16,"maxLength":128}, idempotencyKey, "Idempotency-Key");
    final result = await _send('POST', '/api/v1/me/deletion', authenticated: true, body: body.toJson(), headers: {"Idempotency-Key": idempotencyKey});
    return DeletionReceipt.fromJson(result!);
  }
  Future<ProfilePage> listRiders({String? cursor, int? limit}) async {
    if (cursor != null) WireValidator.requireParameter({"type":"string"}, cursor, "cursor");
    if (limit != null) WireValidator.requireParameter({"type":"integer","minimum":1,"maximum":100,"default":25}, limit, "limit");
    final result = await _send('GET', '/api/v1/riders', authenticated: true, query: {if (cursor != null) "cursor": cursor.toString(), if (limit != null) "limit": limit.toString()});
    return ProfilePage.fromJson(result!);
  }
  Future<Profile> getRider({required String id}) async {
    WireValidator.requireParameter({"type":"string","format":"uuid"}, id, "id");
    final result = await _send('GET', '/api/v1/riders/${Uri.encodeComponent(id)}', authenticated: true);
    return Profile.fromJson(result!);
  }
  Future<Profile> suspendRider({required Reason body, required String id, required String idempotencyKey, required String ifMatch}) async {
    WireValidator.requireParameter({"type":"string","format":"uuid"}, id, "id");
    WireValidator.requireParameter({"type":"string","minLength":16,"maxLength":128}, idempotencyKey, "Idempotency-Key");
    WireValidator.requireParameter({"type":"string","minLength":1,"maxLength":128}, ifMatch, "If-Match");
    final result = await _send('POST', '/api/v1/riders/${Uri.encodeComponent(id)}/suspend', authenticated: true, body: body.toJson(), headers: {"Idempotency-Key": idempotencyKey, "If-Match": ifMatch});
    return Profile.fromJson(result!);
  }
  Future<SavedPlacePage> listPlaces({String? cursor, int? limit}) async {
    if (cursor != null) WireValidator.requireParameter({"type":"string"}, cursor, "cursor");
    if (limit != null) WireValidator.requireParameter({"type":"integer","minimum":1,"maximum":100,"default":25}, limit, "limit");
    final result = await _send('GET', '/api/v1/me/places', authenticated: true, query: {if (cursor != null) "cursor": cursor.toString(), if (limit != null) "limit": limit.toString()});
    return SavedPlacePage.fromJson(result!);
  }
  Future<SavedPlace> savePlace({required SavePlace body, required String idempotencyKey}) async {
    WireValidator.requireParameter({"type":"string","minLength":16,"maxLength":128}, idempotencyKey, "Idempotency-Key");
    final result = await _send('POST', '/api/v1/me/places', authenticated: true, body: body.toJson(), headers: {"Idempotency-Key": idempotencyKey});
    return SavedPlace.fromJson(result!);
  }
  Future<SavedPlace> updatePlace({required SavePlace body, required String id, required String ifMatch}) async {
    WireValidator.requireParameter({"type":"string","format":"uuid"}, id, "id");
    WireValidator.requireParameter({"type":"string","minLength":1,"maxLength":128}, ifMatch, "If-Match");
    final result = await _send('PUT', '/api/v1/me/places/${Uri.encodeComponent(id)}', authenticated: true, body: body.toJson(), headers: {"If-Match": ifMatch});
    return SavedPlace.fromJson(result!);
  }
  Future<void> deletePlace({required String id, required String ifMatch}) async {
    WireValidator.requireParameter({"type":"string","format":"uuid"}, id, "id");
    WireValidator.requireParameter({"type":"string","minLength":1,"maxLength":128}, ifMatch, "If-Match");
    await _send('DELETE', '/api/v1/me/places/${Uri.encodeComponent(id)}', authenticated: true, headers: {"If-Match": ifMatch});
  }
  Future<AddressPage> searchLocations({required PlaceQuery body, String? cursor, int? limit}) async {
    if (cursor != null) WireValidator.requireParameter({"type":"string"}, cursor, "cursor");
    if (limit != null) WireValidator.requireParameter({"type":"integer","minimum":1,"maximum":100,"default":25}, limit, "limit");
    final result = await _send('POST', '/api/v1/locations/search', authenticated: true, body: body.toJson(), query: {if (cursor != null) "cursor": cursor.toString(), if (limit != null) "limit": limit.toString()});
    return AddressPage.fromJson(result!);
  }
  Future<Address> reverseGeocode({required GeoPoint body}) async {
    final result = await _send('POST', '/api/v1/locations/reverse', authenticated: true, body: body.toJson());
    return Address.fromJson(result!);
  }
  Future<Captain> getCaptain() async {
    final result = await _send('GET', '/api/v1/captains/me', authenticated: true);
    return Captain.fromJson(result!);
  }
  Future<UploadTicket> createDocumentUpload({required String idempotencyKey}) async {
    WireValidator.requireParameter({"type":"string","minLength":16,"maxLength":128}, idempotencyKey, "Idempotency-Key");
    final result = await _send('POST', '/api/v1/captains/me/documents/upload', authenticated: true, headers: {"Idempotency-Key": idempotencyKey});
    return UploadTicket.fromJson(result!);
  }
  Future<Document> submitDocument({required DocumentInput body, required String idempotencyKey}) async {
    WireValidator.requireParameter({"type":"string","minLength":16,"maxLength":128}, idempotencyKey, "Idempotency-Key");
    final result = await _send('POST', '/api/v1/captains/me/documents', authenticated: true, body: body.toJson(), headers: {"Idempotency-Key": idempotencyKey});
    return Document.fromJson(result!);
  }
  Future<DocumentPage> listDocuments({String? cursor, int? limit}) async {
    if (cursor != null) WireValidator.requireParameter({"type":"string"}, cursor, "cursor");
    if (limit != null) WireValidator.requireParameter({"type":"integer","minimum":1,"maximum":100,"default":25}, limit, "limit");
    final result = await _send('GET', '/api/v1/captains/me/documents', authenticated: true, query: {if (cursor != null) "cursor": cursor.toString(), if (limit != null) "limit": limit.toString()});
    return DocumentPage.fromJson(result!);
  }
  Future<CaptainPage> listCaptains({String? cursor, int? limit}) async {
    if (cursor != null) WireValidator.requireParameter({"type":"string"}, cursor, "cursor");
    if (limit != null) WireValidator.requireParameter({"type":"integer","minimum":1,"maximum":100,"default":25}, limit, "limit");
    final result = await _send('GET', '/api/v1/captains', authenticated: true, query: {if (cursor != null) "cursor": cursor.toString(), if (limit != null) "limit": limit.toString()});
    return CaptainPage.fromJson(result!);
  }
  Future<Captain> getCaptainById({required String id}) async {
    WireValidator.requireParameter({"type":"string","format":"uuid"}, id, "id");
    final result = await _send('GET', '/api/v1/captains/${Uri.encodeComponent(id)}', authenticated: true);
    return Captain.fromJson(result!);
  }
  Future<Document> reviewDocument({required Decision body, required String id, required String idempotencyKey, required String ifMatch}) async {
    WireValidator.requireParameter({"type":"string","format":"uuid"}, id, "id");
    WireValidator.requireParameter({"type":"string","minLength":16,"maxLength":128}, idempotencyKey, "Idempotency-Key");
    WireValidator.requireParameter({"type":"string","minLength":1,"maxLength":128}, ifMatch, "If-Match");
    final result = await _send('POST', '/api/v1/documents/${Uri.encodeComponent(id)}/decision', authenticated: true, body: body.toJson(), headers: {"Idempotency-Key": idempotencyKey, "If-Match": ifMatch});
    return Document.fromJson(result!);
  }
  Future<Captain> reviewCaptain({required Decision body, required String id, required String idempotencyKey, required String ifMatch}) async {
    WireValidator.requireParameter({"type":"string","format":"uuid"}, id, "id");
    WireValidator.requireParameter({"type":"string","minLength":16,"maxLength":128}, idempotencyKey, "Idempotency-Key");
    WireValidator.requireParameter({"type":"string","minLength":1,"maxLength":128}, ifMatch, "If-Match");
    final result = await _send('POST', '/api/v1/captains/${Uri.encodeComponent(id)}/decision', authenticated: true, body: body.toJson(), headers: {"Idempotency-Key": idempotencyKey, "If-Match": ifMatch});
    return Captain.fromJson(result!);
  }
  Future<Vehicle> updateVehicle({required VehicleInput body, required String ifMatch}) async {
    WireValidator.requireParameter({"type":"string","minLength":1,"maxLength":128}, ifMatch, "If-Match");
    final result = await _send('PUT', '/api/v1/captains/me/vehicle', authenticated: true, body: body.toJson(), headers: {"If-Match": ifMatch});
    return Vehicle.fromJson(result!);
  }
  Future<Captain> setAvailability({required Availability body, required String ifMatch}) async {
    WireValidator.requireParameter({"type":"string","minLength":1,"maxLength":128}, ifMatch, "If-Match");
    final result = await _send('PUT', '/api/v1/captains/me/availability', authenticated: true, body: body.toJson(), headers: {"If-Match": ifMatch});
    return Captain.fromJson(result!);
  }
  Future<VehiclePage> listVehicles({String? cursor, int? limit}) async {
    if (cursor != null) WireValidator.requireParameter({"type":"string"}, cursor, "cursor");
    if (limit != null) WireValidator.requireParameter({"type":"integer","minimum":1,"maximum":100,"default":25}, limit, "limit");
    final result = await _send('GET', '/api/v1/vehicles', authenticated: true, query: {if (cursor != null) "cursor": cursor.toString(), if (limit != null) "limit": limit.toString()});
    return VehiclePage.fromJson(result!);
  }
  Future<Vehicle> reviewVehicle({required Decision body, required String id, required String idempotencyKey, required String ifMatch}) async {
    WireValidator.requireParameter({"type":"string","format":"uuid"}, id, "id");
    WireValidator.requireParameter({"type":"string","minLength":16,"maxLength":128}, idempotencyKey, "Idempotency-Key");
    WireValidator.requireParameter({"type":"string","minLength":1,"maxLength":128}, ifMatch, "If-Match");
    final result = await _send('POST', '/api/v1/vehicles/${Uri.encodeComponent(id)}/decision', authenticated: true, body: body.toJson(), headers: {"Idempotency-Key": idempotencyKey, "If-Match": ifMatch});
    return Vehicle.fromJson(result!);
  }
  Future<VehicleCategoryPage> listCategories({String? cursor, int? limit}) async {
    if (cursor != null) WireValidator.requireParameter({"type":"string"}, cursor, "cursor");
    if (limit != null) WireValidator.requireParameter({"type":"integer","minimum":1,"maximum":100,"default":25}, limit, "limit");
    final result = await _send('GET', '/api/v1/vehicle-categories', authenticated: true, query: {if (cursor != null) "cursor": cursor.toString(), if (limit != null) "limit": limit.toString()});
    return VehicleCategoryPage.fromJson(result!);
  }
  Future<VehicleCategory> updateCategory({required VehicleCategory body, required String id, required String ifMatch}) async {
    WireValidator.requireParameter({"type":"string","format":"uuid"}, id, "id");
    WireValidator.requireParameter({"type":"string","minLength":1,"maxLength":128}, ifMatch, "If-Match");
    final result = await _send('PUT', '/api/v1/vehicle-categories/${Uri.encodeComponent(id)}', authenticated: true, body: body.toJson(), headers: {"If-Match": ifMatch});
    return VehicleCategory.fromJson(result!);
  }
  Future<void> updateLocation({required LocationUpdate body}) async {
    await _send('POST', '/api/v1/captains/me/location', authenticated: true, body: body.toJson());
  }
  Future<LocationUpdate> getTripLocation({required String id}) async {
    WireValidator.requireParameter({"type":"string","format":"uuid"}, id, "id");
    final result = await _send('GET', '/api/v1/trips/${Uri.encodeComponent(id)}/location', authenticated: true);
    return LocationUpdate.fromJson(result!);
  }
  Future<ZonePage> listZones({String? cursor, int? limit}) async {
    if (cursor != null) WireValidator.requireParameter({"type":"string"}, cursor, "cursor");
    if (limit != null) WireValidator.requireParameter({"type":"integer","minimum":1,"maximum":100,"default":25}, limit, "limit");
    final result = await _send('GET', '/api/v1/zones', authenticated: true, query: {if (cursor != null) "cursor": cursor.toString(), if (limit != null) "limit": limit.toString()});
    return ZonePage.fromJson(result!);
  }
  Future<Zone> createZone({required ZoneInput body, required String idempotencyKey}) async {
    WireValidator.requireParameter({"type":"string","minLength":16,"maxLength":128}, idempotencyKey, "Idempotency-Key");
    final result = await _send('POST', '/api/v1/zones', authenticated: true, body: body.toJson(), headers: {"Idempotency-Key": idempotencyKey});
    return Zone.fromJson(result!);
  }
  Future<Zone> updateZone({required ZoneInput body, required String id, required String ifMatch}) async {
    WireValidator.requireParameter({"type":"string","format":"uuid"}, id, "id");
    WireValidator.requireParameter({"type":"string","minLength":1,"maxLength":128}, ifMatch, "If-Match");
    final result = await _send('PUT', '/api/v1/zones/${Uri.encodeComponent(id)}', authenticated: true, body: body.toJson(), headers: {"If-Match": ifMatch});
    return Zone.fromJson(result!);
  }
  Future<FareQuote> quoteFare({required FareRequest body, required String idempotencyKey}) async {
    WireValidator.requireParameter({"type":"string","minLength":16,"maxLength":128}, idempotencyKey, "Idempotency-Key");
    final result = await _send('POST', '/api/v1/fare-quotes', authenticated: true, body: body.toJson(), headers: {"Idempotency-Key": idempotencyKey});
    return FareQuote.fromJson(result!);
  }
  Future<PricingRulePage> listPricing({String? cursor, int? limit}) async {
    if (cursor != null) WireValidator.requireParameter({"type":"string"}, cursor, "cursor");
    if (limit != null) WireValidator.requireParameter({"type":"integer","minimum":1,"maximum":100,"default":25}, limit, "limit");
    final result = await _send('GET', '/api/v1/pricing-rules', authenticated: true, query: {if (cursor != null) "cursor": cursor.toString(), if (limit != null) "limit": limit.toString()});
    return PricingRulePage.fromJson(result!);
  }
  Future<PricingRule> updatePricing({required PricingRule body, required String id, required String ifMatch}) async {
    WireValidator.requireParameter({"type":"string","format":"uuid"}, id, "id");
    WireValidator.requireParameter({"type":"string","minLength":1,"maxLength":128}, ifMatch, "If-Match");
    final result = await _send('PUT', '/api/v1/pricing-rules/${Uri.encodeComponent(id)}', authenticated: true, body: body.toJson(), headers: {"If-Match": ifMatch});
    return PricingRule.fromJson(result!);
  }
  Future<TripOfferPage> listOffers({String? cursor, int? limit}) async {
    if (cursor != null) WireValidator.requireParameter({"type":"string"}, cursor, "cursor");
    if (limit != null) WireValidator.requireParameter({"type":"integer","minimum":1,"maximum":100,"default":25}, limit, "limit");
    final result = await _send('GET', '/api/v1/offers', authenticated: true, query: {if (cursor != null) "cursor": cursor.toString(), if (limit != null) "limit": limit.toString()});
    return TripOfferPage.fromJson(result!);
  }
  Future<Trip> acceptOffer({required String id, required String idempotencyKey, required String ifMatch}) async {
    WireValidator.requireParameter({"type":"string","format":"uuid"}, id, "id");
    WireValidator.requireParameter({"type":"string","minLength":16,"maxLength":128}, idempotencyKey, "Idempotency-Key");
    WireValidator.requireParameter({"type":"string","minLength":1,"maxLength":128}, ifMatch, "If-Match");
    final result = await _send('POST', '/api/v1/offers/${Uri.encodeComponent(id)}/accept', authenticated: true, headers: {"Idempotency-Key": idempotencyKey, "If-Match": ifMatch});
    return Trip.fromJson(result!);
  }
  Future<void> rejectOffer({required Reason body, required String id, required String idempotencyKey, required String ifMatch}) async {
    WireValidator.requireParameter({"type":"string","format":"uuid"}, id, "id");
    WireValidator.requireParameter({"type":"string","minLength":16,"maxLength":128}, idempotencyKey, "Idempotency-Key");
    WireValidator.requireParameter({"type":"string","minLength":1,"maxLength":128}, ifMatch, "If-Match");
    await _send('POST', '/api/v1/offers/${Uri.encodeComponent(id)}/reject', authenticated: true, body: body.toJson(), headers: {"Idempotency-Key": idempotencyKey, "If-Match": ifMatch});
  }
  Future<DispatchRulePage> listDispatchRules({String? cursor, int? limit}) async {
    if (cursor != null) WireValidator.requireParameter({"type":"string"}, cursor, "cursor");
    if (limit != null) WireValidator.requireParameter({"type":"integer","minimum":1,"maximum":100,"default":25}, limit, "limit");
    final result = await _send('GET', '/api/v1/dispatch-rules', authenticated: true, query: {if (cursor != null) "cursor": cursor.toString(), if (limit != null) "limit": limit.toString()});
    return DispatchRulePage.fromJson(result!);
  }
  Future<DispatchRule> updateDispatch({required DispatchRule body, required String id, required String ifMatch}) async {
    WireValidator.requireParameter({"type":"string","format":"uuid"}, id, "id");
    WireValidator.requireParameter({"type":"string","minLength":1,"maxLength":128}, ifMatch, "If-Match");
    final result = await _send('PUT', '/api/v1/dispatch-rules/${Uri.encodeComponent(id)}', authenticated: true, body: body.toJson(), headers: {"If-Match": ifMatch});
    return DispatchRule.fromJson(result!);
  }
  Future<Trip> bookTrip({required BookingRequest body, required String idempotencyKey}) async {
    WireValidator.requireParameter({"type":"string","minLength":16,"maxLength":128}, idempotencyKey, "Idempotency-Key");
    final result = await _send('POST', '/api/v1/trips', authenticated: true, body: body.toJson(), headers: {"Idempotency-Key": idempotencyKey});
    return Trip.fromJson(result!);
  }
  Future<TripPage> listTrips({String? cursor, int? limit, String? status, DateTime? from, DateTime? to}) async {
    if (cursor != null) WireValidator.requireParameter({"type":"string"}, cursor, "cursor");
    if (limit != null) WireValidator.requireParameter({"type":"integer","minimum":1,"maximum":100,"default":25}, limit, "limit");
    if (status != null) WireValidator.requireParameter({"type":"string"}, status, "status");
    if (from != null) WireValidator.requireParameter({"type":"string","format":"date-time"}, from.toUtc().toIso8601String(), "from");
    if (to != null) WireValidator.requireParameter({"type":"string","format":"date-time"}, to.toUtc().toIso8601String(), "to");
    final result = await _send('GET', '/api/v1/trips', authenticated: true, query: {if (cursor != null) "cursor": cursor.toString(), if (limit != null) "limit": limit.toString(), if (status != null) "status": status.toString(), if (from != null) "from": from.toUtc().toIso8601String(), if (to != null) "to": to.toUtc().toIso8601String()});
    return TripPage.fromJson(result!);
  }
  Future<Trip> getTrip({required String id}) async {
    WireValidator.requireParameter({"type":"string","format":"uuid"}, id, "id");
    final result = await _send('GET', '/api/v1/trips/${Uri.encodeComponent(id)}', authenticated: true);
    return Trip.fromJson(result!);
  }
  Future<Trip> transitionTrip({required TripAction body, required String id, required String idempotencyKey, required String ifMatch}) async {
    WireValidator.requireParameter({"type":"string","format":"uuid"}, id, "id");
    WireValidator.requireParameter({"type":"string","minLength":16,"maxLength":128}, idempotencyKey, "Idempotency-Key");
    WireValidator.requireParameter({"type":"string","minLength":1,"maxLength":128}, ifMatch, "If-Match");
    final result = await _send('POST', '/api/v1/trips/${Uri.encodeComponent(id)}/actions', authenticated: true, body: body.toJson(), headers: {"Idempotency-Key": idempotencyKey, "If-Match": ifMatch});
    return Trip.fromJson(result!);
  }
  Future<void> rateTrip({required TripRating body, required String id, required String idempotencyKey}) async {
    WireValidator.requireParameter({"type":"string","format":"uuid"}, id, "id");
    WireValidator.requireParameter({"type":"string","minLength":16,"maxLength":128}, idempotencyKey, "Idempotency-Key");
    await _send('POST', '/api/v1/trips/${Uri.encodeComponent(id)}/rating', authenticated: true, body: body.toJson(), headers: {"Idempotency-Key": idempotencyKey});
  }
  Future<TripReceipt> getReceipt({required String id}) async {
    WireValidator.requireParameter({"type":"string","format":"uuid"}, id, "id");
    final result = await _send('GET', '/api/v1/trips/${Uri.encodeComponent(id)}/receipt', authenticated: true);
    return TripReceipt.fromJson(result!);
  }
  Future<ShareLink> shareTrip({required String id, required String idempotencyKey}) async {
    WireValidator.requireParameter({"type":"string","format":"uuid"}, id, "id");
    WireValidator.requireParameter({"type":"string","minLength":16,"maxLength":128}, idempotencyKey, "Idempotency-Key");
    final result = await _send('POST', '/api/v1/trips/${Uri.encodeComponent(id)}/share', authenticated: true, headers: {"Idempotency-Key": idempotencyKey});
    return ShareLink.fromJson(result!);
  }
  Future<void> revokeShare({required String id}) async {
    WireValidator.requireParameter({"type":"string","format":"uuid"}, id, "id");
    await _send('DELETE', '/api/v1/trips/${Uri.encodeComponent(id)}/share', authenticated: true);
  }
  Future<Incident> createIncident({required IncidentInput body, required String idempotencyKey}) async {
    WireValidator.requireParameter({"type":"string","minLength":16,"maxLength":128}, idempotencyKey, "Idempotency-Key");
    final result = await _send('POST', '/api/v1/incidents', authenticated: true, body: body.toJson(), headers: {"Idempotency-Key": idempotencyKey});
    return Incident.fromJson(result!);
  }
  Future<IncidentPage> listIncidents({String? cursor, int? limit}) async {
    if (cursor != null) WireValidator.requireParameter({"type":"string"}, cursor, "cursor");
    if (limit != null) WireValidator.requireParameter({"type":"integer","minimum":1,"maximum":100,"default":25}, limit, "limit");
    final result = await _send('GET', '/api/v1/incidents', authenticated: true, query: {if (cursor != null) "cursor": cursor.toString(), if (limit != null) "limit": limit.toString()});
    return IncidentPage.fromJson(result!);
  }
  Future<Incident> getIncident({required String id}) async {
    WireValidator.requireParameter({"type":"string","format":"uuid"}, id, "id");
    final result = await _send('GET', '/api/v1/incidents/${Uri.encodeComponent(id)}', authenticated: true);
    return Incident.fromJson(result!);
  }
  Future<Incident> resolveIncident({required Decision body, required String id, required String idempotencyKey, required String ifMatch}) async {
    WireValidator.requireParameter({"type":"string","format":"uuid"}, id, "id");
    WireValidator.requireParameter({"type":"string","minLength":16,"maxLength":128}, idempotencyKey, "Idempotency-Key");
    WireValidator.requireParameter({"type":"string","minLength":1,"maxLength":128}, ifMatch, "If-Match");
    final result = await _send('POST', '/api/v1/incidents/${Uri.encodeComponent(id)}/decision', authenticated: true, body: body.toJson(), headers: {"Idempotency-Key": idempotencyKey, "If-Match": ifMatch});
    return Incident.fromJson(result!);
  }
  Future<Wallet> getWallet() async {
    final result = await _send('GET', '/api/v1/wallet', authenticated: true);
    return Wallet.fromJson(result!);
  }
  Future<LedgerEntryPage> listLedgerEntries({String? cursor, int? limit}) async {
    if (cursor != null) WireValidator.requireParameter({"type":"string"}, cursor, "cursor");
    if (limit != null) WireValidator.requireParameter({"type":"integer","minimum":1,"maximum":100,"default":25}, limit, "limit");
    final result = await _send('GET', '/api/v1/wallet/entries', authenticated: true, query: {if (cursor != null) "cursor": cursor.toString(), if (limit != null) "limit": limit.toString()});
    return LedgerEntryPage.fromJson(result!);
  }
  Future<PaymentIntent> createTopUp({required TopUpRequest body, required String idempotencyKey}) async {
    WireValidator.requireParameter({"type":"string","minLength":16,"maxLength":128}, idempotencyKey, "Idempotency-Key");
    final result = await _send('POST', '/api/v1/wallet/top-ups', authenticated: true, body: body.toJson(), headers: {"Idempotency-Key": idempotencyKey});
    return PaymentIntent.fromJson(result!);
  }
  Future<TransferReceipt> transferFunds({required TransferRequest body, required String idempotencyKey}) async {
    WireValidator.requireParameter({"type":"string","minLength":16,"maxLength":128}, idempotencyKey, "Idempotency-Key");
    final result = await _send('POST', '/api/v1/wallet/transfers', authenticated: true, body: body.toJson(), headers: {"Idempotency-Key": idempotencyKey});
    return TransferReceipt.fromJson(result!);
  }
  Future<PaymentMethodPage> listPaymentMethods({String? cursor, int? limit}) async {
    if (cursor != null) WireValidator.requireParameter({"type":"string"}, cursor, "cursor");
    if (limit != null) WireValidator.requireParameter({"type":"integer","minimum":1,"maximum":100,"default":25}, limit, "limit");
    final result = await _send('GET', '/api/v1/payment-methods', authenticated: true, query: {if (cursor != null) "cursor": cursor.toString(), if (limit != null) "limit": limit.toString()});
    return PaymentMethodPage.fromJson(result!);
  }
  Future<PaymentIntent> createPayment({required PaymentRequest body, required String idempotencyKey}) async {
    WireValidator.requireParameter({"type":"string","minLength":16,"maxLength":128}, idempotencyKey, "Idempotency-Key");
    final result = await _send('POST', '/api/v1/payments', authenticated: true, body: body.toJson(), headers: {"Idempotency-Key": idempotencyKey});
    return PaymentIntent.fromJson(result!);
  }
  Future<PaymentIntentPage> listPayments({String? cursor, int? limit}) async {
    if (cursor != null) WireValidator.requireParameter({"type":"string"}, cursor, "cursor");
    if (limit != null) WireValidator.requireParameter({"type":"integer","minimum":1,"maximum":100,"default":25}, limit, "limit");
    final result = await _send('GET', '/api/v1/payments', authenticated: true, query: {if (cursor != null) "cursor": cursor.toString(), if (limit != null) "limit": limit.toString()});
    return PaymentIntentPage.fromJson(result!);
  }
  Future<PaymentIntent> getPayment({required String id}) async {
    WireValidator.requireParameter({"type":"string","format":"uuid"}, id, "id");
    final result = await _send('GET', '/api/v1/payments/${Uri.encodeComponent(id)}', authenticated: true);
    return PaymentIntent.fromJson(result!);
  }
  Future<PaymentIntent> createTip({required TipRequest body, required String idempotencyKey}) async {
    WireValidator.requireParameter({"type":"string","minLength":16,"maxLength":128}, idempotencyKey, "Idempotency-Key");
    final result = await _send('POST', '/api/v1/tips', authenticated: true, body: body.toJson(), headers: {"Idempotency-Key": idempotencyKey});
    return PaymentIntent.fromJson(result!);
  }
  Future<Refund> createRefund({required RefundRequest body, required String idempotencyKey}) async {
    WireValidator.requireParameter({"type":"string","minLength":16,"maxLength":128}, idempotencyKey, "Idempotency-Key");
    final result = await _send('POST', '/api/v1/refunds', authenticated: true, body: body.toJson(), headers: {"Idempotency-Key": idempotencyKey});
    return Refund.fromJson(result!);
  }
  Future<RefundPage> listRefunds({String? cursor, int? limit}) async {
    if (cursor != null) WireValidator.requireParameter({"type":"string"}, cursor, "cursor");
    if (limit != null) WireValidator.requireParameter({"type":"integer","minimum":1,"maximum":100,"default":25}, limit, "limit");
    final result = await _send('GET', '/api/v1/refunds', authenticated: true, query: {if (cursor != null) "cursor": cursor.toString(), if (limit != null) "limit": limit.toString()});
    return RefundPage.fromJson(result!);
  }
  Future<Refund> decideRefund({required Decision body, required String id, required String idempotencyKey, required String ifMatch}) async {
    WireValidator.requireParameter({"type":"string","format":"uuid"}, id, "id");
    WireValidator.requireParameter({"type":"string","minLength":16,"maxLength":128}, idempotencyKey, "Idempotency-Key");
    WireValidator.requireParameter({"type":"string","minLength":1,"maxLength":128}, ifMatch, "If-Match");
    final result = await _send('POST', '/api/v1/refunds/${Uri.encodeComponent(id)}/decision', authenticated: true, body: body.toJson(), headers: {"Idempotency-Key": idempotencyKey, "If-Match": ifMatch});
    return Refund.fromJson(result!);
  }
  Future<Earnings> getEarnings({DateTime? from, DateTime? to}) async {
    if (from != null) WireValidator.requireParameter({"type":"string","format":"date-time"}, from.toUtc().toIso8601String(), "from");
    if (to != null) WireValidator.requireParameter({"type":"string","format":"date-time"}, to.toUtc().toIso8601String(), "to");
    final result = await _send('GET', '/api/v1/earnings', authenticated: true, query: {if (from != null) "from": from.toUtc().toIso8601String(), if (to != null) "to": to.toUtc().toIso8601String()});
    return Earnings.fromJson(result!);
  }
  Future<Withdrawal> requestWithdrawal({required WithdrawalRequest body, required String idempotencyKey}) async {
    WireValidator.requireParameter({"type":"string","minLength":16,"maxLength":128}, idempotencyKey, "Idempotency-Key");
    final result = await _send('POST', '/api/v1/withdrawals', authenticated: true, body: body.toJson(), headers: {"Idempotency-Key": idempotencyKey});
    return Withdrawal.fromJson(result!);
  }
  Future<WithdrawalPage> listWithdrawals({String? cursor, int? limit}) async {
    if (cursor != null) WireValidator.requireParameter({"type":"string"}, cursor, "cursor");
    if (limit != null) WireValidator.requireParameter({"type":"integer","minimum":1,"maximum":100,"default":25}, limit, "limit");
    final result = await _send('GET', '/api/v1/withdrawals', authenticated: true, query: {if (cursor != null) "cursor": cursor.toString(), if (limit != null) "limit": limit.toString()});
    return WithdrawalPage.fromJson(result!);
  }
  Future<Withdrawal> decideWithdrawal({required Decision body, required String id, required String idempotencyKey, required String ifMatch}) async {
    WireValidator.requireParameter({"type":"string","format":"uuid"}, id, "id");
    WireValidator.requireParameter({"type":"string","minLength":16,"maxLength":128}, idempotencyKey, "Idempotency-Key");
    WireValidator.requireParameter({"type":"string","minLength":1,"maxLength":128}, ifMatch, "If-Match");
    final result = await _send('POST', '/api/v1/withdrawals/${Uri.encodeComponent(id)}/decision', authenticated: true, body: body.toJson(), headers: {"Idempotency-Key": idempotencyKey, "If-Match": ifMatch});
    return Withdrawal.fromJson(result!);
  }
  Future<SettlementPage> listSettlements({String? cursor, int? limit}) async {
    if (cursor != null) WireValidator.requireParameter({"type":"string"}, cursor, "cursor");
    if (limit != null) WireValidator.requireParameter({"type":"integer","minimum":1,"maximum":100,"default":25}, limit, "limit");
    final result = await _send('GET', '/api/v1/settlements', authenticated: true, query: {if (cursor != null) "cursor": cursor.toString(), if (limit != null) "limit": limit.toString()});
    return SettlementPage.fromJson(result!);
  }
  Future<Settlement> getSettlement({required String id}) async {
    WireValidator.requireParameter({"type":"string","format":"uuid"}, id, "id");
    final result = await _send('GET', '/api/v1/settlements/${Uri.encodeComponent(id)}', authenticated: true);
    return Settlement.fromJson(result!);
  }
  Future<Settlement> decideSettlement({required Decision body, required String id, required String idempotencyKey, required String ifMatch}) async {
    WireValidator.requireParameter({"type":"string","format":"uuid"}, id, "id");
    WireValidator.requireParameter({"type":"string","minLength":16,"maxLength":128}, idempotencyKey, "Idempotency-Key");
    WireValidator.requireParameter({"type":"string","minLength":1,"maxLength":128}, ifMatch, "If-Match");
    final result = await _send('POST', '/api/v1/settlements/${Uri.encodeComponent(id)}/decision', authenticated: true, body: body.toJson(), headers: {"Idempotency-Key": idempotencyKey, "If-Match": ifMatch});
    return Settlement.fromJson(result!);
  }
  Future<ExpensePage> listExpenses({String? cursor, int? limit}) async {
    if (cursor != null) WireValidator.requireParameter({"type":"string"}, cursor, "cursor");
    if (limit != null) WireValidator.requireParameter({"type":"integer","minimum":1,"maximum":100,"default":25}, limit, "limit");
    final result = await _send('GET', '/api/v1/expenses', authenticated: true, query: {if (cursor != null) "cursor": cursor.toString(), if (limit != null) "limit": limit.toString()});
    return ExpensePage.fromJson(result!);
  }
  Future<Expense> addExpense({required Expense body, required String idempotencyKey}) async {
    WireValidator.requireParameter({"type":"string","minLength":16,"maxLength":128}, idempotencyKey, "Idempotency-Key");
    final result = await _send('POST', '/api/v1/expenses', authenticated: true, body: body.toJson(), headers: {"Idempotency-Key": idempotencyKey});
    return Expense.fromJson(result!);
  }
  Future<PromotionPage> listPromotions({String? cursor, int? limit}) async {
    if (cursor != null) WireValidator.requireParameter({"type":"string"}, cursor, "cursor");
    if (limit != null) WireValidator.requireParameter({"type":"integer","minimum":1,"maximum":100,"default":25}, limit, "limit");
    final result = await _send('GET', '/api/v1/promotions', authenticated: true, query: {if (cursor != null) "cursor": cursor.toString(), if (limit != null) "limit": limit.toString()});
    return PromotionPage.fromJson(result!);
  }
  Future<Promotion> createPromotion({required PromotionInput body, required String idempotencyKey}) async {
    WireValidator.requireParameter({"type":"string","minLength":16,"maxLength":128}, idempotencyKey, "Idempotency-Key");
    final result = await _send('POST', '/api/v1/promotions', authenticated: true, body: body.toJson(), headers: {"Idempotency-Key": idempotencyKey});
    return Promotion.fromJson(result!);
  }
  Future<Promotion> updatePromotion({required PromotionInput body, required String id, required String ifMatch}) async {
    WireValidator.requireParameter({"type":"string","format":"uuid"}, id, "id");
    WireValidator.requireParameter({"type":"string","minLength":1,"maxLength":128}, ifMatch, "If-Match");
    final result = await _send('PUT', '/api/v1/promotions/${Uri.encodeComponent(id)}', authenticated: true, body: body.toJson(), headers: {"If-Match": ifMatch});
    return Promotion.fromJson(result!);
  }
  Future<CouponResult> checkCoupon({required CouponCheck body}) async {
    final result = await _send('POST', '/api/v1/coupons/check', authenticated: true, body: body.toJson());
    return CouponResult.fromJson(result!);
  }
  Future<Referral> getReferral() async {
    final result = await _send('GET', '/api/v1/referral', authenticated: true);
    return Referral.fromJson(result!);
  }
  Future<IncentivePage> listIncentives({String? cursor, int? limit}) async {
    if (cursor != null) WireValidator.requireParameter({"type":"string"}, cursor, "cursor");
    if (limit != null) WireValidator.requireParameter({"type":"integer","minimum":1,"maximum":100,"default":25}, limit, "limit");
    final result = await _send('GET', '/api/v1/incentives', authenticated: true, query: {if (cursor != null) "cursor": cursor.toString(), if (limit != null) "limit": limit.toString()});
    return IncentivePage.fromJson(result!);
  }
  Future<NoticePage> listNotifications({String? cursor, int? limit}) async {
    if (cursor != null) WireValidator.requireParameter({"type":"string"}, cursor, "cursor");
    if (limit != null) WireValidator.requireParameter({"type":"integer","minimum":1,"maximum":100,"default":25}, limit, "limit");
    final result = await _send('GET', '/api/v1/notifications', authenticated: true, query: {if (cursor != null) "cursor": cursor.toString(), if (limit != null) "limit": limit.toString()});
    return NoticePage.fromJson(result!);
  }
  Future<Notice> sendNotification({required NoticeInput body, required String idempotencyKey}) async {
    WireValidator.requireParameter({"type":"string","minLength":16,"maxLength":128}, idempotencyKey, "Idempotency-Key");
    final result = await _send('POST', '/api/v1/notifications', authenticated: true, body: body.toJson(), headers: {"Idempotency-Key": idempotencyKey});
    return Notice.fromJson(result!);
  }
  Future<void> readNotification({required String id}) async {
    WireValidator.requireParameter({"type":"string","format":"uuid"}, id, "id");
    await _send('POST', '/api/v1/notifications/${Uri.encodeComponent(id)}/read', authenticated: true);
  }
  Future<Ticket> createTicket({required TicketInput body, required String idempotencyKey}) async {
    WireValidator.requireParameter({"type":"string","minLength":16,"maxLength":128}, idempotencyKey, "Idempotency-Key");
    final result = await _send('POST', '/api/v1/tickets', authenticated: true, body: body.toJson(), headers: {"Idempotency-Key": idempotencyKey});
    return Ticket.fromJson(result!);
  }
  Future<TicketPage> listTickets({String? cursor, int? limit}) async {
    if (cursor != null) WireValidator.requireParameter({"type":"string"}, cursor, "cursor");
    if (limit != null) WireValidator.requireParameter({"type":"integer","minimum":1,"maximum":100,"default":25}, limit, "limit");
    final result = await _send('GET', '/api/v1/tickets', authenticated: true, query: {if (cursor != null) "cursor": cursor.toString(), if (limit != null) "limit": limit.toString()});
    return TicketPage.fromJson(result!);
  }
  Future<Ticket> getTicket({required String id}) async {
    WireValidator.requireParameter({"type":"string","format":"uuid"}, id, "id");
    final result = await _send('GET', '/api/v1/tickets/${Uri.encodeComponent(id)}', authenticated: true);
    return Ticket.fromJson(result!);
  }
  Future<TicketMessage> addTicketMessage({required MessageInput body, required String id, required String idempotencyKey}) async {
    WireValidator.requireParameter({"type":"string","format":"uuid"}, id, "id");
    WireValidator.requireParameter({"type":"string","minLength":16,"maxLength":128}, idempotencyKey, "Idempotency-Key");
    final result = await _send('POST', '/api/v1/tickets/${Uri.encodeComponent(id)}/messages', authenticated: true, body: body.toJson(), headers: {"Idempotency-Key": idempotencyKey});
    return TicketMessage.fromJson(result!);
  }
  Future<Ticket> closeTicket({required Reason body, required String id, required String idempotencyKey, required String ifMatch}) async {
    WireValidator.requireParameter({"type":"string","format":"uuid"}, id, "id");
    WireValidator.requireParameter({"type":"string","minLength":16,"maxLength":128}, idempotencyKey, "Idempotency-Key");
    WireValidator.requireParameter({"type":"string","minLength":1,"maxLength":128}, ifMatch, "If-Match");
    final result = await _send('POST', '/api/v1/tickets/${Uri.encodeComponent(id)}/close', authenticated: true, body: body.toJson(), headers: {"Idempotency-Key": idempotencyKey, "If-Match": ifMatch});
    return Ticket.fromJson(result!);
  }
  Future<Dashboard> getDashboard() async {
    final result = await _send('GET', '/api/v1/dashboard', authenticated: true);
    return Dashboard.fromJson(result!);
  }
  Future<ReportRowPage> queryReport({required ReportRequest body, String? cursor, int? limit}) async {
    if (cursor != null) WireValidator.requireParameter({"type":"string"}, cursor, "cursor");
    if (limit != null) WireValidator.requireParameter({"type":"integer","minimum":1,"maximum":100,"default":25}, limit, "limit");
    final result = await _send('POST', '/api/v1/reports/query', authenticated: true, body: body.toJson(), query: {if (cursor != null) "cursor": cursor.toString(), if (limit != null) "limit": limit.toString()});
    return ReportRowPage.fromJson(result!);
  }
  Future<ExportJob> createExport({required ReportRequest body, required String idempotencyKey}) async {
    WireValidator.requireParameter({"type":"string","minLength":16,"maxLength":128}, idempotencyKey, "Idempotency-Key");
    final result = await _send('POST', '/api/v1/reports/exports', authenticated: true, body: body.toJson(), headers: {"Idempotency-Key": idempotencyKey});
    return ExportJob.fromJson(result!);
  }
  Future<ExportJob> getExport({required String id}) async {
    WireValidator.requireParameter({"type":"string","format":"uuid"}, id, "id");
    final result = await _send('GET', '/api/v1/reports/exports/${Uri.encodeComponent(id)}', authenticated: true);
    return ExportJob.fromJson(result!);
  }
  Future<LiveEventPage> listEvents({String? cursor, int? limit}) async {
    if (cursor != null) WireValidator.requireParameter({"type":"string"}, cursor, "cursor");
    if (limit != null) WireValidator.requireParameter({"type":"integer","minimum":1,"maximum":100,"default":25}, limit, "limit");
    final result = await _send('GET', '/api/v1/events', authenticated: true, query: {if (cursor != null) "cursor": cursor.toString(), if (limit != null) "limit": limit.toString()});
    return LiveEventPage.fromJson(result!);
  }
  Future<SettingPage> listSettings({String? cursor, int? limit}) async {
    if (cursor != null) WireValidator.requireParameter({"type":"string"}, cursor, "cursor");
    if (limit != null) WireValidator.requireParameter({"type":"integer","minimum":1,"maximum":100,"default":25}, limit, "limit");
    final result = await _send('GET', '/api/v1/settings', authenticated: true, query: {if (cursor != null) "cursor": cursor.toString(), if (limit != null) "limit": limit.toString()});
    return SettingPage.fromJson(result!);
  }
  Future<Setting> updateSetting({required SettingInput body, required String key, required String ifMatch}) async {
    WireValidator.requireParameter({"type":"string"}, key, "key");
    WireValidator.requireParameter({"type":"string","minLength":1,"maxLength":128}, ifMatch, "If-Match");
    final result = await _send('PUT', '/api/v1/settings/${Uri.encodeComponent(key)}', authenticated: true, body: body.toJson(), headers: {"If-Match": ifMatch});
    return Setting.fromJson(result!);
  }
  Future<AuditEventPage> listAudit({String? cursor, int? limit}) async {
    if (cursor != null) WireValidator.requireParameter({"type":"string"}, cursor, "cursor");
    if (limit != null) WireValidator.requireParameter({"type":"integer","minimum":1,"maximum":100,"default":25}, limit, "limit");
    final result = await _send('GET', '/api/v1/audit', authenticated: true, query: {if (cursor != null) "cursor": cursor.toString(), if (limit != null) "limit": limit.toString()});
    return AuditEventPage.fromJson(result!);
  }
  Future<SystemStatus> systemStatus() async {
    final result = await _send('GET', '/api/v1/system/status', authenticated: true);
    return SystemStatus.fromJson(result!);
  }
  Future<CaptainPerformance> getCaptainPerformance({DateTime? from, DateTime? to}) async {
    if (from != null) WireValidator.requireParameter({"type":"string","format":"date-time"}, from.toUtc().toIso8601String(), "from");
    if (to != null) WireValidator.requireParameter({"type":"string","format":"date-time"}, to.toUtc().toIso8601String(), "to");
    final result = await _send('GET', '/api/v1/captains/me/performance', authenticated: true, query: {if (from != null) "from": from.toUtc().toIso8601String(), if (to != null) "to": to.toUtc().toIso8601String()});
    return CaptainPerformance.fromJson(result!);
  }
  Future<TripStartCode> getTripStartCode({required String id}) async {
    WireValidator.requireParameter({"type":"string","format":"uuid"}, id, "id");
    final result = await _send('GET', '/api/v1/trips/${Uri.encodeComponent(id)}/start-code', authenticated: true);
    return TripStartCode.fromJson(result!);
  }
  Future<FareOptions> quoteFareOptions({required FareRequest body}) async {
    final result = await _send('POST', '/api/v1/fare-quotes/options', authenticated: true, body: body.toJson());
    return FareOptions.fromJson(result!);
  }
  Future<CaptainLocationPage> listCaptainLocations({String? cursor, int? limit}) async {
    if (cursor != null) WireValidator.requireParameter({"type":"string"}, cursor, "cursor");
    if (limit != null) WireValidator.requireParameter({"type":"integer","minimum":1,"maximum":100,"default":25}, limit, "limit");
    final result = await _send('GET', '/api/v1/captains/locations', authenticated: true, query: {if (cursor != null) "cursor": cursor.toString(), if (limit != null) "limit": limit.toString()});
    return CaptainLocationPage.fromJson(result!);
  }
  Future<ReceivedRatingPage> listReceivedRatings({String? cursor, int? limit}) async {
    if (cursor != null) WireValidator.requireParameter({"type":"string"}, cursor, "cursor");
    if (limit != null) WireValidator.requireParameter({"type":"integer","minimum":1,"maximum":100,"default":25}, limit, "limit");
    final result = await _send('GET', '/api/v1/captains/me/ratings', authenticated: true, query: {if (cursor != null) "cursor": cursor.toString(), if (limit != null) "limit": limit.toString()});
    return ReceivedRatingPage.fromJson(result!);
  }
  Future<ContactSession> createTripContact({required String id, required String idempotencyKey}) async {
    WireValidator.requireParameter({"type":"string","format":"uuid"}, id, "id");
    WireValidator.requireParameter({"type":"string","minLength":16,"maxLength":128}, idempotencyKey, "Idempotency-Key");
    final result = await _send('POST', '/api/v1/trips/${Uri.encodeComponent(id)}/contact', authenticated: true, headers: {"Idempotency-Key": idempotencyKey});
    return ContactSession.fromJson(result!);
  }
  Future<FleetSnapshot> getFleetSnapshot() async {
    final result = await _send('GET', '/api/v1/fleet/snapshot', authenticated: true);
    return FleetSnapshot.fromJson(result!);
  }
  Future<FraudReview> getFraudReview({required String id}) async {
    WireValidator.requireParameter({"type":"string","format":"uuid"}, id, "id");
    final result = await _send('GET', '/api/v1/fraud-reviews/${Uri.encodeComponent(id)}', authenticated: true);
    return FraudReview.fromJson(result!);
  }
  Future<FraudReview> decideFraudReview({required Decision body, required String id, required String idempotencyKey, required String ifMatch}) async {
    WireValidator.requireParameter({"type":"string","format":"uuid"}, id, "id");
    WireValidator.requireParameter({"type":"string","minLength":16,"maxLength":128}, idempotencyKey, "Idempotency-Key");
    WireValidator.requireParameter({"type":"string","minLength":1,"maxLength":128}, ifMatch, "If-Match");
    final result = await _send('POST', '/api/v1/fraud-reviews/${Uri.encodeComponent(id)}/decision', authenticated: true, body: body.toJson(), headers: {"Idempotency-Key": idempotencyKey, "If-Match": ifMatch});
    return FraudReview.fromJson(result!);
  }
  Future<ReconciliationPage> listReconciliations({String? cursor, int? limit}) async {
    if (cursor != null) WireValidator.requireParameter({"type":"string"}, cursor, "cursor");
    if (limit != null) WireValidator.requireParameter({"type":"integer","minimum":1,"maximum":100,"default":25}, limit, "limit");
    final result = await _send('GET', '/api/v1/reconciliations', authenticated: true, query: {if (cursor != null) "cursor": cursor.toString(), if (limit != null) "limit": limit.toString()});
    return ReconciliationPage.fromJson(result!);
  }
  Future<Reconciliation> getReconciliation({required String id}) async {
    WireValidator.requireParameter({"type":"string","format":"uuid"}, id, "id");
    final result = await _send('GET', '/api/v1/reconciliations/${Uri.encodeComponent(id)}', authenticated: true);
    return Reconciliation.fromJson(result!);
  }
  Future<Reconciliation> decideReconciliation({required Decision body, required String id, required String idempotencyKey, required String ifMatch}) async {
    WireValidator.requireParameter({"type":"string","format":"uuid"}, id, "id");
    WireValidator.requireParameter({"type":"string","minLength":16,"maxLength":128}, idempotencyKey, "Idempotency-Key");
    WireValidator.requireParameter({"type":"string","minLength":1,"maxLength":128}, ifMatch, "If-Match");
    final result = await _send('POST', '/api/v1/reconciliations/${Uri.encodeComponent(id)}/decision', authenticated: true, body: body.toJson(), headers: {"Idempotency-Key": idempotencyKey, "If-Match": ifMatch});
    return Reconciliation.fromJson(result!);
  }
  Future<PaymentProviderStatusPage> listPaymentProviders({String? cursor, int? limit}) async {
    if (cursor != null) WireValidator.requireParameter({"type":"string"}, cursor, "cursor");
    if (limit != null) WireValidator.requireParameter({"type":"integer","minimum":1,"maximum":100,"default":25}, limit, "limit");
    final result = await _send('GET', '/api/v1/payment-providers', authenticated: true, query: {if (cursor != null) "cursor": cursor.toString(), if (limit != null) "limit": limit.toString()});
    return PaymentProviderStatusPage.fromJson(result!);
  }
  Future<PaymentProviderStatus> getPaymentProvider({required String id}) async {
    WireValidator.requireParameter({"type":"string","format":"uuid"}, id, "id");
    final result = await _send('GET', '/api/v1/payment-providers/${Uri.encodeComponent(id)}', authenticated: true);
    return PaymentProviderStatus.fromJson(result!);
  }
  Future<Health> health() async {
    final result = await _send('GET', '/api/v1/health', authenticated: false);
    return Health.fromJson(result!);
  }
}
