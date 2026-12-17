import 'package:flutter/foundation.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import '../authentication/application/auth_controller.dart';
import '../network/request_key.dart';
import '../shared/error_message.dart';

/// What the staff member may do next with the open settlement.
enum SettlementStep { none, request, waiting, decide, collect, done }

/// Weekly settlements of the commission a captain owes after collecting cash.
/// A captain reads their own; staff approve them and record the payment.
final class SettlementDesk extends ChangeNotifier {
  SettlementDesk(this.auth, this.client) : _session = auth.session {
    auth.addListener(_sessionChanged);
  }
  final AuthController auth;
  final NuqlaClient Function(Session) client;
  Session? _session;
  int _generation = 0;
  bool _disposed = false, busy = false;
  String? error;
  List<Settlement> rows = const [];
  String? next;
  bool loaded = false;
  Settlement? selected;
  FinancialDashboard? board;
  bool boardBusy = false;
  String? boardError;
  int _boardGeneration = 0;
  (String, String)? _sent;

  bool may(String permission) => !_disposed && !auth.busy && !auth.restoring && _session != null && identical(_session, auth.session) &&
      _session!.role == 'control' && _session!.permissions.contains(permission);
  bool get _captain => !_disposed && _session != null && identical(_session, auth.session) && _session!.role == 'captain';
  bool get canList => _captain || may('fin-01.listSettlements') && may('fin-01.getSettlement');
  bool get canReadBoard => may('fin-01.getFinancialDashboard');

  SettlementStep get step {
    final s = selected;
    if (s == null) return SettlementStep.none;
    if (s.status == 'paid') return SettlementStep.done;
    if (s.status == 'approved') return may('fin-01.decideSettlement') ? SettlementStep.collect : SettlementStep.none;
    final waiting = s.pendingApproval;
    if (waiting == null) return may('fin-01.requestSettlementApproval') ? SettlementStep.request : SettlementStep.none;
    return waiting.requesterId != _session!.actorId && may('id-02.decideApproval') ? SettlementStep.decide : SettlementStep.waiting;
  }

  /// Apart from everything else: figures being refreshed never hold up a press.
  Future<bool> loadBoard() async {
    if (!canReadBoard) return false;
    final session = _session!, generation = ++_boardGeneration;
    bool current() => !_disposed && generation == _boardGeneration && identical(session, _session);
    boardBusy = true; boardError = null; _tell();
    try {
      final value = await client(session).getFinancialDashboard();
      if (current()) board = value;
      return current();
    } catch (e) {
      if (current()) { board = null; boardError = errorMessage(e); }
      return false;
    } finally {
      if (current()) { boardBusy = false; _tell(); }
    }
  }

  /// One page for staff, who may have every captain's settlements.
  Future<bool> load(String status, {bool more = false}) async {
    final cursor = more ? next : null, before = more ? rows : const <Settlement>[];
    if (!more) _clearRows();
    return canList && await _run((api) async {
      final page = await api.listSettlements(cursor: cursor, limit: 25, status: status);
      return () { rows = List.unmodifiable([...before, ...page.items]); next = page.nextCursor; loaded = true; };
    });
  }

  /// Every settlement of one captain: one a week, so this stays small.
  Future<bool> loadAll({String? captainId, String? status}) async {
    _clearRows();
    return canList && await _run((api) async {
      final all = <Settlement>[];
      String? cursor;
      do {
        final page = await api.listSettlements(cursor: cursor, limit: 100, status: status, captainId: captainId);
        if (page.items.any((s) => s.captainId != (captainId ?? _session!.actorId)) || page.nextCursor != null && page.nextCursor == cursor) {
          throw const FormatException('Settlements of another captain');
        }
        all.addAll(page.items);
        cursor = page.nextCursor;
      } while (cursor != null);
      return () { rows = List.unmodifiable(all); loaded = true; };
    });
  }

  Future<bool> open(Settlement row) {
    selected = row;
    return refresh();
  }

  Future<bool> refresh() async {
    final id = selected?.id;
    if (id == null || !canList) return false;
    return _run((api) async {
      final value = await api.getSettlement(id: id);
      if (value.id != id) throw const FormatException('Another settlement');
      return () => selected = value;
    });
  }

  Future<bool> request() => _command(SettlementStep.request, 'request', (api, s, key) =>
      api.requestSettlementApproval(id: s.id, ifMatch: '${s.version}', idempotencyKey: key, body: const SettlementDecision(decision: 'approve')));

  Future<bool> decide({required bool approve}) => _command(SettlementStep.decide, 'decide-$approve', (api, s, key) {
    final waiting = s.pendingApproval!;
    return api.decideApproval(id: waiting.id, ifMatch: '${waiting.version}', idempotencyKey: key,
        body: ApprovalConfirmation(decision: approve ? 'approve' : 'reject', commandDigest: waiting.commandDigest));
  });

  Future<bool> collect(String method, String reference) => _command(SettlementStep.collect, 'collect-$method-$reference', (api, s, key) =>
      api.decideSettlement(id: s.id, ifMatch: '${s.version}', idempotencyKey: key,
          body: SettlementDecision(decision: 'approve', collectionMethod: method, externalReference: reference)));

  Future<bool> _command(SettlementStep required, String what, Future<Object> Function(NuqlaClient, Settlement, String) send) async {
    final target = selected;
    if (busy || target == null || step != required) return false;
    final command = '${target.id}:${target.version}:$what';
    // A lost reply is repeated as the same command.
    if (_sent?.$2 != command) _sent = (newRequestKey(), command);
    final key = _sent!.$1;
    final done = await _run((api) async {
      try {
        await send(api, target, key);
      } on ApiException catch (e) {
        if (e.statusCode < 500) _sent = null;
        rethrow;
      }
      return () => _sent = null;
    });
    final failure = error;
    // Either way the server knows better than this screen what the state is now.
    if (identical(selected, target)) {
      await refresh();
      if (failure != null) { error = failure; _tell(); }
    }
    return done;
  }

  Future<bool> _run(Future<void Function()> Function(NuqlaClient) work) async {
    final session = _session;
    if (_disposed || session == null || !identical(session, auth.session)) return false;
    final generation = ++_generation;
    busy = true; error = null; _tell();
    try {
      final apply = await work(client(session));
      if (_disposed || generation != _generation) return false;
      apply();
      return true;
    } catch (e) {
      if (!_disposed && generation == _generation) error = errorMessage(e);
      return false;
    } finally {
      if (!_disposed && generation == _generation) { busy = false; _tell(); }
    }
  }

  void notify() => _tell();

  void _clearRows() { rows = const []; next = null; loaded = false; }
  void _tell() { if (!_disposed) notifyListeners(); }

  void _sessionChanged() {
    final value = auth.busy || auth.restoring ? null : auth.session;
    if (_disposed || identical(value, _session)) return;
    _session = value; ++_generation; _clearRows(); selected = null; ++_boardGeneration; board = null; boardBusy = false; boardError = null; _sent = null; busy = false; error = null;
    notifyListeners();
  }

  @override
  void dispose() { _disposed = true; ++_generation; auth.removeListener(_sessionChanged); super.dispose(); }
}
