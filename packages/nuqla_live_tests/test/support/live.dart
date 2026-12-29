import 'dart:async';
import 'dart:convert';
import 'dart:io';
import 'dart:math';

import 'package:crypto/crypto.dart';
import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:flutter_secure_storage/flutter_secure_storage.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_app/nuqla_app.dart';
import 'package:nuqla_captain/navigation_registry.dart' as captain;
import 'package:nuqla_control/navigation_registry.dart' as control;
import 'package:nuqla_core/nuqla_core.dart';
import 'package:nuqla_rider/navigation_registry.dart' as rider;

/// Real time and real HTTP: nothing between the apps and the server is faked.
class LiveBinding extends LiveTestWidgetsFlutterBinding {
  @override
  bool get overrideHttpClient => false;
  static void start() {
    final binding = LiveBinding();
    binding.framePolicy = LiveTestWidgetsFlutterBindingFramePolicy.fullyLive;
    // The apps' clock runs as far ahead as the tests moved the server's.
    appClock = Clock(() => DateTime.now().add(Live.ahead));
    FlutterSecureStorage.setMockInitialValues({});
  }
}

/// The server that tools/live-tests.sh started.
final class Live {
  Live._(Map<String, dynamic> j)
    : api = Uri.parse(j['api'] as String),
      outside = Uri.parse(j['outside'] as String),
      adminEmail = j['adminEmail'] as String,
      adminPassword = j['adminPassword'] as String,
      _adminTotp = j['adminTotpSecret'] as String;
  final Uri api, outside;
  final String adminEmail, adminPassword, _adminTotp;

  static final Live? _running = switch (Platform.environment['NUQLA_LIVE']) {
    final String path => Live._(jsonDecode(File(path).readAsStringSync()) as Map<String, dynamic>),
    null => null,
  };
  static Live get server => _running!;

  /// Set when there is no server: the tests say why they did not run.
  static String? get skip => _running == null ? 'Run tools/live-tests.sh: these tests need the real server' : null;

  /// How far the tests have moved time forward. The apps read it through [appClock]
  /// (see [LiveBinding.start]), the server through its own clock, so both agree.
  static Duration ahead = Duration.zero;

  /// Time passes on the server and in the apps at once, and the server's timed jobs run as they would
  /// by then: the weekly cash settlement and the risk scan. It answers what those jobs made.
  Future<({int settlements, int risks})> advance(Duration by) async {
    final reply = await http.post(outside.resolve('/clock/${by.inSeconds}'));
    if (reply.statusCode != 200) throw StateError('The clock did not move: ${reply.statusCode} ${reply.body}');
    ahead += Duration(seconds: by.inSeconds);
    final j = jsonDecode(reply.body) as Map<String, dynamic>;
    return (settlements: j['settlements'] as int, risks: j['risks'] as int);
  }

  /// The code in the last text message this phone received.
  Future<String> smsCode(String phone) async {
    final reply = await http.get(outside.resolve('/sms/${Uri.encodeComponent(phone)}'));
    if (reply.statusCode != 200) throw StateError('$phone received no message');
    return RegExp(r'\d{6}').firstMatch(utf8.decode(reply.bodyBytes))!.group(0)!;
  }

  int _lastStep = 0;

  /// The owner's authenticator app. A code works once, so the next sign-in needs the next one:
  /// time moves on to it instead of waiting for it.
  Future<String> adminCode() async {
    int step() => appClock.now().millisecondsSinceEpoch ~/ 30000;
    if (step() <= _lastStep) await advance(Duration(seconds: (_lastStep + 1) * 30 - appClock.now().millisecondsSinceEpoch ~/ 1000 + 1));
    return totp(_adminTotp, _lastStep = step());
  }

  /// The code an authenticator app shows now, by the apps' clock.
  static String totpNow(String secret) => totp(secret, appClock.now().millisecondsSinceEpoch ~/ 30000);

