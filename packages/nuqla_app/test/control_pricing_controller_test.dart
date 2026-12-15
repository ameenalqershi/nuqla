import 'dart:async';
import 'dart:convert';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_app/src/pricing/application/control_pricing_controller.dart';
import 'package:nuqla_app/src/authentication/application/auth_controller.dart';
import 'package:nuqla_app/src/authentication/domain/session_repository.dart';

const zone = '11111111-1111-4111-8111-111111111111';
const economy = '22222222-2222-4222-8222-222222222222';
const taxi = '33333333-3333-4333-8333-333333333333';
const family = '44444444-4444-4444-8444-444444444444';
const scope = ControlPricingScope(zoneId: zone, economyCategoryId: economy,
    taxiCategoryId: taxi, familyCategoryId: family);
final now = DateTime.utc(2026, 12, 15);
const ruleId = '55555555-5555-4555-8555-555555555555';
const otherId = '66666666-6666-4666-8666-666666666666';

PricingRule rule({String id = ruleId, String zoneId = zone,
    String category = economy, bool enabled = true, DateTime? effective}) =>
    PricingRule(id: id, zoneId: zoneId, categoryId: category,
      baseFare: const Money(minorUnits: 12345, currency: 'YER'),
      perKm: const Money(minorUnits: 250, currency: 'YER'),
      perMinute: const Money(minorUnits: 100, currency: 'YER'),
      minimumFare: const Money(minorUnits: 15000, currency: 'YER'),
      commissionBasisPoints: 1000, enabled: enabled, version: 2,
      waitingPerMinute: const Money(minorUnits: 200, currency: 'YER'),
      peakMultiplierBasisPoints: 12000, effectiveFrom: effective ?? now);

Session session({List<String> permissions = const ['prc-01.listPricing'], String role = 'control'}) =>
    Session(accessToken: 'verified-control-access', refreshToken: 'verified-refresh',
      expiresAt: now.add(const Duration(hours: 1)), actorId: zone, role: role, permissions: permissions);

class Sessions implements SessionRepository {
  final events = StreamController<Session?>.broadcast();
  Session? value = session();
  Completer<void>? pendingLogout;
  @override
  Stream<Session?> get changes => events.stream;
  @override
  Future<Session?> restore() async => value;
  @override
  Future<String?> accessToken() async => value?.accessToken;
  @override
  Future<void> logout() async {
    if (pendingLogout != null) await pendingLogout!.future;
    value = null;
  }
  @override
  Future<OtpChallenge> requestOtp(String phone) => throw UnimplementedError();
  @override
  Future<Session> verifyOtp(String challengeId, String code) => throw UnimplementedError();
  @override
  Future<Session> adminLogin(String email, String password, String otpCode) => throw UnimplementedError();
}

http.Response page(List<PricingRule> rules, [String? cursor]) =>
    http.Response(jsonEncode(PricingRulePage(items: rules, nextCursor: cursor).toJson()), 200);

Future<ControlPricingController> create(Sessions repo, MockClient transport,
    {ControlPricingScope? config = scope}) async {
  final auth = AuthController(repo);
  await auth.restore();
  final c = ControlPricingController(NuqlaClient(baseUri: Uri.parse('https://api.test'),
      transport: transport, accessToken: repo.accessToken), auth, config, now: () => now);
  addTearDown(() async { c.dispose(); auth.dispose(); await repo.events.close(); transport.close(); });
  return c;
}

void main() {
  test('explicit zone and category identity across all pages; no inferred or future pricing', () async {
    var calls = 0;
    final c = await create(Sessions(), MockClient((r) async {
      expect(r.method, 'GET');
      expect(r.url.path, '/api/v1/pricing-rules');
      expect(r.headers['authorization'], 'Bearer verified-control-access');
      calls++;
      if (calls == 1) {
        expect(r.url.queryParameters['cursor'], isNull);
        return page([rule(), rule(id: otherId, category: taxi,
          effective: now.add(const Duration(hours: 1)))], 'next');
      }
      expect(r.url.queryParameters['cursor'], 'next');
      return page([rule(id: '77777777-7777-4777-8777-777777777777',
        category: family, zoneId: taxi)]);
    }));
    await c.load();
    expect(calls, 2);
    expect(c.ruleAt(0)?.baseFare.minorUnits, 12345);
    expect(c.ruleAt(1), isNull);
    expect(c.ruleAt(2), isNull);
    expect(c.select(0), isTrue);
    expect(c.selected?.id, ruleId);
    expect(c.select(1), isFalse);
  });

  test('ambiguity across pages, disabled rules and failed refresh do not expose samples', () async {
    var calls = 0;
    final c = await create(Sessions(), MockClient((_) async {
      calls++;
      if (calls == 1) return page([rule()], 'next');
      if (calls == 2) return page([rule(id: otherId),
        rule(id: '77777777-7777-4777-8777-777777777777', category: taxi, enabled: false)]);
      if (calls == 3) return page([rule()]);
      return http.Response('', 503);
    }));
    await c.load();
    expect(c.ruleAt(0), isNull);
    expect(c.ruleAt(1), isNull);
    await c.load();
    expect(c.select(0), isTrue);
    await c.load();
    expect(c.error, isNotNull);
    expect(c.selected, isNull);
    expect(c.ruleAt(0), isNull);
  });

  test('missing permission or approved scope prevents transport', () async {
    final repo = Sessions()..value = session(permissions: []);
    final c = await create(repo, MockClient((_) async => throw StateError('unexpected transport')));
    await c.load();
    expect(c.canRead, isFalse);
    expect(c.loaded, isFalse);
    final unconfigured = await create(Sessions(),
      MockClient((_) async => throw StateError('unexpected transport')), config: null);
    await unconfigured.load();
    expect(unconfigured.canRead, isFalse);
  });

  test('logout starts by invalidating an outstanding HTTP response', () async {
    final repo = Sessions()..pendingLogout = Completer<void>();
    final pending = Completer<http.Response>();
    final started = Completer<void>();
    final c = await create(repo, MockClient((_) {
      started.complete();
      return pending.future;
    }));
    final load = c.load();
    await started.future;
    final logout = c.auth.logout();
    expect(c.canRead, isFalse);
    expect(c.ruleAt(0), isNull);
    pending.complete(page([rule()]));
    await load;
    expect(c.loaded, isFalse);
    expect(c.ruleAt(0), isNull);
    repo.pendingLogout!.complete();
    await logout;
  });
}
