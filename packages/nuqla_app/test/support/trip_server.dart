import 'dart:convert';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';

String uuid(int n) => '00000000-0000-4000-8000-${n.toString().padLeft(12, '0')}';

const riderId = '11111111-1111-4111-8111-111111111111';
const captainId = '22222222-2222-4222-8222-222222222222';
const rivalId = '33333333-3333-4333-8333-333333333333';
const cashId = '8434293b-ae71-4edc-b9fa-1b9348ae078e';
const cash = PaymentMethod(id: cashId, kind: 'cash', label: 'نقداً', enabled: true);
final pickup = Address(id: uuid(901), label: 'نقطة الانطلاق', formattedAddress: 'شارع الزبيري',
    point: const GeoPoint(latitude: 15.34, longitude: 44.21));
final destination = Address(id: uuid(902), label: 'الوجهة', formattedAddress: 'شارع حدة',
    point: const GeoPoint(latitude: 15.31, longitude: 44.19));

/// One request the server answered, as the apps sent it.
final class Call {
  Call(this.actor, this.operation, this.key, this.ifMatch, this.body);
  final String actor, operation;
  final String? key, ifMatch;
  final Map<String, dynamic>? body;
}

final class _Stored {
  _Stored(this.fingerprint, this.status, this.body);
  final String fingerprint;
  final int status;
  final String body;
}

/// A small stateful stand-in for the NUQLA trip API. It keeps the rules the
/// real server keeps for the apps: each actor sees only its own trips, every
/// change needs the current version in If-Match, a repeated Idempotency-Key
/// replays the first answer, and a reused key with other data is refused.
/// Nothing is scripted per step: the trip moves only by the apps' requests.
final class TripServer {
  TripServer({this.startCode = '482913', this.meters = 3200, this.fareMinor = 165000, this.discountMinor = 0});

  final String startCode;
  final int meters, fareMinor, discountMinor;
  static const tokens = {'rider-token': riderId, 'captain-token': captainId, 'rival-token': rivalId};

  final now = DateTime.now().toUtc();
  late final quote = FareQuote(id: uuid(1), categoryId: uuid(2), categoryName: 'اقتصادي', seats: 4,
      amount: const Money(minorUnits: 150000, currency: 'YER'), distanceMeters: 3000, durationSeconds: 420,
      pickupEtaMinSeconds: 60, pickupEtaMaxSeconds: 120, available: true,
      expiresAt: now.add(const Duration(minutes: 5)), tariffVersion: 1);

  final calls = <Call>[];
  final _idempotency = <String, _Stored>{};

  /// Operations whose next successful answer is lost on the way back: the
  /// server commits, the app sees a dropped connection.
  final loseReply = <String>{};

  /// Operations refused once with this status and problem code, before anything changes.
  final refuseOnce = <String, (int, String)>{};

  // The one trip of this world.
  String? tripId;
  String status = 'none';
  int version = 0;
  String? captain;
  String paymentStatus = 'pending';
  String? cancellationReason;
  DateTime? arrivedAt, startedAt, completedAt;
  final timeline = <TripStatusEvent>[];
  int offerVersion = 3;
  String? offerTakenBy;
  bool offerRejected = false;
  int startAttempts = 0;
  int bookings = 0, assignments = 0, completions = 0, cashConfirmations = 0, cancellations = 0;
  String? cancellationQuoteId;

  /// A server fault: trips are returned to anyone who asks, owner or not.
  bool leakTrips = false;

  String get offerId => uuid(500);

  late final client = MockClient(_handle);

  NuqlaClient clientFor(String token) => NuqlaClient(baseUri: Uri.parse('https://api.test'),
      accessToken: () async => token, transport: client);

  Iterable<Call> callsFor(String operation) => calls.where((c) => c.operation == operation);

  int get dueMinor => fareMinor - (discountMinor > fareMinor ? fareMinor : discountMinor);

  Trip trip() {
    final assigned = captain != null;
    return Trip(
      id: tripId!, referenceNumber: 'NU-TEST-1', riderId: riderId,
      rider: const TripParty(id: riderId, displayName: 'راكب'),
      captainId: captain,
      captain: assigned ? TripParty(id: captain!, displayName: 'كابتن') : null,
      vehicle: assigned ? const TripVehicle(make: 'Toyota', model: 'Corolla', color: 'أبيض',
          plate: 'ص 1234', categoryName: 'اقتصادي', seats: 4) : null,
      paymentMethod: cash, timeline: List.of(timeline), bookedAt: now, status: status,
      pickup: pickup, destination: destination, quote: quote,
      finalFare: status == 'completed' ? Money(minorUnits: fareMinor, currency: 'YER') : null,
      discount: discountMinor > 0 ? Money(minorUnits: discountMinor, currency: 'YER') : null,
      paymentStatus: paymentStatus, version: version, updatedAt: now,
      completedAt: completedAt, arrivedAt: arrivedAt, startedAt: startedAt,
      actualDistanceMeters: status == 'completed' ? meters : null,
      actualDurationSeconds: status == 'completed' ? 540 : null,
      cancellationReasonCode: cancellationReason,
    );
  }

