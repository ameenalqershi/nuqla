import 'dart:async';
import 'package:flutter/foundation.dart';
import 'package:http/http.dart' as http;
import 'package:nuqla_api_client/nuqla_api_client.dart';
import '../../network/request_key.dart';
import '../../shared/error_message.dart';

final class _PendingSupportCommand {
  const _PendingSupportCommand(this.key, this.send, {this.retryable = true, this.kind = '', this.target = ''});
  final String key;
  final bool retryable;
  /// What was being sent, and to which ticket: a retry is only ever the same write.
  final String kind, target;
  final Future<Object> Function(NuqlaClient, String) send;
}

/// Explicit ticket creation/reply and versioned control commands. A write is bound to the account
/// captured when it began: its token is that account's current one, never another account's.
/// Runtime owns the transport, refresh, synchronous logout and route reset.
/// After a session/route reset an ambiguous write must be reconciled by reading
/// server state; never automatically submit it again with a new key.
final class SupportTicketCommands extends ChangeNotifier {
  SupportTicketCommands({
    required this.baseUri,
    required http.Client transport,
    required Stream<Session?> sessionChanges,
    Session? initialSession,
    String Function()? newKey,
    Future<String?> Function(Session owner)? accessToken,
  }) : _transport = transport, _accessToken = accessToken,
       _newKey = newKey ?? newRequestKey {
    if (baseUri.scheme != 'https' &&
        !(baseUri.scheme == 'http' &&
          const ['localhost', '127.0.0.1', '10.0.2.2'].contains(baseUri.host))) {
      throw ArgumentError('HTTPS required outside local development');
    }
    _acceptSession(initialSession);
    _subscription = sessionChanges.listen(bindSession,
      onError: (Object _) => bindSession(null), onDone: () => bindSession(null));
  }

  final Uri baseUri;
  final http.Client _transport;
  /// The current token of [owner] if it is still the signed-in account, renewed when needed.
  final Future<String?> Function(Session owner)? _accessToken;
  final String Function() _newKey;
  late final StreamSubscription<Session?> _subscription;
  Session? _session;
  Set<String> _permissions = const {};
  _PendingSupportCommand? _pending;
  bool _disposed = false;
  int _generation = 0;
  bool busy = false;
  String? error;
  Ticket? created;
  Ticket? changed;
  bool _requiresReconciliation = false;
  bool _changePending = false;
  TicketMessage? sent;

  bool get hasUnresolvedWrite => _pending != null;
  bool get canRetry => !busy && _pending?.retryable == true &&
      !_requiresReconciliation && _usable;
  bool get requiresReconciliation => _requiresReconciliation;
  bool get _usable => !_disposed && _session != null &&
      _session!.actorId.isNotEmpty && _session!.accessToken.isNotEmpty;
  bool get canCreate => _usable &&
      (_session!.role == 'rider' || _session!.role == 'captain');
  bool get canReply => canCreate || (_usable && _session!.role == 'control' &&
      _permissions.contains('eng-02.addTicketMessage'));

  bool _controlAllows(String op) => _usable && _session!.role == 'control' &&
      _permissions.contains('eng-02.$op');
  bool get canUpdate => _controlAllows('updateTicket');
  bool get canClose => _controlAllows('closeTicket');

  void _acceptSession(Session? value) {
    _session = value;
    _permissions = Set.unmodifiable(value?.permissions ?? const <String>[]);
  }

  void bindSession(Session? value) {
    if (_disposed) return;
    _acceptSession(value);
    reset();
  }

  Future<bool> create(TicketInput input) async {
    if (!canCreate || busy || _pending != null) return false;
    try {
      // Copy the mutable attachment list into a private wire snapshot.
      final frozen = TicketInput.fromJson(input.toJson());
      if (frozen.subject.trim().isEmpty || frozen.category.trim().isEmpty ||
          frozen.message.trim().isEmpty) throw const FormatException('Empty ticket');
      final actor = _session!.actorId;
      _pending = _PendingSupportCommand(_newKey(), (api, key) async {
        final result = await api.createTicket(body: frozen, idempotencyKey: key);
        if (result.version < 1 || result.messages.isEmpty ||
            result.messages.first.senderId != actor ||
            result.subject != frozen.subject.trim()) {
          throw const FormatException('Inconsistent ticket receipt');
        }
        return result;
      }, kind: 'create');
    } catch (e) {
      error = errorMessage(e);
      notifyListeners();
      return false;
    }
    return _dispatch();
  }

  Future<bool> reply(String ticketId, MessageInput input) async {
    if (!canReply || busy || _pending != null || ticketId.isEmpty) return false;
    try {
      final frozen = MessageInput.fromJson(input.toJson());
      if (frozen.body.trim().isEmpty) throw const FormatException('Empty reply');
      final actor = _session!.actorId;
      _pending = _PendingSupportCommand(_newKey(), (api, key) async {
        final result = await api.addTicketMessage(
          id: ticketId, body: frozen, idempotencyKey: key);
        if (result.senderId != actor || result.body != frozen.body.trim()) {
          throw const FormatException('Inconsistent message receipt');
        }
        return result;
      }, kind: 'reply', target: ticketId);
    } catch (e) {
      error = errorMessage(e);
      notifyListeners();
      return false;
    }
    return _dispatch();
  }

