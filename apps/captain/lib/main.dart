// NUQLA_NAVIGATION_ENTRY — preserve when re-exporting visual widgets.
import 'package:flutter/material.dart';
import 'package:nuqla_core/nuqla_core.dart';
import 'navigation_registry.dart';

void main() => runApp(const NuqlaApp());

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
