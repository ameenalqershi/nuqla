import 'dart:async';
import 'package:flutter/material.dart';
import 'package:nuqla_core/nuqla_core.dart';
import '../shell/screen_feature.dart';
import 'app_dependencies.dart';
import 'compositions/app_composition.dart';
import 'compositions/captain_composition.dart';
import 'compositions/control_composition.dart';
import 'compositions/rider_composition.dart';

/// Binds the original Figma screens to the features of one app. It decides
/// nothing itself: it asks the features in their order, and the first one that
/// owns a slot, a press or a movement answers.
final class OriginalDesignRuntime extends DesignRuntime {
  OriginalDesignRuntime(String role, AppDependencies dependencies) {
    _app = switch (role) {
      'rider' => RiderComposition(dependencies, notifyListeners),
      'captain' => CaptainComposition(dependencies, notifyListeners),
      _ => ControlComposition(dependencies, notifyListeners),
    };
  }

  late final AppComposition _app;
  List<ScreenFeature> get _features => _app.features;

  T? _first<T>(T? Function(ScreenFeature) ask) {
    for (final feature in _features) {
      if (ask(feature) case final answer?) return answer;
    }
    return null;
  }

  @override
  Widget value(String key, Text original) => _first((x) => x.value(key, original)) ?? original;

  @override
  double? metric(String key) => _first((x) => x.metric(key));

  @override
  Widget mapSlot(BuildContext context, String key, Container original) =>
      _first((x) => x.mapSlot(context, key, original)) ?? original;

  @override
  List<ScreenAction> actions(ScreenSpec screen) =>
      _features.reversed.fold(screen.actions, (shown, x) => x.actions(screen, shown));

  @override
  void enter(BuildContext context, int screen) {
    _app.shell.navigator = Navigator.of(context);
    for (final feature in _features) {
      feature.enter(context, screen);
    }
  }

  @override
  Future<bool> activate(BuildContext context, int screen, ScreenAction action) async {
    final shell = _app.shell;
    if (shell.auth.restoring || shell.auth.busy || shell.locked) return true;
    // The touch itself ends first, so no feature ever answers inside the gesture.
    await null;
    for (final feature in _features) {
      if (feature.pressScreens?.contains(screen) == false) continue;
      final answer = feature.activate(context, screen, action);
      final handled = answer is Future<bool?> ? await answer : answer;
      if (handled != null) return handled;
      if (!context.mounted) return true;
    }
    if (_app.opens(action.target)) return false;
    shell.notice(context, 'هذه العملية غير متاحة بعد');
    return true;
  }

  @override
  void longPress(BuildContext context, int screen, ScreenAction action) {
    for (final feature in _features) {
      if (feature.longPress(context, screen, action)) return;
    }
  }

  @override
  Future<void> swipe(BuildContext context, int screen, double velocity) async {
    for (final feature in _features) {
      final answer = feature.swipe(context, screen, velocity);
      if (answer is Future<bool> ? await answer : answer) return;
      if (!context.mounted) return;
    }
  }

  @override
  void dispose() {
    _app.dispose();
    super.dispose();
  }
}
