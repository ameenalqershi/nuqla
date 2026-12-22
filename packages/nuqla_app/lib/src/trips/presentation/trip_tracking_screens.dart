import 'package:nuqla_app/src/shared/app_clock.dart';
import 'dart:async';
import 'package:flutter/material.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import '../../device_location/google_trip_map.dart';
import '../../geography/application/trip_tracking_controller.dart';
import '../../shell/app_foreground.dart';
import '../../shell/screen_feature.dart';
import '../../shell/screen_shell.dart';
import '../../shell/slot_text.dart';
import '../tracked_journey.dart';
import '../trip_text.dart';

/// The verified position and route on the original rider 33, 34 and 36 and
/// captain 3, 4 and 6. One read at a time, only while the journey screen is in
/// front. Nothing is shown unless position and route are fresh and agree.
final class TripTrackingScreens extends ScreenFeature {
  TripTrackingScreens(
    this.shell,
    this.journey, {
    required this.foreground,
    required this.sessionApi,
    this.showsMap = false,
    this.mapBuilder,
    this.waitingMap,
  }) {
    foreground.onChange((active) {
      if (!active) clear();
    });
    shell.beforeRedraw(() {
      if (_reader != null &&
          (!_allowed || !identical(_session, shell.auth.session) || _reader?.tripId != journey.trackedTrip?.id)) {
        clear();
      }
    });
  }

  final ScreenShell shell;
  final TrackedJourney journey;
  final AppForeground foreground;
  final NuqlaClient Function(Session) sessionApi;
  final bool showsMap;
  final TripMapBuilder? mapBuilder;

  /// The streets around the trip while there is no confirmed position to show.
  final Widget Function(Trip)? waitingMap;

  TripTrackingController? _reader;
  Session? _session;
  Timer? _expiry;
  int _generation = 0;
  bool _loading = false, _published = false;
  TripRoute? _route;
  LocationUpdate? _location;
  TripMapFrame? _frame;

  Set<int> get _screens => shell.role == 'rider' ? const {33, 34, 36} : const {3, 4, 6};

  bool get _allowed {
    final trip = journey.trackedTrip;
    return foreground.active &&
        !shell.auth.busy &&
        trip?.captainId != null &&
        !journey.unresolved &&
        const ['assigned', 'arriving', 'arrived', 'inProgress'].contains(trip!.status);
  }

  String? get eta => _verified == null ? null : minutesText(wholeMinutes(_verified!.remainingSeconds));

  String? get distanceAndEta => _verified == null
      ? null
      : '${kilometersText(_verified!.remainingDistanceMeters)} • ${minutesText(wholeMinutes(_verified!.remainingSeconds))}';

  /// The label of the map, with the exact position for a screen reader.
  Widget describe(Text original, String label) {
    final route = _verified, fix = _location, child = slotText(original, label);
    if (route == null || fix == null) return child;
    return Tooltip(
      message:
          'موقع الكابتن المؤكد: ${fix.point.latitude.toStringAsFixed(6)}, ${fix.point.longitude.toStringAsFixed(6)}؛ '
          '${kilometersText(route.remainingDistanceMeters)} متبقية. الخريطة غير حية.',
      child: child,
    );
  }

  bool _freshTime(DateTime value) {
    final now = appClock.now().toUtc(), time = value.toUtc();
    return !time.isAfter(now) && now.difference(time) <= const Duration(seconds: 30);
  }

  TripRoute? get _verified {
    final t = journey.trackedTrip, route = _route, fix = _location;
    if (!_published ||
        !_allowed ||
        !identical(_session, shell.auth.session) ||
        t == null ||
        route == null ||
        fix == null ||
        route.tripId != t.id ||
        route.version != t.version ||
        !_freshTime(fix.recordedAt) ||
        !_freshTime(route.route.calculatedAt) ||
        !fix.accuracyMeters.isFinite ||
        fix.accuracyMeters <= 0 ||
        route.remainingSeconds <= 0 ||
        route.remainingDistanceMeters <= 0 ||
        route.remainingSeconds != route.route.durationSeconds ||
        route.remainingDistanceMeters != route.route.distanceMeters ||
        route.route.points.length < 2 ||
        route.route.points.length > 10000)
      return null;
    return route;
  }

