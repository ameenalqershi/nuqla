import 'dart:typed_data';
import 'package:share_plus/share_plus.dart';

/// Opens the phone's own sheet, where the person saves the file or sends it.
Future<bool> shareFile(String name, String contentType, Uint8List bytes) async {
  try {
    final result = await SharePlus.instance.share(ShareParams(
      files: [XFile.fromData(bytes, mimeType: contentType, name: name)], fileNameOverrides: [name]));
    return result.status != ShareResultStatus.unavailable;
  } on Exception {
    return false;
  }
}