  void _move(String next) {
    status = next; version++;
    timeline.add(TripStatusEvent(status: next, occurredAt: DateTime.now().toUtc()));
  }

  http.Response _json(Object? value, [int status = 200]) => http.Response(
      value == null ? '' : jsonEncode(value), status,
      headers: {'content-type': 'application/json; charset=utf-8'});

  http.Response _problem(int status, String code) => http.Response(
      jsonEncode(Problem(typeValue: 'https://api.test/errors/$code', title: code, status: status,
          code: code, traceId: 'trace').toJson()), status,
      headers: {'content-type': 'application/problem+json; charset=utf-8'});

  bool _owns(String actor) => tripId != null && (actor == riderId || actor == captain);

  Future<http.Response> _handle(http.Request r) async {
    final token = r.headers['authorization']?.replaceFirst('Bearer ', '');
    final actor = tokens[token];
    if (actor == null) return _problem(401, 'unauthorized');
    final path = r.url.path;
    final segments = r.url.pathSegments;
    final body = r.body.isEmpty ? null : jsonDecode(r.body) as Map<String, dynamic>;
    final key = r.headers['idempotency-key'];
    final ifMatch = r.headers['if-match'];
    final operation = _operation(r.method, segments, body);
    calls.add(Call(actor, operation, key, ifMatch, body));

    if (r.method == 'GET') return _read(actor, path, segments, r.url.queryParameters);

    // Replay: the same key from the same actor returns the first answer, unless the data differs.
    final fingerprint = '${r.method} $path $ifMatch ${r.body}';
    final storeKey = '$actor|$key';
    final stored = key == null ? null : _idempotency[storeKey];
    if (stored != null) {
      if (stored.fingerprint != fingerprint) return _problem(409, 'idempotency_conflict');
      return _answer(operation, http.Response(stored.body, stored.status,
          headers: {'content-type': 'application/json; charset=utf-8'}));
    }
    final refusal = refuseOnce.remove(operation);
    if (refusal != null) return _problem(refusal.$1, refusal.$2);
    final response = _write(actor, operation, segments, body, ifMatch);
    if (key != null && response.statusCode < 300) {
      _idempotency[storeKey] = _Stored(fingerprint, response.statusCode, response.body);
    }
    return _answer(operation, response);
  }

  http.Response _answer(String operation, http.Response response) {
    if (response.statusCode < 300 && loseReply.remove(operation)) {
      throw http.ClientException('Connection closed before the reply arrived');
    }
    return response;
  }

  String _operation(String method, List<String> s, Map<String, dynamic>? body) {
    if (method == 'GET') return 'read';
    if (s.length == 3 && s[2] == 'trips') return 'book';
    if (s.length == 5 && s[2] == 'offers') return s[4];
    if (s.length == 5 && s[4] == 'actions') return body?['action'] as String? ?? 'unknown';
    if (s.length == 5 && s[4] == 'cash-confirmation') return 'cash';
    if (s.length == 5 && s[4] == 'cancellation-quote') return 'cancellationQuote';
    return 'unknown';
  }

  http.Response _read(String actor, String path, List<String> s, Map<String, String> query) {
    if (path == '/api/v1/captains/me') {
      if (actor == riderId) return _problem(403, 'forbidden');
      final busy = captain == actor && ['assigned', 'arriving', 'arrived', 'inProgress'].contains(status);
      return _json(Captain(id: actor, fullName: 'كابتن', phone: '+967770000000', status: 'approved',
          availability: busy ? 'busy' : 'online', version: version + 1).toJson());
    }
    if (path == '/api/v1/payment-methods') return _json(const PaymentMethodPage(items: [cash]).toJson());
    if (path == '/api/v1/offers') {
      final visible = actor != riderId && status == 'searching' && offerTakenBy == null && !offerRejected;
      return _json(TripOfferPage(items: [
        if (visible) TripOffer(id: offerId, tripId: tripId!, pickup: pickup, destination: destination,
            categoryName: 'اقتصادي', pickupDistanceMeters: 900, pickupEtaSeconds: 120,
            estimatedEarnings: const Money(minorUnits: 131250, currency: 'YER'),
            expiresAt: DateTime.now().toUtc().add(const Duration(minutes: 2)), version: offerVersion),
      ]).toJson());
    }
    if (path == '/api/v1/trips') {
      final wanted = query['status'];
      return _json(TripPage(items: [if (_owns(actor) && status == wanted) trip()]).toJson());
    }
    if (s.length >= 4 && s[2] == 'trips') {
      if (s[3] != tripId || !(_owns(actor) || leakTrips)) return _problem(404, 'not_found');
      if (s.length == 4) return _json(trip().toJson());
      if (s[4] == 'start-code') {
        if (actor != riderId || status != 'arrived') return _problem(409, 'state_conflict');
        return _json(TripStartCode(code: startCode,
            expiresAt: DateTime.now().toUtc().add(const Duration(minutes: 5))).toJson());
      }
      if (s[4] == 'receipt') {
        if (actor != riderId || status != 'completed') return _problem(409, 'state_conflict');
        return _json(TripReceipt(tripId: tripId!, receiptNumber: 'R-1',
            fare: Money(minorUnits: fareMinor, currency: 'YER'),
            waitingFee: const Money(minorUnits: 0, currency: 'YER'),
            tip: const Money(minorUnits: 0, currency: 'YER'),
            discount: Money(minorUnits: fareMinor - dueMinor, currency: 'YER'),
            paid: Money(minorUnits: dueMinor, currency: 'YER'),
            paymentMethod: cash, issuedAt: completedAt!).toJson());
      }
    }
    throw StateError('Unexpected read $path');
  }

