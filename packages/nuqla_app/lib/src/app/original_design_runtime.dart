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
    _app.shell.stack = pages;
    addListener(_tellOfMore);
  }

  late final AppComposition _app;

  /// One press already waits for a background read, so further ones add nothing.
  bool _waiting = false;
  List<ScreenFeature> get _features => _app.features;

  /// The screen in front, and those that already said their list goes on.
  (BuildContext, int)? _front;
  final _told = <int>{};

  /// The drawn lists hold a few rows and move to the next ones with a swipe that
  /// nothing on them mentions, so each says it once.
  void _tellOfMore() {
    if (_front case (final context, final screen)
        when !_told.contains(screen) && _app.shell.here(context) && _features.any((x) => x.hasBelow(screen))) {
      _told.add(screen);
      _app.shell.notice(context, 'اسحب لأعلى لعرض المزيد');
    }
  }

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
  IconData? rowIcon(String key) => _first((x) => x.rowIcon(key));

  @override
  List<Widget> extras(BuildContext context, int screen) => [
    for (final feature in _features) ...feature.extras(context, screen),
  ];

  @override
  List<ScreenAction> actions(ScreenSpec screen) =>
      _features.reversed.fold(screen.actions, (shown, x) => x.actions(screen, shown));

  @override
  void enter(BuildContext context, int screen) {
    _app.shell.navigator = Navigator.of(context);
    _front = (context, screen);
    for (final feature in _features) {
      feature.enter(context, screen);
    }
    _app.refresh?.front(context, screen);
  }

  @override
  void resume(BuildContext context, int screen) {
    _front = (context, screen);
    for (final feature in _features) {
      feature.resume(context, screen);
    }
    _app.refresh?.front(context, screen, again: true);
  }

  @override
  Future<bool> activate(BuildContext context, int screen, ScreenAction action) =>
      _app.shell.pressed(() => _answer(context, screen, action));

  Future<bool> _answer(BuildContext context, int screen, ScreenAction action) async {
    final shell = _app.shell;
    if (shell.auth.restoring || shell.auth.busy || shell.locked) return true;
    // What an earlier press said is over: it would cover the buttons and the next answer.
    ScaffoldMessenger.maybeOf(context)?.hideCurrentSnackBar();
    // The touch itself ends first, so no feature ever answers inside the gesture.
    await null;
    if (shell.reading) {
      if (_waiting) return true;
      _waiting = true;
      await shell.quiet();
      _waiting = false;
      if (!context.mounted || !shell.here(context)) return true;
    }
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
  void unavailable(BuildContext context, int screen, ScreenAction action, List<String> shown) {
    if (!_app.shell.auth.busy) _app.shell.explain(context, _first((x) => x.unavailable(screen, action)), shown);
  }

  @override
  void longPress(BuildContext context, int screen, ScreenAction action) {
    for (final feature in _features) {
      if (feature.longPress(context, screen, action)) return;
    }
  }

  @override
  Future<void> swipe(BuildContext context, int screen, double velocity) async {
    if (_app.shell.reading) await _app.shell.quiet();
    for (final feature in _features) {
      if (!context.mounted) return;
      final answer = feature.swipe(context, screen, velocity);
      if (answer is Future<bool> ? await answer : answer) return;
    }
  }

  @override
  void dispose() {
    _app.dispose();
    super.dispose();
  }
}