  void clear() {
    ++_generation;
    _clearShown();
    final old = _reader;
    _reader = null;
    _session = null;
    if (old != null) {
      old.dispose();
    }
  }

  void _clearShown() {
    _expiry?.cancel();
    _published = false;
    _route = null;
    _location = null;
    _frame = null;
  }

  @override
  void enter(BuildContext context, int screen) {
    clear();
    if (_screens.contains(screen)) unawaited(load(context, screen));
  }

  @override
  Widget? mapSlot(BuildContext context, String key, Container original) {
    if (!key.contains('-route-map-')) return null;
    if (!showsMap) return original;
    final screen = int.tryParse(key.split('-').last), frame = _frame;
    // The original map rectangle is the only replacement; all other artwork,
    // controls and touch areas remain untouched.
    final trip = journey.trackedTrip;
    var content = trip == null || waitingMap == null
        ? unavailableTripMap('الموقع أو المسار غير متاح')
        : waitingMap!(trip);
    if (_screens.contains(screen) &&
        shell.here(context) &&
        _verified != null &&
        frame != null &&
        frame.fresh &&
        frame.version == journey.trackedTrip?.version) {
      content = mapBuilder?.call(frame) ?? GoogleTripMap(key: ValueKey(frame.tripId), frame: frame);
    }
    return SizedBox(width: original.constraints!.maxWidth, height: original.constraints!.maxHeight, child: content);
  }

  Future<void> load(BuildContext c, int screen) async {
    if (!_allowed || !_screens.contains(screen) || !shell.here(c) || _loading || journey.busy) return;
    final trip = journey.trackedTrip!, session = shell.auth.session!;
    // Keep a still-authorized fresh frame while a serial refresh is pending.
    // It has its own expiry and is cleared on any failed read.
    if (_verified == null) {
      clear();
    } else {
      _reader?.dispose();
      _reader = null;
    }
    final generation = ++_generation;
    _loading = true;
    final reader = TripTrackingController(sessionApi(session), auth: shell.auth);
    _reader = reader;
    _session = session;
    shell.redraw();
    try {
      await reader.load(trip.id);
      // Publish only after the current route, session and both answers agree.
      if (shell.disposed ||
          generation != _generation ||
          !_allowed ||
          !identical(session, shell.auth.session) ||
          !shell.here(c) ||
          journey.trackedTrip?.id != trip.id) {
        if (generation == _generation) clear();
        return;
      }
      _clearShown();
      _route = reader.route;
      _location = reader.location;
      _published = true;
      if (_verified == null) {
        clear();
      } else {
        _show(trip, reader);
      }
      shell.redraw();
    } finally {
      _loading = false;
    }
  }

  void _show(Trip trip, TripTrackingController reader) {
    const life = Duration(seconds: 30);
    final position = reader.location!.recordedAt.add(life), path = reader.route!.route.calculatedAt.add(life);
    final until = position.isBefore(path) ? position : path, published = _route;
    final rider = shell.role == 'rider';
    try {
      _frame = TripMapFrame(
        tripId: trip.id,
        version: trip.version,
        points: published!.route.points,
        captain: _location!.point,
        target: trip.status == 'inProgress' ? trip.destination.point : trip.pickup.point,
        expiresAt: until,
        toPickup: trip.status != 'inProgress',
        top: rider ? 140 : 150,
        bottom: rider ? 40 : 50,
      );
    } on FormatException {
      _clearShown();
    }
    _expiry = Timer(until.difference(appClock.now().toUtc()), () {
      if (shell.disposed || !identical(_route, published)) return;
      _clearShown();
      shell.redraw();
    });
  }

  @override
  void dispose() => clear();
}
