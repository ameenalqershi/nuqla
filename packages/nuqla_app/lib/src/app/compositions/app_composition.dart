import 'package:flutter/widgets.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import '../../authentication/application/auth_controller.dart';
import '../../safety/presentation/trip_contact.dart';
import '../../safety/presentation/trip_safety.dart';
import '../../safety/safety_desk.dart';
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
  late final foreground = AppForeground(watched: dependencies.tripPollInterval != null || dependencies.pickupSource != null);
  late final List<ScreenFeature> features;

  AuthController get auth => dependencies.auth;

  List<ScreenFeature> compose();

  /// Whether a press that no feature owns may open its original [target].
  bool opens(int? target);

  /// What a rider and a captain can both do for their safety during a trip.
  @protected
  TripSafety tripSafety({
    required Trip? Function() trip,
    required String? Function() trustedPhone,
    required Future<void> Function(BuildContext)? contactSupport,
  }) {
    final desk = shell.watch(SafetyDesk(auth, dependencies.sessionApi));
    return TripSafety(
      shell,
      desk,
      TripContact(shell, desk, trip: trip, dial: dependencies.dial),
      trustedPhone: trustedPhone,
      callSupport: contactSupport ?? (c) async => shell.notice(c, 'رقم الدعم غير متاح الآن'),
      openLink: dependencies.openLink,
    );
  }

  void dispose() {
    foreground.dispose();
    for (final feature in features) {
      feature.dispose();
    }
    shell.dispose();
  }
}
