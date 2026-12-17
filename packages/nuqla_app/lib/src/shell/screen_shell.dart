import 'package:flutter/material.dart';
import '../authentication/application/auth_controller.dart';
import 'screen_fields.dart';

/// What every feature needs from the running app: the session, the typed
/// values, navigation, notices, and one way to say that something changed.
final class ScreenShell {
  ScreenShell({required this.role, required this.auth, required VoidCallback redraw})
    : _redraw = redraw,
      _actor = auth.session?.actorId;

  final String role;
  final AuthController auth;
  final VoidCallback _redraw;
  final String? _actor;
  final _beforeRedraw = <VoidCallback>[];
  final _sessionListeners = <VoidCallback>[];
  final _watched = <ChangeNotifier>[];
  late final fields = ScreenFields(blocked: () => auth.busy || locked || _holds.any((busy) => busy()));
  final _holds = <bool Function()>[];

  /// True while a short command that has no controller of its own is running.
  bool locked = false;
  bool disposed = false;

  /// The screen stack of the app; null before the first screen is shown.
  NavigatorState? navigator;

  /// Grows when another person signs in, so an older answer is dropped.
  int epoch = 0;

  /// Follows [controller] for as long as the app runs, then disposes it.
  T watch<T extends ChangeNotifier>(T controller) {
    controller.addListener(changed);
    _watched.add(controller);
    return controller;
  }

  /// No field accepts typing while [busy] is true.
  void holdFieldsWhile(bool Function() busy) => _holds.add(busy);

  /// Runs before every redraw that a state change causes.
  void beforeRedraw(VoidCallback check) => _beforeRedraw.add(check);

  void onSessionChange(VoidCallback listener) {
    _sessionListeners.add(listener);
    auth.addListener(listener);
  }

  /// Every feature is ready: from here on the session redraws the screens.
  void start() => auth.addListener(changed);

  void changed() {
    if (disposed) return;
    for (final check in _beforeRedraw) {
      check();
    }
    // The screens of another person are built from nothing, never redrawn.
    if (_actor != auth.session?.actorId) {
      epoch++;
      return;
    }
    redraw();
  }

  void redraw() {
    if (!disposed) _redraw();
  }

  TextEditingController field(String id) => fields.controller(id);
  String text(String id) => field(id).text.trim();

  Widget input(
    String key,
    Text original, {
    bool secret = false,
    TextInputType? keyboard,
    int? length,
    bool digits = false,
    String? hint,
    bool enabled = true,
    ValueChanged<String>? onChanged,
    VoidCallback? onSearch,
  }) => fields.input(
    key,
    original,
    secret: secret,
    keyboard: keyboard,
    length: length,
    digits: digits,
    hint: hint,
    enabled: enabled,
    onChanged: onChanged,
    onSearch: onSearch,
  );

  /// The screen is in front and the same session is still usable.
  bool here(BuildContext context) =>
      context.mounted && !disposed && ModalRoute.of(context)?.isCurrent == true && !auth.busy;

  /// The screen still exists and the same person is signed in.
  bool live(BuildContext context, int since) => !disposed && context.mounted && since == epoch;

  void notice(BuildContext context, String text) {
    if (!context.mounted) return;
    // The newest message matters most, so it never waits for an older one.
    ScaffoldMessenger.of(context)
      ..hideCurrentSnackBar()
      ..showSnackBar(SnackBar(content: Text(text)));
  }

  void go(BuildContext context, int screen, {bool replace = false}) {
    if (!context.mounted) return;
    FocusScope.of(context).unfocus();
    if (replace) {
      Navigator.of(context).pushReplacementNamed('/screen/$screen');
    } else {
      Navigator.of(context).pushNamed('/screen/$screen');
    }
  }

  /// Leaves every screen behind and starts again from [screen].
  void restart(BuildContext context, int screen) {
    if (context.mounted) Navigator.of(context).pushNamedAndRemoveUntil('/screen/$screen', (_) => false);
  }

  /// Goes back to [screen], or to the first one when it is not open.
  void backTo(BuildContext context, int screen) =>
      Navigator.of(context).popUntil((r) => r.isFirst || r.settings.name == '/screen/$screen');

  void dispose() {
    disposed = true;
    auth.removeListener(changed);
    for (final listener in _sessionListeners) {
      auth.removeListener(listener);
    }
    for (final controller in _watched.reversed) {
      controller
        ..removeListener(changed)
        ..dispose();
    }
    fields.dispose();
  }
}
