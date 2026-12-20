import 'package:nuqla_app/src/shared/app_clock.dart';
import 'package:flutter/foundation.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import '../authentication/application/auth_controller.dart';
import '../network/request_key.dart';
import '../shared/error_message.dart';

const deletionReasons = {'not_using': 'لم أعد أستخدم التطبيق', 'privacy': 'الخصوصية', 'service': 'الخدمة لا تناسبني', 'other': 'سبب آخر'};

/// Changing the phone number and deleting the account. Each needs its own code, and
/// nothing is reported as done before the server confirms it.
final class AccountPrivacy extends ChangeNotifier {
  AccountPrivacy(this.auth, this.client) : _session = auth.session {
    auth.addListener(_sessionChanged);
  }
  final AuthController auth;
  final NuqlaClient Function(Session) client;
  Session? _session;
  bool _disposed = false, busy = false;
  int _generation = 0;
  String? error, reason, newPhone;
  OtpChallenge? _deletion, _phone;
  // A lost reply is asked for again with the same key, so nothing happens twice.
  final _keys = <String, String>{};

  bool get _live => !_disposed && !auth.busy && _session != null && identical(_session, auth.session);
  static bool _usable(OtpChallenge? c) => c != null && c.expiresAt.isAfter(appClock.now().toUtc());
  bool get codeSent => _live && _usable(_deletion);

  void begin() { ++_generation; busy = false; error = null; reason = null; _deletion = null; _keys.clear(); notifyListeners(); }
  void chooseReason(String? value) { if (busy) return; reason = value; notifyListeners(); }

  Future<bool> sendDeletionCode() => _run('deletion-code', (api, key) async {
    final challenge = await api.requestDeletionChallenge(idempotencyKey: key);
    return () => _deletion = challenge;
  });

  Future<bool> delete(String code) async {
    final challenge = _deletion;
    if (!codeSent || challenge == null) { error = 'انتهت صلاحية الرمز. اطلب رمزًا جديدًا'; notifyListeners(); return false; }
    return _run('delete-${challenge.challengeId}-$code-$reason', (api, key) async {
      await api.requestDeletion(idempotencyKey: key, body: AccountDeletionRequest(challengeId: challenge.challengeId, code: code, reasonCode: reason));
      return () => _deletion = null;
    });
  }

  /// A code that was already sent to the same number is used again while it lasts.
  Future<bool> sendPhoneCode(String phone) async {
    if (newPhone == phone && _usable(_phone)) return true;
    return _run('phone-code-$phone', (api, key) async {
      final challenge = await api.requestPhoneChange(idempotencyKey: key, body: PhoneChangeRequest(newPhone: phone));
      return () { _phone = challenge; newPhone = phone; };
    });
  }

  Future<Profile?> confirmPhone(String code, int version) async {
    final challenge = _phone;
    if (challenge == null) return null;
    Profile? result;
    await _run('phone-${challenge.challengeId}-$code-$version', (api, key) async {
      final profile = await api.confirmPhoneChange(idempotencyKey: key, ifMatch: '"$version"', body: PhoneChangeConfirmation(challengeId: challenge.challengeId, code: code));
      if (profile.phone != newPhone) throw const FormatException('Invalid phone change');
      return () { result = profile; _phone = null; newPhone = null; };
    });
    return result;
  }
  bool get phoneCodeUsable => _live && _usable(_phone);

  Future<bool> _run(String command, Future<VoidCallback> Function(NuqlaClient, String) send) async {
    if (!_live || busy) return false;
    final generation = ++_generation, session = _session!, key = _keys[command] ??= newRequestKey();
    bool current() => _live && generation == _generation;
    busy = true; error = null; notifyListeners();
    try {
      final apply = await send(client(session), key);
      _keys.remove(command);
      if (!current()) return false;
      apply();
      return true;
    } catch (e) {
      if (e is ApiException && e.statusCode < 500) _keys.remove(command);
      if (current()) error = errorMessage(e);
      return false;
    } finally {
      if (!_disposed && generation == _generation) { busy = false; notifyListeners(); }
    }
  }

  void _sessionChanged() {
    final next = auth.busy ? null : auth.session;
    if (_disposed || identical(next, _session)) return;
    _session = next; newPhone = null; _phone = null;
    begin();
  }

  @override
  void dispose() { _disposed = true; ++_generation; auth.removeListener(_sessionChanged); super.dispose(); }
}
