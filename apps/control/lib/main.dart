// NUQLA_NAVIGATION_ENTRY — preserve when re-exporting visual widgets.
import 'package:flutter/material.dart';
import 'package:nuqla_core/nuqla_core.dart';
import 'navigation_registry.dart';
import 'package:nuqla_app/nuqla_app.dart';
import 'features/home/presentation/home_page.dart';

void main() => runApp(const bool.fromEnvironment('NUQLA_REVIEW_MODE')
    ? const NuqlaApp(reviewMode: true)
    : NuqlaRuntimeApp(role: 'control', homeBuilder: (dependencies) => HomePage(dependencies: dependencies)));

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
    role: 'Control',
    screens: nuqlaScreens,
    start: 38,
    initialScreen: initialScreen,
    reviewMode: reviewMode,
  );
}
