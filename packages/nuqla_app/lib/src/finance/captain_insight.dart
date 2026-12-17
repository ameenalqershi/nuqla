import 'package:flutter/foundation.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import '../authentication/application/auth_controller.dart';
import '../pricing/application/pricing_edit_controller.dart' show plainNumber;

/// What captain 1, 7, 11 and 21 say about the captain's own work. A value the server
/// does not have is shown as missing, never as zero.
final class CaptainInsight extends ChangeNotifier {
  CaptainInsight(this.auth, this.client) : _session = auth.session { auth.addListener(_sessionChanged); }
  final AuthController auth;
  final NuqlaClient Function(Session) client;
  Session? _session;
  bool _disposed = false;
  final Set<String> _busy = {}, _failed = {};
  CaptainPerformance? week;
  ShiftSummary? shift;
  bool _noShift = false;
  TripFinancialSummary? _trip;
  String? _tripAsked;

  bool get _live => !_disposed && !auth.busy && !auth.restoring && _session != null && identical(_session, auth.session) && _session!.role == 'captain';

  Future<void> loadWeek() => _read('week', (api) async {
    final value = await api.getCaptainPerformance();
    return () => week = value;
  });

  Future<void> loadShift() => _read('shift', (api) async {
    try {
      final value = await api.getLastShift();
      return () { shift = value; _noShift = false; };
    } on ApiException catch (e) {
      if (e.statusCode != 404) rethrow;
      return () { shift = null; _noShift = true; };
    }
  });

  /// The money of a trip that just ended. Asked once for each trip; opening the screen asks again.
  Future<void> loadTrip(String? id, {bool again = false}) async {
    if (id == null || _trip?.tripId == id || _tripAsked == id && !again) return;
    _tripAsked = id;
    await _read('trip', (api) async {
      final value = await api.getTripFinancialSummary(id: id);
      if (value.tripId != id) throw const FormatException('Another trip was returned');
      return () { if (_tripAsked == id) _trip = value; };
    });
  }

  Future<void> _read(String what, Future<VoidCallback> Function(NuqlaClient) work) async {
    if (!_live || !_busy.add(what)) return;
    final session = _session!;
    _failed.remove(what); _tell();
    VoidCallback? apply;
    try {
      apply = await work(client(session));
    } catch (_) {
      // The screens around these values have their own errors; here the value stays missing.
    }
    if (_disposed || !identical(session, _session)) return;
    _busy.remove(what);
    apply == null ? _failed.add(what) : apply();
    _tell();
  }

  String _waiting(String what) => _failed.contains(what) ? 'غير متاح' : _busy.contains(what) ? 'جارٍ التحميل' : '—';
  static String _percent(int basisPoints) => '${plainNumber((basisPoints / 10).round(), 1)}%';
  static String _change(int? basisPoints) => basisPoints == null ? 'آخر 7 أيام'
      : (basisPoints / 10).round() == 0 ? 'دون تغيير' : '${basisPoints > 0 ? '↑' : '↓'} ${_percent(basisPoints.abs())}';
  static String _riyals(Money m) => '${plainNumber(m.minorUnits, 2)} ر.ي';
  static String _trips(int count) => switch (count) { 0 => 'لا رحلات', 1 => 'رحلة واحدة', 2 => 'رحلتان', < 11 => '$count رحلات', _ => '$count رحلة' };

  /// Captain 11 keeps one binding for all its samples, so the sample says which value it is.
  String performance(String? sample) {
    final w = week;
    if (w == null) return sample == 'الأداء خلال الأسبوع' ? 'رحلاتك في آخر 7 أيام' : _waiting('week');
    String rate(int? value) => value == null ? '—' : _percent(value);
    return switch (sample) {
      '4.92' => w.rating?.toStringAsFixed(1) ?? '—',
      'من 5' => w.rating == null ? 'لا تقييمات بعد' : 'من 5',
      '94%' => rate(w.acceptanceBasisPoints),
      '↑ 3%' => w.acceptanceBasisPoints == null ? 'لا طلبات بعد' : _change(w.acceptanceChangeBasisPoints),
      '2.1%' => rate(w.cancellationBasisPoints),
      '↓ 0.5%' => w.cancellationBasisPoints == null ? 'لا رحلات بعد' : _change(w.cancellationChangeBasisPoints),
      '98%' => rate(w.completionBasisPoints),
      'ممتاز' => w.completionBasisPoints == null ? 'لا رحلات بعد' : 'آخر 7 أيام',
      'الأداء خلال الأسبوع' => 'رحلاتك في آخر 7 أيام',
      _ => '—',
    };
  }

  /// The bars run from Saturday to Friday; the last seven days hold each of them once.
  double? bar(int index) {
    final days = week?.daily;
    if (days == null || days.length > 7) return null;
    final most = days.fold(0.0, (m, d) => d.value > m ? d.value : m);
    final day = days.where((d) => (DateTime.parse(d.key).weekday + 1) % 7 == index).firstOrNull;
    return day == null ? null : most == 0 ? 0 : day.value / most;
  }

  String today(String key) {
    final w = week;
    if (w == null) return _waiting('week');
    return key == 'duty-earnings' ? _riyals(w.todayNet) : [_trips(w.todayTrips), if (w.rating != null) '${w.rating!.toStringAsFixed(1)} تقييم'].join(' • ');
  }

  String shiftText() {
    final s = shift;
    if (s == null) return _noShift ? 'لا وردية سابقة بعد' : _waiting('shift');
    final hours = s.onlineMinutes ~/ 60, minutes = s.onlineMinutes % 60;
    return '${_trips(s.tripCount)} • ${hours == 0 ? '' : '$hours س '}$minutes د • ${_riyals(s.earnings)}';
  }

  String tripMoney(String key, String? id) {
    final t = _trip;
    if (t == null || t.tripId != id) return _waiting('trip');
    return _riyals(key == 'captain-trip-commission' ? t.commission : t.netEarnings);
  }

  void _tell() { if (!_disposed) notifyListeners(); }

  void _sessionChanged() {
    final value = auth.busy || auth.restoring ? null : auth.session;
    if (_disposed || identical(value, _session)) return;
    _session = value;
    week = null; shift = null; _noShift = false; _trip = null; _tripAsked = null; _busy.clear(); _failed.clear();
    notifyListeners();
  }

  @override
  void dispose() { _disposed = true; auth.removeListener(_sessionChanged); super.dispose(); }
}
