import 'dart:io';
import 'package:flutter_test/flutter_test.dart';

/// Keeps the structure described in docs/architecture/flutter-architecture.md.
/// When one of these fails, move the code to the place it belongs to; the
/// limits are not there to be raised.
void main() {
  final lib = Directory('lib/src');
  final sources = {
    for (final file in lib.listSync(recursive: true).whereType<File>())
      if (file.path.endsWith('.dart')) file.path.substring('lib/src/'.length): file.readAsStringSync(),
  };
  final directive = RegExp(r"^(?:import|export) '([^']+)'", multiLine: true);

  /// The files of this package that [path] uses.
  Iterable<String> uses(String path) sync* {
    for (final match in directive.allMatches(sources[path]!)) {
      final target = match[1]!;
      if (!target.contains(':')) yield Uri.parse(path).resolve(target).path;
    }
  }

  bool shows(String path) => path.startsWith('app/') || path.contains('/presentation/');
  String feature(String path) => path.split('/').first;

  /// The screens of a feature are one part, everything below them another.
  String part(String path) => path.contains('/presentation/') ? '${feature(path)}/presentation' : feature(path);

  List<String> cycles(Map<String, Set<String>> graph) {
    final done = <String>{}, found = <String>[];
    void visit(String node, List<String> trail) {
      if (trail.contains(node)) {
        found.add([...trail.skip(trail.indexOf(node)), node].join(' -> '));
        return;
      }
      if (done.contains(node)) return;
      for (final next in graph[node] ?? const <String>{}) {
        visit(next, [...trail, node]);
      }
      done.add(node);
    }

    graph.keys.forEach((node) => visit(node, const []));
    return found;
  }

  List<String> offenders(bool Function(String path, String target) wrong) => [
    for (final path in sources.keys)
      for (final target in uses(path))
        if (wrong(path, target)) '$path uses $target',
  ];

  test('the sources are found, and every import leads to one of them', () {
    expect(sources.length, greaterThan(100));
    expect(offenders((_, target) => !sources.containsKey(target)), isEmpty);
  });

  test('no file imports itself through others', () {
    expect(cycles({for (final path in sources.keys) path: uses(path).toSet()}), isEmpty);
  });

  test('no feature depends on itself through others', () {
    final graph = <String, Set<String>>{};
    for (final path in sources.keys) {
      for (final target in uses(path)) {
        if (part(path) != part(target)) (graph[part(path)] ??= {}).add(part(target));
      }
    }
    expect(cycles(graph), isEmpty);
  });

  test('only screens and the app itself know about screens', () {
    expect(offenders((path, target) => target.contains('/presentation/') && !shows(path)), isEmpty);
  });

  test('nothing outside the app folder knows how an app is put together', () {
    expect(offenders((path, target) => feature(target) == 'app' && feature(path) != 'app'), isEmpty);
  });

  test('the shared folders know no feature', () {
    const below = {'shared', 'network'};
    expect(offenders((path, target) => below.contains(feature(path)) && !below.contains(feature(target))), isEmpty);
    // The shell follows the session, and nothing else.
    const session = {'shell', 'shared', 'network', 'authentication'};
    expect(offenders((path, target) => feature(path) == 'shell' && !session.contains(feature(target))), isEmpty);
  });

  test('a feature of one app never leans on the composition of another', () {
    const apps = ['rider', 'captain', 'control'];
    for (final app in apps) {
      final source = sources['app/compositions/${app}_composition.dart']!;
      for (final other in apps.where((x) => x != app)) {
        expect(source, isNot(contains('${other}_composition.dart')));
      }
    }
  });

  test('a file keeps one responsibility small enough to read', () {
    expect([
      for (final MapEntry(:key, :value) in sources.entries)
        if ('\n'.allMatches(value).length > 400) '$key has ${'\n'.allMatches(value).length} lines',
    ], isEmpty);
  });

  test('the runtime only asks the features and never decides', () {
    final runtime = sources['app/original_design_runtime.dart']!;
    expect('\n'.allMatches(runtime).length, lessThanOrEqualTo(150));
    for (final use in uses('app/original_design_runtime.dart')) {
      expect(use, anyOf(startsWith('app/'), 'shell/screen_feature.dart'));
    }
    expect(runtime, isNot(contains('nuqla_api_client')));
    expect(runtime, isNot(matches(RegExp(r"'(rider|captain|control)-\d"))));
  });

  test('a big class is never hidden behind parts or private extensions', () {
    final hidden = RegExp(
      r"^(part( of)? |extension\s+(\w+\s+)?on\s+\w*(Runtime|Screens|Controller|Desk|Composition)\b)",
      multiLine: true,
    );
    expect([
      for (final MapEntry(:key, :value) in sources.entries)
        if (hidden.hasMatch(value)) key,
    ], isEmpty);
  });

  test('screens never build a connection or keep secrets themselves', () {
    final low = RegExp(r"package:http/|flutter_secure_storage|NuqlaClient\(|\bMethodChannel\(");
    expect([
      for (final MapEntry(:key, :value) in sources.entries)
        if (shows(key) && feature(key) != 'app' && low.hasMatch(value)) key,
    ], isEmpty);
  });

  test('every screen feature is put to work by an app', () {
    final built = [
      for (final MapEntry(:key, :value) in sources.entries)
        if (key.startsWith('app/compositions/')) value,
    ].join();
    final declared = RegExp(r'^(?:final )?class (\w+) extends ScreenFeature', multiLine: true);
    expect([
      for (final source in sources.values)
        for (final match in declared.allMatches(source))
          if (!RegExp('\\b${match[1]}\\(').hasMatch(built)) match[1],
    ], isEmpty);
  });

  test('a feature is asked about every screen it answers for', () {
    final missing = <String>[],
        feature = RegExp(r'^(?:final |abstract )?class (\w+) extends ScreenFeature', multiLine: true);
    for (final source in sources.values) {
      for (final match in feature.allMatches(source)) {
        final body = source.substring(match.start, source.indexOf('\n}\n', match.start));
        final declared = RegExp(r'get pressScreens =>([^;]*);').firstMatch(body)?[1],
            start = body.indexOf(' activate(');
        // Without the list it is always asked; a list that is not written out is the one its presses use.
        if (declared == null || start < 0 || !RegExp(r'\d').hasMatch(declared)) continue;
        final end = body.indexOf('\n  }\n', start), press = body.substring(start, end < 0 ? null : end);
        final answered = <String>{
          for (final m in RegExp(r'\bscreen [!=]= (\d+)').allMatches(press)) m[1]!,
          for (final m in RegExp(r'[\[{]([\d, ]+)[\]}]\.contains\(screen\)').allMatches(press))
            ...m[1]!.split(RegExp(', *')),
          // The screen comes first in a pattern, the target after it.
          for (final m in RegExp(r'\(((?:\d+(?: \|\| )?)+), (?:\d|_|null|!=)').allMatches(press))
            ...m[1]!.split(' || '),
          // Rows that a feature adds to one role's screen are pressed there.
          for (final m in RegExp(r"\('(?:rider|captain|control)', (\d+)\):").allMatches(body)) m[1]!,
        };
        final owned = RegExp(r'\d+').allMatches(declared).map((m) => m[0]!).toSet();
        final left = answered.difference(owned);
        if (left.isNotEmpty) missing.add('${match[1]} is never asked about ${left.join(', ')}');
      }
    }
    expect(missing, isEmpty);
  });

  test('the three apps never import each other', () {
    for (final app in const ['rider', 'captain', 'control']) {
      for (final folder in ['lib', 'test']) {
        final files = Directory(
          '../../apps/$app/$folder',
        ).listSync(recursive: true).whereType<File>().where((f) => f.path.endsWith('.dart'));
        expect(files, isNotEmpty);
        for (final file in files) {
          for (final match in directive.allMatches(file.readAsStringSync())) {
            for (final other in const ['rider', 'captain', 'control'].where((x) => x != app)) {
              expect(
                match[1],
                isNot(anyOf(startsWith('package:nuqla_$other/'), contains('apps/$other/'))),
                reason: file.path,
              );
            }
          }
        }
      }
    }
  });
}