  static String totp(String secret, int step) {
    const letters = 'ABCDEFGHIJKLMNOPQRSTUVWXYZ234567';
    final bits = secret.split('').map((c) => letters.indexOf(c).toRadixString(2).padLeft(5, '0')).join();
    final key = [for (var i = 0; i + 8 <= bits.length; i += 8) int.parse(bits.substring(i, i + 8), radix: 2)];
    final hash = Hmac(sha1, key).convert((ByteData(8)..setInt64(0, step)).buffer.asUint8List()).bytes;
    final at = hash.last & 15;
    final value = (hash[at] & 127) << 24 | hash[at + 1] << 16 | hash[at + 2] << 8 | hash[at + 3];
    return (value % 1000000).toString().padLeft(6, '0');
  }
}

/// What the live tests did on each original screen, one JSON line per event, for
/// tools/verify-live-screens.mjs: the screens seen, the buttons pressed, the server's answers
/// to them, and the refusals the tests checked. Written only when NUQLA_LIVE_COVERAGE names a file.
final class Coverage {
  static final String? _file = Platform.environment['NUQLA_LIVE_COVERAGE'];
  static String _test = '';
  static final String _source = Platform.environment['NUQLA_LIVE_FILE'] ?? '';

  static void during(WidgetTester tester) {
    _test = tester.testDescription;
  }

  static String name(Phone phone, int screen) => '${phone.role}-${screen.toString().padLeft(2, '0')}';

  static void _write(Map<String, Object?> event) {
    final file = _file;
    if (file == null || _test.isEmpty) return;
    File(file).writeAsStringSync('${jsonEncode({'file': _source, 'test': _test, ...event})}\n', mode: FileMode.append);
  }

  static void seen(Phone phone, int screen) => _write({'event': 'see', 'screen': name(phone, screen)});
  static void press(Phone phone, String screen, String? action) =>
      _write({'event': 'press', 'screen': screen, 'action': action});
  static void answer(Phone phone, String method, String path, int status) {
    final screen = phone.pressedOn;
    if (screen != null) _write({'event': 'answer', 'screen': screen, 'method': method, 'path': path, 'status': status});
  }
  static void refusal(Phone phone, String screen, String message) =>
      _write({'event': 'refusal', 'screen': screen, 'message': message});
}

/// One answer of the server, as an app saw it.
typedef Exchange = ({String method, String path, int status, String body});

/// The phone's network. Signed storage addresses go to the storage the server uses.
final _public = Uri.parse('https://api.live.test');

final class _Network extends http.BaseClient {
  _Network(this.seen, this.phone);
  final List<Exchange> seen;
  final Phone phone;
  int waiting = 0;
  final _inner = http.Client();
  @override
  Future<http.StreamedResponse> send(http.BaseRequest request) async {
    final url = request.url;
    if (url.host == 'storage.live.test') {
      if (request.headers.keys.any((k) => k.toLowerCase() == 'authorization')) {
        throw StateError('The session was sent to file storage');
      }
      final moved = http.Request(request.method, Live.server.outside.replace(path: '/storage${url.path}', query: url.query))
        ..bodyBytes = await request.finalize().toBytes()
        ..headers.addAll(request.headers);
      return _inner.send(moved);
    }
    // The apps are given the public HTTPS address, as when they are released; here it leads to the test server.
    if (url.origin != _public.origin) throw StateError('Unexpected address: ${url.host}');
    if (phone.offline || phone._closed) throw http.ClientException('No network', url);
    if (phone.hearsNothingOf case final part? when request.method == 'GET' && url.path.contains(part)) {
      throw http.ClientException('The read was lost', url);
    }
    waiting++;
    final http.Response reply;
    try {
      final here = Live.server.api.replace(path: url.path, query: url.hasQuery ? url.query : null);
      reply = await http.Response.fromStream(await _inner.send(http.Request(request.method, here)
        ..headers.addAll(request.headers)
        ..bodyBytes = await request.finalize().toBytes()));
    } finally {
      waiting--;
    }
    seen.add((method: request.method, path: url.path, status: reply.statusCode,
      body: reply.statusCode < 400 ? '' : utf8.decode(reply.bodyBytes)));
    Coverage.answer(phone, request.method, url.path, reply.statusCode);
    if (phone.losesAnswerTo case final part? when request.method != 'GET' && url.path.contains(part)) {
      phone.losesAnswerTo = null;
      throw http.ClientException('The answer was lost', url);
    }
    return http.StreamedResponse(Stream.value(reply.bodyBytes), reply.statusCode,
      headers: reply.headers, request: request, contentLength: reply.bodyBytes.length);
  }

