import 'dart:async';
import 'package:flutter/widgets.dart';
import 'package:nuqla_core/nuqla_core.dart';

/// One feature of the running app, bound to the original screens it owns.
///
/// A feature keeps its own state and its own rules. It answers only for its
/// slots and actions and returns null for everything else, so the app asks the
/// next one. No feature knows the list it is part of; what it needs from
/// another feature is passed to its constructor.
abstract class ScreenFeature {
  const ScreenFeature();

  /// The live content of an original text slot.
  Widget? value(String key, Text original) => null;

  /// The height of an original chart bar, from 0 to 1.
  double? metric(String key) => null;

  /// The live content of an original map rectangle.
  Widget? mapSlot(BuildContext context, String key, Container original) => null;

  /// The icon that fits what a live row says, in place of the drawn one.
  IconData? rowIcon(String key) => null;

  /// Live controls that the design has no drawing for, each a [Positioned] on
  /// the 390 by 844 screen.
  List<Widget> extras(BuildContext context, int screen) => const [];

  /// The touch areas of a screen. [shown] already holds what the features
  /// further down the list decided.
  List<ScreenAction> actions(ScreenSpec screen, List<ScreenAction> shown) => shown;

  void enter(BuildContext context, int screen) {}

  /// The screen is in front again because the one above it closed.
  void resume(BuildContext context, int screen) {}

  /// Reads the screen in front again while it stays open, for what another
  /// person changed meanwhile. It keeps the place in a list, says nothing about
  /// a failure, and answers null when there is nothing to read now.
  Future<void>? refresh(BuildContext context, int screen) => null;

  /// The screens whose presses this feature may own. Null asks it every time.
  Set<int>? get pressScreens => null;

  /// True when the press was handled here, false to open the original target.
  FutureOr<bool?> activate(BuildContext context, int screen, ScreenAction action) => null;

  /// Why a drawn row or button does nothing now, when this feature knows.
  String? unavailable(int screen, ScreenAction action) => null;

  bool longPress(BuildContext context, int screen, ScreenAction action) => false;

  /// True when moving up on the screen would bring rows that do not fit on it.
  bool hasBelow(int screen) => false;

  /// True when this feature owns vertical movement on the screen.
  FutureOr<bool> swipe(BuildContext context, int screen, double velocity) => false;

  void dispose() {}
}
