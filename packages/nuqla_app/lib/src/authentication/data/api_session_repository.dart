import 'package:nuqla_app/src/shared/app_clock.dart';
import 'dart:async';
import 'package:http/http.dart' as http;
import 'package:nuqla_api_client/nuqla_api_client.dart';
import '../domain/session_repository.dart';
import '../domain/session_vault.dart';

final class ApiSessionRepository implements SessionRepository {
  ApiSessionRepository({required Uri baseUri, required http.Client transport,
      required this.role, required SessionVault vault, DateTime Function()? now})
      : _vault = vault, _now = now ?? appClock.now {
    _publicApi = NuqlaClient(baseUri: baseUri, transport: transport);
    api = NuqlaClient(baseUri: baseUri, transport: transport, accessToken: accessToken);
  }
  final String role;
  final _changes = StreamController<Session?>.broadcast();
  @override
  Stream<Session?> get changes => _changes.stream;
  void dispose() => _changes.close();
  final SessionVault _vault;
  final DateTime Function() _now;
  late final NuqlaClient _publicApi;
  late final NuqlaClient api;
  Session? _session;
  Future<Session>? _refreshing;
  int _generation = 0;
  Future<Session> _save(Session session, int generation) async {
    if (session.role != role || generation != _generation) throw StateError('Session changed');
    await _vault.write(session);
    if (generation != _generation) { await _vault.clear(); throw StateError('Session changed'); }
    final before = _session;
    _session = session;
    // A renewed token for the same account changes nothing the screens rely on; requests ask
    // [accessToken] for the current one. Only another account or other permissions is a change.
    if (!sameAccount(before, session)) _changes.add(session);
    return session;
  }

  /// The same person signed in with the same role and permissions.
  static bool sameAccount(Session? a, Session? b) =>
      a != null && b != null && a.actorId == b.actorId && a.role == b.role &&
      a.permissions.length == b.permissions.length && a.permissions.toSet().containsAll(b.permissions);
  @override
  Future<Session?> restore() async {
    final value = await _vault.read();
    if (value == null) return null;
    if (value.role != role) { await _vault.clear(); return null; }
    _session = value;
    try { await accessToken(); return _session; }
    on ApiException catch (error) {
      // A sign-in that finished meanwhile is not undone by the refusal of the session it replaced.
      if (error.statusCode == 401) {
        if (!identical(_session, value)) return _session;
        await _vault.clear(); _session = null; return null;
      }
      // The server could not be asked. The stored session stays; the next request renews it.
      return _session;
    } on Object {
      return _session;
    }
  }
  @override
  Future<OtpChallenge> requestOtp(String phone) => _publicApi.requestOtp(
    body: OtpRequest(phone: phone, purpose: 'signIn', role: role));
  @override
  Future<Session> verifyOtp(String challengeId, String code) async {
    final generation = _generation;
    return _save(await _publicApi.verifyOtp(body: OtpVerify(challengeId: challengeId, code: code)), generation);
  }
  @override
  Future<Session> adminLogin(String email, String password, String otpCode) async {
    final generation = _generation;
    return _save(await _publicApi.adminLogin(body: AdminLogin(email: email, password: password, otpCode: otpCode)), generation);
  }
  @override
  Future<String?> accessToken() async {
    final session = _session;
    if (session == null) return null;
    if (session.expiresAt.isAfter(_now().toUtc().add(const Duration(seconds: 30)))) return session.accessToken;
    return _renew(session);
  }
  /// The server says that what this person may do has changed: the session that says so is asked for now.
  Future<void> renew() async {
    if (_session case final session?) await _renew(session);
  }
  Future<String?> _renew(Session session) async {
    final generation = _generation;
    final pending = _refreshing ??= _publicApi.refreshSession(body: RefreshRequest(refreshToken: session.refreshToken))
        .then((value) => _save(value, generation));
    try { return (await pending).accessToken; }
    on ApiException catch (error) {
      if (error.statusCode == 401 && identical(_session, session)) { _session = null; await _vault.clear(); _changes.add(null); }
      rethrow;
    } finally { if (identical(_refreshing, pending)) _refreshing = null; }
  }
  String? _refusedToken;
  /// The server refused [token] although it has not expired here: the session was ended
  /// there. Renew it once; when that is refused too, the person is signed out here as well.
  Future<void> refused(String token) async {
    final session = _session;
    if (session == null || session.accessToken != token || _refusedToken == token) return;
    _refusedToken = token;
    final generation = _generation;
    final pending = _refreshing ??= _publicApi.refreshSession(body: RefreshRequest(refreshToken: session.refreshToken))
        .then((value) => _save(value, generation));
    try { await pending; }
    on ApiException catch (error) {
      if (error.statusCode == 401 && identical(_session, session)) { _session = null; await _vault.clear(); _changes.add(null); }
    } on Object {
      // The server could not be asked; the next request tries again.
      if (_refusedToken == token) _refusedToken = null;
    } finally { if (identical(_refreshing, pending)) _refreshing = null; }
  }
  @override
  Future<void> logout() async {
    try { if (_session != null) await api.logout(); }
    finally { _generation++; _session = null; _refreshing = null; await _vault.clear(); _changes.add(null); }
  }
}