  Future<bool> update(Ticket previous, TicketUpdate input) async {
    if (!canUpdate || busy || _pending != null || previous.version < 1 ||
        previous.status == 'closed' || previous.id.isEmpty) return false;
    if ((input.status == 'closed' && !canClose) ||
        (input.message != null && !canReply)) return false;
    try {
      final frozen = TicketUpdate.fromJson(input.toJson());
      final id = previous.id;
      final version = previous.version;
      _pending = _PendingSupportCommand('', (api, _) async {
        final result = await api.updateTicket(id: id, body: frozen,
          ifMatch: '"$version"');
        if (result.id != id || result.version < version ||
            ((previous.status != frozen.status || frozen.message != null ||
              (frozen.assignedStaffId != null && frozen.assignedStaffId != previous.assignedStaffId)) &&
              result.version <= version) ||
            result.status != frozen.status ||
            (frozen.assignedStaffId != null &&
              result.assignedStaffId != frozen.assignedStaffId) ||
            (frozen.status == 'open' && result.assignedStaffId != null)) {
          throw const FormatException('Inconsistent update receipt');
        }
        return result;
      }, retryable: false);
    } catch (e) {
      error = errorMessage(e);
      notifyListeners();
      return false;
    }
    _changePending = true;
    return _dispatch();
  }

  Future<bool> close(Ticket previous, Reason input) async {
    if (!canClose || busy || _pending != null || previous.version < 1 ||
        previous.status == 'closed' || previous.id.isEmpty) return false;
    try {
      final frozen = Reason.fromJson(input.toJson());
      if (frozen.reasonCode.trim().isEmpty) throw const FormatException('Empty reason');
      final id = previous.id;
      final version = previous.version;
      _pending = _PendingSupportCommand(_newKey(), (api, key) async {
        final result = await api.closeTicket(id: id, body: frozen,
          idempotencyKey: key, ifMatch: '"$version"');
        if (result.id != id || result.version <= version || result.status != 'closed') {
          throw const FormatException('Inconsistent close receipt');
        }
        return result;
      });
    } catch (e) {
      error = errorMessage(e);
      notifyListeners();
      return false;
    }
    _changePending = true;
    return _dispatch();
  }

  Future<bool> retry() async {
    if (!canRetry) return false;
    return _dispatch();
  }

  /// The unresolved write is [kind] for [target]; anything else must not resend it.
  bool pendingIs(String kind, [String target = '']) =>
      _pending != null && _pending!.kind == kind && _pending!.target == target;

  Future<bool> _dispatch() async {
    final pending = _pending!;
    final session = _session!;
    final generation = ++_generation;
    busy = true;
    error = null;
    created = null;
    changed = null;
    sent = null;
    notifyListeners();
    if (!_current(generation)) return false;
    if (!_usable) {
      busy = false;
      error = 'انتهت صلاحية الجلسة. تحقق من حالة الطلب قبل إعادة الإرسال.';
      notifyListeners();
      return false;
    }
    final api = NuqlaClient(baseUri: baseUri, transport: _transport,
      accessToken: () async {
        if (!_current(generation) || !_usable) return null;
        final token = await (_accessToken?.call(session) ?? Future.value(session.accessToken));
        return _current(generation) && _usable ? token : null;
      });
    try {
      final result = await pending.send(api, pending.key);
      if (!_current(generation)) return false;
      if (result is Ticket) {
        if (_changePending) { changed = result; } else { created = result; }
      }
      if (result is TicketMessage) sent = result;
      _pending = null;
      _changePending = false;
      _requiresReconciliation = false;
      return true;
    } catch (e) {
      if (_current(generation)) {
        // No automatic retries and no replacement key after ambiguous failure.
        // Even a later rejection cannot prove an earlier write did not commit.
        if (e is ApiException && e.statusCode == 401) {
          _acceptSession(null);
          _pending = null;
        }
        if (!pending.retryable || (e is ApiException && e.statusCode == 412)) {
          _requiresReconciliation = true;
        }
        error = errorMessage(e);
      }
      return false;
    } finally {
      if (_current(generation)) {
        busy = false;
        notifyListeners();
      }
    }
  }

  bool _current(int generation) => !_disposed && generation == _generation;

  /// Only call after reconciling any ambiguous write, or when leaving the
  /// session. Reset cannot cancel a write that already reached the server.
  void reset() {
    if (_disposed) return;
    ++_generation;
    _pending = null;
    _changePending = false;
    _requiresReconciliation = false;
    created = null;
    changed = null;
    sent = null;
    busy = false;
    error = null;
    notifyListeners();
  }

  @override
  void dispose() {
    _disposed = true;
    ++_generation;
    _subscription.cancel();
    _acceptSession(null);
    _pending = null;
    _changePending = false;
    _requiresReconciliation = false;
    created = null;
    changed = null;
    sent = null;
    super.dispose();
  }
}
