import 'dart:async';
import 'package:flutter/material.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_core/nuqla_core.dart';
import '../../device_location/google_trip_map.dart';
import '../../device_location/rider_device_pickup.dart';
import '../../shell/app_foreground.dart';
import '../../shell/screen_feature.dart';
import '../../shell/screen_shell.dart';
import '../../shell/slot_text.dart';

/// The pickup point on the original rider 20 and 30. It comes from the phone or
/// from a deliberate choice on the map, and always needs a confirmation.
final class PickupScreens extends ScreenFeature {
  PickupScreens(
    this.shell,
    this.device, {
    required this.foreground,
    required this.mayStart,
    required this.onStart,
    required this.onDestination,
    required this.editingPlace,
    this.showsMap = false,
    this.mapBuilder,
  }) {
    _watchSession();
  }

  final ScreenShell shell;

  /// Null while this phone's location is not used.
  final RiderDevicePickup? device;
  final AppForeground foreground;

  /// Whether another trip may be started from here; explains why when not.
  final Future<bool> Function(BuildContext) mayStart;
  final VoidCallback onStart;

  /// Continues to a destination that was chosen before the pickup point.
  final Future<void> Function(BuildContext, Address) onDestination;

  /// Screen 3 also chooses the address of a saved place.
  final bool Function() editingPlace;
  final bool showsMap;
  final PickupMapBuilder? mapBuilder;

  Address? _destination;
  Session? _session;
  GeoPoint? _anchor;
  int _mapEpoch = 0;
  bool _moving = false;

  void _watchSession() {
    if (device == null) return;
    var known = shell.auth.session;
    shell.onSessionChange(() {
      final session = shell.auth.busy ? null : shell.auth.session;
      if (shell.disposed || identical(session, known)) return;
      known = session;
      _forget();
    });
    foreground.onChange((active) {
      // During the first native permission dialog no map or anchor is visible
      // yet. Do not invalidate the pending authorization reply.
      if (!active && (_anchor != null || _moving)) _clearMap();
    });
  }

  void _clearMap() {
    ++_mapEpoch;
    _anchor = null;
    _moving = false;
  }

  void _forget() {
    _destination = null;
    _session = null;
    _clearMap();
  }

  @override
  Widget? value(String key, Text original) {
    if (!key.startsWith('pickup-')) return null;
    final text = slotText(original, _text(key)), candidate = device?.candidate;
    // The full address stays readable even when the original title slot is
    // shorter than the provider address.
    return key == 'pickup-title' && candidate != null
        ? Tooltip(message: candidate.formattedAddress, child: text)
        : text;
  }

  String _text(String key) {
    final device = this.device, candidate = device?.candidate;
    if (key == 'pickup-map') return 'خريطة غير حية';
    if (device == null) return key == 'pickup-title' ? 'تحديد الموقع غير متاح' : '—';
    return switch (key) {
      'pickup-title' => candidate?.label ?? (device.busy ? 'جارٍ تحديد الموقع' : 'حدد موقع الانطلاق'),
      'pickup-detail' =>
        candidate == null
            ? (_moving
                  ? 'حرّك الخريطة لاختيار النقطة'
                  : device.error ?? (_anchor != null ? 'حرّك الخريطة لاختيار النقطة' : 'تحقق من الموقع الدقيق'))
            : candidate.formattedAddress == candidate.label
            ? 'أكّد النقطة للمتابعة'
            : candidate.formattedAddress,
      'pickup-confirm' =>
        device.busy || _moving
            ? 'جارٍ التحقق'
            : candidate == null
            ? 'إعادة المحاولة'
            : 'تأكيد الموقع',
      'pickup-settings-title' => 'خدمات الموقع',
      'pickup-settings-info' => 'تحقق من إذن الموقع الدقيق',
      'pickup-settings-action' => 'تحديد الموقع',
      _ => '—',
    };
  }

