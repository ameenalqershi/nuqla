import 'package:firebase_core/firebase_core.dart';
import 'package:firebase_messaging/firebase_messaging.dart';
import 'package:flutter/foundation.dart';
import 'package:nuqla_app/nuqla_app.dart';

/// Firebase Cloud Messaging, configured at build time (see docs/KEYS.ar.md).
/// These values identify the app; they are not server secrets.
final class FirebasePushSource implements PushTokenSource {
  FirebasePushSource._(this._options);
  final FirebaseOptions _options;
  Future<FirebaseMessaging>? _messaging;

  /// Null unless NUQLA_PUSH is on, so builds without Firebase are unchanged.
  static FirebasePushSource? fromEnvironment() {
    if (!const bool.fromEnvironment('NUQLA_PUSH')) return null;
    final ios = defaultTargetPlatform == TargetPlatform.iOS;
    const project = String.fromEnvironment('NUQLA_FIREBASE_PROJECT_ID');
    const sender = String.fromEnvironment('NUQLA_FIREBASE_SENDER_ID');
    final key = ios
        ? const String.fromEnvironment('NUQLA_FIREBASE_IOS_API_KEY')
        : const String.fromEnvironment('NUQLA_FIREBASE_ANDROID_API_KEY');
    final app = ios
        ? const String.fromEnvironment('NUQLA_FIREBASE_IOS_APP_ID')
        : const String.fromEnvironment('NUQLA_FIREBASE_ANDROID_APP_ID');
    if ([project, sender, key, app].any((v) => v.isEmpty)) {
      throw ArgumentError('NUQLA_PUSH requires every NUQLA_FIREBASE_* value');
    }
    return FirebasePushSource._(FirebaseOptions(
        apiKey: key, appId: app, messagingSenderId: sender, projectId: project));
  }

  Future<FirebaseMessaging> _ready() => _messaging ??= () async {
    await Firebase.initializeApp(options: _options);
    return FirebaseMessaging.instance;
  }();

  @override
  String get platform => defaultTargetPlatform == TargetPlatform.iOS ? 'ios' : 'android';

  @override
  Future<String?> token() async {
    final messaging = await _ready();
    final permission = await messaging.requestPermission();
    if (permission.authorizationStatus == AuthorizationStatus.denied) return null;
    // iOS hides a notification while the app is open unless told otherwise.
    await messaging.setForegroundNotificationPresentationOptions(alert: true, sound: true);
    return messaging.getToken();
  }

  @override
  Stream<String> get changes async* {
    yield* (await _ready()).onTokenRefresh;
  }
}
