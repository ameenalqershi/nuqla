import 'dart:async';
import 'package:flutter/material.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_core/nuqla_core.dart';
import '../captains/captain_account_controller.dart';
import '../captains/control_captains_controller.dart';
import '../shared/change_confirmation.dart';
import '../shared/error_message.dart';
import '../staff/staff_sheets.dart' show chooseFrom;
import '../support/support_desk.dart';
import '../trips/trip_history_controller.dart';
import 'list_filter.dart';
import '../pricing/application/pricing_edit_controller.dart' show plainNumber;
import 'rider_directory.dart';

/// What the customer and filter screens need from the running app.
final class ControlListHost {
  const ControlListHost({required this.api, required this.trips, required this.captains, required this.account, required this.support,
    required this.accountNotes, required this.notice, required this.go, required this.here});
  final NuqlaClient? Function() api;
  final TripHistoryController? Function() trips;
  final ControlCaptainsController? Function() captains;
  final CaptainAccountController? Function() account;
  final SupportDesk? Function() support;
  final TextEditingController Function() accountNotes;
  final void Function(BuildContext, String) notice;
  final void Function(BuildContext, int) go;
  final bool Function(BuildContext) here;
}

/// The original control screens 09 and 10 (customers), 62 (trip filter) and 65 (people filter).
final class ControlListScreens {
  ControlListScreens(this.riders, this.host, this.changed);
  /// Null when customer management is switched off; the filters still work.
  final RiderDirectory? riders;
  final ControlListHost host;
  final VoidCallback changed;

  ListFilter draft = ListFilter();
  ListFilter? _nextTrips, _nextTickets, _nextCaptains;
  bool _forRiders = false, _loading = false;
  int? _from;

  static const _rows = {'control-09-fig-19:2250': 0, 'control-09-fig-19:2252': 1, 'control-09-fig-19:2254': 2};
  static String nameOf(RiderAdminSummary r) => r.profile.fullName.trim().isEmpty ? 'عميل دون اسم' : r.profile.fullName;
  static String _state(RiderAdminSummary r) => riderStates[r.profile.status] ?? 'طلب حذف الحساب';
  static String _trips(int n) => switch (n) { 0 => 'لا توجد رحلات', 1 => 'رحلة واحدة', 2 => 'رحلتان', >= 3 && <= 10 => '$n رحلات', _ => '$n رحلة' };
  static String _tickets(int n) => switch (n) { 0 => 'لا توجد تذاكر مفتوحة', 1 => 'تذكرة مفتوحة', 2 => 'تذكرتان مفتوحتان', >= 3 && <= 10 => '$n تذاكر مفتوحة', _ => '$n تذكرة مفتوحة' };

  String _balance({bool full = false}) {
    String riyals(Money m) => '${plainNumber(m.minorUnits, 2)} ر.ي';
    if (riders?.canReadWallet != true) return 'خارج صلاحياتك';
    final w = riders?.wallet;
    if (w == null) return 'تعذر قراءة الرصيد';
    return full ? 'المتاح ${riyals(w.available)} • المحجوز ${riyals(w.held)}' : riyals(w.available);
  }

