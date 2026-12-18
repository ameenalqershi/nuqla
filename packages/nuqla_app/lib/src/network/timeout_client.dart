import 'package:http/http.dart' as http;

final class TimeoutClient extends http.BaseClient {
  TimeoutClient(this._inner);
  final http.Client _inner;
  static const timeout = Duration(seconds: 20);
  /// The slowest upload still waited for: a photo of 20 MB gets about 11 minutes on a weak link.
  static const slowestUploadBytesPerSecond = 32 * 1024;
  /// The reply must start within [timeout] after the body is sent; a large body adds its own time.
  static Duration limitFor(http.BaseRequest request) => timeout +
      Duration(seconds: (request.contentLength ?? 0) ~/ slowestUploadBytesPerSecond);
  @override
  Future<http.StreamedResponse> send(http.BaseRequest request) async {
    final response = await _inner.send(request).timeout(limitFor(request));
    return http.StreamedResponse(response.stream.timeout(timeout), response.statusCode,
      contentLength: response.contentLength, request: response.request,
      headers: response.headers, isRedirect: response.isRedirect,
      persistentConnection: response.persistentConnection, reasonPhrase: response.reasonPhrase);
  }
  @override
  void close() => _inner.close();
}
