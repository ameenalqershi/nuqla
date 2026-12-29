import 'dart:async';
import 'package:flutter/material.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_core/nuqla_core.dart';
import '../../shell/row_icons.dart';
import '../../captains/captain_account_controller.dart';
import '../../captains/control_captains_controller.dart';
import '../../shared/change_confirmation.dart';
import '../../shared/error_message.dart';
import '../../trips/trip_history_controller.dart';
import '../../shared/list_filter.dart';
import '../rider_directory.dart';
import '../../shared/choice_sheet.dart';
import '../../shell/screen_feature.dart';
import '../../shell/screen_shell.dart';
import '../../shell/session_gate.dart';
import '../../shell/slot_text.dart';
import '../../shared/list_handoff.dart';
import '../../geography/data/service_catalog.dart';
import '../../shared/money_text.dart';

/// The original control screens 09 and 10 (customers), 62 (trip filter) and 65 (people filter).
final class ControlListScreens extends ScreenFeature {
  ControlListScreens(
    this.shell,
    this.handoff,
    this.catalog, {
    required SessionGate gate,
    required this.mayReadTickets,
    this.riders,
    this.trips,
    this.captains,
    this.account,
  }) {
    gate.follow((_) {
      draft = ListFilter();
      _from = null;
      handoff.clear();
    });
  }

  final ScreenShell shell;
  final ListHandoff handoff;
  final ServiceCatalog catalog;
  final bool Function() mayReadTickets;

  /// Null when customer management is switched off; the filters still work.
  final RiderDirectory? riders;

  /// Null while that list is not read here.
  final TripHistoryController? trips;
  final ControlCaptainsController? captains;
  final CaptainAccountController? account;

  ListFilter draft = ListFilter();
  bool _forRiders = false, _loading = false;
  int? _from;

  static const _rows = {'control-09-fig-19:2250': 0, 'control-09-fig-19:2252': 1, 'control-09-fig-19:2254': 2};
  static String _state(RiderAdminSummary r) => riderStates[r.profile.status] ?? 'طلب حذف الحساب';
  static String _trips(int n) => switch (n) {
    0 => 'لا توجد رحلات',
    1 => 'رحلة واحدة',
    2 => 'رحلتان',
    >= 3 && <= 10 => '$n رحلات',
    _ => '$n رحلة',
  };
  static String _tickets(int n) => switch (n) {
    0 => 'لا توجد تذاكر مفتوحة',
    1 => 'تذكرة مفتوحة',
    2 => 'تذكرتان مفتوحتان',
    >= 3 && <= 10 => '$n تذاكر مفتوحة',
    _ => '$n تذكرة مفتوحة',
  };

  String _balance({bool full = false}) {
    String riyals(Money m) => moneyText(m);
    if (riders?.canReadWallet != true) return 'خارج صلاحياتك';
    final w = riders?.wallet;
    if (w == null) return 'تعذر قراءة الرصيد';
    return full ? 'المتاح ${riyals(w.available)} • المحجوز ${riyals(w.held)}' : riyals(w.available);
  }

  @override
  IconData? rowIcon(String key) => key.startsWith('control-rider-icon-') ? subjectIcons['account'] : null;

