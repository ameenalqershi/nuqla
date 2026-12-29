import 'dart:async';
import 'package:flutter/material.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_core/nuqla_core.dart';
import '../../shell/row_icons.dart';
import '../../device_location/google_trip_map.dart';
import '../../shared/list_filter.dart';
import '../../shared/list_handoff.dart';
import '../../shared/change_confirmation.dart';
import '../../shared/money_text.dart';
import '../../shared/yemen_time.dart';
import '../../shell/screen_feature.dart';
import '../../shell/screen_shell.dart';
import '../../shell/slot_text.dart';
import '../staff_completion_controller.dart';
import '../trip_history_controller.dart';
import '../trip_text.dart';
import 'operator_cancellation.dart';
import 'trips_browser.dart';

/// All trips on the original control 3, one of them on 4 and 40, and its
/// events on 69. On 40 the original «متابعة الإجراء» confirms a quoted
/// cancellation, or for a running trip offers staff completion at the
/// booked estimate, which the server allows only for a stuck trip.
final class ControlTripScreens extends ScreenFeature {
  ControlTripScreens(
    this.shell,
    this.handoff,
    this.trips, {
    this.cancellation,
    this.completion,
    required this.mayReassign,
    this.safety = false,
  });

  final ScreenShell shell;
  final ListHandoff handoff;

  /// Null while trips are not read here; then nothing is shown or opened.
  final TripHistoryController? trips;
  final OperatorCancellation? cancellation;
  final StaffCompletionController? completion;
  final bool Function(Trip?) mayReassign;
  final bool safety;

  static const _screens = [3, 4, 40, 62, 69];
  static const _cancelRow = 'control-40-local-5-69-20-272', _proceed = 'control-40-local-5-69-20-754';
  int _eventOffset = 0;
  static const _rows = {
    'control-03-fig-19:2208': 0,
    'control-03-fig-19:2210': 1,
    'control-03-fig-19:2212': 2,
    'control-03-fig-19:2214': 3,
    'control-03-fig-19:2216': 4,
  };

  /// The three drawn choices above the list, and the state each one shows.
  static const _chips = {
    'control-03-all': ('كل الرحلات', 20.0, null),
    'control-03-running': ('الرحلات الجارية', 137.0, 'inProgress'),
    'control-03-waiting': ('الرحلات المعلقة', 254.0, 'searching'),
  };
  Trip? _rowAt(int index) {
    final rows = trips?.rows ?? const <Trip>[];
    return index >= 0 && index < rows.length ? rows[index] : null;
  }

  String _title(Trip trip) => '${tripReference(trip.referenceNumber)} • ${tripStatusText(trip)}';
  String _eventStatus(String status) => switch (status) {
    'searching' => 'تم الحجز',
    'assigned' => 'قبول الكابتن',
    'arriving' => 'الكابتن في الطريق',
    'arrived' => 'الوصول للراكب',
    'inProgress' => 'بدء الرحلة',
    'completed' => 'إنهاء الرحلة',
    'cancelled' => 'إلغاء الرحلة',
    'noShow' => 'بلاغ عدم حضور',
    _ => 'حالة غير متاحة',
  };
  static const _completeLabel = 'إنهاء بالأجرة المقدّرة';
  String get _completeText => completion?.busy == true ? 'جارٍ التحقق' : _completeLabel;

  @override
  Widget? value(String key, Text original) => key.startsWith('control-trip-chip-')
      ? original
      : key.startsWith('control-trip-')
      ? slotText(original, _text(key))
      : null;