  @override
  void close() => _inner.close();
}

final class _Vault implements SessionVault {
  Session? value;
  @override
  Future<Session?> read() async => value;
  @override
  Future<void> write(Session session) async => value = session;
  @override
  Future<void> clear() async => value = null;
}

/// The phone's GPS: wherever the test puts it, read fresh every time.
final class Gps implements BackgroundTripLocationSource {
  GeoPoint _from = tahrir, _to = tahrir;
  DateTime _left = appClock.now();
  double _seconds = 0;
  bool _tracking = false;
  static const tahrir = GeoPoint(latitude: 15.3540, longitude: 44.2060),
      babYemen = GeoPoint(latitude: 15.3475, longitude: 44.2140);

  GeoPoint get at {
    final done = _seconds == 0 ? 1.0 : (appClock.now().difference(_left).inMilliseconds / 1000 / _seconds).clamp(0.0, 1.0);
    return GeoPoint(latitude: _from.latitude + (_to.latitude - _from.latitude) * done,
      longitude: _from.longitude + (_to.longitude - _from.longitude) * done);
  }

  bool get arrived => appClock.now().difference(_left).inMilliseconds >= _seconds * 1000;

  /// How long the drive started last still takes, by the apps' clock.
  Duration get left => Duration(milliseconds: max(0, (_seconds * 1000).ceil() - appClock.now().difference(_left).inMilliseconds));

  /// Drives in a straight line, as the test maps do.
  void drive(GeoPoint to, {double metersPerSecond = 35}) {
    final from = at;
    const metersPerDegree = 111320;
    final north = (to.latitude - from.latitude) * metersPerDegree;
    final east = (to.longitude - from.longitude) * metersPerDegree * cos(from.latitude * pi / 180);
    _from = from;
    _to = to;
    _left = appClock.now();
    _seconds = sqrt(north * north + east * east) / metersPerSecond;
  }

  @override
  Future<bool> authorize() async => true;
  @override
  Future<LocationUpdate> read() async {
    final now = appClock.now().toUtc(); // A fix carries the phone's time, which the tests may move forward.
    return LocationUpdate(point: at, recordedAt: now, accuracyMeters: 5, sequence: now.millisecondsSinceEpoch);
  }

  @override
  Future<void> cancel() async {}
  @override
  Future<bool> startTripTracking(DateTime expiresAt) async => _tracking = true;
  @override
  Future<bool> tripTrackingActive() async => _tracking;
  @override
  Future<void> stopTripTracking() async => _tracking = false;
}

/// A one-pixel photo; storage, the virus scanner and the server treat it as any other.
final photo = base64Decode(
  'iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==');

/// One of the three apps with its original screens and the settings it is released with.
final class Phone {
  /// [again] is the same phone after its app was closed: the stored session is still there.
  /// [switchedOn] names release settings, such as PAYMENTS, that this test turns on; the files in infra/apps stay as they are.
  Phone(this.role, {Phone? again, Set<String> switchedOn = const {}})
    : _before = again, switchedOn = again?.switchedOn ?? switchedOn, _key = GlobalKey(), _vault = again?._vault ?? _Vault(), gps = again?.gps ?? Gps() {
    deps = _release(this);
    _all.add(this);
  }
  static final List<Phone> _all = [];

