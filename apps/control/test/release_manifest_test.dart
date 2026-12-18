import 'dart:io';

import 'package:flutter_test/flutter_test.dart';

void main() {
  // Debug and profile builds add INTERNET by themselves; only the main manifest reaches a release build.
  test('the released app may reach the server', () {
    final manifest = File('android/app/src/main/AndroidManifest.xml').readAsStringSync();
    expect(manifest, contains('<uses-permission android:name="android.permission.INTERNET"/>'));
  });
}
