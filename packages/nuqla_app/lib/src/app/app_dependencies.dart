import 'package:http/http.dart' as http;
import 'package:nuqla_api_client/nuqla_api_client.dart';
import '../authentication/application/auth_controller.dart';
import '../authentication/data/api_session_repository.dart';
import '../authentication/data/secure_session_vault.dart';
import '../authentication/domain/session_vault.dart';
import '../network/timeout_client.dart';

final class AppDependencies {
  AppDependencies({required String role, Uri? baseUri, http.Client? transport, SessionVault? vault, this.enableReportingDashboard = false}) {
    final uri = baseUri ?? Uri.parse(const String.fromEnvironment('NUQLA_API_URL', defaultValue: 'http://localhost:3000'));
    final local = ['localhost', '127.0.0.1', '10.0.2.2'].contains(uri.host);
    if (uri.scheme != 'https' && !local) throw ArgumentError('The API must use HTTPS outside local development');
    _transport = TimeoutClient(transport ?? http.Client());
    _repository = ApiSessionRepository(baseUri: uri, transport: _transport, role: role, vault: vault ?? SecureSessionVault(role));
    api = _repository.api; auth = AuthController(_repository);
  }
  /// Explicit qualification switch. Production entry points do not enable it.
  final bool enableReportingDashboard;
  Stream<Session?> get sessionChanges => _repository.changes;
  late final http.Client _transport;
  late final ApiSessionRepository _repository;
  late final NuqlaClient api;
  late final AuthController auth;
  void dispose() { auth.dispose(); _repository.dispose(); _transport.close(); }
}