  /// The app that was closed to open this one.
  final Phone? _before;
  bool _closed = false;
  final String role;
  final Set<String> switchedOn;
  final GlobalKey _key;
  final _Vault _vault;
  final Gps gps;
  final List<Exchange> seen = [];
  final List<String> dialled = [];

  /// The messages that passed over the page. They last seconds, so a test that looks later asks here.
  final Set<String> said = {};
  static DateTime _heard = DateTime.fromMillisecondsSinceEpoch(0);

  static void _listen() {
    if (DateTime.now().difference(_heard) < const Duration(milliseconds: 600)) return;
    _heard = DateTime.now();
    for (final phone in _all) {
      final bar = phone._inside(find.byWidgetPredicate((w) => w is SnackBar)), texts = find.descendant(of: bar, matching: find.byType(Text));
      for (final e in texts.evaluate()) {
        if ((e.widget as Text).data case final text?) phone.said.add(text);
      }
    }
  }

  /// The phone has no network: nothing it asks leaves it.
  bool offline = false;

  /// Reads of a path containing this fail, so the app goes on with what it already knows.
  String? hearsNothingOf;

  /// The server does the next change on a path containing this, and its answer is lost on the way back, once.
  String? losesAnswerTo;
  final List<({String name, String type, int size})> saved = [];
  late final _Network _network = _Network(seen, this);
  /// The screen of the last press, which the answers that follow belong to.
  String? pressedOn;
  late final AppDependencies deps;
  bool get waiting => _network.waiting > 0;

  Map<int, ScreenSpec> get screens => switch (role) {
    'rider' => rider.nuqlaScreens,
    'captain' => captain.nuqlaScreens,
    _ => control.nuqlaScreens,
  };
  int get start => const {'rider': 1, 'captain': 44}[role] ?? 38;
  int get home => const {'rider': 2, 'captain': 53}[role] ?? 1;
  Session? get session => _vault.value;

  Widget app({int? screen}) => SizedBox(
    key: _key,
    width: 390,
    height: 844,
    child: MediaQuery(
      data: const MediaQueryData(size: Size(390, 844)),
      child: NuqlaRuntimeApp(role: role, screens: screens, start: start, home: screen ?? home, dependencies: deps),
    ),
  );

  // Every finder looks only inside this phone, at its visible page.
  Finder _inside(Finder inner) => find.descendant(of: find.byKey(_key), matching: inner);
  Finder key(String id) => _inside(find.byKey(ValueKey(id)));
  Finder text(String value) => _inside(find.text(value));
  Finder containing(String value) => _inside(find.textContaining(value));
  Finder type(Type widget) => _inside(find.byType(widget));
  Finder screen(int number) => key('screen-$number');

  /// Everything readable on this phone now, for failure messages.
  String get shown => [
    for (final e in _inside(find.byWidgetPredicate((w) => w is Text || w is EditableText)).evaluate())
      switch (e.widget) { Text(:final data?) => data, EditableText(:final controller) => controller.text, _ => '' },
  ].where((t) => t.isNotEmpty).join(' | ');

  List<int> get open => [
    for (final n in screens.keys) if (screen(n).evaluate().isNotEmpty) n,
  ];

  /// Before the first test.
  static final none = Phone._();
  Phone._() : _before = null, role = '', switchedOn = const {}, _key = GlobalKey(), _vault = _Vault(), gps = Gps();

  bool _disposed = false;
  void dispose() {
    if (role.isEmpty || _disposed) return;
    _disposed = true;
    deps.dispose();
  }
}

