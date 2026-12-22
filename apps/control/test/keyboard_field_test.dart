import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_app/nuqla_app.dart';
import 'package:nuqla_control/navigation_registry.dart';

class _EmptyVault implements SessionVault {
  @override
  Future<Session?> read() async => null;
  @override
  Future<void> write(Session session) async {}
  @override
  Future<void> clear() async {}
}

/// A finger on the original sign-in field, then the phone's keyboard: the field keeps its focus,
/// its size and the keyboard, and stays in sight above it. (Tests that type with enterText never
/// touch the field or open a keyboard, so they cannot see this.)
void main() {
  testWidgets('the control sign-in field keeps focus, size and keyboard when the keyboard opens', (tester) async {
    // A Galaxy S21+ in points, and a keyboard of 300 points.
    tester.view.devicePixelRatio = 3;
    tester.view.physicalSize = const Size(384 * 3, 854 * 3);
    addTearDown(tester.view.reset);
    final deps = AppDependencies(
      role: 'control',
      baseUri: Uri.parse('https://api.test'),
      vault: _EmptyVault(),
      transport: MockClient((r) async => http.Response('{}', 404)),
    );
    addTearDown(deps.dispose);
    await tester.pumpWidget(NuqlaRuntimeApp(role: 'control', screens: nuqlaScreens, start: 38, home: 1, dependencies: deps));
    await tester.pumpAndSettle();

    final field = find.byKey(const ValueKey('design-field-admin-email'));
    expect(field, findsOneWidget);
    final before = tester.getRect(field);

    // A real touch in the middle of the field, not enterText.
    await tester.tapAt(before.center);
    await tester.pump();
    final editable = find.descendant(of: field, matching: find.byType(EditableText));
    expect(tester.state<EditableTextState>(editable).widget.focusNode.hasFocus, isTrue, reason: 'the touch reached the field');
    expect(tester.testTextInput.isVisible, isTrue, reason: 'the keyboard was asked for');

    tester.view.viewInsets = const FakeViewPadding(bottom: 300 * 3);
    await tester.pumpAndSettle();

    final after = tester.getRect(field);
    expect(tester.state<EditableTextState>(editable).widget.focusNode.hasFocus, isTrue, reason: 'focus survives the keyboard');
    expect(tester.testTextInput.isVisible, isTrue, reason: 'the keyboard stays open');
    expect(after.size.width, moreOrLessEquals(before.size.width, epsilon: 0.5), reason: 'the screen is not squeezed');
    expect(after.size.height, moreOrLessEquals(before.size.height, epsilon: 0.5), reason: 'the screen is not squeezed');
    expect(after.bottom, lessThanOrEqualTo(854 - 300), reason: 'the field is above the keyboard');

    tester.testTextInput.enterText('owner@nuqla.demo');
    await tester.pump();
    expect(tester.widget<TextField>(field).controller!.text, 'owner@nuqla.demo');
  });
}
