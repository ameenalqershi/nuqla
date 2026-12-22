import 'dart:async';
import 'package:flutter/foundation.dart';
import 'package:http/http.dart' as http;
import '../shared/app_clock.dart';

/// Notices when the server can no longer be reached. One lost request is an
/// accident; several over a few seconds, with no answer between them, are an outage.
final class ConnectionWatch extends http.BaseClient with ChangeNotifier {
  ConnectionWatch(this._inner);

  final http.Client _inner;
  static const _tries = 3, _patience = Duration(seconds: 8);
  int _failures = 0;
  DateTime? _since;

  /// When the server last answered anything, even a refusal.
  DateTime? answeredAt;
  bool lost = false;

  @override
  Future<http.StreamedResponse> send(http.BaseRequest request) async {
    try {
      final response = await _inner.send(request);
      answeredAt = appClock.now();
      _failures = 0;
      _since = null;
      _set(false);
      return response;
    } on TimeoutException {
      _failed();
      rethrow;
    } on http.ClientException {
      _failed();
      rethrow;
    }
  }

  void _failed() {
    final now = appClock.now();
    _since ??= now;
    if (++_failures >= _tries && now.difference(_since!) >= _patience) _set(true);
  }

  void _set(bool value) {
    if (lost == value) return;
    lost = value;
    notifyListeners();
  }

  @override
  void close() {
    _inner.close();
    dispose();
  }
}