/// What the app is released with: infra/apps, read here and not at compile time
/// because the three apps run in one process.
AppDependencies _release(Phone phone) {
  final role = phone.role;
  final file = File('../../infra/apps/$role.example.json');
  final settings = jsonDecode(file.readAsStringSync()) as Map<String, dynamic>;
  final used = <String>{'NUQLA_API_URL'};
  T? read<T>(String name) {
    used.add('NUQLA_$name');
    return settings['NUQLA_$name'] as T?;
  }

  bool on(String name) => (read<bool>(name) ?? false) || phone.switchedOn.contains(name);
  Duration seconds(String name) => Duration(seconds: read<int>(name)!);
  Map<String, String> reasons(String name) => {
    for (final pair in (read<String>(name) ?? '').split(';').where((p) => p.isNotEmpty))
      pair.split('=').first: pair.split('=').last,
  };
  final isRider = role == 'rider', isCaptain = role == 'captain', isControl = role == 'control';
  final economy = read<String>('ECONOMY_CATEGORY_ID') ?? '', taxi = read<String>('TAXI_CATEGORY_ID') ?? '',
      family = read<String>('FAMILY_CATEGORY_ID') ?? '';
  final deps = AppDependencies(
    role: role,
    baseUri: _public,
    transport: phone._network,
    vault: phone._vault,
    enableSupport: on('SUPPORT'),
    enableSafety: on('SAFETY'),
    enablePromotions: on('PROMOTIONS'),
    enablePayments: on('PAYMENTS'),
    enableAccountPrivacy: on('ACCOUNT_PRIVACY'),
    enableZones: on('ZONES'),
    enableHomeward: on('CAPTAIN_HOMEWARD'),
    enableSettlements: on('SETTLEMENTS'),
    enableCashCycle: on('CASH_CYCLE'),
    enableTripRecovery: on('TRIP_RECOVERY'),
    enableTripTracking: on('TRIP_TRACKING'),
    enableGoogleTripMap: on('GOOGLE_TRIP_MAP'),
    enableTripHistory: on('TRIP_HISTORY'),
    enableTripRatings: on('TRIP_RATINGS'),
    enableCashEarnings: on('CASH_EARNINGS'),
    enableReportedNoShow: on('REPORTED_NO_SHOW'),
    enableCaptainDocuments: on('CAPTAIN_DOCUMENTS'),
    enableCaptainRegistration: on('CAPTAIN_REGISTRATION'),
    enableServiceSettings: on('SERVICE_SETTINGS'),
    enableRiskReviews: on('RISK_REVIEWS'),
    enableNotices: on('NOTICES'),
    enableReportingDashboard: on('REPORTS'),
    enableControlTripRead: on('CONTROL_TRIP_READ'),
    enableControlReassignment: on('CONTROL_REASSIGNMENT'),
    enableControlCancellation: on('CONTROL_CANCELLATION'),
    enableControlCaptains: on('CONTROL_CAPTAINS'),
    enableControlRiders: on('CONTROL_RIDERS'),
    enableDispatchRules: on('CONTROL_DISPATCH_RULES'),
    enableSystemMonitoring: on('CONTROL_SYSTEM'),
    enableStaffAccess: on('CONTROL_STAFF'),
    enableDocumentReview: on('CONTROL_DOCUMENT_REVIEW'),
    suspensionReasons: reasons('SUSPENSION_REASONS'),
    reassignmentReasons: reasons('REASSIGNMENT_REASONS'),
    operatorCancellationReasons: reasons('CONTROL_CANCELLATION_REASONS'),
    documentKindLabels: reasons('DOCUMENT_KINDS'),
    documentRejectionReasons: reasons('DOCUMENT_REJECTION_REASONS'),
    vehicleDocumentKinds: {...(read<String>('VEHICLE_DOCUMENT_KINDS') ?? '').split(',').where((k) => k.isNotEmpty)},
    // The apps on the phones read an open screen again every 20 seconds; a test need not wait that long.
    refreshInterval: const Duration(seconds: 3),
    tripPollInterval: isControl ? null : seconds('TRIP_POLL_SECONDS'),
    controlPricingScope: isControl
        ? ControlPricingScope(
            zoneId: read<String>('CONTROL_PRICING_ZONE_ID')!,
            economyCategoryId: economy,
            taxiCategoryId: taxi,
            familyCategoryId: family,
          )
        : null,
    captainLocationSource: isCaptain && on('CAPTAIN_GPS') ? phone.gps : null,
    captainLocationPolicy: isCaptain
        ? CaptainLocationPolicy(
            interval: seconds('GPS_INTERVAL_SECONDS'),
            maximumAge: seconds('GPS_MAX_AGE_SECONDS'),
            maximumAccuracyMeters: read<int>('GPS_MAX_ACCURACY_METERS')!.toDouble(),
            allowBackgroundTripTracking: on('CAPTAIN_BACKGROUND_GPS'),
          )
        : null,
    enableGooglePickupMap: on('GOOGLE_PICKUP_MAP'),
    riderLocationSource: isRider && on('RIDER_GPS') ? phone.gps : null,
    riderPickupPolicy: isRider
        ? RiderPickupPolicy(
            maximumAge: seconds('RIDER_GPS_MAX_AGE_SECONDS'),
            confirmationLifetime: seconds('RIDER_PICKUP_LIFETIME_SECONDS'),
            maximumAccuracyMeters: read<int>('RIDER_GPS_MAX_ACCURACY_METERS')!.toDouble(),
            maximumSnapMeters: read<int>('RIDER_PICKUP_MAX_SNAP_METERS')!.toDouble(),
          )
        : null,
    riderFareQualification: isRider
        ? RiderFareQualification(
            economyCategoryId: economy,
            taxiCategoryId: taxi,
            familyCategoryId: family,
            confirmedPickup: (_) async => null,
            cancellationReasons: reasons('RIDER_CANCELLATION_REASONS'),
          )
        : null,
    // The maps themselves are Android views; the data they would draw is real.
    tripMapBuilder: (_) => const SizedBox.expand(key: ValueKey('live-trip-map')),
    pickupMapBuilder: (_, _, _, _) => const SizedBox.expand(key: ValueKey('live-pickup-map')),
    documentImages: isControl ? null : ({required bool camera}) async => photo,
    dial: (number) async {
      phone.dialled.add(number);
      return true;
    },
    openLink: (_) async => true,
    saveFile: (name, type, bytes) async {
      phone.saved.add((name: name, type: type, size: bytes.length));
      return true;
    },
  );
  // A release setting this harness does not know would silently stay off.
  final unknown = settings.keys.where((k) => !used.contains(k) && !k.startsWith('NUQLA_FIREBASE') && k != 'NUQLA_PUSH');
  if (unknown.isNotEmpty) throw StateError('Release settings not applied in the live tests: ${unknown.join(', ')}');
  return deps;
}