  String _text(String key) {
    final t = trips?.selected;
    switch (key) {
      case 'control-trip-list-scope':
        return trips?.canList == true
            ? trips!.filter.summary(tripStates, 'ضمن صلاحياتك • كل الفترات')
            : 'الرحلات غير متاحة';
      // The row that reaches both sides of the trip.
      case 'control-trip-management-unavailable':
        if (!safety) return 'الإجراء غير متاح';
        return const ['assigned', 'arriving', 'arrived', 'inProgress'].contains(t?.status)
            ? 'رقم الراكب أو الكابتن'
            : 'متاح أثناء الرحلة فقط';
      case 'control-trip-cancel-state':
        return cancellation?.stateText(t) ?? 'الإجراء غير متاح';
      case 'control-trip-proceed':
        if (completion?.eligible(t) == true) return _completeText;
        return cancellation?.proceedText(t) ?? 'متابعة الإجراء';
      case 'control-trip-reassign-state':
        return mayReassign(t) ? 'للطلبات المؤهلة' : 'الإجراء غير متاح';
    }
    if (key.startsWith('control-trip-row-') || key.startsWith('control-trip-sub-')) return _rowText(key);
    if (key.startsWith('control-trip-event-')) return _eventText(key);
    if (t == null) return key == 'control-trip-reference' ? 'الرحلة غير متاحة' : '—';
    return switch (key) {
      'control-trip-reference' => 'الرحلة ${tripReference(t.referenceNumber)}',
      'control-trip-status' => tripStatusText(t),
      'control-trip-rider' => t.rider.displayName,
      'control-trip-captain' => t.captain?.displayName ?? 'لم يُسند كابتن',
      'control-trip-fare' =>
        t.finalFare == null
            ? 'تقديري • ${moneyText(t.quote.amount)}'
            : '${t.fareBasis == 'estimated' ? 'نهائي بالتقدير' : 'نهائي'} • ${moneyText(t.finalFare!)}',
      'control-trip-timeline-summary' => t.timeline.isEmpty ? 'لا توجد أحداث' : _event(t.timeline.last),
      _ => '—',
    };
  }

  @override
  IconData? rowIcon(String key) => !key.startsWith('control-trip-icon-') ? null : _icon(_rowAt(rowOf(key)));

  /// The icon that fits the state of a trip.
  IconData? _icon(Trip? trip) => switch (trip?.status) {
    null => null,
    'searching' => Icons.schedule,
    'completed' => Icons.check_circle_outline,
    'cancelled' || 'noShow' => Icons.cancel_outlined,
    _ => subjectIcons['trip'],
  };

  /// Staff who may read the trips see all of them on 3, under the drawn filter button and choices.
  @override
  List<Widget> extras(BuildContext context, int screen) => screen != 3 || trips?.canList != true
      ? const []
      : [
          Positioned(
            top: 158,
            left: 0,
            width: 390,
            height: 664,
            child: TripsBrowser(
              trips: trips!,
              rowKeys: [
                for (final MapEntry(:key, :value) in _rows.entries)
                  if (value >= 0) key,
              ],
              title: _title,
              icon: _icon,
              onOpen: _open,
            ),
          ),
        ];

  String _rowText(String key) {
    final index = int.tryParse(key.split('-').last) ?? -1, trip = _rowAt(index), x = trips;
    final title = key.startsWith('control-trip-row-');
    // A role that may read the trips sees every one in the list above; the drawn rows stay blank beneath.
    if (x?.canList == true) return '';
    if (trip != null) return title ? _title(trip) : '${trip.pickup.label} ← ${trip.destination.label}';
    if (index != 0) return '';
    if (!title) return x?.busy != true && x?.error != null ? '${x!.error!} اضغط هنا للمحاولة.' : '';
    if (x?.busy == true) return 'جارٍ تحميل الرحلات';
    if (x?.error != null) return 'تعذر تحميل الرحلات';
    return x?.canList == true ? 'لا توجد رحلات' : 'الرحلات غير متاحة';
  }

  String _event(TripStatusEvent event) => switch (event.eventKind) {
    'assignment_released' => 'تحرير الإسناد السابق',
    'meter_gap_bridged' => 'تجاوز انقطاع الموقع',
    'estimated_fare' => 'إنهاء بالأجرة المقدّرة',
    _ => _eventStatus(event.status),
  };

  String _eventText(String key) {
    final index = (int.tryParse(key.split('-').last) ?? -1) + _eventOffset;
    final timeline = trips?.selected?.timeline ?? const <TripStatusEvent>[];
    if (index < 0 || index >= timeline.length) return '';
    return key.startsWith('control-trip-event-time-')
        ? yemenClock(timeline[index].occurredAt)
        : _event(timeline[index]);
  }

  /// The position of a running trip is not read here, and the original picture
  /// would look like one.
  @override
  Widget? mapSlot(BuildContext context, String key, Container original) => key != 'control-trip-map-04'
      ? null
      : SizedBox(
          width: original.constraints!.maxWidth,
          height: original.constraints!.maxHeight,
          child: unavailableTripMap('الخريطة الحية غير متاحة'),
        );

