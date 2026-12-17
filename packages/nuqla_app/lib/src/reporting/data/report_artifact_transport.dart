import 'dart:typed_data';
import 'package:http/http.dart' as http;
import 'package:nuqla_api_client/nuqla_api_client.dart';

/// A bounded in-memory attachment. The runtime must recheck the session
/// before any save/share action. No automatic persistence or browser launch.
final class ReportDownloadPayload {
  ReportDownloadPayload._(this.fileName, this.contentType, Uint8List bytes) : bytes = bytes.asUnmodifiableView();
  final String fileName;
  final String contentType;
  final Uint8List bytes;
}

/// Opt-in native HTTP gateway transport. The deployment must explicitly
/// approve the HTTPS origin and a transport honoring no-redirect/abort
/// semantics; do not supply a web transport that follows redirects.
final class ReportArtifactTransport {
  ReportArtifactTransport({required this.origin, required this.transport}) {
    if (origin.scheme != 'https' ||
        origin.host.isEmpty ||
        origin.userInfo.isNotEmpty ||
        origin.hasQuery ||
        origin.hasFragment ||
        (origin.path.isNotEmpty && origin.path != '/')) {
      throw ArgumentError('An explicit HTTPS gateway origin is required');
    }
  }

  final Uri origin;
  final http.Client transport;
  static const int maxBytes = 8 * 1024 * 1024;
  static final _jobId = RegExp(r'^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$');

  /// The one address a report file may have; anything else is refused before any
  /// credential is read or sent.
  Uri locator(ExportJob job) {
    if (!_jobId.hasMatch(job.id) || job.id.replaceAll('-', '') == '00000000000000000000000000000000') {
      throw const FormatException('Invalid report id');
    }
    final expected = origin.resolve('/private/report-exports/${job.id.toLowerCase()}');
    // Use only our configured origin and canonical route, never the response
    // URL as a destination for a bearer token.
    if (job.downloadUrl != expected.toString()) {
      throw const FormatException('Untrusted report locator');
    }
    return expected;
  }

  Future<ReportDownloadPayload> read(
    ExportJob job,
    String format,
    String token,
    Future<void> abort,
    bool Function() current,
  ) async {
    final uri = locator(job);
    if (format != 'csv' && format != 'pdf') throw const FormatException('Invalid format');
    if (!current()) throw StateError('Report session changed');
    final mime = format == 'csv' ? 'text/csv' : 'application/pdf';
    final request = http.AbortableRequest('GET', uri, abortTrigger: abort)
      ..followRedirects = false
      ..headers.addAll({'Authorization': 'Bearer $token', 'Accept': mime});
    final response = await transport.send(request);
    final contentType = response.headers['content-type']?.split(';').first.trim().toLowerCase();
    final disposition = response.headers['content-disposition']?.split(';').first.trim().toLowerCase();
    final cache = (response.headers['cache-control'] ?? '').toLowerCase().split(',').map((v) => v.trim()).toSet();
    final length = response.contentLength;
    if (!current() ||
        response.statusCode != 200 ||
        response.isRedirect ||
        contentType != mime ||
        disposition != 'attachment' ||
        !cache.containsAll({'private', 'no-store'}) ||
        response.headers['x-content-type-options']?.toLowerCase() != 'nosniff' ||
        (length != null && (length <= 0 || length > maxBytes))) {
      await response.stream.listen((_) {}).cancel();
      if (response.statusCode != 200) throw ApiException(response.statusCode, null);
      throw const FormatException('Invalid report attachment');
    }
    final bytes = BytesBuilder(copy: true);
    await for (final chunk in response.stream) {
      if (!current() || chunk.length > maxBytes - bytes.length) {
        throw const FormatException('Report attachment exceeded limits or session changed');
      }
      bytes.add(chunk);
    }
    if (!current() || bytes.length == 0 || (length != null && bytes.length != length)) {
      throw const FormatException('Incomplete report attachment');
    }
    return ReportDownloadPayload._(
      'report-${job.id.toLowerCase().replaceAll('-', '')}.$format',
      mime,
      bytes.takeBytes(),
    );
  }
}
