// NUQLA_NAVIGATION_ENTRY — preserve when re-exporting visual widgets.
import 'package:flutter/material.dart';
import 'package:nuqla_core/nuqla_core.dart';
import 'navigation_registry.dart';
import 'package:nuqla_app/nuqla_app.dart';
import 'report_file.dart';

void main() => runApp(const bool.fromEnvironment('NUQLA_REVIEW_MODE')
    ? const NuqlaApp(reviewMode: true)
    : NuqlaRuntimeApp(role: 'control', screens: nuqlaScreens, start: 38, home: 1,
        dependencies: AppDependencies(role: 'control', refreshInterval: AppDependencies.everydayRefresh, saveFile: shareFile, pdfPages: pdfPages)));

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
