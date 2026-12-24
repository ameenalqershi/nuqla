import 'package:http/http.dart' as http;

/// Tells the session when the server refuses a token it sent: the server ended that
/// session before its time (a sign-out on another phone, a suspension by the staff).
final class SessionGuardClient extends http.BaseClient {
  SessionGuardClient(this._inner, this._refused);
  final http.Client _inner;
  final void Function(String token) _refused;

  @override
  Future<http.StreamedResponse> send(http.BaseRequest request) async {
    final response = await _inner.send(request);
    final sent = request.headers['Authorization'] ?? request.headers['authorization'];
    if (response.statusCode == 401 && sent != null && sent.startsWith('Bearer ')) {
      _refused(sent.substring(7));
    }
    return response;
  }

  @override
  void close() => _inner.close();
}