  @override
  List<ScreenAction> actions(ScreenSpec screen, List<ScreenAction> shown) {
    final x = trips, number = screen.number, selected = x?.busy == true ? null : x?.selected;
    if (!_screens.contains(number)) return shown;
    if (number == 3) {
      // The rows of the list answer for themselves; the filter button and the drawn choices stay.
      if (x?.canList != true)
        return [
          for (final a in shown)
            if (a.target == null) a,
        ];
      return [
        for (final a in shown)
          if (a.target == null || a.target == 62) a,
        for (final MapEntry(:key, value: (label, left, _)) in _chips.entries)
          ScreenAction(key, label, Rect.fromLTWH(left, 120, 105, 32), 3),
      ];
    }
    if (selected == null || number == 62 || number == 69)
      return [
        for (final a in shown)
          if (a.target == null) a,
      ];
    if (number == 4)
      return [
        for (final a in shown)
          if (a.target == null || a.target == 69 || a.target == 40) a,
      ];
    return [for (final a in shown) ?_manage(a, selected)];
  }

  @override
  String? unavailable(int screen, ScreenAction action) {
    final t = trips?.selected, x = cancellation?.controller;
    if (screen != 40 || t == null) return null;
    if (trips!.busy || x?.busy == true) return 'جارٍ التحميل، لحظة من فضلك';
    if (const ['completed', 'cancelled', 'noShow'].contains(t.status)) return 'انتهت هذه الرحلة، فلا يمكن تغييرها';
    if (action.target == 5) {
      if (x?.quoteFor(t) != null) return 'أكمل الإلغاء أو ارجع قبل إعادة التعيين';
      return const ['assigned', 'arriving'].contains(t.status)
          ? 'إعادة التعيين خارج صلاحياتك أو لا تناسب طريقة الدفع'
          : t.status == 'searching'
          ? 'لم يُسند كابتن بعد، فلا حاجة لإعادة التعيين'
          : 'وصل الكابتن إلى الراكب، فلا يمكن استبداله';
    }
    if (action.id == _cancelRow) {
      if (t.status == 'inProgress') return 'بدأت الرحلة، ولا تُلغى بعد البدء';
      return x?.permitted == true ? 'لا تُلغى من هنا رحلة مدفوعة إلكترونيًا' : 'إلغاء الرحلات خارج صلاحياتك';
    }
    return action.id == _proceed ? 'اختر أولًا إعادة التعيين أو الإلغاء من القائمة' : null;
  }

  /// One action of the original 40, or null when this trip does not allow it.
  ScreenAction? _manage(ScreenAction a, Trip trip) {
    final x = cancellation?.controller, quoted = x?.quoteFor(trip) != null;
    if (a.target == null || a.target == 5 && !quoted && mayReassign(trip)) return a;
    if (a.id == _cancelRow)
      return x?.canQuote(trip) == true ? ScreenAction(a.id, 'إلغاء الرحلة', a.rect, a.target) : null;
    if (a.id == _proceed && quoted) {
      return x!.canConfirm(trip) ? ScreenAction(a.id, cancellation!.proceedText(trip), a.rect, a.target) : null;
    }
    if (a.id == _proceed && completion?.eligible(trip) == true)
      return ScreenAction(a.id, _completeText, a.rect, a.target);
    return a.target == 69 || a.id == 'control-40-fig-19:2222' && safety ? a : null;
  }

  @override
  Future<void>? refresh(BuildContext context, int screen) => switch (screen) {
    3 => trips?.fresh(),
    // A cancellation being confirmed belongs to the trip exactly as it was read.
    4 || 40 || 69 when cancellation?.open != true && completion?.busy != true => trips?.refreshSelected(),
    _ => null,
  };

  @override
  void enter(BuildContext context, int screen) {
    if (screen == 3) unawaited(trips?.load(handoff.takeTrips()));
  }

  @override
  bool hasBelow(int screen) => switch (screen) {
    69 => _eventOffset + 5 < (trips?.selected?.timeline.length ?? 0),
    _ => false,
  };

