import 'dart:async';
import 'package:flutter/material.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_core/nuqla_core.dart';
import '../../shared/money_text.dart';
import '../../shell/screen_feature.dart';
import '../../shell/screen_shell.dart';
import '../../shell/slot_text.dart';
import '../trip_history_controller.dart';
import '../trip_recovery.dart' show tripDue;
import '../trip_text.dart';
import '../viewed_trip.dart';
import 'rating_screens.dart';

/// Earlier trips on the original rider 26 and captain 12, opened on 9 and 30.
/// History is read-only and never touches the running journey.
final class TripHistoryScreens extends ScreenFeature {
  TripHistoryScreens(
    this.shell,
    this.viewed, {
    required this.ratings,
    this.paysOnline = false,
    this.reports = false,
    this.captainMoney,
    this.onOpened,
    this.rebook,
  });

  final ScreenShell shell;
  final ViewedTrip viewed;
  final RatingScreens ratings;

  /// An unpaid trip is settled from its receipt button.
  final bool paysOnline;

  /// A problem with the trip can be reported to support.
  final bool reports;

  /// Commission and net of a finished trip; null while they are not read.
  final String Function(String key, String tripId)? captainMoney;
  final void Function(Trip)? onOpened;

  /// Prices a new trip to the place of an earlier one; null while booking is switched off.
  final Future<void> Function(BuildContext, Address)? rebook;
  bool _again = false;

  bool get _rider => shell.role == 'rider';
  int get _list => _rider ? 26 : 12;
  int get _detail => _rider ? 9 : 30;
  TripHistoryController? get _history => viewed.history;

  Trip? _row(int index) {
    final rows = _history?.rows ?? const <Trip>[];
    return index >= 0 && index < rows.length ? rows[index] : null;
  }

  String _title(Trip t) => _rider ? t.destination.label : 'الرحلة ${tripReference(t.referenceNumber)}';

  int? _index(ScreenAction a) => (_rider
      ? const {'rider-26-fig-19:2096': 0, 'rider-26-fig-19:2098': 1, 'rider-26-fig-19:2100': 2}
      : const {'captain-12-fig-19:2164': 0, 'captain-12-fig-19:2166': 1, 'captain-12-fig-19:2168': 2})[a.id];

  @override
  Widget? value(String key, Text original) => key.startsWith('history-') ? slotText(original, _text(key)) : null;

  String _text(String key) {
    final history = _history;
    final parts = key.split('-');
    if (parts.length == 3 && parts[1] == 'row') {
      final index = int.tryParse(parts[2]) ?? -1;
      return _rowText(index, true);
    }
    if (parts.length == 3 && parts[1] == 'status') {
      final index = int.tryParse(parts[2]) ?? -1;
      return _rowText(index, false);
    }
    final t = history?.selected;
    if (!viewed.fromHistory || t == null) return key == 'history-reference' ? 'الرحلة غير متاحة' : '—';
    return switch (key) {
      'history-reference' => 'الرحلة ${tripReference(t.referenceNumber)}',
      'history-pickup' => t.pickup.label,
      'history-destination' => t.destination.label,
      // A trip that did not run has nothing measured or earned; "unavailable" would read as a failure.
      'history-measurement' => t.status != 'completed' && t.actualDistanceMeters == null ? '—' : measuredText(t),
      'history-fare' => t.finalFare == null ? '—' : moneyText(t.finalFare!),
      'history-commission' || 'history-net' =>
        t.status != 'completed'
            ? '—'
            : captainMoney != null
            ? captainMoney!(key.replaceFirst('history', 'captain-trip'), t.id)
            : 'غير متاح',
      'history-report' => !reports ? 'الخدمة غير متاحة' : 'الإبلاغ عن مشكلة',
      _ => '—',
    };
  }

  String _rowText(int index, bool title) {
    final t = _row(index);
    if (t == null) {
      if (!title || index != 0) return '';
      final h = _history;
      return h?.busy == true
          ? 'جارٍ تحميل الرحلات'
          : h?.error != null
          ? 'تعذر تحميل الرحلات'
          : 'لا توجد رحلات';
    }
    return title
        ? _title(t)
        : t.status == 'completed' && t.finalFare != null
        ? '${tripStatusText(t)} • ${moneyText(shell.role == 'rider' ? tripDue(t) : t.finalFare!)}'
        : tripStatusText(t);
  }

