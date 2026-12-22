import 'package:flutter/services.dart';

/// Copies [text]. False when the device or browser does not allow it.
Future<bool> copyText(String text) async {
  try {
    await Clipboard.setData(ClipboardData(text: text));
    return true;
  } catch (_) {
    return false;
  }
}
