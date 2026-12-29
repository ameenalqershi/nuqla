// NUQLA_NAVIGATION_ENTRY — preserve when re-exporting visual widgets.
import 'package:flutter/material.dart';
import 'package:nuqla_core/nuqla_core.dart';
import 'navigation_registry.dart';
import 'package:nuqla_app/nuqla_app.dart';
import 'document_image_picker.dart';
import 'firebase_push_source.dart';
import 'phone_dialer.dart';

void main() => runApp(const bool.fromEnvironment('NUQLA_REVIEW_MODE')
    ? const NuqlaApp(reviewMode: true)
    : NuqlaRuntimeApp(role: 'captain', screens: nuqlaScreens, start: 44, home: 53,
        dependencies: AppDependencies(role: 'captain', refreshInterval: AppDependencies.everydayRefresh, documentImages: pickDocumentImage, dial: dialPhone, openLink: openLink,
            pushTokens: FirebasePushSource.fromEnvironment())));

class NuqlaApp extends StatelessWidget {
  const NuqlaApp({
    super.key,
    this.initialScreen,
    this.reviewMode = const bool.fromEnvironment(
      'NUQLA_REVIEW_MODE',
      defaultValue: false,
    ),
  });
  final int? initialScreen;
  final bool reviewMode;
  @override
  Widget build(BuildContext context) => NuqlaNavigationApp(
    role: 'Captain',
    screens: nuqlaScreens,
    start: 44,
    initialScreen: initialScreen,
    reviewMode: reviewMode,
  );
}