/// Real fonts, so text takes the room it takes on a phone.
Future<void> loadFonts() async {
  Future<ByteData> file(String name) async =>
      ByteData.sublistView(await File('../../apps/rider/assets/fonts/$name.ttf').readAsBytes());
  await (FontLoader('Tajawal')..addFont(file('Tajawal-Medium'))..addFont(file('Tajawal-Bold'))).load();
  await (FontLoader('NuqlaSymbols')..addFont(file('NuqlaSymbols'))).load();
  Future<ByteData> own(String name) async =>
      ByteData.sublistView(await File('../nuqla_core/fonts/$name.ttf').readAsBytes());
  await (FontLoader(Glass.text)..addFont(own('NuqlaText-Medium'))..addFont(own('NuqlaText-SemiBold'))).load();
  await (FontLoader(Glass.display)..addFont(own('Alexandria-SemiBold'))..addFont(own('Alexandria-Bold'))).load();
}

/// What a person does with a phone, waiting for the server as a person would.
extension Hands on WidgetTester {
  /// The captain drives to [to] at a car's speed, the clock moving with the car instead of waiting for it.
  /// It moves 15 seconds at a time and waits for the phone to report each position, since a running
  /// meter refuses a trip with more than 30 seconds between two positions. Then one more from the end.
  Future<void> drives(Phone phone, GeoPoint to) async {
    phone.gps.drive(to);
    bool reported(int before) => phone.seen.skip(before).any((e) => e.method == 'POST' && e.path.contains('location') && e.status < 300);
    for (var arrived = false; !arrived;) {
      final step = phone.gps.left < const Duration(seconds: 15) ? phone.gps.left + const Duration(seconds: 1) : const Duration(seconds: 15);
      arrived = phone.gps.left <= step;
      final before = phone.seen.length;
      await passes(step);
      await until(() => reported(before), 'the phone to report where it is', on: phone);
    }
    final before = phone.seen.length;
    await until(() => reported(before), 'the position at the end', on: phone);
  }

