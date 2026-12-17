import 'dart:typed_data';
import 'package:crypto/crypto.dart';
import 'package:http/http.dart' as http;
import 'package:nuqla_api_client/nuqla_api_client.dart';

/// A photo the user chose. The type comes from the bytes, never from a name.
final class PickedImage {
  PickedImage(this.bytes) : contentType = _detect(bytes), digest = sha256.convert(bytes).toString() {
    if (bytes.isEmpty || bytes.length > maximumBytes) throw const FormatException('حجم الصورة غير مسموح');
  }
  static const maximumBytes = 20 * 1024 * 1024;
  final Uint8List bytes;
  final String contentType, digest;
  static String _detect(Uint8List b) {
    if (b.length > 3 && b[0] == 0xFF && b[1] == 0xD8 && b[2] == 0xFF) return 'image/jpeg';
    if (b.length > 8 && b[0] == 0x89 && b[1] == 0x50 && b[2] == 0x4E && b[3] == 0x47) return 'image/png';
    throw const FormatException('اختر صورة JPEG أو PNG');
  }
}

/// Moves private bytes to and from signed storage URLs. The session token is
/// never attached: a signed URL is its own short-lived credential.
final class PrivateFileTransfer {
  PrivateFileTransfer(this._http);
  final http.Client _http;
  Future<void> upload(UploadTicket ticket, PickedImage image) async {
    final url = _secure(ticket.uploadUrl);
    if (ticket.method != 'PUT' || ticket.contentType != image.contentType)
      throw const FormatException('Invalid upload ticket');
    final request = http.Request('PUT', url)..bodyBytes = image.bytes;
    for (final h in ticket.requiredHeaders) {
      if (h.name.toLowerCase() == 'authorization') throw const FormatException('Invalid upload header');
      request.headers[h.name] = h.value;
    }
    final response = await http.Response.fromStream(await _http.send(request));
    if (response.statusCode < 200 || response.statusCode >= 300) throw const FormatException('تعذر رفع الصورة');
  }

  Future<Uint8List> download(AttachmentAccess access) async {
    final response = await http.Response.fromStream(await _http.send(http.Request('GET', _secure(access.url))));
    if (response.statusCode != 200) throw const FormatException('تعذر فتح الملف');
    return PickedImage(response.bodyBytes).bytes;
  }

  static Uri _secure(String value) {
    final url = Uri.parse(value);
    if (url.scheme != 'https' || url.host.isEmpty || url.userInfo.isNotEmpty)
      throw const FormatException('Unsafe file address');
    return url;
  }
}
