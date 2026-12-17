import 'dart:async';
import 'package:flutter/foundation.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import '../authentication/application/auth_controller.dart';
import '../network/request_key.dart';
import '../shared/error_message.dart';

/// The captain's own costs and this month's total, both as the server keeps them.
final class ExpenseDesk extends ChangeNotifier {
  ExpenseDesk(this.auth, this.client) : _session = auth.session { auth.addListener(_sessionChanged); }
  final AuthController auth;
  final NuqlaClient Function(Session) client;
  Session? _session;
  int _generation = 0;
  bool _disposed = false, busy = false, loaded = false;
  String? error;
  List<Expense> rows = const [];
  ExpenseSummary? month;
  String? _next;
  (String key, String body)? _sent;

  bool get canRead => !_disposed && !auth.busy && !auth.restoring && _session != null && identical(_session, auth.session) && _session!.role == 'captain';
  bool get hasMore => _next != null;

  Future<bool> load() => _run((api) async {
    final (page, total) = await (api.listExpenses(limit: 50), api.getExpenseSummary()).wait;
    return () { rows = List.unmodifiable(page.items); _next = page.nextCursor; month = total; loaded = true; };
  });

  Future<bool> more() async {
    final cursor = _next;
    return cursor != null && !busy && await _run((api) async {
      final page = await api.listExpenses(cursor: cursor, limit: 50);
      if (page.nextCursor == cursor) throw const FormatException('Repeated expense cursor');
      return () { rows = List.unmodifiable([...rows, ...page.items]); _next = page.nextCursor; };
    });
  }

  Future<bool> add(ExpenseInput input) async {
    final body = input.toJson().toString();
    // A lost reply is repeated as the same command, so one cost is never written twice.
    if (_sent?.$2 != body) _sent = (newRequestKey(), body);
    final done = await _run((api) async {
      try {
        await api.addExpense(idempotencyKey: _sent!.$1, body: input);
      } on ApiException catch (e) {
        if (e.statusCode < 500) _sent = null;
        rethrow;
      }
      return () => _sent = null;
    });
    if (done) await load();
    return done;
  }

  Future<bool> remove(Expense expense) async {
    final done = await _run((api) async {
      try {
        await api.deleteExpense(id: expense.id);
      } on ApiException catch (e) {
        // Already gone is what was asked for.
        if (e.statusCode != 404) rethrow;
      }
      return () {};
    });
    if (done) await load();
    return done;
  }

  Future<bool> _run(Future<VoidCallback> Function(NuqlaClient) work) async {
    if (!canRead) return false;
    final generation = ++_generation;
    busy = true; error = null; _tell();
    try {
      final apply = await work(client(_session!));
      if (_disposed || generation != _generation) return false;
      apply();
      return true;
    } on ParallelWaitError catch (e) {
      final (first, second) = e.errors as (AsyncError?, AsyncError?);
      if (!_disposed && generation == _generation) error = errorMessage((first ?? second)!.error);
      return false;
    } catch (e) {
      if (!_disposed && generation == _generation) error = errorMessage(e);
      return false;
    } finally {
      if (!_disposed && generation == _generation) { busy = false; _tell(); }
    }
  }

  void notify() => _tell();
  void _tell() { if (!_disposed) notifyListeners(); }

  void _sessionChanged() {
    final value = auth.busy || auth.restoring ? null : auth.session;
    if (_disposed || identical(value, _session)) return;
    _session = value; ++_generation;
    rows = const []; month = null; _next = null; _sent = null; loaded = false; busy = false; error = null;
    notifyListeners();
  }

  @override
  void dispose() { _disposed = true; ++_generation; auth.removeListener(_sessionChanged); super.dispose(); }
}
