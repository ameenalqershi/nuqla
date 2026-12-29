import 'dart:async';
import 'package:flutter/material.dart';
import '../../shell/screen_feature.dart';
import '../../shell/slot_text.dart';
import '../captain_insight.dart';

/// The captain's week on the original 11, and the figures that the work and
/// trip screens read with it.
final class PerformanceScreens extends ScreenFeature {
  const PerformanceScreens(this.insight, {required this.endedTrip});

  final CaptainInsight insight;

  /// The running trip once it is finished; its money is read then.
  final String? Function() endedTrip;

  @override
  Widget? value(String key, Text original) =>
      key == 'performance-unavailable' ? slotText(original, insight.performance(original.data)) : null;

  @override
  double? metric(String key) => key.startsWith('performance-bar-') ? insight.bar(int.parse(key.split('-').last)) : null;

  @override
  Future<void>? refresh(BuildContext context, int screen) => switch (screen) {
    11 => insight.loadWeek(),
    21 => insight.loadShift(),
    _ => null,
  };

  @override
  void enter(BuildContext context, int screen) {
    if (screen == 1 || screen == 11) unawaited(insight.loadWeek());
    if (screen == 21) unawaited(insight.loadShift());
    if (screen == 7) unawaited(insight.loadTrip(endedTrip(), again: true));
  }
}
