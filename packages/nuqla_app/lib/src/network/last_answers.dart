import 'dart:async';
import 'package:http/http.dart' as http;

/// Keeps the last answer to each read. A refresh that nobody asked for falls
/// back on it when the network fails, so what is on the screen stays there; a
/// read that a person asked for still fails openly.
final class LastAnswers extends http.BaseClient {
  LastAnswers(this._inner);

  final http.Client _inner;
  static const _most = 60, _largest = 256 * 1024;
  static final _quiet = Object();
  final _kept = <Uri, http.Response>{};

  /// Runs [read] as a refresh that nobody asked for.
  static T quietly<T>(T Function() read) => runZoned(read, zoneValues: {_quiet: true});

  /// What was read for one person is never shown to another.
  void forget() => _kept.clear();

  @override
  Future<http.StreamedResponse> send(http.BaseRequest request) async {
    if (request.method != 'GET') return _inner.send(request);
    final kept = Zone.current[_quiet] == true ? _kept[request.url] : null;
    final http.StreamedResponse answer;
    try {
      answer = await _inner.send(request);
      if (answer.statusCode != 200 || !_isData(answer)) {
        return kept != null && (answer.statusCode == 429 || answer.statusCode >= 500) ? _again(kept, request) : answer;
      }
      final whole = await http.Response.fromStream(answer);
      _keep(request.url, whole);
      return _again(whole, request);
    } catch (_) {
      if (kept == null) rethrow;
      return _again(kept, request);
    }
  }

  static bool _isData(http.StreamedResponse answer) =>
      (answer.headers['content-type'] ?? '').startsWith('application/json');

  void _keep(Uri url, http.Response answer) {
    _kept.remove(url);
    if (answer.bodyBytes.length > _largest) return;
    _kept[url] = answer;
    if (_kept.length > _most) _kept.remove(_kept.keys.first);
  }

  static http.StreamedResponse _again(http.Response kept, http.BaseRequest request) => http.StreamedResponse(
    Stream.value(kept.bodyBytes),
    kept.statusCode,
    contentLength: kept.bodyBytes.length,
    request: request,
    headers: kept.headers,
    reasonPhrase: kept.reasonPhrase,
  );

  @override
  void close() => _inner.close();
}
