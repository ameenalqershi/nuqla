import 'package:flutter/widgets.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import '../../authentication/application/auth_controller.dart';
import '../../safety/presentation/trip_contact.dart';
import '../../safety/presentation/trip_safety.dart';
import '../../safety/safety_desk.dart';
import '../../shell/app_foreground.dart';
import '../../shell/quiet_refresh.dart';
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
    shell.refreshEvery = dependencies.refreshInterval;
    shell.start();
    // Another set of rights empties the lists; the page in front is read again with them.
    shell.onSessionChange(() => refresh?.soon());
  }

  final AppDependencies dependencies;
  final ScreenShell shell;
  late final gate = SessionGate(shell);
  late final foreground = AppForeground(
    watched:
        dependencies.tripPollInterval != null ||
        dependencies.pickupSource != null ||
        dependencies.refreshInterval != null,
  );
  late final List<ScreenFeature> features;

  /// Keeps the open screen up to date; null when the app is told not to.
  late final QuietRefresh? refresh = switch (dependencies.refreshInterval) {
    final interval? => QuietRefresh(
      shell,
      foreground,
      interval: interval,
      reads: (context, screen) => [for (final feature in features) ?feature.refresh(context, screen)],
    ),
    null => null,
  };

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
    refresh?.dispose();
    foreground.dispose();
    for (final feature in features) {
      feature.dispose();
    }
    shell.dispose();
  }
}