  String text(String key) {
    final x = riders, r = x?.selected;
    if (key.startsWith('control-rider-row-')) {
      final index = int.parse(key.split('-').last), row = index < (x?.rows.length ?? 0) ? x!.rows[index] : null, name = key.contains('-name-');
      if (row != null) return name ? nameOf(row) : '${_state(row)} • ${_trips(row.tripCount)}';
      if (index != 0 || !name) return '';
      return x == null || !x.canList ? 'قائمة العملاء غير متاحة' : x.busy ? 'جارٍ التحميل' : x.error != null ? 'تعذر تحميل العملاء' : 'لا توجد نتائج';
    }
    String value(String Function(RiderAdminSummary) read) => r == null ? (x?.busy == true ? 'جارٍ التحميل' : '—') : read(r);
    return switch (key) {
      'control-rider-filter' => x?.filter.summary(riderStates, 'حسب المدينة والحالة') ?? 'غير متاح',
      'control-rider-name' => value(nameOf),
      'control-rider-reference' => value((r) => 'ID: ${r.referenceNumber} • ${_state(r)}'),
      'control-rider-wallet' => value((_) => _balance()),
      'control-rider-trips' => value((r) => r.cancelledTripCount == 0 ? _trips(r.tripCount) : '${_trips(r.tripCount)} • ${r.cancelledTripCount} ملغاة'),
      'control-rider-tickets' => value((r) => _tickets(r.openTicketCount)),
      'control-rider-account' => value((r) => !_mayChange(r) ? 'خارج صلاحياتك' : r.profile.status == 'suspended' ? 'إعادة تفعيل الحساب' : 'تعليق الحساب'),
      'control-filter-city' => draft.city?.name ?? 'كل المدن المتاحة لك',
      'control-filter-category' => draft.category?.name ?? 'الكل',
      'control-filter-trip-status' => tripStates[draft.status] ?? 'الكل',
      'control-filter-period' => tripPeriods[draft.days] ?? 'كل الفترات',
      // Every trip is paid in cash until electronic payment exists.
      'control-filter-payment' => 'نقدًا',
      'control-filter-title' => _forRiders ? 'بحث وتصفية العملاء' : 'بحث وتصفية الكباتن',
      'control-filter-people-status' => (_forRiders ? riderStates : captainStates)[draft.status] ?? 'الكل',
      'control-filter-label-2' => _forRiders ? 'الاسم أو الهاتف أو الرقم' : 'الفئة',
      'control-filter-value-2' => _forRiders ? draft.query ?? 'الكل' : draft.category?.name ?? 'الكل',
      'control-filter-label-3' => _forRiders ? 'إعادة الضبط' : 'التوثيق',
      'control-filter-value-3' => _forRiders ? 'مسح كل الاختيارات' : documentStates[draft.documents] ?? 'الكل',
      _ => '—',
    };
  }

  bool _mayChange(RiderAdminSummary r) => r.profile.status != 'pendingDeletion' && host.account()?.mayChange('rider') == true;

  /// Null leaves the list of this screen as it is.
  List<ScreenAction>? actions(int screen, List<ScreenAction> list) {
    ScreenAction at(String id, String label, double y) => ScreenAction('control-filter-$id', label, Rect.fromLTWH(20, y, 350, 75), screen);
    final x = riders;
    return switch (screen) {
      9 => [for (final a in list)
        if (_rows[a.id] case final index?) ...[
          if (x != null && !x.busy && index < x.rows.length) ScreenAction(a.id, nameOf(x.rows[index]), a.rect, a.target, visible: a.visible),
        ] else if (a.target == null || x?.canList == true) a],
      10 => [for (final a in list) if (a.target == null || x?.selected != null && (a.target != 39 || _mayChange(x!.selected!))) a],
      62 => [...list, at('city', 'المدينة', 126), at('status', 'الحالة', 217), at('period', 'الفترة', 308), at('category', 'الفئة', 490)],
      65 => [...list, at('city', 'المدينة', 126), at('status', 'الحالة', 217),
        at(_forRiders ? 'query' : 'category', text('control-filter-label-2'), 308), at(_forRiders ? 'reset' : 'documents', text('control-filter-label-3'), 399)],
      _ => null,
    };
  }

  /// Starts the read a screen needs. A filter chosen for it is used once.
  Future<void>? enter(int screen) {
    switch (screen) {
      case 9: return riders?.load();
      case 3: final f = _nextTrips; _nextTrips = null; return host.trips()?.load(f);
      case 19: final f = _nextTickets; _nextTickets = null; return host.support()?.load(of: f?.rider);
      case 67: final f = _nextCaptains; _nextCaptains = null; return f == null ? null : host.captains()?.filter(f);
      default: return null;
    }
  }

  Future<void> swipe(BuildContext c, double velocity) async {
    final x = riders;
    if (x == null || velocity.abs() < 100) return;
    await (velocity < 0 ? x.next() : x.previous());
    if (x.error != null && host.here(c)) host.notice(c, x.error!);
  }

