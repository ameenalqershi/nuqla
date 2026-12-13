import 'package:nuqla_api_client/nuqla_api_client.dart';

abstract interface class SessionVault {
  Future<Session?> read();
  Future<void> write(Session session);
  Future<void> clear();
}