  bool _version(String? ifMatch, int expected) => ifMatch == '"$expected"';

  http.Response _write(String actor, String operation, List<String> s, Map<String, dynamic>? body, String? ifMatch) {
    switch (operation) {
      case 'book':
        if (actor != riderId) return _problem(403, 'forbidden');
        final request = BookingRequest.fromJson(body!);
        if (request.quoteId != quote.id || request.paymentMethodId != cashId) return _problem(409, 'state_conflict');
        if (tripId != null && !['completed', 'cancelled', 'noShow'].contains(status)) {
          return _problem(409, 'state_conflict');
        }
        tripId = uuid(100 + ++bookings);
        version = 0; captain = null; paymentStatus = 'pending'; timeline.clear();
        offerTakenBy = null; offerRejected = false;
        _move('searching');
        return _json(trip().toJson());
      case 'accept':
      case 'reject':
        if (s[3] != offerId || status != 'searching') return _problem(409, 'state_conflict');
        if (offerTakenBy != null && offerTakenBy != actor) return _problem(409, 'offer_already_taken');
        if (!_version(ifMatch, offerVersion)) return _problem(412, 'version_conflict');
        if (operation == 'reject') { offerRejected = true; return _json(null, 204); }
        offerTakenBy = actor; captain = actor; assignments++;
        _move('assigned');
        return _json(trip().toJson());
      case 'cancellationQuote':
        if (actor != riderId || s[3] != tripId) return _problem(404, 'not_found');
        if (!['searching', 'assigned', 'arriving', 'arrived'].contains(status)) {
          return _problem(409, 'invalid_trip_transition');
        }
        cancellationQuoteId = uuid(700 + version);
        return _json(CancellationQuote(id: cancellationQuoteId!, tripId: tripId!,
            reasonCode: body!['reasonCode'] as String, fee: const Money(minorUnits: 0, currency: 'YER'),
            currency: 'YER', canCancel: true, tripVersion: version,
            expiresAt: DateTime.now().toUtc().add(const Duration(minutes: 1))).toJson());
      case 'cash':
        if (s[3] != tripId || actor != captain) return _problem(404, 'not_found');
        if (!_version(ifMatch, version)) return _problem(412, 'version_conflict');
        if (status != 'completed' || paymentStatus != 'pending') return _problem(409, 'state_conflict');
        paymentStatus = 'succeeded'; version++; cashConfirmations++;
        return _json(TripCashConfirmation(tripId: tripId!, amount: Money(minorUnits: dueMinor, currency: 'YER'),
            confirmedAt: DateTime.now().toUtc()).toJson());
    }
    // Trip actions.
    if (s[3] != tripId || !_owns(actor)) return _problem(404, 'not_found');
    if (!_version(ifMatch, version)) return _problem(412, 'version_conflict');
    switch (operation) {
      case 'cancel':
        if (actor != riderId) return _problem(403, 'forbidden');
        if (body!['cancellationQuoteId'] != cancellationQuoteId) return _problem(409, 'cancellation_quote_expired');
        if (!['searching', 'assigned', 'arriving', 'arrived'].contains(status)) {
          return _problem(409, 'invalid_trip_transition');
        }
        cancellationReason = body['reasonCode'] as String; cancellations++;
        _move('cancelled');
        return _json(trip().toJson());
    }
    if (actor != captain) return _problem(403, 'forbidden');
    switch (operation) {
      case 'arrive':
        if (!['assigned', 'arriving'].contains(status)) return _problem(409, 'state_conflict');
        arrivedAt = DateTime.now().toUtc();
        _move('arrived');
      case 'start':
        if (status != 'arrived') return _problem(409, 'invalid_trip_transition');
        if (body!['startCode'] != startCode) { startAttempts++; return _problem(409, 'start_code_invalid'); }
        startedAt = DateTime.now().toUtc();
        _move('inProgress');
      case 'complete':
        if (status != 'inProgress') return _problem(409, 'invalid_trip_transition');
        completedAt = DateTime.now().toUtc(); completions++;
        _move('completed');
      case 'noShow':
        if (status != 'arrived') return _problem(409, 'state_conflict');
        _move('noShow');
      default:
        return _problem(400, 'validation_failed');
    }
    return _json(trip().toJson());
  }
}
