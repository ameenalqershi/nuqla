import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'report_answers.dart';
import 'report_scope.dart';

/// The figures of the operations dashboard, the analytics and the forecast.
final class ReportOverview {
  ReportOverview(this.api, this.scope, this.latest);

  final NuqlaClient api;
  final ReportScope scope;

  /// The newest time that an honest answer may carry.
  final DateTime Function() latest;
  OperationsDashboard? dashboard;
  AnalyticsSummary? analytics;
  DemandForecast? forecast;
  final Map<String, int> _requests = {};
  final Set<String> _busy = {};
  final Map<String, String> _errors = {};

  bool busy(String operation) => _busy.contains(operation);
  String? error(String operation) => _errors[operation];

  void clear() {
    dashboard = null;
    analytics = null;
    forecast = null;
    _requests.clear();
    _errors.clear();
    stopWaiting();
  }

  /// Nothing that is still on its way will be shown.
  void stopWaiting() => _busy.clear();

  /// Each overview operation has independent permission and request identity.
  /// The runtime must reset on navigation/session changes.
  Future<void> _read<T>(String op, void Function() clear, Future<T> Function() read, void Function(T) accept) async {
    if (scope.disposed) return;
    clear();
    final generation = scope.generation;
    final serial = (_requests[op] ?? 0) + 1;
    _requests[op] = serial;
    bool current() => scope.current(generation) && _requests[op] == serial;
    _errors.remove(op);
    if (!scope.allows(op)) {
      _busy.remove(op);
      _errors[op] = 'لا توجد صلاحية لقراءة هذه البيانات.';
      scope.changed();
      return;
    }
    _busy.add(op);
    scope.changed();
    if (!current()) return;
    try {
      final result = await read();
      if (current()) accept(result);
    } catch (e) {
      if (!current()) return;
      if (ReportScope.denied(e)) scope.reset();
      _errors[op] = ReportScope.message(e);
    } finally {
      if (current()) _busy.remove(op);
      if (!scope.disposed) scope.changed();
    }
  }

  Future<void> loadDashboard() => _read<OperationsDashboard>(
    'getDashboard',
    () => dashboard = null,
    api.getDashboard,
    (value) => dashboard = checkedDashboard(value, latest()),
  );

  Future<void> loadAnalytics({String? cityId, DateTime? from, DateTime? to}) =>
      _read<AnalyticsSummary>('getAnalyticsSummary', () => analytics = null, () async {
        checkDateRange(from, to);
        return api.getAnalyticsSummary(cityId: cityId, from: from, to: to);
      }, (value) => analytics = checkedAnalytics(value));

  Future<void> loadForecast({String? cityId}) => _read<DemandForecast>(
    'getDemandForecast',
    () => forecast = null,
    () => api.getDemandForecast(cityId: cityId),
    (value) => forecast = checkedForecast(value, cityId: cityId, latest: latest()),
  );
}