  String text(String key) {
    final x = riders, r = x?.selected;
    if (key.startsWith('control-rider-row-')) {
      final index = int.parse(key.split('-').last),
          row = index < (x?.rows.length ?? 0) ? x!.rows[index] : null,
          name = key.contains('-name-');
      if (row != null) return name ? riderName(row) : '${_state(row)} • ${_trips(row.tripCount)}';
      if (index != 0 || !name) return '';
      return x == null || !x.canList
          ? 'قائمة العملاء غير متاحة'
          : x.busy
          ? 'جارٍ التحميل'
          : x.error != null
          ? 'تعذر تحميل العملاء'
          : 'لا توجد نتائج';
    }
    String value(String Function(RiderAdminSummary) read) =>
        r == null ? (x?.busy == true ? 'جارٍ التحميل' : '—') : read(r);
    return switch (key) {
      'control-rider-filter' => x?.filter.summary(riderStates, 'حسب المدينة والحالة') ?? 'غير متاح',
      'control-rider-name' => value(riderName),
      'control-rider-reference' => value((r) => 'ID: ${r.referenceNumber} • ${_state(r)}'),
      'control-rider-wallet' => value((_) => _balance()),
      'control-rider-trips' => value(
        (r) =>
            r.cancelledTripCount == 0 ? _trips(r.tripCount) : '${_trips(r.tripCount)} • ${r.cancelledTripCount} ملغاة',
      ),
      'control-rider-tickets' => value((r) => _tickets(r.openTicketCount)),
      'control-rider-account' => value(
        (r) => !_mayChange(r)
            ? 'خارج صلاحياتك'
            : r.profile.status == 'suspended'
            ? 'إعادة تفعيل الحساب'
            : 'تعليق الحساب',
      ),
      'control-filter-city' => draft.city?.name ?? 'كل المدن المتاحة لك',
      'control-filter-category' => draft.category?.name ?? 'الكل',
      'control-filter-trip-status' => tripStates[draft.status] ?? 'الكل',
      'control-filter-period' => tripPeriods[draft.days] ?? 'كل الفترات',
      // The list holds every trip, however it was paid; the screen draws no choice here.
      'control-filter-payment' => 'الكل',
      'control-filter-title' => _forRiders ? 'بحث وتصفية العملاء' : 'بحث وتصفية الكباتن',
      'control-filter-people-status' => (_forRiders ? riderStates : captainStates)[draft.status] ?? 'الكل',
      'control-filter-label-2' => _forRiders ? 'الاسم أو الهاتف أو الرقم' : 'الفئة',
      'control-filter-value-2' => _forRiders ? draft.query ?? 'الكل' : draft.category?.name ?? 'الكل',
      'control-filter-label-3' => _forRiders ? 'إعادة الضبط' : 'التوثيق',
      'control-filter-value-3' => _forRiders ? 'مسح كل الاختيارات' : documentStates[draft.documents] ?? 'الكل',
      _ => '—',
    };
  }

  bool _mayChange(RiderAdminSummary r) => r.profile.status != 'pendingDeletion' && account?.mayChange('rider') == true;

  @override
  List<ScreenAction> actions(ScreenSpec screen, List<ScreenAction> shown) =>
      _rowsOf(screen.number, screen.actions) ?? shown;

  /// Null leaves the list of this screen as it is.
  List<ScreenAction>? _rowsOf(int screen, List<ScreenAction> list) {
    ScreenAction at(String id, String label, double y) =>
        ScreenAction('control-filter-$id', label, Rect.fromLTWH(20, y, 350, 75), screen);
    final x = riders;
    return switch (screen) {
      9 => [
        for (final a in list)
          if (_rows[a.id] case final index?) ...[
            if (x != null && !x.busy && index < x.rows.length)
              ScreenAction(a.id, riderName(x.rows[index]), a.rect, a.target, visible: a.visible),
          ] else if (a.target == null || x?.canList == true)
            a,
      ],
      10 => [
        for (final a in list)
          if (a.target == null || x?.selected != null && (a.target != 39 || _mayChange(x!.selected!))) a,
      ],
      62 => [
        ...list,
        at('city', 'المدينة', 126),
        at('status', 'الحالة', 217),
        at('period', 'الفترة', 308),
        at('category', 'الفئة', 490),
      ],
      65 => [
        ...list,
        at('city', 'المدينة', 126),
        at('status', 'الحالة', 217),
        at(_forRiders ? 'query' : 'category', text('control-filter-label-2'), 308),
        at(_forRiders ? 'reset' : 'documents', text('control-filter-label-3'), 399),
      ],
      _ => null,
    };
  }

