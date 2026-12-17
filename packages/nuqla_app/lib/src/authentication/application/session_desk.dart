import 'package:flutter/foundation.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import '../../network/request_key.dart';
import '../../shared/error_message.dart';
import 'auth_controller.dart';

/// Every page of one list, in order. A repeated cursor is a broken server, not an endless loop.
Future<List<T>> everyPage<T>(Future<(List<T>, String?)> Function(String? cursor) read, {int pages = 20}) async {
  final all = <T>[];
  String? cursor;
  for (var i = 0; i < pages; i++) {
    final (items, next) = await read(cursor);
    all.addAll(items);
    if (next == null) return all;
    if (next == cursor || items.isEmpty) throw const FormatException('Invalid page');
    cursor = next;
  }
  return all;
}

/// The session fence that every desk of a signed-in person shares: an answer for an older session, or an
/// older question, never reaches the screen, and a lost reply is repeated as the same command.
base class SessionDesk extends ChangeNotifier {
  SessionDesk(this.auth, this.client) : _session = auth.session {
    auth.addListener(_sessionChanged);
  }
  final AuthController auth;
  final NuqlaClient Function(Session) client;
  Session? _session;
  int _generation = 0;
  bool _disposed = false, busy = false;
  String? error;
  (String, String)? _sent;

  bool get live => !_disposed && !auth.busy && !auth.restoring && _session != null && identical(_session, auth.session);
  bool isRole(String role) => live && _session!.role == role;
  bool may(String permission) => isRole('control') && _session!.permissions.contains(permission);
  String? get me => live ? _session!.actorId : null;

  Future<bool> run(Future<void Function()> Function(NuqlaClient) work) async {
    if (!live || busy) return false;
    final session = _session!, generation = ++_generation;
    bool current() => !_disposed && generation == _generation && identical(session, _session);
    busy = true;
    error = null;
    tell();
    try {
      final apply = await work(client(session));
      if (!current()) return false;
      apply();
      return true;
    } catch (e) {
      if (current()) error = errorMessage(e);
      return false;
    } finally {
      if (current()) {
        busy = false;
        tell();
      }
    }
  }

  Future<bool> command<T>(String what, Future<T> Function(NuqlaClient, String key) send, void Function(T) apply) {
    if (busy) return Future.value(false);
    if (_sent?.$2 != what) _sent = (newRequestKey(), what);
    final key = _sent!.$1;
    return run((api) async {
      try {
        final value = await send(api, key);
        return () {
          _sent = null;
          apply(value);
        };
      } on ApiException catch (e) {
        if (e.statusCode < 500) _sent = null;
        rethrow;
      }
    });
  }

  void tell() {
    if (!_disposed) notifyListeners();
  }

  /// Everything that belongs to one person.
  @protected
  void forget() {}

  void _sessionChanged() {
    final value = auth.busy || auth.restoring ? null : auth.session;
    if (_disposed || identical(value, _session)) return;
    _session = value;
    ++_generation;
    _sent = null;
    busy = false;
    error = null;
    forget();
    notifyListeners();
  }

  @override
  void dispose() {
    _disposed = true;
    ++_generation;
    auth.removeListener(_sessionChanged);
    super.dispose();
  }
}
