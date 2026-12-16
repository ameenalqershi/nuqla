import 'package:flutter/foundation.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import '../authentication/application/auth_controller.dart';
import '../shared/error_message.dart';

/// Reads only the explicitly enabled cash-reporting projection. Every
/// authentication transition and screen exit invalidates outstanding reads.
final class CashEarningsController extends ChangeNotifier {
  CashEarningsController(this.api, this.auth) : _session = auth.session {
    auth.addListener(_authChanged);
  }

  final NuqlaClient api;
  final AuthController auth;
  Session? _session;
  int _generation = 0;
  bool _disposed = false;
  bool busy = false;
  String? error;
  Earnings? _data;

  bool get canRead => !_disposed && !auth.busy && !auth.restoring &&
      _session != null && identical(auth.session, _session) &&
      _session!.role == 'captain' &&
      _session!.expiresAt.isAfter(DateTime.now().toUtc());
  Earnings? get data => canRead && !busy && error == null ? _data : null;

  void _authChanged() {
    if (_disposed) return;
    final next = auth.busy || auth.restoring ? null : auth.session;
    if (!identical(next, _session) || !canRead) {
      _session = next;
      reset();
    }
  }

  void reset() {
    if (_disposed) return;
    ++_generation;
    _data = null;
    busy = false;
    error = null;
    notifyListeners();
  }

  bool _current(int generation) => canRead && _generation == generation;

  Future<void> load() async {
    reset();
    if (!canRead) return;
    final generation = ++_generation;
    busy = true;
    notifyListeners();
    try {
      final result = await api.getEarnings();
      if (!_current(generation)) return;
      _validate(result);
      _data = result;
    } catch (e) {
      if (_current(generation)) error = errorMessage(e);
    } finally {
      if (!_disposed && _generation == generation) {
        busy = false;
        notifyListeners();
      }
    }
  }

  static DateTime yemenTime(DateTime utc) =>
      utc.toUtc().add(const Duration(hours: 3));
  static String dayKey(DateTime day) =>
      '${day.year.toString().padLeft(4, '0')}-${day.month.toString().padLeft(2, '0')}-${day.day.toString().padLeft(2, '0')}';

  static void _validate(Earnings e) {
    bool money(Money m) => m.currency == 'YER' && m.minorUnits >= 0;
    final duration = e.to.difference(e.from);
    if (!e.to.isAfter(e.from) || duration > const Duration(days: 31) ||
        !money(e.gross) || !money(e.commission) || !money(e.net) ||
        e.gross.minorUnits != e.commission.minorUnits + e.net.minorUnits ||
        e.trips < 0 || e.onlineMinutes < 0 ||
        e.onlineMinutes > duration.inMinutes ||
        e.daily.isEmpty || e.daily.length > 32) {
      throw const FormatException('Invalid cash earnings projection');
    }
    final start = yemenTime(e.from);
    final end = yemenTime(e.to.subtract(const Duration(microseconds: 1)));
    var day = DateTime.utc(start.year, start.month, start.day);
    final last = DateTime.utc(end.year, end.month, end.day);
    var index = 0;
    var amount = 0, trips = 0, minutes = 0;
    while (!day.isAfter(last)) {
      if (index >= e.daily.length) {
        throw const FormatException('Incomplete earnings days');
      }
      final item = e.daily[index++];
      if (item.day != dayKey(day) || !money(item.amount) ||
          item.trips < 0 || item.onlineMinutes < 0 || item.onlineMinutes > 1440) {
        throw const FormatException('Invalid earnings day');
      }
      amount += item.amount.minorUnits;
      trips += item.trips;
      minutes += item.onlineMinutes;
      day = day.add(const Duration(days: 1));
    }
    // Daily minutes and whole-period minutes are independently floored.
    if (index != e.daily.length || amount != e.net.minorUnits ||
        trips != e.trips || minutes > e.onlineMinutes ||
        e.onlineMinutes - minutes >= e.daily.length) {
      throw const FormatException('Inconsistent earnings totals');
    }
  }

  List<DailyEarnings> get chartDays {
    final days = data?.daily;
    if (days == null) return const [];
    return List.unmodifiable(days.skip(days.length > 7 ? days.length - 7 : 0));
  }

  double? chartRatio(int index) {
    final days = chartDays;
    if (index < 0 || index >= days.length) return null;
    final maximum = days.fold<int>(0, (m, d) =>
        d.amount.minorUnits > m ? d.amount.minorUnits : m);
    return maximum == 0 ? 0.0 : days[index].amount.minorUnits / maximum;
  }

  @override
  void dispose() {
    _disposed = true;
    ++_generation;
    auth.removeListener(_authChanged);
    super.dispose();
  }
}
