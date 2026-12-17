import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'report_answers.dart';
import 'report_scope.dart';

/// The live events of the service, oldest first and one page at a time.
final class ReportEvents {
  ReportEvents(this.api, this.scope, this.latest);

  final NuqlaClient api;
  final ReportScope scope;
  final DateTime Function() latest;
  List<LiveEvent> items = const [];
  String? _cursor;
  final Set<String> _usedCursors = {};
  bool loaded = false;
  bool busy = false;
  String? error;

  bool get hasMore => _cursor != null;

  void _forgetPages() {
    items = const [];
    _cursor = null;
    _usedCursors.clear();
    loaded = false;
  }

  void clear() {
    _forgetPages();
    busy = false;
    error = null;
  }

  Future<void> load() async {
    if (scope.disposed || busy) return;
    _forgetPages();
    await _page(null);
  }

  Future<void> next() async {
    if (busy || _cursor == null) return;
    await _page(_cursor);
  }

  Future<void> _page(String? cursor) async {
    if (scope.disposed) return;
    if (!scope.allows('listEvents')) {
      error = 'لا توجد صلاحية لقراءة الأحداث.';
      scope.changed();
      return;
    }
    final generation = scope.generation;
    busy = true;
    error = null;
    scope.changed();
    if (!scope.current(generation)) return;
    try {
      final page = await api.listEvents(cursor: cursor, limit: reportPageSize);
      if (!scope.current(generation)) return;
      items = checkedEvents(items, page, _usedCursors, latest());
      _cursor = page.nextCursor;
      if (_cursor != null) _usedCursors.add(_cursor!);
      loaded = true;
    } catch (e) {
      if (!scope.current(generation)) return;
      if (ReportScope.denied(e)) scope.reset();
      error = ReportScope.message(e);
    } finally {
      if (scope.current(generation)) busy = false;
      if (!scope.disposed) scope.changed();
    }
  }
}
