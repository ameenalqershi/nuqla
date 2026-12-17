import 'package:flutter/widgets.dart';

/// Whether the app is in front. Without [watched] nothing is followed, and
/// features that need the foreground stay off.
final class AppForeground with WidgetsBindingObserver {
  AppForeground({required this.watched}) {
    if (!watched) return;
    WidgetsBinding.instance.addObserver(this);
    final state = WidgetsBinding.instance.lifecycleState;
    active = state == null || state == AppLifecycleState.resumed;
  }

  final bool watched;
  final _listeners = <void Function(bool active)>[];
  bool active = false;

  void onChange(void Function(bool active) listener) => _listeners.add(listener);

  @override
  void didChangeAppLifecycleState(AppLifecycleState state) {
    active = state == AppLifecycleState.resumed;
    for (final listener in _listeners) {
      listener(active);
    }
  }

  void dispose() {
    if (watched) WidgetsBinding.instance.removeObserver(this);
    _listeners.clear();
  }
}
