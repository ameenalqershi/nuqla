import 'dart:convert';
import 'dart:math' as math;
import 'package:flutter/foundation.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import '../../authentication/application/auth_controller.dart';
import '../../shared/error_message.dart';
import '../../proposals/proposal_controller.dart';

/// A stored zone, a waiting change of it, or a proposed zone that does not exist yet.
final class ZoneEntry {
  const ZoneEntry({this.zone, this.proposal});
  final Zone? zone;
  final ZoneProposal? proposal;
}

const _blank = ZoneInput(name: '', polygon: [], enabled: true, cityId: '', priceMultiplierBasisPoints: 10000);

/// A new zone or a zone change that a second staff member must approve.
final class ZoneEditController extends ProposalController<ZoneEntry, ZoneInput> {
  ZoneEditController(super.auth, super.client);

  @override String get readPermission => 'map-01.listZones';
  @override String get requestPermission => 'map-01.requestZoneApproval';
  @override String get updatePermission => item?.zone == null ? 'map-01.createZone' : 'map-01.updateZone';
  @override String? requesterOf(ZoneEntry item) => item.proposal?.requesterId;
  @override ZoneInput? proposedOf(ZoneEntry item) => item.proposal?.input;
  @override ZoneInput valuesOf(ZoneEntry item) => item.zone == null ? item.proposal?.input ?? _blank : zoneInput(item.zone!);
  @override String bodyOf(ZoneInput input) => jsonEncode(input.toJson());

  @override
  Future<bool> sendProposal(NuqlaClient api, ZoneEntry item, ZoneInput input, String key) async {
    final result = await api.requestZoneApproval(idempotencyKey: key,
        body: ZoneChangeRequest(zoneId: item.zone?.id, zoneVersion: item.zone?.version, input: input));
    return result.status == 'pending' && (item.zone == null || result.resourceId == item.zone!.id);
  }

  @override
  Future<bool> sendApproval(NuqlaClient api, ZoneEntry item, ZoneInput input) async {
    final zone = item.zone;
    if (zone == null) {
      // One proposal creates one zone, also when a lost reply is repeated.
      final result = await api.createZone(idempotencyKey: item.proposal!.id.replaceAll('-', ''), body: input);
      return result.name == input.name && result.cityId == input.cityId;
    }
    final result = await api.updateZone(id: zone.id, ifMatch: '"${zone.version}"', body: input);
    return result.id == zone.id && result.version == zone.version + 1;
  }
}

ZoneInput zoneInput(Zone z) => ZoneInput(name: z.name, polygon: z.polygon, enabled: z.enabled, cityId: z.cityId,
    priceMultiplierBasisPoints: z.priceMultiplierBasisPoints);

/// Zones with their waiting changes, the live fleet, and the demand a captain sees.
final class ZoneDesk extends ChangeNotifier {
  ZoneDesk(this.auth, this.client) : _session = auth.session { auth.addListener(_sessionChanged); }
  final AuthController auth;
  final NuqlaClient Function(Session) client;
  Session? _session;
  bool _disposed = false;
  final Set<String> _busy = {};
  String? error;
  List<ZoneEntry>? entries;
  List<City> cities = const [];
  FleetSnapshot? fleet;
  ZoneDemandMap? demand;

  bool get _live => !_disposed && !auth.busy && !auth.restoring && _session != null && identical(_session, auth.session);
  bool may(String operation) => _live && _session!.role == 'control' && _session!.permissions.contains('map-01.$operation');
  bool get canAdd => may('requestZoneApproval');
  bool loading(String what) => _busy.contains(what);

  Future<bool> loadZones() => _read('zones', may('listZones'), (api) async {
    final zones = <Zone>[], waiting = <ZoneProposal>[];
    String? cursor;
    do { final page = await api.listZones(cursor: cursor, limit: 100); zones.addAll(page.items); cursor = page.nextCursor; } while (cursor != null);
    if (may('listZoneRequests')) {
      do { final page = await api.listZoneRequests(cursor: cursor, limit: 100); waiting.addAll(page.items); cursor = page.nextCursor; } while (cursor != null);
    }
    final places = await api.listCities(limit: 100);
    zones.sort((a, b) => a.name.compareTo(b.name));
    return () {
      cities = places.items;
      entries = [
        for (final p in waiting) if (p.zoneId == null) ZoneEntry(proposal: p),
        for (final z in zones) ZoneEntry(zone: z, proposal: waiting.where((p) => p.zoneId == z.id && p.zoneVersion == z.version).firstOrNull),
      ];
    };
  });

  Future<bool> loadFleet() => _read('fleet', may('getFleetSnapshot'), (api) async {
    final value = await api.getFleetSnapshot();
    return () => fleet = value;
  });

