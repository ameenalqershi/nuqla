import 'dart:async';
import 'dart:convert';
import 'dart:io';
import 'dart:typed_data';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_app/nuqla_app.dart';
// ignore: implementation_imports
import 'package:nuqla_app/src/app/compositions/app_composition.dart';
// ignore: implementation_imports
import 'package:nuqla_app/src/app/compositions/captain_composition.dart';
import 'package:nuqla_core/nuqla_core.dart';
import 'package:nuqla_captain/navigation_registry.dart';

/// Presses that nobody answers in the release settings, signed in or out. The
/// app tells the user that the operation is not available yet. Each one must
/// have a reason here; a new dead button, or one that starts working, fails.
const unanswered = <String, String>{
  'captain-22-fig-32:2774': 'No feature opens this error screen; the app reports the problem in a notice instead.',
  'captain-26-fig-32:2718': 'Electronic payments are off in the release settings until a real provider is chosen.',
  'captain-39-fig-32:2734': 'Electronic payments are off in the release settings until a real provider is chosen.',
  'captain-39-fig-32:2736': 'Electronic payments are off in the release settings until a real provider is chosen.',
  'captain-40-fig-32:2738': 'Electronic payments are off in the release settings until a real provider is chosen.',
  'captain-41-fig-32:2740': 'Electronic payments are off in the release settings until a real provider is chosen.',
  'captain-42-fig-32:2744': 'No feature opens this error screen; the app reports the problem in a notice instead.',
  'captain-51-fig-32:2760': 'Electronic payments are off in the release settings until a real provider is chosen.',
  'captain-51-fig-32:2768': 'Electronic payments are off in the release settings until a real provider is chosen.',
  'captain-51-fig-32:2770': 'Electronic payments are off in the release settings until a real provider is chosen.',
  'captain-51-fig-32:2772': 'Electronic payments are off in the release settings until a real provider is chosen.',
};

/// What the app says when nobody can carry out a press.
const notAvailable = 'هذه العملية غير متاحة بعد';

class _Vault implements SessionVault {
  Session? value;
  @override
  Future<Session?> read() async => value;
  @override
  Future<void> write(Session s) async => value = s;
  @override
  Future<void> clear() async => value = null;
}

/// Every permission a control role can hold, as the contract names them.
List<String> _everyPermission() {
  final paths = (jsonDecode(File('../../docs/contracts/openapi.v1.json').readAsStringSync()) as Map)['paths'] as Map;
  return {
    for (final path in paths.values)
      for (final operation in (path as Map).values)
        if (operation is Map && operation['x-control-permission'] is String)
          operation['x-control-permission'] as String,
  }.toList();
}

/// Asks the features of the app in their order, as the runtime does, and
/// names the presses that none of them answers.
Future<Set<String>> _unanswered(WidgetTester tester, {required bool signedIn}) async {
  final missing = <String>{};
  for (final spec in nuqlaScreens.values) {
    final vault = _Vault();
    if (signedIn) {
      vault.value = Session(
        accessToken: 'access',
        refreshToken: 'refresh',
        expiresAt: DateTime.now().toUtc().add(const Duration(hours: 1)),
        actorId: '11111111-1111-4111-8111-111111111111',
        role: 'captain',
        permissions: 'captain' == 'control' ? _everyPermission() : const [],
      );
    }
    final deps = AppDependencies(
      role: 'captain',
      vault: vault,
      baseUri: Uri.parse('https://api.test'),
      transport: MockClient((_) async => http.Response('', 503)),
      documentImages: ({required bool camera}) async => Uint8List(0),
      dial: (_) async => true,
      openLink: (_) async => true,
      saveFile: (_, _, _) async => true,
    );
    final AppComposition app = CaptainComposition(deps, () {});
    await tester.runAsync(deps.auth.restore);
    expect(deps.auth.session != null, signedIn);
    late BuildContext context;
    final navigator = GlobalKey<NavigatorState>();
    await tester.pumpWidget(
      MaterialApp(
        navigatorKey: navigator,
        onGenerateRoute: (r) => MaterialPageRoute<void>(settings: r, builder: (_) => const SizedBox()),
        home: const SizedBox(),
      ),
    );
    final actions = app.features.reversed.fold(spec.actions, (shown, x) => x.actions(spec, shown));
    for (final action in actions) {
      // Every press starts from a fresh page, whatever the last one opened.
      unawaited(
        navigator.currentState!.pushAndRemoveUntil(
          MaterialPageRoute<void>(
            builder: (c) {
              context = c;
              return const Scaffold();
            },
          ),
          (_) => false,
        ),
      );
      await tester.pump();
      await tester.pump();
      app.shell.navigator = navigator.currentState;
      ScaffoldMessenger.of(context).clearSnackBars();
      await tester.pump();
      final answered = await _answered(tester, app, context, spec.number, action);
      await tester.pump();
      if (!answered && !app.opens(action.target) || find.text(notAvailable).evaluate().isNotEmpty) {
        missing.add(action.id);
      }
    }
    app.dispose();
    deps.dispose();
    await tester.pumpWidget(const SizedBox());
  }
  return missing;
}

Future<bool> _answered(WidgetTester tester, AppComposition app, BuildContext c, int screen, ScreenAction action) async {
  for (final feature in app.features) {
    if (feature.pressScreens?.contains(screen) == false) continue;
    final answer = feature.activate(c, screen, action);
    if (answer is! Future<bool?>) {
      if (answer != null) return true;
      continue;
    }
    bool? handled;
    var done = false;
    unawaited(answer.then((v) => handled = v, onError: (_) => handled = true).whenComplete(() => done = true));
    for (var i = 0; i < 20 && !done; i++) {
      await tester.pump(const Duration(milliseconds: 50));
      await tester.runAsync(() => Future<void>.delayed(const Duration(milliseconds: 5)));
    }
    // A feature still waiting, on a choice or a dialog, has taken the press.
    if (!done || handled != null) return true;
  }
  return false;
}

void main() {
  testWidgets(
    'with the release settings, every original press is answered or has a reason',
    (tester) async {
      final signedIn = await _unanswered(tester, signedIn: true);
      final signedOut = await _unanswered(tester, signedIn: false);
      final missing = signedIn.intersection(signedOut), known = unanswered.keys.toSet();
      // A new dead press needs a feature, or a reason above; a fixed one leaves the list.
      expect(missing.difference(known), isEmpty, reason: 'presses nobody answers');
      expect(known.difference(missing), isEmpty, reason: 'presses that are answered now');
    },
    // The release settings switch the features on; plain test runs keep them off.
    skip: const String.fromEnvironment('NUQLA_API_URL').isEmpty,
    timeout: const Timeout(Duration(minutes: 20)),
  );
}
