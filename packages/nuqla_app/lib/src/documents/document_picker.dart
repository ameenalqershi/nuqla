import 'package:nuqla_app/src/shared/app_clock.dart';
import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import '../shell/screen_shell.dart';
import 'private_files.dart';

typedef DocumentImageSource = Future<Uint8List?> Function({required bool camera});

/// Choosing the photo of a document and the day it expires.
final class DocumentPicker {
  const DocumentPicker(this.shell, this.source);

  final ScreenShell shell;
  final DocumentImageSource source;

  /// Null when nothing was chosen or the screen was left meanwhile.
  Future<PickedImage?> image(BuildContext c) async {
    final camera = await showModalBottomSheet<bool>(
      context: c,
      builder: (sheet) => SafeArea(
        child: Column(
          mainAxisSize: MainAxisSize.min,
          children: [
            ListTile(
              key: const ValueKey('document-image-camera'),
              leading: const Icon(Icons.photo_camera_outlined),
              title: const Text('التقاط صورة'),
              onTap: () => Navigator.pop(sheet, true),
            ),
            ListTile(
              key: const ValueKey('document-image-gallery'),
              leading: const Icon(Icons.photo_library_outlined),
              title: const Text('اختيار من الصور'),
              onTap: () => Navigator.pop(sheet, false),
            ),
          ],
        ),
      ),
    );
    if (camera == null || shell.disposed || !shell.here(c)) return null;
    try {
      final bytes = await source(camera: camera);
      if (bytes != null && !shell.disposed && shell.here(c)) return PickedImage(bytes);
    } on FormatException catch (e) {
      if (shell.here(c)) shell.notice(c, e.message);
    } on PlatformException {
      if (shell.here(c)) shell.notice(c, 'تعذر الوصول إلى الصور. تحقق من الأذونات.');
    }
    return null;
  }

  /// A document that has already expired is never accepted.
  Future<DateTime?> expiry(BuildContext c, String help) {
    final now = appClock.now(), tomorrow = DateTime(now.year, now.month, now.day + 1);
    return showDatePicker(
      context: c,
      firstDate: tomorrow,
      lastDate: DateTime(now.year + 20, now.month, now.day),
      initialDate: tomorrow,
      helpText: help,
    );
  }
}
