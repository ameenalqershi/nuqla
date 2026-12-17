// Generated transport conformance tests; not business integration.
import 'dart:convert';
import 'dart:io';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:test/test.dart';
void main() {
 final fixtures=jsonDecode(File('../../docs/contracts/fixtures/wire.json').readAsStringSync()) as List<dynamic>;
 Map<String,dynamic> full(String name) => (fixtures.firstWhere((x)=>x['name']==name&&x['variant']=='full')['value'] as Map<String,dynamic>);
 test("requestOtp HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "POST");
   expect(r.url.path, "/api/v1/auth/otp");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], isNull);
   expect(jsonDecode(r.body), full("OtpRequest"));
   return http.Response(jsonEncode(full("OtpChallenge")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.requestOtp(body: OtpRequest.fromJson(full("OtpRequest")));
  expect(result.toJson(),full("OtpChallenge"));
  expect(called,1);
 });
 test("verifyOtp HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "POST");
   expect(r.url.path, "/api/v1/auth/otp/verify");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], isNull);
   expect(jsonDecode(r.body), full("OtpVerify"));
   return http.Response(jsonEncode(full("Session")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.verifyOtp(body: OtpVerify.fromJson(full("OtpVerify")));
  expect(result.toJson(),full("Session"));
  expect(called,1);
 });
 test("adminLogin HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "POST");
   expect(r.url.path, "/api/v1/auth/admin");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], isNull);
   expect(jsonDecode(r.body), full("AdminLogin"));
   return http.Response(jsonEncode(full("Session")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.adminLogin(body: AdminLogin.fromJson(full("AdminLogin")));
  expect(result.toJson(),full("Session"));
  expect(called,1);
 });
 test("refreshSession HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "POST");
   expect(r.url.path, "/api/v1/auth/refresh");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], isNull);
   expect(jsonDecode(r.body), full("RefreshRequest"));
   return http.Response(jsonEncode(full("Session")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.refreshSession(body: RefreshRequest.fromJson(full("RefreshRequest")));
  expect(result.toJson(),full("Session"));
  expect(called,1);
 });
 test("logout HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "POST");
   expect(r.url.path, "/api/v1/auth/logout");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.body, isEmpty);
   return http.Response('', 204, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  await client.logout();
  expect(called,1);
 });
 test("listStaff HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "GET");
   expect(r.url.path, "/api/v1/staff");
   expect(r.url.queryParameters, {"cursor":"fixture value","limit":"1"});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.body, isEmpty);
   return http.Response(jsonEncode(full("StaffPage")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.listStaff(cursor: "fixture value", limit: 1);
  expect(result.toJson(),full("StaffPage"));
  expect(called,1);
 });
 test("createStaff HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "POST");
   expect(r.url.path, "/api/v1/staff");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.headers["Idempotency-Key"], "fixture-key-1234567890");
   expect(jsonDecode(r.body), full("StaffInput"));
   return http.Response(jsonEncode(full("Staff")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.createStaff(body: StaffInput.fromJson(full("StaffInput")), idempotencyKey: "fixture-key-1234567890");
  expect(result.toJson(),full("Staff"));
  expect(called,1);
 });
 test("updateStaff HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "PUT");
   expect(r.url.path, "/api/v1/staff/12345678-1234-4234-8234-123456789abc");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.headers["If-Match"], "\"v1\"");
   expect(jsonDecode(r.body), full("StaffInput"));
   return http.Response(jsonEncode(full("Staff")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.updateStaff(body: StaffInput.fromJson(full("StaffInput")), id: "12345678-1234-4234-8234-123456789abc", ifMatch: "\"v1\"");
  expect(result.toJson(),full("Staff"));
  expect(called,1);
 });
 test("listApprovals HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "GET");
   expect(r.url.path, "/api/v1/approvals");
   expect(r.url.queryParameters, {"cursor":"fixture value","limit":"1"});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.body, isEmpty);
   return http.Response(jsonEncode(full("ApprovalPage")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.listApprovals(cursor: "fixture value", limit: 1);
  expect(result.toJson(),full("ApprovalPage"));
  expect(called,1);
 });
 test("decideApproval HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "POST");
   expect(r.url.path, "/api/v1/approvals/12345678-1234-4234-8234-123456789abc/decision");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.headers["Idempotency-Key"], "fixture-key-1234567890");
   expect(r.headers["If-Match"], "\"v1\"");
   expect(jsonDecode(r.body), full("ApprovalConfirmation"));
   return http.Response(jsonEncode(full("Approval")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.decideApproval(body: ApprovalConfirmation.fromJson(full("ApprovalConfirmation")), id: "12345678-1234-4234-8234-123456789abc", idempotencyKey: "fixture-key-1234567890", ifMatch: "\"v1\"");
  expect(result.toJson(),full("Approval"));
  expect(called,1);
 });
 test("getProfile HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "GET");
   expect(r.url.path, "/api/v1/me");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.body, isEmpty);
   return http.Response(jsonEncode(full("Profile")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.getProfile();
  expect(result.toJson(),full("Profile"));
  expect(called,1);
 });
 test("updateProfile HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "PUT");
   expect(r.url.path, "/api/v1/me");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.headers["If-Match"], "\"v1\"");
   expect(jsonDecode(r.body), full("UpdateProfile"));
   return http.Response(jsonEncode(full("Profile")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.updateProfile(body: UpdateProfile.fromJson(full("UpdateProfile")), ifMatch: "\"v1\"");
  expect(result.toJson(),full("Profile"));
  expect(called,1);
 });
 test("getPreferences HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "GET");
   expect(r.url.path, "/api/v1/me/preferences");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.body, isEmpty);
   return http.Response(jsonEncode(full("Preferences")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.getPreferences();
  expect(result.toJson(),full("Preferences"));
  expect(called,1);
 });
 test("updatePreferences HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "PUT");
   expect(r.url.path, "/api/v1/me/preferences");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(jsonDecode(r.body), full("Preferences"));
   return http.Response(jsonEncode(full("Preferences")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.updatePreferences(body: Preferences.fromJson(full("Preferences")));
  expect(result.toJson(),full("Preferences"));
  expect(called,1);
 });
 test("requestDeletion HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "POST");
   expect(r.url.path, "/api/v1/me/deletion");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.headers["Idempotency-Key"], "fixture-key-1234567890");
   expect(jsonDecode(r.body), full("AccountDeletionRequest"));
   return http.Response(jsonEncode(full("DeletionReceipt")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.requestDeletion(body: AccountDeletionRequest.fromJson(full("AccountDeletionRequest")), idempotencyKey: "fixture-key-1234567890");
  expect(result.toJson(),full("DeletionReceipt"));
  expect(called,1);
 });
 test("listRiders HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "GET");
   expect(r.url.path, "/api/v1/riders");
   expect(r.url.queryParameters, {"cursor":"fixture value","limit":"1","cityId":"12345678-1234-4234-8234-123456789abc","status":"fixture value","query":"fixture value"});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.body, isEmpty);
   return http.Response(jsonEncode(full("RiderAdminSummaryPage")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.listRiders(cursor: "fixture value", limit: 1, cityId: "12345678-1234-4234-8234-123456789abc", status: "fixture value", query: "fixture value");
  expect(result.toJson(),full("RiderAdminSummaryPage"));
  expect(called,1);
 });
 test("getRider HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "GET");
   expect(r.url.path, "/api/v1/riders/12345678-1234-4234-8234-123456789abc");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.body, isEmpty);
   return http.Response(jsonEncode(full("RiderAdminSummary")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.getRider(id: "12345678-1234-4234-8234-123456789abc");
  expect(result.toJson(),full("RiderAdminSummary"));
  expect(called,1);
 });
 test("suspendRider HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "POST");
   expect(r.url.path, "/api/v1/riders/12345678-1234-4234-8234-123456789abc/suspend");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.headers["Idempotency-Key"], "fixture-key-1234567890");
   expect(r.headers["If-Match"], "\"v1\"");
   expect(jsonDecode(r.body), full("Reason"));
   return http.Response(jsonEncode(full("Profile")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.suspendRider(body: Reason.fromJson(full("Reason")), id: "12345678-1234-4234-8234-123456789abc", idempotencyKey: "fixture-key-1234567890", ifMatch: "\"v1\"");
  expect(result.toJson(),full("Profile"));
  expect(called,1);
 });
 test("listPlaces HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "GET");
   expect(r.url.path, "/api/v1/me/places");
   expect(r.url.queryParameters, {"cursor":"fixture value","limit":"1"});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.body, isEmpty);
   return http.Response(jsonEncode(full("SavedPlacePage")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.listPlaces(cursor: "fixture value", limit: 1);
  expect(result.toJson(),full("SavedPlacePage"));
  expect(called,1);
 });
 test("savePlace HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "POST");
   expect(r.url.path, "/api/v1/me/places");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.headers["Idempotency-Key"], "fixture-key-1234567890");
   expect(jsonDecode(r.body), full("SavePlace"));
   return http.Response(jsonEncode(full("SavedPlace")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.savePlace(body: SavePlace.fromJson(full("SavePlace")), idempotencyKey: "fixture-key-1234567890");
  expect(result.toJson(),full("SavedPlace"));
  expect(called,1);
 });
 test("updatePlace HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "PUT");
   expect(r.url.path, "/api/v1/me/places/12345678-1234-4234-8234-123456789abc");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.headers["If-Match"], "\"v1\"");
   expect(jsonDecode(r.body), full("SavePlace"));
   return http.Response(jsonEncode(full("SavedPlace")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.updatePlace(body: SavePlace.fromJson(full("SavePlace")), id: "12345678-1234-4234-8234-123456789abc", ifMatch: "\"v1\"");
  expect(result.toJson(),full("SavedPlace"));
  expect(called,1);
 });
 test("deletePlace HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "DELETE");
   expect(r.url.path, "/api/v1/me/places/12345678-1234-4234-8234-123456789abc");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.headers["If-Match"], "\"v1\"");
   expect(r.body, isEmpty);
   return http.Response('', 204, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  await client.deletePlace(id: "12345678-1234-4234-8234-123456789abc", ifMatch: "\"v1\"");
  expect(called,1);
 });
 test("searchLocations HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "POST");
   expect(r.url.path, "/api/v1/locations/search");
   expect(r.url.queryParameters, {"cursor":"fixture value","limit":"1"});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(jsonDecode(r.body), full("PlaceQuery"));
   return http.Response(jsonEncode(full("AddressPage")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.searchLocations(body: PlaceQuery.fromJson(full("PlaceQuery")), cursor: "fixture value", limit: 1);
  expect(result.toJson(),full("AddressPage"));
  expect(called,1);
 });
 test("reverseGeocode HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "POST");
   expect(r.url.path, "/api/v1/locations/reverse");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(jsonDecode(r.body), full("GeoPoint"));
   return http.Response(jsonEncode(full("Address")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.reverseGeocode(body: GeoPoint.fromJson(full("GeoPoint")));
  expect(result.toJson(),full("Address"));
  expect(called,1);
 });
 test("getCaptain HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "GET");
   expect(r.url.path, "/api/v1/captains/me");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.body, isEmpty);
   return http.Response(jsonEncode(full("Captain")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.getCaptain();
  expect(result.toJson(),full("Captain"));
  expect(called,1);
 });
 test("createDocumentUpload HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "POST");
   expect(r.url.path, "/api/v1/captains/me/documents/upload");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.headers["Idempotency-Key"], "fixture-key-1234567890");
   expect(jsonDecode(r.body), full("FileUploadRequest"));
   return http.Response(jsonEncode(full("UploadTicket")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.createDocumentUpload(body: FileUploadRequest.fromJson(full("FileUploadRequest")), idempotencyKey: "fixture-key-1234567890");
  expect(result.toJson(),full("UploadTicket"));
  expect(called,1);
 });
 test("submitDocument HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "POST");
   expect(r.url.path, "/api/v1/captains/me/documents");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.headers["Idempotency-Key"], "fixture-key-1234567890");
   expect(jsonDecode(r.body), full("DocumentInput"));
   return http.Response(jsonEncode(full("Document")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.submitDocument(body: DocumentInput.fromJson(full("DocumentInput")), idempotencyKey: "fixture-key-1234567890");
  expect(result.toJson(),full("Document"));
  expect(called,1);
 });
 test("listDocuments HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "GET");
   expect(r.url.path, "/api/v1/captains/me/documents");
   expect(r.url.queryParameters, {"cursor":"fixture value","limit":"1"});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.body, isEmpty);
   return http.Response(jsonEncode(full("DocumentPage")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.listDocuments(cursor: "fixture value", limit: 1);
  expect(result.toJson(),full("DocumentPage"));
  expect(called,1);
 });
 test("listCaptains HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "GET");
   expect(r.url.path, "/api/v1/captains");
   expect(r.url.queryParameters, {"cursor":"fixture value","limit":"1","cityId":"12345678-1234-4234-8234-123456789abc","availability":"fixture value","status":"fixture value","categoryId":"12345678-1234-4234-8234-123456789abc","documentStatus":"fixture value","query":"fixture value"});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.body, isEmpty);
   return http.Response(jsonEncode(full("CaptainPage")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.listCaptains(cursor: "fixture value", limit: 1, cityId: "12345678-1234-4234-8234-123456789abc", availability: "fixture value", status: "fixture value", categoryId: "12345678-1234-4234-8234-123456789abc", documentStatus: "fixture value", query: "fixture value");
  expect(result.toJson(),full("CaptainPage"));
  expect(called,1);
 });
 test("getCaptainById HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "GET");
   expect(r.url.path, "/api/v1/captains/12345678-1234-4234-8234-123456789abc");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.body, isEmpty);
   return http.Response(jsonEncode(full("CaptainAdminSummary")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.getCaptainById(id: "12345678-1234-4234-8234-123456789abc");
  expect(result.toJson(),full("CaptainAdminSummary"));
  expect(called,1);
 });
 test("reviewDocument HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "POST");
   expect(r.url.path, "/api/v1/documents/12345678-1234-4234-8234-123456789abc/decision");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.headers["Idempotency-Key"], "fixture-key-1234567890");
   expect(r.headers["If-Match"], "\"v1\"");
   expect(jsonDecode(r.body), full("DocumentDecision"));
   return http.Response(jsonEncode(full("Document")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.reviewDocument(body: DocumentDecision.fromJson(full("DocumentDecision")), id: "12345678-1234-4234-8234-123456789abc", idempotencyKey: "fixture-key-1234567890", ifMatch: "\"v1\"");
  expect(result.toJson(),full("Document"));
  expect(called,1);
 });
 test("reviewCaptain HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "POST");
   expect(r.url.path, "/api/v1/captains/12345678-1234-4234-8234-123456789abc/decision");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.headers["Idempotency-Key"], "fixture-key-1234567890");
   expect(r.headers["If-Match"], "\"v1\"");
   expect(jsonDecode(r.body), full("Decision"));
   return http.Response(jsonEncode(full("Captain")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.reviewCaptain(body: Decision.fromJson(full("Decision")), id: "12345678-1234-4234-8234-123456789abc", idempotencyKey: "fixture-key-1234567890", ifMatch: "\"v1\"");
  expect(result.toJson(),full("Captain"));
  expect(called,1);
 });
 test("updateVehicle HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "PUT");
   expect(r.url.path, "/api/v1/captains/me/vehicle");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.headers["If-Match"], "\"v1\"");
   expect(jsonDecode(r.body), full("VehicleInput"));
   return http.Response(jsonEncode(full("Vehicle")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.updateVehicle(body: VehicleInput.fromJson(full("VehicleInput")), ifMatch: "\"v1\"");
  expect(result.toJson(),full("Vehicle"));
  expect(called,1);
 });
 test("setAvailability HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "PUT");
   expect(r.url.path, "/api/v1/captains/me/availability");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.headers["If-Match"], "\"v1\"");
   expect(jsonDecode(r.body), full("Availability"));
   return http.Response(jsonEncode(full("Captain")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.setAvailability(body: Availability.fromJson(full("Availability")), ifMatch: "\"v1\"");
  expect(result.toJson(),full("Captain"));
  expect(called,1);
 });
 test("listVehicles HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "GET");
   expect(r.url.path, "/api/v1/vehicles");
   expect(r.url.queryParameters, {"cursor":"fixture value","limit":"1","cityId":"12345678-1234-4234-8234-123456789abc","categoryId":"12345678-1234-4234-8234-123456789abc","documentStatus":"fixture value"});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.body, isEmpty);
   return http.Response(jsonEncode(full("VehiclePage")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.listVehicles(cursor: "fixture value", limit: 1, cityId: "12345678-1234-4234-8234-123456789abc", categoryId: "12345678-1234-4234-8234-123456789abc", documentStatus: "fixture value");
  expect(result.toJson(),full("VehiclePage"));
  expect(called,1);
 });
 test("reviewVehicle HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "POST");
   expect(r.url.path, "/api/v1/vehicles/12345678-1234-4234-8234-123456789abc/decision");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.headers["Idempotency-Key"], "fixture-key-1234567890");
   expect(r.headers["If-Match"], "\"v1\"");
   expect(jsonDecode(r.body), full("Decision"));
   return http.Response(jsonEncode(full("Vehicle")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.reviewVehicle(body: Decision.fromJson(full("Decision")), id: "12345678-1234-4234-8234-123456789abc", idempotencyKey: "fixture-key-1234567890", ifMatch: "\"v1\"");
  expect(result.toJson(),full("Vehicle"));
  expect(called,1);
 });
 test("listCategories HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "GET");
   expect(r.url.path, "/api/v1/vehicle-categories");
   expect(r.url.queryParameters, {"cursor":"fixture value","limit":"1"});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.body, isEmpty);
   return http.Response(jsonEncode(full("VehicleCategoryPage")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.listCategories(cursor: "fixture value", limit: 1);
  expect(result.toJson(),full("VehicleCategoryPage"));
  expect(called,1);
 });
 test("updateCategory HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "PUT");
   expect(r.url.path, "/api/v1/vehicle-categories/12345678-1234-4234-8234-123456789abc");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.headers["If-Match"], "\"v1\"");
   expect(jsonDecode(r.body), full("VehicleCategoryInput"));
   return http.Response(jsonEncode(full("VehicleCategory")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.updateCategory(body: VehicleCategoryInput.fromJson(full("VehicleCategoryInput")), id: "12345678-1234-4234-8234-123456789abc", ifMatch: "\"v1\"");
  expect(result.toJson(),full("VehicleCategory"));
  expect(called,1);
 });
 test("updateLocation HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "POST");
   expect(r.url.path, "/api/v1/captains/me/location");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(jsonDecode(r.body), full("LocationUpdate"));
   return http.Response('', 204, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  await client.updateLocation(body: LocationUpdate.fromJson(full("LocationUpdate")));
  expect(called,1);
 });
 test("getTripLocation HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "GET");
   expect(r.url.path, "/api/v1/trips/12345678-1234-4234-8234-123456789abc/location");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.body, isEmpty);
   return http.Response(jsonEncode(full("LocationUpdate")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.getTripLocation(id: "12345678-1234-4234-8234-123456789abc");
  expect(result.toJson(),full("LocationUpdate"));
  expect(called,1);
 });
 test("listZones HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "GET");
   expect(r.url.path, "/api/v1/zones");
   expect(r.url.queryParameters, {"cursor":"fixture value","limit":"1","cityId":"12345678-1234-4234-8234-123456789abc"});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.body, isEmpty);
   return http.Response(jsonEncode(full("ZonePage")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.listZones(cursor: "fixture value", limit: 1, cityId: "12345678-1234-4234-8234-123456789abc");
  expect(result.toJson(),full("ZonePage"));
  expect(called,1);
 });
 test("createZone HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "POST");
   expect(r.url.path, "/api/v1/zones");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.headers["Idempotency-Key"], "fixture-key-1234567890");
   expect(jsonDecode(r.body), full("ZoneInput"));
   return http.Response(jsonEncode(full("Zone")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.createZone(body: ZoneInput.fromJson(full("ZoneInput")), idempotencyKey: "fixture-key-1234567890");
  expect(result.toJson(),full("Zone"));
  expect(called,1);
 });
 test("updateZone HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "PUT");
   expect(r.url.path, "/api/v1/zones/12345678-1234-4234-8234-123456789abc");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.headers["If-Match"], "\"v1\"");
   expect(jsonDecode(r.body), full("ZoneInput"));
   return http.Response(jsonEncode(full("Zone")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.updateZone(body: ZoneInput.fromJson(full("ZoneInput")), id: "12345678-1234-4234-8234-123456789abc", ifMatch: "\"v1\"");
  expect(result.toJson(),full("Zone"));
  expect(called,1);
 });
 test("quoteFare HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "POST");
   expect(r.url.path, "/api/v1/fare-quotes");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.headers["Idempotency-Key"], "fixture-key-1234567890");
   expect(jsonDecode(r.body), full("FareRequest"));
   return http.Response(jsonEncode(full("FareQuote")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.quoteFare(body: FareRequest.fromJson(full("FareRequest")), idempotencyKey: "fixture-key-1234567890");
  expect(result.toJson(),full("FareQuote"));
  expect(called,1);
 });
 test("listPricing HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "GET");
   expect(r.url.path, "/api/v1/pricing-rules");
   expect(r.url.queryParameters, {"cursor":"fixture value","limit":"1"});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.body, isEmpty);
   return http.Response(jsonEncode(full("PricingRulePage")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.listPricing(cursor: "fixture value", limit: 1);
  expect(result.toJson(),full("PricingRulePage"));
  expect(called,1);
 });
 test("updatePricing HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "PUT");
   expect(r.url.path, "/api/v1/pricing-rules/12345678-1234-4234-8234-123456789abc");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.headers["If-Match"], "\"v1\"");
   expect(jsonDecode(r.body), full("PricingRuleInput"));
   return http.Response(jsonEncode(full("PricingRule")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.updatePricing(body: PricingRuleInput.fromJson(full("PricingRuleInput")), id: "12345678-1234-4234-8234-123456789abc", ifMatch: "\"v1\"");
  expect(result.toJson(),full("PricingRule"));
  expect(called,1);
 });
 test("listOffers HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "GET");
   expect(r.url.path, "/api/v1/offers");
   expect(r.url.queryParameters, {"cursor":"fixture value","limit":"1"});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.body, isEmpty);
   return http.Response(jsonEncode(full("TripOfferPage")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.listOffers(cursor: "fixture value", limit: 1);
  expect(result.toJson(),full("TripOfferPage"));
  expect(called,1);
 });
 test("acceptOffer HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "POST");
   expect(r.url.path, "/api/v1/offers/12345678-1234-4234-8234-123456789abc/accept");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.headers["Idempotency-Key"], "fixture-key-1234567890");
   expect(r.headers["If-Match"], "\"v1\"");
   expect(r.body, isEmpty);
   return http.Response(jsonEncode(full("Trip")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.acceptOffer(id: "12345678-1234-4234-8234-123456789abc", idempotencyKey: "fixture-key-1234567890", ifMatch: "\"v1\"");
  expect(result.toJson(),full("Trip"));
  expect(called,1);
 });
 test("rejectOffer HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "POST");
   expect(r.url.path, "/api/v1/offers/12345678-1234-4234-8234-123456789abc/reject");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.headers["Idempotency-Key"], "fixture-key-1234567890");
   expect(r.headers["If-Match"], "\"v1\"");
   expect(jsonDecode(r.body), full("Reason"));
   return http.Response('', 204, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  await client.rejectOffer(body: Reason.fromJson(full("Reason")), id: "12345678-1234-4234-8234-123456789abc", idempotencyKey: "fixture-key-1234567890", ifMatch: "\"v1\"");
  expect(called,1);
 });
 test("listDispatchRules HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "GET");
   expect(r.url.path, "/api/v1/dispatch-rules");
   expect(r.url.queryParameters, {"cursor":"fixture value","limit":"1"});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.body, isEmpty);
   return http.Response(jsonEncode(full("DispatchRulePage")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.listDispatchRules(cursor: "fixture value", limit: 1);
  expect(result.toJson(),full("DispatchRulePage"));
  expect(called,1);
 });
 test("updateDispatch HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "PUT");
   expect(r.url.path, "/api/v1/dispatch-rules/12345678-1234-4234-8234-123456789abc");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.headers["If-Match"], "\"v1\"");
   expect(jsonDecode(r.body), full("DispatchRuleInput"));
   return http.Response(jsonEncode(full("DispatchRule")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.updateDispatch(body: DispatchRuleInput.fromJson(full("DispatchRuleInput")), id: "12345678-1234-4234-8234-123456789abc", ifMatch: "\"v1\"");
  expect(result.toJson(),full("DispatchRule"));
  expect(called,1);
 });
 test("bookTrip HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "POST");
   expect(r.url.path, "/api/v1/trips");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.headers["Idempotency-Key"], "fixture-key-1234567890");
   expect(jsonDecode(r.body), full("BookingRequest"));
   return http.Response(jsonEncode(full("Trip")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.bookTrip(body: BookingRequest.fromJson(full("BookingRequest")), idempotencyKey: "fixture-key-1234567890");
  expect(result.toJson(),full("Trip"));
  expect(called,1);
 });
 test("listTrips HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "GET");
   expect(r.url.path, "/api/v1/trips");
   expect(r.url.queryParameters, {"cursor":"fixture value","limit":"1","status":"fixture value","from":"2026-12-13T01:00:00.000Z","to":"2026-12-13T01:00:00.000Z","cityId":"12345678-1234-4234-8234-123456789abc","categoryId":"12345678-1234-4234-8234-123456789abc","paymentMethodId":"12345678-1234-4234-8234-123456789abc","riderId":"12345678-1234-4234-8234-123456789abc","captainId":"12345678-1234-4234-8234-123456789abc"});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.body, isEmpty);
   return http.Response(jsonEncode(full("TripPage")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.listTrips(cursor: "fixture value", limit: 1, status: "fixture value", from: DateTime.parse("2026-12-13T01:00:00.000Z"), to: DateTime.parse("2026-12-13T01:00:00.000Z"), cityId: "12345678-1234-4234-8234-123456789abc", categoryId: "12345678-1234-4234-8234-123456789abc", paymentMethodId: "12345678-1234-4234-8234-123456789abc", riderId: "12345678-1234-4234-8234-123456789abc", captainId: "12345678-1234-4234-8234-123456789abc");
  expect(result.toJson(),full("TripPage"));
  expect(called,1);
 });
 test("getTrip HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "GET");
   expect(r.url.path, "/api/v1/trips/12345678-1234-4234-8234-123456789abc");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.body, isEmpty);
   return http.Response(jsonEncode(full("Trip")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.getTrip(id: "12345678-1234-4234-8234-123456789abc");
  expect(result.toJson(),full("Trip"));
  expect(called,1);
 });
 test("transitionTrip HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "POST");
   expect(r.url.path, "/api/v1/trips/12345678-1234-4234-8234-123456789abc/actions");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.headers["Idempotency-Key"], "fixture-key-1234567890");
   expect(r.headers["If-Match"], "\"v1\"");
   expect(jsonDecode(r.body), full("TripAction"));
   return http.Response(jsonEncode(full("Trip")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.transitionTrip(body: TripAction.fromJson(full("TripAction")), id: "12345678-1234-4234-8234-123456789abc", idempotencyKey: "fixture-key-1234567890", ifMatch: "\"v1\"");
  expect(result.toJson(),full("Trip"));
  expect(called,1);
 });
 test("rateTrip HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "POST");
   expect(r.url.path, "/api/v1/trips/12345678-1234-4234-8234-123456789abc/rating");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.headers["Idempotency-Key"], "fixture-key-1234567890");
   expect(jsonDecode(r.body), full("TripRating"));
   return http.Response(jsonEncode(full("RatingReceipt")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.rateTrip(body: TripRating.fromJson(full("TripRating")), id: "12345678-1234-4234-8234-123456789abc", idempotencyKey: "fixture-key-1234567890");
  expect(result.toJson(),full("RatingReceipt"));
  expect(called,1);
 });
 test("getReceipt HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "GET");
   expect(r.url.path, "/api/v1/trips/12345678-1234-4234-8234-123456789abc/receipt");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.body, isEmpty);
   return http.Response(jsonEncode(full("TripReceipt")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.getReceipt(id: "12345678-1234-4234-8234-123456789abc");
  expect(result.toJson(),full("TripReceipt"));
  expect(called,1);
 });
 test("shareTrip HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "POST");
   expect(r.url.path, "/api/v1/trips/12345678-1234-4234-8234-123456789abc/share");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.headers["Idempotency-Key"], "fixture-key-1234567890");
   expect(r.body, isEmpty);
   return http.Response(jsonEncode(full("ShareLink")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.shareTrip(id: "12345678-1234-4234-8234-123456789abc", idempotencyKey: "fixture-key-1234567890");
  expect(result.toJson(),full("ShareLink"));
  expect(called,1);
 });
 test("revokeShare HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "DELETE");
   expect(r.url.path, "/api/v1/trips/12345678-1234-4234-8234-123456789abc/share");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.body, isEmpty);
   return http.Response('', 204, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  await client.revokeShare(id: "12345678-1234-4234-8234-123456789abc");
  expect(called,1);
 });
 test("createIncident HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "POST");
   expect(r.url.path, "/api/v1/incidents");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.headers["Idempotency-Key"], "fixture-key-1234567890");
   expect(jsonDecode(r.body), full("IncidentInput"));
   return http.Response(jsonEncode(full("Incident")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.createIncident(body: IncidentInput.fromJson(full("IncidentInput")), idempotencyKey: "fixture-key-1234567890");
  expect(result.toJson(),full("Incident"));
  expect(called,1);
 });
 test("listIncidents HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "GET");
   expect(r.url.path, "/api/v1/incidents");
   expect(r.url.queryParameters, {"cursor":"fixture value","limit":"1","category":"fixture value","status":"fixture value"});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.body, isEmpty);
   return http.Response(jsonEncode(full("IncidentPage")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.listIncidents(cursor: "fixture value", limit: 1, category: "fixture value", status: "fixture value");
  expect(result.toJson(),full("IncidentPage"));
  expect(called,1);
 });
 test("getIncident HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "GET");
   expect(r.url.path, "/api/v1/incidents/12345678-1234-4234-8234-123456789abc");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.body, isEmpty);
   return http.Response(jsonEncode(full("Incident")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.getIncident(id: "12345678-1234-4234-8234-123456789abc");
  expect(result.toJson(),full("Incident"));
  expect(called,1);
 });
 test("resolveIncident HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "POST");
   expect(r.url.path, "/api/v1/incidents/12345678-1234-4234-8234-123456789abc/decision");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.headers["Idempotency-Key"], "fixture-key-1234567890");
   expect(r.headers["If-Match"], "\"v1\"");
   expect(jsonDecode(r.body), full("IncidentDecision"));
   return http.Response(jsonEncode(full("Incident")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.resolveIncident(body: IncidentDecision.fromJson(full("IncidentDecision")), id: "12345678-1234-4234-8234-123456789abc", idempotencyKey: "fixture-key-1234567890", ifMatch: "\"v1\"");
  expect(result.toJson(),full("Incident"));
  expect(called,1);
 });
 test("getWallet HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "GET");
   expect(r.url.path, "/api/v1/wallet");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.body, isEmpty);
   return http.Response(jsonEncode(full("Wallet")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.getWallet();
  expect(result.toJson(),full("Wallet"));
  expect(called,1);
 });
 test("listLedgerEntries HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "GET");
   expect(r.url.path, "/api/v1/wallet/entries");
   expect(r.url.queryParameters, {"cursor":"fixture value","limit":"1"});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.body, isEmpty);
   return http.Response(jsonEncode(full("LedgerEntryPage")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.listLedgerEntries(cursor: "fixture value", limit: 1);
  expect(result.toJson(),full("LedgerEntryPage"));
  expect(called,1);
 });
 test("createTopUp HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "POST");
   expect(r.url.path, "/api/v1/wallet/top-ups");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.headers["Idempotency-Key"], "fixture-key-1234567890");
   expect(jsonDecode(r.body), full("TopUpRequest"));
   return http.Response(jsonEncode(full("PaymentIntent")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.createTopUp(body: TopUpRequest.fromJson(full("TopUpRequest")), idempotencyKey: "fixture-key-1234567890");
  expect(result.toJson(),full("PaymentIntent"));
  expect(called,1);
 });
 test("transferFunds HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "POST");
   expect(r.url.path, "/api/v1/wallet/transfers");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.headers["Idempotency-Key"], "fixture-key-1234567890");
   expect(jsonDecode(r.body), full("TransferRequest"));
   return http.Response(jsonEncode(full("TransferReceipt")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.transferFunds(body: TransferRequest.fromJson(full("TransferRequest")), idempotencyKey: "fixture-key-1234567890");
  expect(result.toJson(),full("TransferReceipt"));
  expect(called,1);
 });
 test("listPaymentMethods HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "GET");
   expect(r.url.path, "/api/v1/payment-methods");
   expect(r.url.queryParameters, {"cursor":"fixture value","limit":"1"});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.body, isEmpty);
   return http.Response(jsonEncode(full("PaymentMethodPage")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.listPaymentMethods(cursor: "fixture value", limit: 1);
  expect(result.toJson(),full("PaymentMethodPage"));
  expect(called,1);
 });
 test("createPayment HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "POST");
   expect(r.url.path, "/api/v1/payments");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.headers["Idempotency-Key"], "fixture-key-1234567890");
   expect(jsonDecode(r.body), full("PaymentRequest"));
   return http.Response(jsonEncode(full("PaymentIntent")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.createPayment(body: PaymentRequest.fromJson(full("PaymentRequest")), idempotencyKey: "fixture-key-1234567890");
  expect(result.toJson(),full("PaymentIntent"));
  expect(called,1);
 });
 test("listPayments HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "GET");
   expect(r.url.path, "/api/v1/payments");
   expect(r.url.queryParameters, {"cursor":"fixture value","limit":"1"});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.body, isEmpty);
   return http.Response(jsonEncode(full("PaymentIntentPage")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.listPayments(cursor: "fixture value", limit: 1);
  expect(result.toJson(),full("PaymentIntentPage"));
  expect(called,1);
 });
 test("getPayment HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "GET");
   expect(r.url.path, "/api/v1/payments/12345678-1234-4234-8234-123456789abc");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.body, isEmpty);
   return http.Response(jsonEncode(full("PaymentIntent")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.getPayment(id: "12345678-1234-4234-8234-123456789abc");
  expect(result.toJson(),full("PaymentIntent"));
  expect(called,1);
 });
 test("createTip HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "POST");
   expect(r.url.path, "/api/v1/tips");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.headers["Idempotency-Key"], "fixture-key-1234567890");
   expect(jsonDecode(r.body), full("TipRequest"));
   return http.Response(jsonEncode(full("PaymentIntent")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.createTip(body: TipRequest.fromJson(full("TipRequest")), idempotencyKey: "fixture-key-1234567890");
  expect(result.toJson(),full("PaymentIntent"));
  expect(called,1);
 });
 test("createRefund HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "POST");
   expect(r.url.path, "/api/v1/refunds");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.headers["Idempotency-Key"], "fixture-key-1234567890");
   expect(jsonDecode(r.body), full("RefundRequest"));
   return http.Response(jsonEncode(full("Refund")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.createRefund(body: RefundRequest.fromJson(full("RefundRequest")), idempotencyKey: "fixture-key-1234567890");
  expect(result.toJson(),full("Refund"));
  expect(called,1);
 });
 test("listRefunds HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "GET");
   expect(r.url.path, "/api/v1/refunds");
   expect(r.url.queryParameters, {"cursor":"fixture value","limit":"1"});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.body, isEmpty);
   return http.Response(jsonEncode(full("RefundPage")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.listRefunds(cursor: "fixture value", limit: 1);
  expect(result.toJson(),full("RefundPage"));
  expect(called,1);
 });
 test("decideRefund HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "POST");
   expect(r.url.path, "/api/v1/refunds/12345678-1234-4234-8234-123456789abc/decision");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.headers["Idempotency-Key"], "fixture-key-1234567890");
   expect(r.headers["If-Match"], "\"v1\"");
   expect(jsonDecode(r.body), full("Decision"));
   return http.Response(jsonEncode(full("Refund")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.decideRefund(body: Decision.fromJson(full("Decision")), id: "12345678-1234-4234-8234-123456789abc", idempotencyKey: "fixture-key-1234567890", ifMatch: "\"v1\"");
  expect(result.toJson(),full("Refund"));
  expect(called,1);
 });
 test("getEarnings HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "GET");
   expect(r.url.path, "/api/v1/earnings");
   expect(r.url.queryParameters, {"from":"2026-12-13T01:00:00.000Z","to":"2026-12-13T01:00:00.000Z"});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.body, isEmpty);
   return http.Response(jsonEncode(full("Earnings")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.getEarnings(from: DateTime.parse("2026-12-13T01:00:00.000Z"), to: DateTime.parse("2026-12-13T01:00:00.000Z"));
  expect(result.toJson(),full("Earnings"));
  expect(called,1);
 });
 test("requestWithdrawal HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "POST");
   expect(r.url.path, "/api/v1/withdrawals");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.headers["Idempotency-Key"], "fixture-key-1234567890");
   expect(jsonDecode(r.body), full("WithdrawalRequest"));
   return http.Response(jsonEncode(full("Withdrawal")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.requestWithdrawal(body: WithdrawalRequest.fromJson(full("WithdrawalRequest")), idempotencyKey: "fixture-key-1234567890");
  expect(result.toJson(),full("Withdrawal"));
  expect(called,1);
 });
 test("listWithdrawals HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "GET");
   expect(r.url.path, "/api/v1/withdrawals");
   expect(r.url.queryParameters, {"cursor":"fixture value","limit":"1"});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.body, isEmpty);
   return http.Response(jsonEncode(full("WithdrawalPage")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.listWithdrawals(cursor: "fixture value", limit: 1);
  expect(result.toJson(),full("WithdrawalPage"));
  expect(called,1);
 });
 test("decideWithdrawal HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "POST");
   expect(r.url.path, "/api/v1/withdrawals/12345678-1234-4234-8234-123456789abc/decision");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.headers["Idempotency-Key"], "fixture-key-1234567890");
   expect(r.headers["If-Match"], "\"v1\"");
   expect(jsonDecode(r.body), full("Decision"));
   return http.Response(jsonEncode(full("Withdrawal")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.decideWithdrawal(body: Decision.fromJson(full("Decision")), id: "12345678-1234-4234-8234-123456789abc", idempotencyKey: "fixture-key-1234567890", ifMatch: "\"v1\"");
  expect(result.toJson(),full("Withdrawal"));
  expect(called,1);
 });
 test("listSettlements HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "GET");
   expect(r.url.path, "/api/v1/settlements");
   expect(r.url.queryParameters, {"cursor":"fixture value","limit":"1","status":"fixture value","captainId":"12345678-1234-4234-8234-123456789abc"});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.body, isEmpty);
   return http.Response(jsonEncode(full("SettlementPage")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.listSettlements(cursor: "fixture value", limit: 1, status: "fixture value", captainId: "12345678-1234-4234-8234-123456789abc");
  expect(result.toJson(),full("SettlementPage"));
  expect(called,1);
 });
 test("getSettlement HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "GET");
   expect(r.url.path, "/api/v1/settlements/12345678-1234-4234-8234-123456789abc");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.body, isEmpty);
   return http.Response(jsonEncode(full("Settlement")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.getSettlement(id: "12345678-1234-4234-8234-123456789abc");
  expect(result.toJson(),full("Settlement"));
  expect(called,1);
 });
 test("decideSettlement HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "POST");
   expect(r.url.path, "/api/v1/settlements/12345678-1234-4234-8234-123456789abc/decision");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.headers["Idempotency-Key"], "fixture-key-1234567890");
   expect(r.headers["If-Match"], "\"v1\"");
   expect(jsonDecode(r.body), full("SettlementDecision"));
   return http.Response(jsonEncode(full("Settlement")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.decideSettlement(body: SettlementDecision.fromJson(full("SettlementDecision")), id: "12345678-1234-4234-8234-123456789abc", idempotencyKey: "fixture-key-1234567890", ifMatch: "\"v1\"");
  expect(result.toJson(),full("Settlement"));
  expect(called,1);
 });
 test("listExpenses HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "GET");
   expect(r.url.path, "/api/v1/expenses");
   expect(r.url.queryParameters, {"cursor":"fixture value","limit":"1"});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.body, isEmpty);
   return http.Response(jsonEncode(full("ExpensePage")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.listExpenses(cursor: "fixture value", limit: 1);
  expect(result.toJson(),full("ExpensePage"));
  expect(called,1);
 });
 test("addExpense HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "POST");
   expect(r.url.path, "/api/v1/expenses");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.headers["Idempotency-Key"], "fixture-key-1234567890");
   expect(jsonDecode(r.body), full("ExpenseInput"));
   return http.Response(jsonEncode(full("Expense")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.addExpense(body: ExpenseInput.fromJson(full("ExpenseInput")), idempotencyKey: "fixture-key-1234567890");
  expect(result.toJson(),full("Expense"));
  expect(called,1);
 });
 test("listPromotions HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "GET");
   expect(r.url.path, "/api/v1/promotions");
   expect(r.url.queryParameters, {"cursor":"fixture value","limit":"1"});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.body, isEmpty);
   return http.Response(jsonEncode(full("PromotionPage")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.listPromotions(cursor: "fixture value", limit: 1);
  expect(result.toJson(),full("PromotionPage"));
  expect(called,1);
 });
 test("createPromotion HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "POST");
   expect(r.url.path, "/api/v1/promotions");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.headers["Idempotency-Key"], "fixture-key-1234567890");
   expect(jsonDecode(r.body), full("PromotionInput"));
   return http.Response(jsonEncode(full("Promotion")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.createPromotion(body: PromotionInput.fromJson(full("PromotionInput")), idempotencyKey: "fixture-key-1234567890");
  expect(result.toJson(),full("Promotion"));
  expect(called,1);
 });
 test("updatePromotion HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "PUT");
   expect(r.url.path, "/api/v1/promotions/12345678-1234-4234-8234-123456789abc");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.headers["If-Match"], "\"v1\"");
   expect(jsonDecode(r.body), full("PromotionInput"));
   return http.Response(jsonEncode(full("Promotion")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.updatePromotion(body: PromotionInput.fromJson(full("PromotionInput")), id: "12345678-1234-4234-8234-123456789abc", ifMatch: "\"v1\"");
  expect(result.toJson(),full("Promotion"));
  expect(called,1);
 });
 test("checkCoupon HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "POST");
   expect(r.url.path, "/api/v1/coupons/check");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(jsonDecode(r.body), full("CouponCheck"));
   return http.Response(jsonEncode(full("CouponResult")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.checkCoupon(body: CouponCheck.fromJson(full("CouponCheck")));
  expect(result.toJson(),full("CouponResult"));
  expect(called,1);
 });
 test("getReferral HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "GET");
   expect(r.url.path, "/api/v1/referral");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.body, isEmpty);
   return http.Response(jsonEncode(full("Referral")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.getReferral();
  expect(result.toJson(),full("Referral"));
  expect(called,1);
 });
 test("listIncentives HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "GET");
   expect(r.url.path, "/api/v1/incentives");
   expect(r.url.queryParameters, {"cursor":"fixture value","limit":"1"});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.body, isEmpty);
   return http.Response(jsonEncode(full("IncentivePage")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.listIncentives(cursor: "fixture value", limit: 1);
  expect(result.toJson(),full("IncentivePage"));
  expect(called,1);
 });
 test("listNotifications HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "GET");
   expect(r.url.path, "/api/v1/notifications");
   expect(r.url.queryParameters, {"cursor":"fixture value","limit":"1"});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.body, isEmpty);
   return http.Response(jsonEncode(full("NoticePage")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.listNotifications(cursor: "fixture value", limit: 1);
  expect(result.toJson(),full("NoticePage"));
  expect(called,1);
 });
 test("sendNotification HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "POST");
   expect(r.url.path, "/api/v1/notifications");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.headers["Idempotency-Key"], "fixture-key-1234567890");
   expect(jsonDecode(r.body), full("NoticeConfirmation"));
   return http.Response(jsonEncode(full("Notice")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.sendNotification(body: NoticeConfirmation.fromJson(full("NoticeConfirmation")), idempotencyKey: "fixture-key-1234567890");
  expect(result.toJson(),full("Notice"));
  expect(called,1);
 });
 test("readNotification HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "POST");
   expect(r.url.path, "/api/v1/notifications/12345678-1234-4234-8234-123456789abc/read");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.body, isEmpty);
   return http.Response('', 204, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  await client.readNotification(id: "12345678-1234-4234-8234-123456789abc");
  expect(called,1);
 });
 test("createTicket HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "POST");
   expect(r.url.path, "/api/v1/tickets");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.headers["Idempotency-Key"], "fixture-key-1234567890");
   expect(jsonDecode(r.body), full("TicketInput"));
   return http.Response(jsonEncode(full("Ticket")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.createTicket(body: TicketInput.fromJson(full("TicketInput")), idempotencyKey: "fixture-key-1234567890");
  expect(result.toJson(),full("Ticket"));
  expect(called,1);
 });
 test("listTickets HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "GET");
   expect(r.url.path, "/api/v1/tickets");
   expect(r.url.queryParameters, {"cursor":"fixture value","limit":"1","status":"fixture value","requesterId":"12345678-1234-4234-8234-123456789abc"});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.body, isEmpty);
   return http.Response(jsonEncode(full("TicketPage")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.listTickets(cursor: "fixture value", limit: 1, status: "fixture value", requesterId: "12345678-1234-4234-8234-123456789abc");
  expect(result.toJson(),full("TicketPage"));
  expect(called,1);
 });
 test("getTicket HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "GET");
   expect(r.url.path, "/api/v1/tickets/12345678-1234-4234-8234-123456789abc");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.body, isEmpty);
   return http.Response(jsonEncode(full("Ticket")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.getTicket(id: "12345678-1234-4234-8234-123456789abc");
  expect(result.toJson(),full("Ticket"));
  expect(called,1);
 });
 test("updateTicket HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "PUT");
   expect(r.url.path, "/api/v1/tickets/12345678-1234-4234-8234-123456789abc");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.headers["If-Match"], "\"v1\"");
   expect(jsonDecode(r.body), full("TicketUpdate"));
   return http.Response(jsonEncode(full("Ticket")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.updateTicket(body: TicketUpdate.fromJson(full("TicketUpdate")), id: "12345678-1234-4234-8234-123456789abc", ifMatch: "\"v1\"");
  expect(result.toJson(),full("Ticket"));
  expect(called,1);
 });
 test("addTicketMessage HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "POST");
   expect(r.url.path, "/api/v1/tickets/12345678-1234-4234-8234-123456789abc/messages");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.headers["Idempotency-Key"], "fixture-key-1234567890");
   expect(jsonDecode(r.body), full("MessageInput"));
   return http.Response(jsonEncode(full("TicketMessage")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.addTicketMessage(body: MessageInput.fromJson(full("MessageInput")), id: "12345678-1234-4234-8234-123456789abc", idempotencyKey: "fixture-key-1234567890");
  expect(result.toJson(),full("TicketMessage"));
  expect(called,1);
 });
 test("closeTicket HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "POST");
   expect(r.url.path, "/api/v1/tickets/12345678-1234-4234-8234-123456789abc/close");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.headers["Idempotency-Key"], "fixture-key-1234567890");
   expect(r.headers["If-Match"], "\"v1\"");
   expect(jsonDecode(r.body), full("Reason"));
   return http.Response(jsonEncode(full("Ticket")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.closeTicket(body: Reason.fromJson(full("Reason")), id: "12345678-1234-4234-8234-123456789abc", idempotencyKey: "fixture-key-1234567890", ifMatch: "\"v1\"");
  expect(result.toJson(),full("Ticket"));
  expect(called,1);
 });
 test("getDashboard HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "GET");
   expect(r.url.path, "/api/v1/dashboard");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.body, isEmpty);
   return http.Response(jsonEncode(full("OperationsDashboard")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.getDashboard();
  expect(result.toJson(),full("OperationsDashboard"));
  expect(called,1);
 });
 test("queryReport HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "POST");
   expect(r.url.path, "/api/v1/reports/query");
   expect(r.url.queryParameters, {"cursor":"fixture value","limit":"1"});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(jsonDecode(r.body), full("ReportRequest"));
   return http.Response(jsonEncode(full("ReportRowPage")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.queryReport(body: ReportRequest.fromJson(full("ReportRequest")), cursor: "fixture value", limit: 1);
  expect(result.toJson(),full("ReportRowPage"));
  expect(called,1);
 });
 test("createExport HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "POST");
   expect(r.url.path, "/api/v1/reports/exports");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.headers["Idempotency-Key"], "fixture-key-1234567890");
   expect(jsonDecode(r.body), full("ReportRequest"));
   return http.Response(jsonEncode(full("ExportJob")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.createExport(body: ReportRequest.fromJson(full("ReportRequest")), idempotencyKey: "fixture-key-1234567890");
  expect(result.toJson(),full("ExportJob"));
  expect(called,1);
 });
 test("getExport HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "GET");
   expect(r.url.path, "/api/v1/reports/exports/12345678-1234-4234-8234-123456789abc");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.body, isEmpty);
   return http.Response(jsonEncode(full("ExportJob")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.getExport(id: "12345678-1234-4234-8234-123456789abc");
  expect(result.toJson(),full("ExportJob"));
  expect(called,1);
 });
 test("listEvents HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "GET");
   expect(r.url.path, "/api/v1/events");
   expect(r.url.queryParameters, {"cursor":"fixture value","limit":"1"});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.body, isEmpty);
   return http.Response(jsonEncode(full("LiveEventPage")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.listEvents(cursor: "fixture value", limit: 1);
  expect(result.toJson(),full("LiveEventPage"));
  expect(called,1);
 });
 test("listSettings HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "GET");
   expect(r.url.path, "/api/v1/settings");
   expect(r.url.queryParameters, {"cursor":"fixture value","limit":"1"});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.body, isEmpty);
   return http.Response(jsonEncode(full("SettingPage")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.listSettings(cursor: "fixture value", limit: 1);
  expect(result.toJson(),full("SettingPage"));
  expect(called,1);
 });
 test("updateSetting HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "PUT");
   expect(r.url.path, "/api/v1/settings/fixture-key");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.headers["If-Match"], "\"v1\"");
   expect(jsonDecode(r.body), full("SettingInput"));
   return http.Response(jsonEncode(full("Setting")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.updateSetting(body: SettingInput.fromJson(full("SettingInput")), key: "fixture-key", ifMatch: "\"v1\"");
  expect(result.toJson(),full("Setting"));
  expect(called,1);
 });
 test("listAudit HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "GET");
   expect(r.url.path, "/api/v1/audit");
   expect(r.url.queryParameters, {"cursor":"fixture value","limit":"1"});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.body, isEmpty);
   return http.Response(jsonEncode(full("AuditEventPage")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.listAudit(cursor: "fixture value", limit: 1);
  expect(result.toJson(),full("AuditEventPage"));
  expect(called,1);
 });
 test("systemStatus HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "GET");
   expect(r.url.path, "/api/v1/system/status");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.body, isEmpty);
   return http.Response(jsonEncode(full("SystemStatus")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.systemStatus();
  expect(result.toJson(),full("SystemStatus"));
  expect(called,1);
 });
 test("getCaptainPerformance HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "GET");
   expect(r.url.path, "/api/v1/captains/me/performance");
   expect(r.url.queryParameters, {"from":"2026-12-13T01:00:00.000Z","to":"2026-12-13T01:00:00.000Z"});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.body, isEmpty);
   return http.Response(jsonEncode(full("CaptainPerformance")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.getCaptainPerformance(from: DateTime.parse("2026-12-13T01:00:00.000Z"), to: DateTime.parse("2026-12-13T01:00:00.000Z"));
  expect(result.toJson(),full("CaptainPerformance"));
  expect(called,1);
 });
 test("getTripStartCode HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "GET");
   expect(r.url.path, "/api/v1/trips/12345678-1234-4234-8234-123456789abc/start-code");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.body, isEmpty);
   return http.Response(jsonEncode(full("TripStartCode")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.getTripStartCode(id: "12345678-1234-4234-8234-123456789abc");
  expect(result.toJson(),full("TripStartCode"));
  expect(called,1);
 });
 test("quoteFareOptions HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "POST");
   expect(r.url.path, "/api/v1/fare-quotes/options");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(jsonDecode(r.body), full("FareRequest"));
   return http.Response(jsonEncode(full("FareOptions")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.quoteFareOptions(body: FareRequest.fromJson(full("FareRequest")));
  expect(result.toJson(),full("FareOptions"));
  expect(called,1);
 });
 test("listCaptainLocations HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "GET");
   expect(r.url.path, "/api/v1/captains/locations");
   expect(r.url.queryParameters, {"cursor":"fixture value","limit":"1"});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.body, isEmpty);
   return http.Response(jsonEncode(full("CaptainLocationPage")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.listCaptainLocations(cursor: "fixture value", limit: 1);
  expect(result.toJson(),full("CaptainLocationPage"));
  expect(called,1);
 });
 test("listReceivedRatings HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "GET");
   expect(r.url.path, "/api/v1/captains/me/ratings");
   expect(r.url.queryParameters, {"cursor":"fixture value","limit":"1"});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.body, isEmpty);
   return http.Response(jsonEncode(full("ReceivedRatingPage")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.listReceivedRatings(cursor: "fixture value", limit: 1);
  expect(result.toJson(),full("ReceivedRatingPage"));
  expect(called,1);
 });
 test("createTripContact HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "POST");
   expect(r.url.path, "/api/v1/trips/12345678-1234-4234-8234-123456789abc/contact");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.headers["Idempotency-Key"], "fixture-key-1234567890");
   expect(jsonDecode(r.body), full("ContactTarget"));
   return http.Response(jsonEncode(full("ContactSession")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.createTripContact(body: ContactTarget.fromJson(full("ContactTarget")), id: "12345678-1234-4234-8234-123456789abc", idempotencyKey: "fixture-key-1234567890");
  expect(result.toJson(),full("ContactSession"));
  expect(called,1);
 });
 test("getFleetSnapshot HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "GET");
   expect(r.url.path, "/api/v1/fleet/snapshot");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.body, isEmpty);
   return http.Response(jsonEncode(full("FleetSnapshot")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.getFleetSnapshot();
  expect(result.toJson(),full("FleetSnapshot"));
  expect(called,1);
 });
 test("getFraudReview HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "GET");
   expect(r.url.path, "/api/v1/fraud-reviews/12345678-1234-4234-8234-123456789abc");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.body, isEmpty);
   return http.Response(jsonEncode(full("FraudReview")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.getFraudReview(id: "12345678-1234-4234-8234-123456789abc");
  expect(result.toJson(),full("FraudReview"));
  expect(called,1);
 });
 test("decideFraudReview HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "POST");
   expect(r.url.path, "/api/v1/fraud-reviews/12345678-1234-4234-8234-123456789abc/decision");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.headers["Idempotency-Key"], "fixture-key-1234567890");
   expect(r.headers["If-Match"], "\"v1\"");
   expect(jsonDecode(r.body), full("Decision"));
   return http.Response(jsonEncode(full("FraudReview")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.decideFraudReview(body: Decision.fromJson(full("Decision")), id: "12345678-1234-4234-8234-123456789abc", idempotencyKey: "fixture-key-1234567890", ifMatch: "\"v1\"");
  expect(result.toJson(),full("FraudReview"));
  expect(called,1);
 });
 test("listReconciliations HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "GET");
   expect(r.url.path, "/api/v1/reconciliations");
   expect(r.url.queryParameters, {"cursor":"fixture value","limit":"1"});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.body, isEmpty);
   return http.Response(jsonEncode(full("ReconciliationPage")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.listReconciliations(cursor: "fixture value", limit: 1);
  expect(result.toJson(),full("ReconciliationPage"));
  expect(called,1);
 });
 test("getReconciliation HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "GET");
   expect(r.url.path, "/api/v1/reconciliations/12345678-1234-4234-8234-123456789abc");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.body, isEmpty);
   return http.Response(jsonEncode(full("Reconciliation")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.getReconciliation(id: "12345678-1234-4234-8234-123456789abc");
  expect(result.toJson(),full("Reconciliation"));
  expect(called,1);
 });
 test("decideReconciliation HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "POST");
   expect(r.url.path, "/api/v1/reconciliations/12345678-1234-4234-8234-123456789abc/decision");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.headers["Idempotency-Key"], "fixture-key-1234567890");
   expect(r.headers["If-Match"], "\"v1\"");
   expect(jsonDecode(r.body), full("Decision"));
   return http.Response(jsonEncode(full("Reconciliation")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.decideReconciliation(body: Decision.fromJson(full("Decision")), id: "12345678-1234-4234-8234-123456789abc", idempotencyKey: "fixture-key-1234567890", ifMatch: "\"v1\"");
  expect(result.toJson(),full("Reconciliation"));
  expect(called,1);
 });
 test("listPaymentProviders HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "GET");
   expect(r.url.path, "/api/v1/payment-providers");
   expect(r.url.queryParameters, {"cursor":"fixture value","limit":"1"});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.body, isEmpty);
   return http.Response(jsonEncode(full("PaymentProviderStatusPage")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.listPaymentProviders(cursor: "fixture value", limit: 1);
  expect(result.toJson(),full("PaymentProviderStatusPage"));
  expect(called,1);
 });
 test("getPaymentProvider HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "GET");
   expect(r.url.path, "/api/v1/payment-providers/12345678-1234-4234-8234-123456789abc");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.body, isEmpty);
   return http.Response(jsonEncode(full("PaymentProviderStatus")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.getPaymentProvider(id: "12345678-1234-4234-8234-123456789abc");
  expect(result.toJson(),full("PaymentProviderStatus"));
  expect(called,1);
 });
 test("updatePaymentProvider HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "PUT");
   expect(r.url.path, "/api/v1/payment-providers/12345678-1234-4234-8234-123456789abc");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.headers["Idempotency-Key"], "fixture-key-1234567890");
   expect(r.headers["If-Match"], "\"v1\"");
   expect(jsonDecode(r.body), full("PaymentProviderUpdate"));
   return http.Response(jsonEncode(full("PaymentProviderStatus")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.updatePaymentProvider(body: PaymentProviderUpdate.fromJson(full("PaymentProviderUpdate")), id: "12345678-1234-4234-8234-123456789abc", idempotencyKey: "fixture-key-1234567890", ifMatch: "\"v1\"");
  expect(result.toJson(),full("PaymentProviderStatus"));
  expect(called,1);
 });
 test("health HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "GET");
   expect(r.url.path, "/api/v1/health");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], isNull);
   expect(r.body, isEmpty);
   return http.Response(jsonEncode(full("Health")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.health();
  expect(result.toJson(),full("Health"));
  expect(called,1);
 });
 test("listCities HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "GET");
   expect(r.url.path, "/api/v1/cities");
   expect(r.url.queryParameters, {"cursor":"fixture value","limit":"1"});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.body, isEmpty);
   return http.Response(jsonEncode(full("CityPage")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.listCities(cursor: "fixture value", limit: 1);
  expect(result.toJson(),full("CityPage"));
  expect(called,1);
 });
 test("requestPhoneChange HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "POST");
   expect(r.url.path, "/api/v1/me/phone-change/challenge");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.headers["Idempotency-Key"], "fixture-key-1234567890");
   expect(jsonDecode(r.body), full("PhoneChangeRequest"));
   return http.Response(jsonEncode(full("OtpChallenge")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.requestPhoneChange(body: PhoneChangeRequest.fromJson(full("PhoneChangeRequest")), idempotencyKey: "fixture-key-1234567890");
  expect(result.toJson(),full("OtpChallenge"));
  expect(called,1);
 });
 test("confirmPhoneChange HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "POST");
   expect(r.url.path, "/api/v1/me/phone-change/confirm");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.headers["Idempotency-Key"], "fixture-key-1234567890");
   expect(r.headers["If-Match"], "\"v1\"");
   expect(jsonDecode(r.body), full("PhoneChangeConfirmation"));
   return http.Response(jsonEncode(full("Profile")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.confirmPhoneChange(body: PhoneChangeConfirmation.fromJson(full("PhoneChangeConfirmation")), idempotencyKey: "fixture-key-1234567890", ifMatch: "\"v1\"");
  expect(result.toJson(),full("Profile"));
  expect(called,1);
 });
 test("requestDeletionChallenge HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "POST");
   expect(r.url.path, "/api/v1/me/deletion/challenge");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.headers["Idempotency-Key"], "fixture-key-1234567890");
   expect(r.body, isEmpty);
   return http.Response(jsonEncode(full("OtpChallenge")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.requestDeletionChallenge(idempotencyKey: "fixture-key-1234567890");
  expect(result.toJson(),full("OtpChallenge"));
  expect(called,1);
 });
 test("registerCaptain HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "POST");
   expect(r.url.path, "/api/v1/captains/me/registration");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.headers["Idempotency-Key"], "fixture-key-1234567890");
   expect(jsonDecode(r.body), full("CaptainRegistration"));
   return http.Response(jsonEncode(full("Captain")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.registerCaptain(body: CaptainRegistration.fromJson(full("CaptainRegistration")), idempotencyKey: "fixture-key-1234567890");
  expect(result.toJson(),full("Captain"));
  expect(called,1);
 });
 test("submitCaptainIdentity HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "POST");
   expect(r.url.path, "/api/v1/captains/me/identity");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.headers["Idempotency-Key"], "fixture-key-1234567890");
   expect(jsonDecode(r.body), full("CaptainIdentitySubmission"));
   return http.Response(jsonEncode(full("Captain")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.submitCaptainIdentity(body: CaptainIdentitySubmission.fromJson(full("CaptainIdentitySubmission")), idempotencyKey: "fixture-key-1234567890");
  expect(result.toJson(),full("Captain"));
  expect(called,1);
 });
 test("listCaptainDocuments HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "GET");
   expect(r.url.path, "/api/v1/captains/12345678-1234-4234-8234-123456789abc/documents");
   expect(r.url.queryParameters, {"cursor":"fixture value","limit":"1"});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.body, isEmpty);
   return http.Response(jsonEncode(full("DocumentPage")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.listCaptainDocuments(id: "12345678-1234-4234-8234-123456789abc", cursor: "fixture value", limit: 1);
  expect(result.toJson(),full("DocumentPage"));
  expect(called,1);
 });
 test("changeCaptainAccount HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "POST");
   expect(r.url.path, "/api/v1/captains/12345678-1234-4234-8234-123456789abc/account-actions");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.headers["Idempotency-Key"], "fixture-key-1234567890");
   expect(r.headers["If-Match"], "\"v1\"");
   expect(jsonDecode(r.body), full("AccountAction"));
   return http.Response(jsonEncode(full("Captain")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.changeCaptainAccount(body: AccountAction.fromJson(full("AccountAction")), id: "12345678-1234-4234-8234-123456789abc", idempotencyKey: "fixture-key-1234567890", ifMatch: "\"v1\"");
  expect(result.toJson(),full("Captain"));
  expect(called,1);
 });
 test("changeRiderAccount HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "POST");
   expect(r.url.path, "/api/v1/riders/12345678-1234-4234-8234-123456789abc/account-actions");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.headers["Idempotency-Key"], "fixture-key-1234567890");
   expect(r.headers["If-Match"], "\"v1\"");
   expect(jsonDecode(r.body), full("AccountAction"));
   return http.Response(jsonEncode(full("Profile")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.changeRiderAccount(body: AccountAction.fromJson(full("AccountAction")), id: "12345678-1234-4234-8234-123456789abc", idempotencyKey: "fixture-key-1234567890", ifMatch: "\"v1\"");
  expect(result.toJson(),full("Profile"));
  expect(called,1);
 });
 test("createAttachmentUpload HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "POST");
   expect(r.url.path, "/api/v1/attachments/uploads");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.headers["Idempotency-Key"], "fixture-key-1234567890");
   expect(jsonDecode(r.body), full("FileUploadRequest"));
   return http.Response(jsonEncode(full("UploadTicket")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.createAttachmentUpload(body: FileUploadRequest.fromJson(full("FileUploadRequest")), idempotencyKey: "fixture-key-1234567890");
  expect(result.toJson(),full("UploadTicket"));
  expect(called,1);
 });
 test("getAttachmentAccess HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "GET");
   expect(r.url.path, "/api/v1/attachments/12345678-1234-4234-8234-123456789abc/access");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.body, isEmpty);
   return http.Response(jsonEncode(full("AttachmentAccess")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.getAttachmentAccess(id: "12345678-1234-4234-8234-123456789abc");
  expect(result.toJson(),full("AttachmentAccess"));
  expect(called,1);
 });
 test("requestCategoryApproval HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "POST");
   expect(r.url.path, "/api/v1/vehicle-categories/12345678-1234-4234-8234-123456789abc/approval-requests");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.headers["Idempotency-Key"], "fixture-key-1234567890");
   expect(r.headers["If-Match"], "\"v1\"");
   expect(jsonDecode(r.body), full("VehicleCategoryInput"));
   return http.Response(jsonEncode(full("Approval")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.requestCategoryApproval(body: VehicleCategoryInput.fromJson(full("VehicleCategoryInput")), id: "12345678-1234-4234-8234-123456789abc", idempotencyKey: "fixture-key-1234567890", ifMatch: "\"v1\"");
  expect(result.toJson(),full("Approval"));
  expect(called,1);
 });
 test("listZoneRequests HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "GET");
   expect(r.url.path, "/api/v1/zones/approval-requests");
   expect(r.url.queryParameters, {"cursor":"fixture value","limit":"1"});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.body, isEmpty);
   return http.Response(jsonEncode(full("ZoneProposalPage")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.listZoneRequests(cursor: "fixture value", limit: 1);
  expect(result.toJson(),full("ZoneProposalPage"));
  expect(called,1);
 });
 test("requestZoneApproval HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "POST");
   expect(r.url.path, "/api/v1/zones/approval-requests");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.headers["Idempotency-Key"], "fixture-key-1234567890");
   expect(jsonDecode(r.body), full("ZoneChangeRequest"));
   return http.Response(jsonEncode(full("Approval")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.requestZoneApproval(body: ZoneChangeRequest.fromJson(full("ZoneChangeRequest")), idempotencyKey: "fixture-key-1234567890");
  expect(result.toJson(),full("Approval"));
  expect(called,1);
 });
 test("getRiderWallet HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "GET");
   expect(r.url.path, "/api/v1/riders/12345678-1234-4234-8234-123456789abc/wallet");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.body, isEmpty);
   return http.Response(jsonEncode(full("Wallet")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.getRiderWallet(id: "12345678-1234-4234-8234-123456789abc");
  expect(result.toJson(),full("Wallet"));
  expect(called,1);
 });
 test("redeemReferral HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "POST");
   expect(r.url.path, "/api/v1/referral/redemptions");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(jsonDecode(r.body), full("ReferralRedemption"));
   return http.Response(jsonEncode(full("Referral")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.redeemReferral(body: ReferralRedemption.fromJson(full("ReferralRedemption")));
  expect(result.toJson(),full("Referral"));
  expect(called,1);
 });
 test("listFraudReviews HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "GET");
   expect(r.url.path, "/api/v1/fraud-reviews");
   expect(r.url.queryParameters, {"cursor":"fixture value","limit":"1"});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.body, isEmpty);
   return http.Response(jsonEncode(full("FraudReviewPage")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.listFraudReviews(cursor: "fixture value", limit: 1);
  expect(result.toJson(),full("FraudReviewPage"));
  expect(called,1);
 });
 test("quoteCancellation HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "POST");
   expect(r.url.path, "/api/v1/trips/12345678-1234-4234-8234-123456789abc/cancellation-quote");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(jsonDecode(r.body), full("CancellationRequest"));
   return http.Response(jsonEncode(full("CancellationQuote")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.quoteCancellation(body: CancellationRequest.fromJson(full("CancellationRequest")), id: "12345678-1234-4234-8234-123456789abc");
  expect(result.toJson(),full("CancellationQuote"));
  expect(called,1);
 });
 test("confirmCashReceipt HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "POST");
   expect(r.url.path, "/api/v1/trips/12345678-1234-4234-8234-123456789abc/cash-confirmation");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.headers["Idempotency-Key"], "fixture-key-1234567890");
   expect(r.headers["If-Match"], "\"v1\"");
   expect(r.body, isEmpty);
   return http.Response(jsonEncode(full("TripCashConfirmation")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.confirmCashReceipt(id: "12345678-1234-4234-8234-123456789abc", idempotencyKey: "fixture-key-1234567890", ifMatch: "\"v1\"");
  expect(result.toJson(),full("TripCashConfirmation"));
  expect(called,1);
 });
 test("getTripFinancialSummary HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "GET");
   expect(r.url.path, "/api/v1/trips/12345678-1234-4234-8234-123456789abc/financial-summary");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.body, isEmpty);
   return http.Response(jsonEncode(full("TripFinancialSummary")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.getTripFinancialSummary(id: "12345678-1234-4234-8234-123456789abc");
  expect(result.toJson(),full("TripFinancialSummary"));
  expect(called,1);
 });
 test("listDispatchCandidates HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "GET");
   expect(r.url.path, "/api/v1/trips/12345678-1234-4234-8234-123456789abc/candidates");
   expect(r.url.queryParameters, {"cursor":"fixture value","limit":"1"});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.body, isEmpty);
   return http.Response(jsonEncode(full("DispatchCandidatePage")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.listDispatchCandidates(id: "12345678-1234-4234-8234-123456789abc", cursor: "fixture value", limit: 1);
  expect(result.toJson(),full("DispatchCandidatePage"));
  expect(called,1);
 });
 test("reassignTrip HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "POST");
   expect(r.url.path, "/api/v1/trips/12345678-1234-4234-8234-123456789abc/reassign");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.headers["Idempotency-Key"], "fixture-key-1234567890");
   expect(r.headers["If-Match"], "\"v1\"");
   expect(jsonDecode(r.body), full("TripReassignment"));
   return http.Response(jsonEncode(full("Trip")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.reassignTrip(body: TripReassignment.fromJson(full("TripReassignment")), id: "12345678-1234-4234-8234-123456789abc", idempotencyKey: "fixture-key-1234567890", ifMatch: "\"v1\"");
  expect(result.toJson(),full("Trip"));
  expect(called,1);
 });
 test("getDemandMap HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "GET");
   expect(r.url.path, "/api/v1/demand-map");
   expect(r.url.queryParameters, {"cityId":"12345678-1234-4234-8234-123456789abc"});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.body, isEmpty);
   return http.Response(jsonEncode(full("ZoneDemandMap")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.getDemandMap(cityId: "12345678-1234-4234-8234-123456789abc");
  expect(result.toJson(),full("ZoneDemandMap"));
  expect(called,1);
 });
 test("setHomewardMode HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "PUT");
   expect(r.url.path, "/api/v1/captains/me/homeward-mode");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.headers["If-Match"], "\"v1\"");
   expect(jsonDecode(r.body), full("HomewardMode"));
   return http.Response(jsonEncode(full("HomewardMode")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.setHomewardMode(body: HomewardMode.fromJson(full("HomewardMode")), ifMatch: "\"v1\"");
  expect(result.toJson(),full("HomewardMode"));
  expect(called,1);
 });
 test("getLastShift HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "GET");
   expect(r.url.path, "/api/v1/captains/me/last-shift");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.body, isEmpty);
   return http.Response(jsonEncode(full("ShiftSummary")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.getLastShift();
  expect(result.toJson(),full("ShiftSummary"));
  expect(called,1);
 });
 test("quoteTopUp HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "POST");
   expect(r.url.path, "/api/v1/wallet/top-up-quotes");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(jsonDecode(r.body), full("TopUpQuoteRequest"));
   return http.Response(jsonEncode(full("TopUpQuote")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.quoteTopUp(body: TopUpQuoteRequest.fromJson(full("TopUpQuoteRequest")));
  expect(result.toJson(),full("TopUpQuote"));
  expect(called,1);
 });
 test("quoteTransfer HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "POST");
   expect(r.url.path, "/api/v1/wallet/transfer-quotes");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(jsonDecode(r.body), full("TransferQuoteRequest"));
   return http.Response(jsonEncode(full("TransferQuote")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.quoteTransfer(body: TransferQuoteRequest.fromJson(full("TransferQuoteRequest")));
  expect(result.toJson(),full("TransferQuote"));
  expect(called,1);
 });
 test("listAvailablePaymentProviders HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "GET");
   expect(r.url.path, "/api/v1/payment-providers/available");
   expect(r.url.queryParameters, {"cursor":"fixture value","limit":"1"});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.body, isEmpty);
   return http.Response(jsonEncode(full("RiderPaymentProviderPage")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.listAvailablePaymentProviders(cursor: "fixture value", limit: 1);
  expect(result.toJson(),full("RiderPaymentProviderPage"));
  expect(called,1);
 });
 test("getPaymentReceipt HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "GET");
   expect(r.url.path, "/api/v1/payments/12345678-1234-4234-8234-123456789abc/receipt");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.body, isEmpty);
   return http.Response(jsonEncode(full("PaymentReceipt")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.getPaymentReceipt(id: "12345678-1234-4234-8234-123456789abc");
  expect(result.toJson(),full("PaymentReceipt"));
  expect(called,1);
 });
 test("listPayoutMethods HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "GET");
   expect(r.url.path, "/api/v1/payout-methods");
   expect(r.url.queryParameters, {"cursor":"fixture value","limit":"1"});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.body, isEmpty);
   return http.Response(jsonEncode(full("PayoutMethodPage")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.listPayoutMethods(cursor: "fixture value", limit: 1);
  expect(result.toJson(),full("PayoutMethodPage"));
  expect(called,1);
 });
 test("createPayoutMethod HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "POST");
   expect(r.url.path, "/api/v1/payout-methods");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.headers["Idempotency-Key"], "fixture-key-1234567890");
   expect(jsonDecode(r.body), full("PayoutMethodInput"));
   return http.Response(jsonEncode(full("PayoutMethod")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.createPayoutMethod(body: PayoutMethodInput.fromJson(full("PayoutMethodInput")), idempotencyKey: "fixture-key-1234567890");
  expect(result.toJson(),full("PayoutMethod"));
  expect(called,1);
 });
 test("updatePayoutMethod HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "PUT");
   expect(r.url.path, "/api/v1/payout-methods/12345678-1234-4234-8234-123456789abc");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.headers["If-Match"], "\"v1\"");
   expect(jsonDecode(r.body), full("PayoutMethodInput"));
   return http.Response(jsonEncode(full("PayoutMethod")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.updatePayoutMethod(body: PayoutMethodInput.fromJson(full("PayoutMethodInput")), id: "12345678-1234-4234-8234-123456789abc", ifMatch: "\"v1\"");
  expect(result.toJson(),full("PayoutMethod"));
  expect(called,1);
 });
 test("getWithdrawal HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "GET");
   expect(r.url.path, "/api/v1/withdrawals/12345678-1234-4234-8234-123456789abc");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.body, isEmpty);
   return http.Response(jsonEncode(full("Withdrawal")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.getWithdrawal(id: "12345678-1234-4234-8234-123456789abc");
  expect(result.toJson(),full("Withdrawal"));
  expect(called,1);
 });
 test("deleteExpense HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "DELETE");
   expect(r.url.path, "/api/v1/expenses/12345678-1234-4234-8234-123456789abc");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.body, isEmpty);
   return http.Response('', 204, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  await client.deleteExpense(id: "12345678-1234-4234-8234-123456789abc");
  expect(called,1);
 });
 test("getExpenseSummary HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "GET");
   expect(r.url.path, "/api/v1/expenses/summary");
   expect(r.url.queryParameters, {"from":"2026-12-13T01:00:00.000Z","to":"2026-12-13T01:00:00.000Z"});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.body, isEmpty);
   return http.Response(jsonEncode(full("ExpenseSummary")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.getExpenseSummary(from: DateTime.parse("2026-12-13T01:00:00.000Z"), to: DateTime.parse("2026-12-13T01:00:00.000Z"));
  expect(result.toJson(),full("ExpenseSummary"));
  expect(called,1);
 });
 test("registerPushDevice HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "PUT");
   expect(r.url.path, "/api/v1/notifications/devices/current");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(jsonDecode(r.body), full("PushDeviceInput"));
   return http.Response('', 204, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  await client.registerPushDevice(body: PushDeviceInput.fromJson(full("PushDeviceInput")));
  expect(called,1);
 });
 test("assignIncident HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "POST");
   expect(r.url.path, "/api/v1/incidents/12345678-1234-4234-8234-123456789abc/assignment");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.headers["Idempotency-Key"], "fixture-key-1234567890");
   expect(r.headers["If-Match"], "\"v1\"");
   expect(jsonDecode(r.body), full("IncidentAssignment"));
   return http.Response(jsonEncode(full("Incident")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.assignIncident(body: IncidentAssignment.fromJson(full("IncidentAssignment")), id: "12345678-1234-4234-8234-123456789abc", idempotencyKey: "fixture-key-1234567890", ifMatch: "\"v1\"");
  expect(result.toJson(),full("Incident"));
  expect(called,1);
 });
 test("previewNotification HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "POST");
   expect(r.url.path, "/api/v1/notifications/preview");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(jsonDecode(r.body), full("NoticeInput"));
   return http.Response(jsonEncode(full("NoticePreview")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.previewNotification(body: NoticeInput.fromJson(full("NoticeInput")));
  expect(result.toJson(),full("NoticePreview"));
  expect(called,1);
 });
 test("listStaffRoles HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "GET");
   expect(r.url.path, "/api/v1/staff/roles");
   expect(r.url.queryParameters, {"cursor":"fixture value","limit":"1"});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.body, isEmpty);
   return http.Response(jsonEncode(full("StaffRolePage")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.listStaffRoles(cursor: "fixture value", limit: 1);
  expect(result.toJson(),full("StaffRolePage"));
  expect(called,1);
 });
 test("updateStaffRole HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "PUT");
   expect(r.url.path, "/api/v1/staff/roles/12345678-1234-4234-8234-123456789abc");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.headers["If-Match"], "\"v1\"");
   expect(jsonDecode(r.body), full("StaffRoleInput"));
   return http.Response(jsonEncode(full("StaffRole")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.updateStaffRole(body: StaffRoleInput.fromJson(full("StaffRoleInput")), id: "12345678-1234-4234-8234-123456789abc", ifMatch: "\"v1\"");
  expect(result.toJson(),full("StaffRole"));
  expect(called,1);
 });
 test("getSecurityPolicy HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "GET");
   expect(r.url.path, "/api/v1/security/policy");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.body, isEmpty);
   return http.Response(jsonEncode(full("SecurityPolicy")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.getSecurityPolicy();
  expect(result.toJson(),full("SecurityPolicy"));
  expect(called,1);
 });
 test("updateSecurityPolicy HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "PUT");
   expect(r.url.path, "/api/v1/security/policy");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.headers["Idempotency-Key"], "fixture-key-1234567890");
   expect(r.headers["If-Match"], "\"v1\"");
   expect(jsonDecode(r.body), full("SecurityPolicyInput"));
   return http.Response(jsonEncode(full("SecurityPolicy")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.updateSecurityPolicy(body: SecurityPolicyInput.fromJson(full("SecurityPolicyInput")), idempotencyKey: "fixture-key-1234567890", ifMatch: "\"v1\"");
  expect(result.toJson(),full("SecurityPolicy"));
  expect(called,1);
 });
 test("getReportSummary HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "POST");
   expect(r.url.path, "/api/v1/reports/summary");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(jsonDecode(r.body), full("ReportRequest"));
   return http.Response(jsonEncode(full("ReportSummary")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.getReportSummary(body: ReportRequest.fromJson(full("ReportRequest")));
  expect(result.toJson(),full("ReportSummary"));
  expect(called,1);
 });
 test("getDemandForecast HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "GET");
   expect(r.url.path, "/api/v1/demand-forecast");
   expect(r.url.queryParameters, {"cityId":"12345678-1234-4234-8234-123456789abc"});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.body, isEmpty);
   return http.Response(jsonEncode(full("DemandForecast")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.getDemandForecast(cityId: "12345678-1234-4234-8234-123456789abc");
  expect(result.toJson(),full("DemandForecast"));
  expect(called,1);
 });
 test("getAuditDetail HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "GET");
   expect(r.url.path, "/api/v1/audit/12345678-1234-4234-8234-123456789abc");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.body, isEmpty);
   return http.Response(jsonEncode(full("AuditDetail")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.getAuditDetail(id: "12345678-1234-4234-8234-123456789abc");
  expect(result.toJson(),full("AuditDetail"));
  expect(called,1);
 });
 test("getTripEvents HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "GET");
   expect(r.url.path, "/api/v1/trips/12345678-1234-4234-8234-123456789abc/events");
   expect(r.url.queryParameters, {"cursor":"fixture value","limit":"1"});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.body, isEmpty);
   return http.Response(jsonEncode(full("TripStatusEventPage")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.getTripEvents(id: "12345678-1234-4234-8234-123456789abc", cursor: "fixture value", limit: 1);
  expect(result.toJson(),full("TripStatusEventPage"));
  expect(called,1);
 });
 test("activateStaff HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "POST");
   expect(r.url.path, "/api/v1/auth/admin/activate");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], isNull);
   expect(jsonDecode(r.body), full("StaffActivationRequest"));
   return http.Response(jsonEncode(full("StaffActivation")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.activateStaff(body: StaffActivationRequest.fromJson(full("StaffActivationRequest")));
  expect(result.toJson(),full("StaffActivation"));
  expect(called,1);
 });
 test("requestPricingApproval HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "POST");
   expect(r.url.path, "/api/v1/pricing-rules/12345678-1234-4234-8234-123456789abc/approval-requests");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.headers["Idempotency-Key"], "fixture-key-1234567890");
   expect(r.headers["If-Match"], "\"v1\"");
   expect(jsonDecode(r.body), full("PricingRuleInput"));
   return http.Response(jsonEncode(full("Approval")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.requestPricingApproval(body: PricingRuleInput.fromJson(full("PricingRuleInput")), id: "12345678-1234-4234-8234-123456789abc", idempotencyKey: "fixture-key-1234567890", ifMatch: "\"v1\"");
  expect(result.toJson(),full("Approval"));
  expect(called,1);
 });
 test("getAnalyticsSummary HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "GET");
   expect(r.url.path, "/api/v1/dashboard/analytics");
   expect(r.url.queryParameters, {"cityId":"12345678-1234-4234-8234-123456789abc","from":"2026-12-13T01:00:00.000Z","to":"2026-12-13T01:00:00.000Z"});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.body, isEmpty);
   return http.Response(jsonEncode(full("AnalyticsSummary")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.getAnalyticsSummary(cityId: "12345678-1234-4234-8234-123456789abc", from: DateTime.parse("2026-12-13T01:00:00.000Z"), to: DateTime.parse("2026-12-13T01:00:00.000Z"));
  expect(result.toJson(),full("AnalyticsSummary"));
  expect(called,1);
 });
 test("getFinancialDashboard HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "GET");
   expect(r.url.path, "/api/v1/dashboard/financial");
   expect(r.url.queryParameters, {"cityId":"12345678-1234-4234-8234-123456789abc","from":"2026-12-13T01:00:00.000Z","to":"2026-12-13T01:00:00.000Z"});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.body, isEmpty);
   return http.Response(jsonEncode(full("FinancialDashboard")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.getFinancialDashboard(cityId: "12345678-1234-4234-8234-123456789abc", from: DateTime.parse("2026-12-13T01:00:00.000Z"), to: DateTime.parse("2026-12-13T01:00:00.000Z"));
  expect(result.toJson(),full("FinancialDashboard"));
  expect(called,1);
 });
 test("getTripReport HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "POST");
   expect(r.url.path, "/api/v1/reports/trips/summary");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(jsonDecode(r.body), full("ReportFilter"));
   return http.Response(jsonEncode(full("TripReportSummary")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.getTripReport(body: ReportFilter.fromJson(full("ReportFilter")));
  expect(result.toJson(),full("TripReportSummary"));
  expect(called,1);
 });
 test("getRevenueReport HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "POST");
   expect(r.url.path, "/api/v1/reports/revenue/summary");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(jsonDecode(r.body), full("ReportFilter"));
   return http.Response(jsonEncode(full("RevenueReportSummary")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.getRevenueReport(body: ReportFilter.fromJson(full("ReportFilter")));
  expect(result.toJson(),full("RevenueReportSummary"));
  expect(called,1);
 });
 test("getCaptainReport HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "POST");
   expect(r.url.path, "/api/v1/reports/captains/summary");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(jsonDecode(r.body), full("ReportFilter"));
   return http.Response(jsonEncode(full("CaptainReportSummary")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.getCaptainReport(body: ReportFilter.fromJson(full("ReportFilter")));
  expect(result.toJson(),full("CaptainReportSummary"));
  expect(called,1);
 });
 test("getRiderReport HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "POST");
   expect(r.url.path, "/api/v1/reports/riders/summary");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(jsonDecode(r.body), full("ReportFilter"));
   return http.Response(jsonEncode(full("RiderReportSummary")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.getRiderReport(body: ReportFilter.fromJson(full("ReportFilter")));
  expect(result.toJson(),full("RiderReportSummary"));
  expect(called,1);
 });
 test("getPaymentReport HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "POST");
   expect(r.url.path, "/api/v1/reports/payments/summary");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(jsonDecode(r.body), full("ReportFilter"));
   return http.Response(jsonEncode(full("PaymentReportSummary")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.getPaymentReport(body: ReportFilter.fromJson(full("ReportFilter")));
  expect(result.toJson(),full("PaymentReportSummary"));
  expect(called,1);
 });
 test("getFleetManagementSummary HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "GET");
   expect(r.url.path, "/api/v1/captains/summary");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.body, isEmpty);
   return http.Response(jsonEncode(full("FleetManagementSummary")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.getFleetManagementSummary();
  expect(result.toJson(),full("FleetManagementSummary"));
  expect(called,1);
 });
 test("getVehicleFleetSummary HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "GET");
   expect(r.url.path, "/api/v1/vehicles/summary");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.body, isEmpty);
   return http.Response(jsonEncode(full("VehicleFleetSummary")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.getVehicleFleetSummary();
  expect(result.toJson(),full("VehicleFleetSummary"));
  expect(called,1);
 });
 test("getSafetySummary HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "GET");
   expect(r.url.path, "/api/v1/incidents/summary");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.body, isEmpty);
   return http.Response(jsonEncode(full("SafetySummary")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.getSafetySummary();
  expect(result.toJson(),full("SafetySummary"));
  expect(called,1);
 });
 test("getSupportSummary HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "GET");
   expect(r.url.path, "/api/v1/tickets/summary");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.body, isEmpty);
   return http.Response(jsonEncode(full("SupportSummary")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.getSupportSummary();
  expect(result.toJson(),full("SupportSummary"));
  expect(called,1);
 });
 test("getPaymentOperationsSummary HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "GET");
   expect(r.url.path, "/api/v1/payments/summary");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.body, isEmpty);
   return http.Response(jsonEncode(full("PaymentOperationsSummary")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.getPaymentOperationsSummary();
  expect(result.toJson(),full("PaymentOperationsSummary"));
  expect(called,1);
 });
 test("getMapContext HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "POST");
   expect(r.url.path, "/api/v1/locations/context");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(jsonDecode(r.body), full("GeoPoint"));
   return http.Response(jsonEncode(full("MapContext")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.getMapContext(body: GeoPoint.fromJson(full("GeoPoint")));
  expect(result.toJson(),full("MapContext"));
  expect(called,1);
 });
 test("getSupportContact HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "GET");
   expect(r.url.path, "/api/v1/support/contact");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.body, isEmpty);
   return http.Response(jsonEncode(full("SupportContact")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.getSupportContact();
  expect(result.toJson(),full("SupportContact"));
  expect(called,1);
 });
 test("getTripRoute HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "GET");
   expect(r.url.path, "/api/v1/trips/12345678-1234-4234-8234-123456789abc/route");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.body, isEmpty);
   return http.Response(jsonEncode(full("TripRoute")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.getTripRoute(id: "12345678-1234-4234-8234-123456789abc");
  expect(result.toJson(),full("TripRoute"));
  expect(called,1);
 });
 test("completeAttachmentUpload HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "POST");
   expect(r.url.path, "/api/v1/attachments/uploads/12345678-1234-4234-8234-123456789abc/complete");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.headers["Idempotency-Key"], "fixture-key-1234567890");
   expect(r.body, isEmpty);
   return http.Response(jsonEncode(full("UploadState")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.completeAttachmentUpload(id: "12345678-1234-4234-8234-123456789abc", idempotencyKey: "fixture-key-1234567890");
  expect(result.toJson(),full("UploadState"));
  expect(called,1);
 });
 test("getAttachmentUploadState HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "GET");
   expect(r.url.path, "/api/v1/attachments/uploads/12345678-1234-4234-8234-123456789abc");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.body, isEmpty);
   return http.Response(jsonEncode(full("UploadState")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.getAttachmentUploadState(id: "12345678-1234-4234-8234-123456789abc");
  expect(result.toJson(),full("UploadState"));
  expect(called,1);
 });
 test("completeDocumentUpload HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "POST");
   expect(r.url.path, "/api/v1/captains/me/documents/uploads/12345678-1234-4234-8234-123456789abc/complete");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.headers["Idempotency-Key"], "fixture-key-1234567890");
   expect(r.body, isEmpty);
   return http.Response(jsonEncode(full("UploadState")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.completeDocumentUpload(id: "12345678-1234-4234-8234-123456789abc", idempotencyKey: "fixture-key-1234567890");
  expect(result.toJson(),full("UploadState"));
  expect(called,1);
 });
 test("getDocumentUploadState HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "GET");
   expect(r.url.path, "/api/v1/captains/me/documents/uploads/12345678-1234-4234-8234-123456789abc");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.body, isEmpty);
   return http.Response(jsonEncode(full("UploadState")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.getDocumentUploadState(id: "12345678-1234-4234-8234-123456789abc");
  expect(result.toJson(),full("UploadState"));
  expect(called,1);
 });
 test("resolveSharedTrip HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "GET");
   expect(r.url.path, "/api/v1/shared-trip");
   expect(r.url.queryParameters, {"token":"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa"});
   expect(r.headers['Authorization'], isNull);
   expect(r.body, isEmpty);
   return http.Response(jsonEncode(full("SharedTripSnapshot")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.resolveSharedTrip(token: "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa");
  expect(result.toJson(),full("SharedTripSnapshot"));
  expect(called,1);
 });
 test("getApproval HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "GET");
   expect(r.url.path, "/api/v1/approvals/12345678-1234-4234-8234-123456789abc");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.body, isEmpty);
   return http.Response(jsonEncode(full("Approval")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.getApproval(id: "12345678-1234-4234-8234-123456789abc");
  expect(result.toJson(),full("Approval"));
  expect(called,1);
 });
 test("requestSettlementApproval HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "POST");
   expect(r.url.path, "/api/v1/settlements/12345678-1234-4234-8234-123456789abc/approval-requests");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.headers["Idempotency-Key"], "fixture-key-1234567890");
   expect(r.headers["If-Match"], "\"v1\"");
   expect(jsonDecode(r.body), full("SettlementDecision"));
   return http.Response(jsonEncode(full("Approval")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.requestSettlementApproval(body: SettlementDecision.fromJson(full("SettlementDecision")), id: "12345678-1234-4234-8234-123456789abc", idempotencyKey: "fixture-key-1234567890", ifMatch: "\"v1\"");
  expect(result.toJson(),full("Approval"));
  expect(called,1);
 });
 test("requestRefundApproval HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "POST");
   expect(r.url.path, "/api/v1/refunds/approval-requests");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.headers["Idempotency-Key"], "fixture-key-1234567890");
   expect(jsonDecode(r.body), full("RefundRequest"));
   return http.Response(jsonEncode(full("Approval")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.requestRefundApproval(body: RefundRequest.fromJson(full("RefundRequest")), idempotencyKey: "fixture-key-1234567890");
  expect(result.toJson(),full("Approval"));
  expect(called,1);
 });
 test("requestCaptainAccountApproval HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "POST");
   expect(r.url.path, "/api/v1/captains/12345678-1234-4234-8234-123456789abc/approval-requests");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.headers["Idempotency-Key"], "fixture-key-1234567890");
   expect(r.headers["If-Match"], "\"v1\"");
   expect(jsonDecode(r.body), full("AccountAction"));
   return http.Response(jsonEncode(full("Approval")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.requestCaptainAccountApproval(body: AccountAction.fromJson(full("AccountAction")), id: "12345678-1234-4234-8234-123456789abc", idempotencyKey: "fixture-key-1234567890", ifMatch: "\"v1\"");
  expect(result.toJson(),full("Approval"));
  expect(called,1);
 });
 test("requestRiderAccountApproval HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "POST");
   expect(r.url.path, "/api/v1/riders/12345678-1234-4234-8234-123456789abc/approval-requests");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.headers["Idempotency-Key"], "fixture-key-1234567890");
   expect(r.headers["If-Match"], "\"v1\"");
   expect(jsonDecode(r.body), full("AccountAction"));
   return http.Response(jsonEncode(full("Approval")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.requestRiderAccountApproval(body: AccountAction.fromJson(full("AccountAction")), id: "12345678-1234-4234-8234-123456789abc", idempotencyKey: "fixture-key-1234567890", ifMatch: "\"v1\"");
  expect(result.toJson(),full("Approval"));
  expect(called,1);
 });
 test("requestReconciliationApproval HTTP contract", () async {
  var called=0;
  final transport=MockClient((r) async {
   called++;
   expect(r.method, "POST");
   expect(r.url.path, "/api/v1/reconciliations/12345678-1234-4234-8234-123456789abc/approval-requests");
   expect(r.url.queryParameters, {});
   expect(r.headers['Authorization'], 'Bearer fixture-token');
   expect(r.headers["Idempotency-Key"], "fixture-key-1234567890");
   expect(r.headers["If-Match"], "\"v1\"");
   expect(jsonDecode(r.body), full("Decision"));
   return http.Response(jsonEncode(full("Approval")), 200, headers: {'content-type':'application/json'});
  });
  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');
  final result=await client.requestReconciliationApproval(body: Decision.fromJson(full("Decision")), id: "12345678-1234-4234-8234-123456789abc", idempotencyKey: "fixture-key-1234567890", ifMatch: "\"v1\"");
  expect(result.toJson(),full("Approval"));
  expect(called,1);
 });
}