  /// Null when the tap belongs to another feature; otherwise whether it was handled here.
  Future<bool?> activate(BuildContext c, int screen, ScreenAction action) async {
    final t = action.target, x = riders;
    if (t == null) return null;
    switch (screen) {
      case 26 when t == 9 && x != null:
        if (x.canList) return false;
        host.notice(c, 'إدارة العملاء خارج صلاحياتك');
        return true;
      case 3 when t == 62:
        _from = 3; draft = host.trips()?.filter.copy() ?? ListFilter();
        return host.trips()?.canList != true;
      case 6 || 67 when t == 65 && host.captains() != null:
        _from = screen; _forRiders = false; draft = screen == 67 ? host.captains()!.applied.copy() : ListFilter();
        return !host.captains()!.canList;
      case 11 when t == 8 && host.captains() != null:
        if (!host.captains()!.canList) { host.notice(c, 'قائمة الكباتن خارج صلاحياتك'); return true; }
        _nextCaptains = ListFilter(documents: 'expired'); host.go(c, 67);
        return true;
      case 9 when x != null:
        if (t == 65) { _from = 9; _forRiders = true; draft = x.filter.copy(); return false; }
        final index = _rows[action.id];
        if (index == null || index >= x.rows.length || action.label != nameOf(x.rows[index])) return true;
        if (await x.open(x.rows[index].profile.id)) { if (host.here(c)) host.go(c, 10); }
        else if (host.here(c)) { host.notice(c, x.error ?? 'تعذر فتح بيانات العميل'); }
        return true;
      case 10 when x?.selected != null:
        final rider = x!.selected!;
        switch (t) {
          case 3 when host.trips()?.canList == true: _nextTrips = ListFilter(rider: rider); host.go(c, 3);
          case 19 when host.support()?.may('listTickets') == true: _nextTickets = ListFilter(rider: rider); host.go(c, 19);
          case 39 when _mayChange(rider): host.accountNotes().clear(); host.account()!.beginRider(rider); host.go(c, 39);
          case 16: host.notice(c, _balance(full: true));
          default: host.notice(c, 'هذه البيانات خارج صلاحياتك');
        }
        return true;
      case 62 || 65 when _from != null:
        if (action.id.startsWith('control-filter-')) { await _choose(c, screen, action.id.substring(15)); changed(); return true; }
        return _apply(c, screen);
      default:
        return null;
    }
  }

  Future<bool> _apply(BuildContext c, int screen) async {
    final target = screen == 62 ? 3 : _forRiders ? 9 : 67, chosen = draft.copy();
    if (_from != target) { _nextCaptains = chosen; host.go(c, target); return true; }
    Navigator.of(c).pop();
    unawaited(switch (target) { 3 => host.trips()?.load(chosen), 9 => riders?.load(chosen), _ => host.captains()?.filter(chosen) });
    return true;
  }

  Future<void> _choose(BuildContext c, int screen, String field) async {
    Future<void> pick(String title, Map<String, String> values, void Function(String?) set) async {
      final value = await chooseFrom(c, title, [('', 'الكل'), for (final e in values.entries) (e.key, e.value)]);
      if (value != null) set(value.isEmpty ? null : value);
    }
    switch (field) {
      case 'city':
        final rows = await _read(c, (api) async => (await api.listCities(limit: 100)).items);
        if (rows == null || !c.mounted) return;
        await pick('المدينة', {for (final v in rows) v.id: v.name}, (id) => draft.city = rows.where((v) => v.id == id).firstOrNull);
      case 'category':
        final rows = await _read(c, (api) async => (await api.listCategories(limit: 100)).items);
        if (rows == null || !c.mounted) return;
        await pick('الفئة', {for (final v in rows) v.id: v.name}, (id) => draft.category = rows.where((v) => v.id == id).firstOrNull);
      case 'status': await pick('الحالة', screen == 62 ? tripStates : _forRiders ? riderStates : captainStates, (v) => draft.status = v);
      case 'documents': await pick('التوثيق', documentStates, (v) => draft.documents = v);
      case 'period':
        await pick('الفترة', {for (final e in tripPeriods.entries) '${e.key}': e.value}, (v) => draft.days = v == null ? null : int.parse(v));
      case 'query':
        final value = await askForText(c, 'بحث عن عميل', 'الاسم أو الهاتف أو رقم العميل', action: 'بحث', length: 100);
        if (value != null) draft.query = value.trim().replaceAll(RegExp(r'\s+'), ' ').isEmpty ? null : value.trim().replaceAll(RegExp(r'\s+'), ' ');
      case 'reset': draft = ListFilter();
    }
  }

  Future<T?> _read<T>(BuildContext c, Future<T> Function(NuqlaClient) read) async {
    final api = host.api();
    if (api == null || _loading) return null;
    _loading = true;
    try {
      final rows = await read(api);
      return host.api() != null && host.here(c) ? rows : null;
    } catch (e) {
      if (host.here(c)) host.notice(c, errorMessage(e));
      return null;
    } finally { _loading = false; }
  }

  void clear() { draft = ListFilter(); _nextTrips = null; _nextTickets = null; _nextCaptains = null; _from = null; }
}