  /// Time passes for the server and every app, then the apps get a moment to read what changed.
  Future<({int settlements, int risks})> passes(Duration by) async {
    final made = await Live.server.advance(by);
    await pump(const Duration(milliseconds: 300));
    return made;
  }

  Future<void> show(List<Phone> phones, {Map<Phone, int> screens = const {}}) async {
    // An app is closed between two requests. Closed while its session is being renewed, it would leave
    // a used token behind, and the new one would start signed out (#158). A second desk beside the first closes nothing.
    final closing = [for (final p in phones) if (p._before case final old? when !old._disposed && !phones.contains(old)) old];
    for (var calm = 0; closing.isNotEmpty && calm < 2;) {
      await pump(const Duration(milliseconds: 30));
      calm = closing.any((p) => p.waiting) ? 0 : calm + 1;
    }
    // What it was about to ask never leaves it, although its last page is still being taken away.
    for (final p in closing) {
      p._closed = true;
    }
    await binding.setSurfaceSize(Size(390.0 * phones.length, 844));
    await pumpWidget(Directionality(
      textDirection: TextDirection.ltr,
      child: Row(children: [for (final p in phones) p.app(screen: screens[p])]),
    ));
    Coverage.during(this);
    for (final MapEntry(key: phone, value: screen) in screens.entries) {
      if (phones.contains(phone)) Coverage.seen(phone, screen);
    }
  }

  Future<void> until(bool Function() ready, String what, {Phone? on, Duration within = const Duration(seconds: 25)}) async {
    final end = DateTime.now().add(within);
    while (!ready()) {
      if (DateTime.now().isAfter(end)) {
        fail('Waited ${within.inSeconds}s for $what'
            '${on == null ? '' : '\n${on.role} is on ${on.open}: ${on.shown}\nrefused: ${on.seen.where((e) => e.status >= 400).toList()}'
                '\nlast: ${on.seen.reversed.take(8).map((e) => '${e.method} ${e.path} ${e.status}').join(', ')}'}');
      }
      await pump(const Duration(milliseconds: 60));
      Phone._listen();
    }
  }

  /// The app says [text] over whatever page is open, or said it since the last call that asked.
  Future<void> hears(Phone phone, String text, {Duration within = const Duration(seconds: 25)}) async {
    await until(() => phone.said.any((t) => t.contains(text)), 'the message «$text»', on: phone, within: within);
    phone.said.clear();
  }

  /// Opens a page inside the running app, as a press on the way to it does. The app is never closed.
  Future<void> opens(Phone phone, int number) async {
    state<NavigatorState>(phone.type(Navigator).first).pushNamed('/screen/$number');
    await pump(const Duration(milliseconds: 60));
    await seeScreen(phone, number);
  }

  /// Nothing has been asked of the server for a while, and every answer is drawn.
  Future<void> settled(List<Phone> phones, {Duration quiet = const Duration(milliseconds: 700)}) async {
    var last = DateTime.now(), count = -1;
    final end = last.add(const Duration(seconds: 20));
    while (DateTime.now().difference(last) < quiet && DateTime.now().isBefore(end)) {
      await pump(const Duration(milliseconds: 60));
      Phone._listen();
      final now = phones.fold(0, (sum, p) => sum + p.seen.length);
      if (now != count || phones.any((p) => p.waiting)) {
        count = now;
        last = DateTime.now();
      }
    }
  }

