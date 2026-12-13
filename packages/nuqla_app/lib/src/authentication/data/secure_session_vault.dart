import 'dart:convert';
import 'package:flutter_secure_storage/flutter_secure_storage.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import '../domain/session_vault.dart';

final class SecureSessionVault implements SessionVault {
  SecureSessionVault(String role) : _key = 'nuqla.session.$role';
  final String _key;
  final _storage = const FlutterSecureStorage(
    aOptions: AndroidOptions(encryptedSharedPreferences: true),
  );
  @override
  Future<Session?> read() async {
    final value = await _storage.read(key: _key);
    if (value == null) return null;
    try { return Session.fromJson(jsonDecode(value) as Map<String, dynamic>); }
    on FormatException { await clear(); return null; }
    on TypeError { await clear(); return null; }
  }
  @override
  Future<void> write(Session session) => _storage.write(key: _key, value: jsonEncode(session.toJson()));
  @override
  Future<void> clear() => _storage.delete(key: _key);
}
