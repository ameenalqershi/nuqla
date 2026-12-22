import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:nuqla_core/nuqla_core.dart';

import 'live.dart';

/// The design draws the phone's status bar on every screen.
const _painted = {'10:27', '▮▮  ◉  85%'};

/// Samples that are true here: each is drawn from the server's answer or the app's own rule,
/// and only happens to equal what the designer wrote.
const _true = {
  'rider 11': {'+967 7XX XXX XXX'}, // how to write a number
  'rider 13': {'+967'},
  'captain 45': {'+967'},
  'captain 47': {'15 دقيقة'}, // the shortest break, chosen first
  'captain 11': {'من 5'}, // the highest rating
  // The fares in force: the seeded tariffs are the designer's own numbers, written the same way.
  'control 13': {'سعر البداية 400 ر.ي', 'سعر البداية 500 ر.ي', 'سعر البداية 800 ر.ي', '20 ر.ي / دقيقة'},
  'control 14': {'وزن 40%', 'وزن 25%', 'وزن 20%', 'وزن 15%'}, // the rules in force
  // The period that was asked for, the highest rating, and the server's busiest hours: the run's own
  // trips fall in 17:00–20:00 when the run happens in that window, as it did on 20 December.
  'control 27': {'آخر 7 أيام', 'من 5', 'الذروة 17:00 – 20:00'},
  'control 66': {'30 دقيقة', '5'}, // the policy in force
};

/// Text slots that still show the sample the designer wrote, where the sample reads like data:
/// it has a digit in it. Labels without digits are meant to stay.
List<String> samplesShown(Phone phone, int screen) => [
  for (final e in phone.type(DesignText).evaluate())
    if (e.widget as DesignText case DesignText(:final data)
        when data.contains(RegExp(r'[0-9٠-٩]')) && !_painted.contains(data) && !(_true['${phone.role} $screen']?.contains(data) ?? false) && _shows(e, data))
      data,
];

bool _shows(Element slot, String sample) {
  final texts = find.descendant(of: find.byElementPredicate((x) => x == slot), matching: find.byType(Text));
  return texts.evaluate().any((e) => (e.widget as Text).data == sample);
}
