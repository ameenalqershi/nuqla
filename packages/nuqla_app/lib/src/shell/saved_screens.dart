import 'package:flutter/material.dart';
import 'package:nuqla_core/nuqla_core.dart';
import 'fitted_text.dart';
import 'screen_feature.dart';

/// The original control 49 after any saved change. It comes after the features
/// that have more to say there, and its button always leads back to the work.
final class SavedScreens extends ScreenFeature {
  const SavedScreens();

  @override
  Widget? value(String key, Text original) => switch (key) {
    'outcome-note' => fittedText(original, 'سُجّل الإجراء في سجل التدقيق.'),
    'outcome-action' => fittedText(original, 'متابعة'),
    _ => null,
  };

  @override
  Set<int>? get pressScreens => const {49};

  @override
  bool? activate(BuildContext context, int screen, ScreenAction action) {
    if (action.target == null) return null;
    Navigator.of(context).maybePop();
    return true;
  }
}