  @override
  Future<bool> swipe(BuildContext c, int screen, double velocity) async {
    if (screen != 3 && screen != 69) return false;
    final x = trips;
    // The list on 3 scrolls by itself.
    if (screen == 3 || x == null || velocity.abs() < 100 || !shell.here(c)) return true;
    final count = x.selected?.timeline.length ?? 0;
    if (velocity < 0 && _eventOffset + 5 < count) _eventOffset += 5;
    if (velocity > 0) _eventOffset = (_eventOffset - 5).clamp(0, count);
    shell.redraw();
    return true;
  }

  @override
  Set<int>? get pressScreens => const {1, 3, 4, 40, 62, 69};

  @override
  Future<bool?> activate(BuildContext c, int screen, ScreenAction action) async {
    final t = action.target;
    if (screen == 1 && t == 3 && trips != null) return false;
    if (!_screens.contains(screen)) return null;
    if (t == null) return false;
    final trip = trips?.selected;
    if (screen == 3) {
      if (_chips[action.id] case (_, _, final state)) {
        final x = trips!;
        if (x.busy) return true;
        final again = x.filter.status == state;
        await x.load(x.filter.copy()..status = state);
        if (again && x.error == null && shell.here(c)) shell.notice(c, 'حُدّثت قائمة الرحلات');
        return true;
      }
    } else if (trip == null || screen != 4 && screen != 40) {
      return true;
    } else if (screen == 40 && action.id == _cancelRow) {
      await cancellation?.choose(c, trip);
    } else if (screen == 40 && action.id == _proceed && cancellation?.controller.quoteFor(trip) != null) {
      await cancellation!.confirm(c, trip);
    } else if (screen == 40 && action.id == _proceed && completion?.eligible(trip) == true) {
      await _complete(c, trip);
    } else if (t == 69 || screen == 4 && t == 40 || screen == 40 && t == 5 && mayReassign(trip)) {
      await _openSection(c, t);
    }
    return true;
  }

  /// After an explicit confirmation, asks the server to complete this exact
  /// revision at the booked estimate; its refusal is shown as sent.
  Future<void> _complete(BuildContext c, Trip trip) async {
    final x = completion!;
    if (!x.canComplete(trip) || !shell.here(c)) return;
    final answer = await confirmChange(
      c,
      _completeLabel,
      [
        'الرحلة ${tripReference(trip.referenceNumber)}',
        'الأجرة المقدّرة عند الحجز ${moneyText(trip.quote.amount)}',
        'تُقبل فقط إذا تعطّل عدّاد الرحلة أو انقطع موقع الكابتن، ويبقى تحصيل النقد على الكابتن.',
      ],
      [('complete', 'إنهاء الرحلة')],
    );
    if (answer != 'complete' || !shell.here(c) || trips?.selected?.version != trip.version) return;
    final done = await x.complete(trip);
    if (!shell.here(c)) return;
    shell.notice(c, done ? 'أُنهيت الرحلة بالأجرة المقدّرة' : x.error ?? 'تعذر إنهاء الرحلة');
    await trips?.refreshSelected();
  }

  Future<void> _open(BuildContext c, Trip row) async {
    final h = trips;
    if (h == null || h.busy || !shell.here(c)) return;
    if (!h.canDetail) return shell.notice(c, 'تفاصيل الرحلات خارج صلاحياتك');
    if (!await h.select(row)) {
      if (shell.here(c)) shell.notice(c, h.error ?? 'الرحلة غير متاحة');
      return;
    }
    if (!shell.here(c) || h.selected == null) return;
    try {
      await Navigator.of(c).pushNamed('/screen/4');
    } finally {
      if (!shell.disposed) {
        // Back on the list where it was left, with what changed meanwhile.
        h.clearSelection();
        await h.fresh();
      }
    }
  }

  Future<void> _openSection(BuildContext c, int screen) async {
    final h = trips;
    if (h == null || !h.canDetail || h.busy || !shell.here(c)) return;
    if (!await h.refreshSelected()) {
      if (shell.here(c)) shell.notice(c, h.error ?? 'الرحلة غير متاحة');
      return;
    }
    if (!shell.here(c) || h.selected == null) return;
    _eventOffset = 0;
    shell.redraw();
    await Navigator.of(c).pushNamed('/screen/$screen');
    if (shell.here(c) && !shell.disposed) await h.refreshSelected();
  }
}