  @override
  Widget? value(String key, Text original) =>
      key.startsWith('control-rider-') || key.startsWith('control-filter-') ? slotText(original, text(key)) : null;

  @override
  Future<void>? refresh(BuildContext context, int screen) => switch (screen) {
    9 when riders?.atTop == true => riders!.load(riders!.filter),
    10 => riders?.again(),
    _ => null,
  };

  @override
  void enter(BuildContext context, int screen) {
    if (screen == 9 && riders != null) unawaited(_load(context, riders!));
  }

  Future<void> _load(BuildContext c, RiderDirectory x) async {
    await x.load();
    if (x.error != null && shell.here(c)) shell.notice(c, x.error!);
  }

  @override
  bool hasBelow(int screen) => screen == 9 && riders?.hasNext == true;

  @override
  Future<bool> swipe(BuildContext c, int screen, double velocity) async {
    if (screen != 9) return false;
    final x = riders;
    if (x == null || velocity.abs() < 100 || !shell.here(c)) return true;
    await (velocity < 0 ? x.next() : x.previous());
    if (x.error != null && shell.here(c)) shell.notice(c, x.error!);
    return true;
  }

  /// Null when the tap belongs to another feature; otherwise whether it was handled here.
  @override
  Future<bool?> activate(BuildContext c, int screen, ScreenAction action) async {
    final t = action.target, x = riders;
    if (t == null) return null;
    switch (screen) {
      case 26 when t == 9 && x != null:
        if (x.canList) return false;
        shell.denied(c, 'إدارة العملاء خارج صلاحياتك');
        return true;
      case 3 when t == 62:
        _from = 3;
        draft = trips?.filter.copy() ?? ListFilter();
        return trips?.canList != true;
      case 6 || 67 when t == 65 && captains != null:
        _from = screen;
        _forRiders = false;
        draft = screen == 67 ? captains!.applied.copy() : ListFilter();
        if (captains!.canList) return false;
        shell.denied(c, 'قائمة الكباتن خارج صلاحياتك');
        return true;
      case 11 when t == 8 && captains != null:
        if (!captains!.canList) {
          shell.denied(c, 'قائمة الكباتن خارج صلاحياتك');
          return true;
        }
        handoff.toCaptains(ListFilter(documents: 'expired'));
        shell.go(c, 67);
        return true;
      case 9 when x != null:
        if (t == 65) {
          _from = 9;
          _forRiders = true;
          draft = x.filter.copy();
          return false;
        }
        final index = _rows[action.id];
        if (index == null || index >= x.rows.length || action.label != riderName(x.rows[index])) return true;
        if (await x.open(x.rows[index].profile.id)) {
          if (shell.here(c)) shell.go(c, 10);
        } else if (shell.here(c)) {
          shell.notice(c, x.error ?? 'تعذر فتح بيانات العميل');
        }
        return true;
      case 10 when x?.selected != null:
        final rider = x!.selected!;
        switch (t) {
          case 3 when trips?.canList == true:
            handoff.toTrips(ListFilter(rider: rider));
            shell.go(c, 3);
          case 19 when mayReadTickets():
            handoff.toTickets(ListFilter(rider: rider));
            shell.go(c, 19);
          case 39 when _mayChange(rider):
            shell.field('control-account-notes').clear();
            account!.beginRider(rider);
            shell.go(c, 39);
          case 16:
            shell.notice(c, _balance(full: true));
          default:
            shell.denied(c, 'هذه البيانات خارج صلاحياتك');
        }
        return true;
      case 54:
        shell.go(c, _emptyFilter ?? 62, replace: true);
        return true;
      case 62 || 65 when _from != null:
        if (action.id.startsWith('control-filter-')) {
          await _choose(c, screen, action.id.substring(15));
          shell.changed();
          return true;
        }
        return _apply(c, screen);
      default:
        return null;
    }
  }