  @override
  Widget? mapSlot(BuildContext c, String key, Container original) {
    if (key != 'rider-pickup-map-20') return null;
    if (!showsMap) return original;
    final session = _session, anchor = _anchor, device = this.device, generation = _mapEpoch;
    bool current() =>
        shell.here(c) &&
        foreground.active &&
        session != null &&
        identical(session, shell.auth.session) &&
        identical(session, _session) &&
        generation == _mapEpoch;
    Widget child = unavailableTripMap('حدد موقعك أو ابحث عن وجهة أولاً');
    if (current() && anchor != null && device != null && TripMapFrame.validPoint(anchor)) {
      void moving() {
        if (!current()) return;
        _moving = true;
        device.clear();
        shell.redraw();
      }

      void selected(GeoPoint point) {
        if (!current() || !_moving || !TripMapFrame.validPoint(point)) return;
        _moving = false;
        unawaited(device.resolveManual(point));
      }

      final candidate = device.candidate?.point;
      child =
          mapBuilder?.call(anchor, candidate, moving, selected) ??
          GooglePickupMap(
            key: ValueKey(generation),
            anchor: anchor,
            candidate: candidate,
            moving: moving,
            selected: selected,
          );
    }
    return SizedBox(width: original.constraints!.maxWidth, height: original.constraints!.maxHeight, child: child);
  }

  @override
  List<ScreenAction> actions(ScreenSpec screen, List<ScreenAction> shown) {
    final device = this.device;
    if (device == null || screen.number != 20 && screen.number != 30) return shown;
    if (screen.number == 20 && (device.busy || _moving)) return const [];
    final label = screen.number == 30 ? 'تحديد الموقع' : _text('pickup-confirm');
    return [for (final a in shown) ScreenAction(a.id, label, a.rect, a.target, visible: a.visible)];
  }

  @override
  void enter(BuildContext context, int screen) {
    if (screen != 20 && _session != null) {
      device?.clear();
      _forget();
    }
    if (screen == 20 && device != null && identical(_session, shell.auth.session)) unawaited(_capture(context));
  }

  @override
  Set<int>? get pressScreens => const {2, 3, 20, 30};

  @override
  Future<bool?> activate(BuildContext c, int screen, ScreenAction action) async {
    final device = this.device, t = action.target;
    if (device == null) return null;
    if (screen == 3 && t == 20 && !editingPlace() || screen == 2 && t == 30 || screen == 30 && t == 2) {
      await begin(c);
      return true;
    }
    if (screen == 20) {
      await _confirm(c, device);
      return true;
    }
    if (screen == 3 && t == null && !editingPlace() || screen == 2 && t == 3) {
      device.clear();
      _forget();
    }
    return null;
  }

  Future<void> _confirm(BuildContext c, RiderDevicePickup device) async {
    if (device.busy || _moving) return;
    if (!identical(_session, shell.auth.session)) {
      device.clear();
      shell.notice(c, 'أعد تحديد نقطة الانطلاق');
      return;
    }
    final displayed = device.candidate;
    if (displayed == null) return _capture(c);
    if (!device.confirm(displayed)) {
      shell.notice(c, 'تعذر تأكيد الموقع');
      return;
    }
    final destination = _destination;
    _forget();
    if (destination == null) {
      shell.go(c, 3, replace: true);
    } else {
      await onDestination(c, destination);
    }
  }

  Future<void> _capture(BuildContext c) async {
    final device = this.device, session = _session, generation = _mapEpoch;
    if (device == null || session == null || !identical(session, shell.auth.session) || _moving) return;
    await device.capture();
    if (!shell.here(c) ||
        generation != _mapEpoch ||
        !identical(session, shell.auth.session) ||
        !identical(session, _session) ||
        _moving)
      return;
    // A real destination is an initial camera anchor only. It cannot become
    // pickup without a deliberate map selection and confirmation.
    if (showsMap) _anchor ??= device.candidate?.point ?? _destination?.point;
    shell.redraw();
  }

  Future<void> begin(BuildContext c, {Address? destination}) async {
    final device = this.device, session = shell.auth.session;
    if (device == null || session == null || device.busy || !shell.here(c)) return;
    if (!await mayStart(c)) return;
    if (!shell.here(c) || !identical(shell.auth.session, session)) return;
    device.clear();
    onStart();
    _clearMap();
    _destination = destination;
    _session = session;
    shell.go(c, 20);
  }
}