  Future<void> see(Phone phone, Finder what, {Duration within = const Duration(seconds: 25)}) =>
      until(() => what.evaluate().isNotEmpty, what.describeMatch(Plurality.many), on: phone, within: within);

  /// The app refuses what was typed or chosen, and says so: a wrong case the test asked for on purpose.
  ///
  /// [from] is the page whose button was refused, when the refusal opened another page.
  Future<void> seeRefused(Phone phone, String message, {String? from}) async {
    await see(phone, phone.containing(message));
    Coverage.during(this);
    final on = phone.open;
    if (from != null || on.isNotEmpty) Coverage.refusal(phone, from ?? Coverage.name(phone, on.last), message);
  }

  /// The test has just checked, its own way, that the app refused a wrong input on the page it is on.
  void refusedHere(Phone phone, String what) {
    Coverage.during(this);
    final on = phone.open;
    if (on.isNotEmpty) Coverage.refusal(phone, Coverage.name(phone, on.last), what);
  }

  Future<void> seeScreen(Phone phone, int number, {Duration within = const Duration(seconds: 25)}) async {
    await see(phone, phone.screen(number), within: within);
    Coverage.during(this);
    Coverage.seen(phone, number);
    // The page slides in for 180 ms.
    await pump(const Duration(milliseconds: 250));
  }

  Future<void> touch(Phone phone, String id) => touchOn(phone, phone.key(id), action: id);

  Future<void> touchOn(Phone phone, Finder what, {String? action}) async {
    await see(phone, what);
    Coverage.during(this);
    final on = phone.open;
    if (on.isNotEmpty) {
      phone.pressedOn = Coverage.name(phone, on.last);
      Coverage.press(phone, phone.pressedOn!, action);
    }
    ScaffoldMessenger.maybeOf(element(what.first))?.clearSnackBars();
    await pump(const Duration(milliseconds: 300));
    // An answer that just arrived may have redrawn the page.
    await see(phone, what);
    await tap(what.last);
    await pump(const Duration(milliseconds: 250));
  }

  /// Two people press at the same moment, or one person presses twice: nothing answers in between.
  Future<void> atOnce((Phone, String) one, (Phone, String) other) async {
    for (final (phone, id) in [one, other]) {
      await see(phone, phone.key(id));
      phone.pressedOn = Coverage.name(phone, phone.open.last);
      ScaffoldMessenger.maybeOf(element(phone.key(id).first))?.clearSnackBars();
    }
    await pump(const Duration(milliseconds: 300));
    await tap(one.$1.key(one.$2).last);
    await tap(other.$1.key(other.$2).last, warnIfMissed: false);
    await pump(const Duration(milliseconds: 250));
  }

  /// Turns the page of a list, as a finger does.
  Future<void> swipeUp(Phone phone) async {
    await flingFrom(getCenter(phone.screen(phone.open.last)), const Offset(0, -250), 1500);
    await pump(const Duration(milliseconds: 250));
  }

  Future<void> write(Phone phone, String field, String value) async {
    final box = phone.key('design-field-$field');
    await see(phone, box);
    final text = find.descendant(of: box, matching: find.byType(EditableText), matchRoot: true);
    // A field takes no text while its screen loads, which may start under the first letter. A person types again.
    for (var tries = 0; tries < 5; tries++) {
      await until(() => find.descendant(of: box, matching: find.byType(TextField), matchRoot: true)
          .evaluate().every((e) => (e.widget as TextField).enabled ?? true), 'the field $field to accept text', on: phone);
      await enterText(box, value);
      await pump(const Duration(milliseconds: 60));
      if (value.isEmpty || widget<EditableText>(text.first).controller.text.isNotEmpty) return;
    }
    fail('The field $field keeps no text. ${phone.shown}');
  }
}