  Future<bool> loadDemand() => _read('demand', _live && _session!.role == 'captain', (api) async {
    final value = await api.getDemandMap();
    return () => demand = value;
  });

  Future<bool> _read(String what, bool allowed, Future<VoidCallback> Function(NuqlaClient) work) async {
    if (!allowed || !_busy.add(what)) return false;
    final session = _session!;
    error = null; _tell();
    VoidCallback? apply;
    String? failure;
    try { apply = await work(client(session)); } catch (e) { failure = errorMessage(e); }
    if (_disposed || !identical(session, _session)) return false;
    _busy.remove(what);
    if (apply == null) {
      error = failure;
      // Old live figures would look current.
      if (what == 'fleet') fleet = null;
      if (what == 'demand') demand = null;
    } else { apply(); }
    _tell();
    return apply != null;
  }

  ZoneDemand? demandOf(String zoneId) => fleet?.zones.where((z) => z.zoneId == zoneId).firstOrNull;
  String? cityName(String id) => cities.where((c) => c.id == id).firstOrNull?.name;

  void notify() => _tell();
  void _tell() { if (!_disposed) notifyListeners(); }

  void _sessionChanged() {
    final value = auth.busy || auth.restoring ? null : auth.session;
    if (_disposed || identical(value, _session)) return;
    _session = value;
    entries = null; cities = const []; fleet = null; demand = null; error = null; _busy.clear();
    notifyListeners();
  }

  @override
  void dispose() { _disposed = true; auth.removeListener(_sessionChanged); super.dispose(); }
}

/// Reads a pasted boundary: GeoJSON, or one "latitude, longitude" point per line.
/// Null when it is not a usable area. The server still checks the shape.
List<GeoPoint>? readBoundary(String text) {
  const arabic = '٠١٢٣٤٥٦٧٨٩';
  final plain = text.replaceAllMapped(RegExp('[$arabic٫،؛]'), (m) => switch (m[0]!) {
    '٫' => '.', '،' => ',', '؛' => ';', final d => '${arabic.indexOf(d)}',
  }).trim();
  final points = <GeoPoint>[];
  GeoPoint point(num latitude, num longitude) => GeoPoint(
      latitude: double.parse(latitude.toStringAsFixed(6)), longitude: double.parse(longitude.toStringAsFixed(6)));
  if (plain.startsWith('{')) {
    final List<Object?>? ring;
    try { ring = _ring(jsonDecode(plain)); } on FormatException { return null; }
    if (ring == null) return null;
    for (final pair in ring) {
      // GeoJSON writes the longitude first.
      if (pair is! List || pair.length < 2 || pair[0] is! num || pair[1] is! num) return null;
      points.add(point(pair[1] as num, pair[0] as num));
    }
  } else {
    for (final line in plain.split(RegExp(r'[\n;]'))) {
      if (line.trim().isEmpty) continue;
      final pair = RegExp(r'^\s*\(?\s*(-?\d{1,3}(?:\.\d+)?)\s*[,\s]\s*(-?\d{1,3}(?:\.\d+)?)\s*\)?\s*,?\s*$').firstMatch(line);
      if (pair == null) return null;
      points.add(point(double.parse(pair[1]!), double.parse(pair[2]!)));
    }
  }
  bool same(GeoPoint a, GeoPoint b) => a.latitude == b.latitude && a.longitude == b.longitude;
  if (points.length > 1 && same(points.first, points.last)) points.removeLast();
  if (points.length < 3 || points.length > 512 || points.any((p) => p.latitude.abs() >= 90 || p.longitude.abs() > 180)) return null;
  return points;
}

List<Object?>? _ring(Object? value) {
  if (value is! Map) return null;
  switch (value['type']) {
    case 'Polygon':
      final rings = value['coordinates'];
      // A hole cannot be stored, so it is not dropped silently.
      return rings is List && rings.length == 1 && rings.first is List ? rings.first as List : null;
    case 'Feature': return _ring(value['geometry']);
    case 'FeatureCollection':
      final features = value['features'];
      return features is List && features.length == 1 ? _ring(features.first) : null;
  }
  return null;
}

/// Approximate size, so that a misplaced point is noticed before approval.
double squareKilometers(List<GeoPoint> points) {
  if (points.length < 3) return 0;
  final middle = points.fold(0.0, (sum, p) => sum + p.latitude) / points.length * math.pi / 180;
  var twice = 0.0;
  for (var i = 0; i < points.length; i++) {
    final a = points[i], b = points[(i + 1) % points.length];
    twice += (b.longitude - a.longitude) * (b.latitude + a.latitude - 2 * points.first.latitude);
  }
  return twice.abs() / 2 * 111.195 * 111.195 * math.cos(middle);
}
