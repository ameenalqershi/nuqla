import 'package:http/http.dart' as http;

final class TimeoutClient extends http.BaseClient {
  TimeoutClient(this._inner);
  final http.Client _inner;
  static const timeout = Duration(seconds: 20);
  @override
  Future<http.StreamedResponse> send(http.BaseRequest request) async {
    final response = await _inner.send(request).timeout(timeout);
    return http.StreamedResponse(response.stream.timeout(timeout), response.statusCode,
      contentLength: response.contentLength, request: response.request,
      headers: response.headers, isRedirect: response.isRedirect,
      persistentConnection: response.persistentConnection, reasonPhrase: response.reasonPhrase);
  }
  @override
  void close() => _inner.close();
}