  Future<bool> _apply(BuildContext c, int screen) async {
    final target = screen == 62
            ? 3
            : _forRiders
            ? 9
            : 67,
        chosen = draft.copy();
    if (_from != target) {
      handoff.toCaptains(chosen);
      shell.go(c, target);
      return true;
    }
    Navigator.of(c).pop();
    unawaited(
      Future<Object?>.value(switch (target) {
        3 => trips?.load(chosen),
        9 => riders?.load(chosen),
        _ => captains?.filter(chosen),
      }).then((_) => _sayWhenEmpty(target, screen, chosen)),
    );
    return true;
  }

  /// The original 54, when the chosen filter leaves nothing. Its button opens the same filter again.
  void _sayWhenEmpty(int list, int filter, ListFilter chosen) {
    final empty = switch (list) {
      3 => trips != null && trips!.error == null && !trips!.busy && trips!.rows.isEmpty,
      9 => riders != null && riders!.error == null && !riders!.busy && riders!.rows.isEmpty,
      _ => captains != null && captains!.error == null && !captains!.busy && captains!.rows.isEmpty,
    };
    if (!empty || chosen.summary(const {}, '').isEmpty && chosen.status == null || shell.disposed) return;
    String? front;
    shell.navigator?.popUntil((r) {
      front = r.settings.name;
      return true;
    });
    if (front != '/screen/$list') return;
    _emptyFilter = filter;
    shell.navigator!.pushNamed('/screen/54');
  }

  /// The filter screen that left nothing.
  int? _emptyFilter;

  Future<void> _choose(BuildContext c, int screen, String field) async {
    Future<void> pick(String title, Map<String, String> values, void Function(String?) set) async {
      final value = await chooseFrom(c, title, [('', 'الكل'), for (final e in values.entries) (e.key, e.value)]);
      if (value != null) set(value.isEmpty ? null : value);
    }

    switch (field) {
      case 'city':
        final rows = await _read(c, catalog.cities);
        if (rows == null || !c.mounted) return;
        await pick('المدينة', {
          for (final v in rows) v.id: v.name,
        }, (id) => draft.city = rows.where((v) => v.id == id).firstOrNull);
      case 'category':
        final rows = await _read(c, catalog.categories);
        if (rows == null || !c.mounted) return;
        await pick('الفئة', {
          for (final v in rows) v.id: v.name,
        }, (id) => draft.category = rows.where((v) => v.id == id).firstOrNull);
      case 'status':
        await pick(
          'الحالة',
          screen == 62
              ? tripStates
              : _forRiders
              ? riderStates
              : captainStates,
          (v) => draft.status = v,
        );
      case 'documents':
        await pick('التوثيق', documentStates, (v) => draft.documents = v);
      case 'period':
        await pick('الفترة', {
          for (final e in tripPeriods.entries) '${e.key}': e.value,
        }, (v) => draft.days = v == null ? null : int.parse(v));
      case 'query':
        final value = await askForText(c, 'بحث عن عميل', 'الاسم أو الهاتف أو رقم العميل', action: 'بحث', length: 100);
        if (value != null)
          draft.query = value.trim().replaceAll(RegExp(r'\s+'), ' ').isEmpty
              ? null
              : value.trim().replaceAll(RegExp(r'\s+'), ' ');
      case 'reset':
        final empty = draft.city == null && draft.status == null && draft.query == null;
        draft = ListFilter();
        shell.notice(c, empty ? 'لا توجد اختيارات لمسحها' : 'مُسحت كل الاختيارات');
    }
  }

  Future<T?> _read<T>(BuildContext c, Future<T> Function() read) async {
    if (!catalog.available || _loading) return null;
    _loading = true;
    try {
      final rows = await read();
      return catalog.available && shell.here(c) ? rows : null;
    } catch (e) {
      if (shell.here(c)) shell.notice(c, errorMessage(e));
      return null;
    } finally {
      _loading = false;
    }
  }
}
