import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';

import 'live.dart';

/// Steps on the rider's original screens that the shared journeys do not take.
extension RiderSteps on WidgetTester {
  /// A finger held on a button, which some screens use for a second action (removing a saved place).
  /// It is a press on the screen like any other, and the answers that follow belong to it.
  Future<void> holds(Phone phone, String id) async {
    final what = phone.key(id);
    await see(phone, what);
    Coverage.during(this);
    final on = phone.open;
    if (on.isNotEmpty) {
      phone.pressedOn = Coverage.name(phone, on.last);
      Coverage.press(phone, phone.pressedOn!, id);
    }
    await longPress(what.last);
    await pump(const Duration(milliseconds: 250));
  }

  /// The server answered [method] on a path containing [part], with [status] when given or any success.
  Future<void> answered(Phone phone, String method, String part, {int? status, int since = 0}) => until(
    () => phone.seen.skip(since).any((e) => e.method == method && e.path.contains(part) &&
        (status == null ? e.status < 300 : e.status == status)),
    '$method $part ${status ?? 'ok'}', on: phone);

  /// Empties a field the screen filled in by itself.
  Future<void> clears(Phone phone, String field) async {
    final box = phone.key('design-field-$field');
    await see(phone, box);
    await enterText(box, '');
    await pump(const Duration(milliseconds: 60));
  }

  /// The snack bar the app showed last, closed so the next one can be read.
  Future<void> dismissNotices(Phone phone) async {
    final screen = phone.open;
    if (screen.isEmpty) return;
    ScaffoldMessenger.maybeOf(element(phone.screen(screen.last)))?.clearSnackBars();
    await pump(const Duration(milliseconds: 100));
  }
}