  @override
  List<ScreenAction> actions(ScreenSpec screen, List<ScreenAction> shown) {
    final history = _history;
    if (history == null) return shown;
    if (screen.number == _list) {
      return [
        for (final a in shown)
          if (a.target == null)
            a
          else if (_row(_index(a) ?? -1) case final trip? when !history.busy)
            ScreenAction(a.id, _title(trip), a.rect, a.target, visible: a.visible),
      ];
    }
    if (!viewed.fromHistory || screen.number != _detail) return shown;
    return [
      for (final a in shown)
        if (a.target == null ||
            !_rider && a.target == 27 && reports ||
            _rider && a.target == 4 && rebook != null ||
            _rider && a.target == 56 && (history.canReceipt || paysOnline && viewed.unpaid() != null) ||
            _rider && a.target == 37 && ratings.eligible(history.selected))
          a,
    ];
  }

  @override
  String? unavailable(int screen, ScreenAction action) =>
      _rider && screen == 9 && action.target == 56 && endedTripStatuses.contains(viewed.trip?.status)
      ? viewed.trip!.status == 'completed'
            ? 'تصدر الفاتورة بعد تأكيد الدفع'
            : 'لا فاتورة لرحلة لم تتم'
      : null;

  @override
  Future<void>? refresh(BuildContext context, int screen) => screen == _list && _history?.atTop == true ? _history!.load() : null;

  @override
  void enter(BuildContext context, int screen) {
    if (screen == _list) unawaited(_load(context));
  }

  /// A rider without any trip sees the original 48 instead of an empty list.
  Future<void> _load(BuildContext c) async {
    final history = _history;
    if (history == null) return;
    await history.load();
    if (_rider && history.rows.isEmpty && !history.busy && history.error == null && history.canList &&
        shell.here(c) && ModalRoute.of(c)?.settings.name == '/screen/$_list') {
      shell.go(c, 48, replace: true);
    }
  }

  @override
  Set<int>? get pressScreens => _rider ? const {8, 9, 26, 31} : const {12, 15, 30, 53};

  @override
  Future<bool?> activate(BuildContext c, int screen, ScreenAction action) async {
    final history = _history, t = action.target;
    if (history == null) return null;
    // Opening the history never waits for a startup recovery in flight: every
    // later booking or offer command is still checked by the journey itself.
    if (_rider ? (screen == 31 || screen == 8) && t == 26 : (screen == 53 || screen == 15) && t == 12) return false;
    if (screen == _list) {
      if (t == null) {
        history.reset();
        return false;
      }
      final trip = _row(_index(action) ?? -1);
      if (trip != null && action.label == _title(trip)) await _open(c, trip);
      return true;
    }
    if (!viewed.fromHistory || screen != _detail) return null;
    if (t == null) return false;
    if (_rider && t == 4 && rebook != null) {
      // The new trip starts from the list, so the old one is no longer in view.
      _again = true;
      Navigator.of(c).pop();
      return true;
    }
    if (_rider && t == 56 && history.canReceipt) {
      final loaded = await history.loadReceipt();
      if (!shell.here(c)) return true;
      loaded ? shell.go(c, 56) : shell.notice(c, history.error ?? 'الإيصال غير متاح');
    } else {
      shell.notice(c, 'الخدمة غير متاحة');
    }
    return true;
  }

  @override
  bool hasBelow(int screen) => screen == _list && _history?.hasNext == true;

  @override
  Future<bool> swipe(BuildContext c, int screen, double velocity) async {
    final history = _history;
    if (history == null || screen != _list) return false;
    if (velocity.abs() >= 100 && shell.here(c)) await (velocity < 0 ? history.next() : history.previous());
    return true;
  }

  Future<void> _open(BuildContext c, Trip row) => _show(c, () => _history!.select(row));

  /// Opens the trip that a notice names.
  Future<void> openId(BuildContext c, String id) => _show(c, () => _history!.selectId(id));

  Future<void> _show(BuildContext c, Future<bool> Function() select) async {
    final history = _history!;
    if (history.busy || viewed.fromHistory || !shell.here(c)) return;
    if (!await select()) {
      if (shell.here(c)) shell.notice(c, history.error ?? 'تعذر تحميل الرحلة');
      return;
    }
    final trip = history.selected;
    if (!shell.here(c) || trip == null) return;
    viewed.fromHistory = true;
    _again = false;
    shell.redraw();
    onOpened?.call(trip);
    try {
      await Navigator.of(c).pushNamed('/screen/$_detail');
    } finally {
      viewed.fromHistory = false;
      if (!shell.disposed) {
        history.clearSelection();
        shell.redraw();
      }
    }
    if (_again && c.mounted && shell.here(c)) await rebook!(c, trip.destination);
  }
}
