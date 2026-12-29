import 'dart:async';
import 'package:flutter/foundation.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import '../../shared/error_message.dart';
import '../domain/session_repository.dart';

final class AuthController extends ChangeNotifier {
  AuthController(this.repository) {
    _subscription = repository.changes.listen((value) {
      endedByServer = value == null && session != null && !busy;
      session = value;
      if (!_disposed) notifyListeners();
    });
  }
  late final StreamSubscription<Session?> _subscription;
  final SessionRepository repository;
  Session? session;
  OtpChallenge? challenge;
  String? error;
  bool busy = false;
  bool restoring = true;
  bool _disposed = false;
  /// The server ended the session of a person who did not sign out; told once on the sign-in screen.
  bool endedByServer = false;
  Future<void> _run(Future<void> Function() operation) async {
    if (busy) return;
    busy = true; error = null; notifyListeners();
    try { await operation(); } catch (e) { error = errorMessage(e); }
    finally { busy = false; if (!_disposed) notifyListeners(); }
  }
  Future<void> restore() => _run(() async { try { session = await repository.restore(); } finally { restoring = false; } });
  Future<void> request(String phone) => _run(() async { challenge = await repository.requestOtp(phone); });
  /// The server refused what was typed (for staff: any of the three), not the account or the connection.
  bool codeRejected = false;
  Future<void> verify(String code) => _run(() async {
    final current = challenge;
    codeRejected = false;
    if (current == null) return;
    try {
      session = await repository.verifyOtp(current.challengeId, code);
    } on ApiException catch (e) {
      codeRejected = e.statusCode == 400;
      rethrow;
    }
  });
  Future<void> adminLogin(String email, String password, String otp) => _run(() async {
    codeRejected = false;
    try {
      session = await repository.adminLogin(email, password, otp);
    } on ApiException catch (e) {
      codeRejected = e.statusCode == 401;
      rethrow;
    }
  });
  void changePhone() { challenge = null; error = null; notifyListeners(); }
  Future<void> logout() => _run(() async {
    try { await repository.logout(); } finally { session = null; challenge = null; }
  });
  @override
  void dispose() { _disposed = true; _subscription.cancel(); super.dispose(); }
}
