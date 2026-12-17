import 'package:flutter/foundation.dart';
import '../../authentication/application/auth_controller.dart';
import '../../shell/app_foreground.dart';
import '../../shell/screen_feature.dart';
import '../../shell/screen_shell.dart';
import '../../shell/session_gate.dart';
import '../app_dependencies.dart';

/// Builds the features of one app and the order in which they are asked.
/// Features never see each other; what one needs from another is handed over
/// here and nowhere else.
abstract class AppComposition {
  AppComposition(this.dependencies, VoidCallback redraw, {required String role})
    : shell = ScreenShell(role: role, auth: dependencies.auth, redraw: redraw) {
    features = compose();
    gate.start();
    shell.start();
  }

  final AppDependencies dependencies;
  final ScreenShell shell;
  late final gate = SessionGate(shell);
  late final foreground = AppForeground(watched: dependencies.tripPollInterval != null);
  late final List<ScreenFeature> features;

  AuthController get auth => dependencies.auth;

  List<ScreenFeature> compose();

  /// Whether a press that no feature owns may open its original [target].
  bool opens(int? target);

  void dispose() {
    foreground.dispose();
    for (final feature in features) {
      feature.dispose();
    }
    shell.dispose();
  }
}
