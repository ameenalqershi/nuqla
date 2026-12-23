import 'dart:async';
import 'package:flutter/material.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_core/nuqla_core.dart';
import '../../shared/change_confirmation.dart';
import '../../shared/numbers.dart';
import '../../shell/screen_feature.dart';
import '../../shell/screen_fields.dart';
import '../../shell/screen_shell.dart';
import '../../shell/slot_text.dart';
import '../dispatch_rules_controller.dart';

/// How offers are shared out, on the original control 14, and changing it on 31.
final class DispatchRulesScreens extends ScreenFeature {
  DispatchRulesScreens(this.shell, this.rules);

  final ScreenShell shell;
  final DispatchRulesController rules;

  static const _fields = {
    'rules-eta': 2,
    'rules-distance': 2,
    'rules-rating': 2,
    'rules-fairness': 2,
    'rules-radius': 3,
    'rules-timeout': 0,
  };

  void _fill() {
    final r = rules.rule;
    if (r == null) return;
    final values = [
      r.etaWeightBasisPoints,
      r.distanceWeightBasisPoints,
      r.ratingWeightBasisPoints,
      r.fairnessWeightBasisPoints,
      r.radiusMeters,
      r.offerTimeoutSeconds,
    ];
    for (final (i, e) in _fields.entries.indexed) {
      shell.field(e.key).text = e.value == 0 ? '${values[i]}' : plainNumber(values[i], e.value);
    }
  }

  @override
  Widget? value(String key, Text original) {
    if (!key.startsWith('rules-')) return null;
    final x = rules, r = x.rule;
    if (r == null) return slotText(original, x.busy ? 'جارٍ التحميل' : 'غير متاح');
    if (_fields.containsKey(key)) {
      return shell.input(
        key,
        original,
        enabled: x.canEdit && !x.busy,
        length: 6,
        next: keyAfter(key, _fields.keys),
        keyboard: const TextInputType.numberWithOptions(decimal: true),
      );
    }
    String weight(int v) => 'وزن ${plainNumber(v, 2)}%';
    return slotText(original, switch (key) {
      'rules-view-eta' => weight(r.etaWeightBasisPoints),
      'rules-view-distance' => weight(r.distanceWeightBasisPoints),
      'rules-view-rating' => weight(r.ratingWeightBasisPoints),
      'rules-view-fairness' => weight(r.fairnessWeightBasisPoints),
      'rules-view-limit' => '${plainNumber(r.radiusMeters, 3)} كم • ${r.offerTimeoutSeconds} ثانية',
      _ => '—',
    });
  }

  @override
  void enter(BuildContext context, int screen) {
    if (screen == 14) unawaited(rules.load());
    if (screen == 31) _fill();
  }

  @override
  Set<int>? get pressScreens => const {14, 25, 26, 31, 49};

  @override
  Future<bool?> activate(BuildContext c, int screen, ScreenAction action) async {
    final x = rules, t = action.target;
    if (t == null) return null;
    if (screen == 49 && x.saved) {
      x.seen();
      Navigator.of(c).pop();
      return true;
    }
    if (t == 14 && (screen == 25 || screen == 26)) return false;
    if (screen == 14) return _mayOpen(c);
    if (screen != 31) return null;
    await _save(c);
    return true;
  }

  /// False opens the original screen that changes the rules.
  Future<bool> _mayOpen(BuildContext c) async {
    final x = rules;
    if (await shell.occupied(c, x, () => x.busy)) return true;
    if (x.rule == null) {
      await x.load();
      if (x.rule == null && shell.here(c)) shell.notice(c, x.error ?? 'ليست لديك صلاحية عرض قواعد التوزيع');
      return true;
    }
    if (!x.canEdit) {
      shell.notice(c, 'ليست لديك صلاحية تعديل قواعد التوزيع');
      return true;
    }
    return false;
  }

  Future<void> _save(BuildContext c) async {
    final x = rules;
    final rule = x.rule;
    if (x.busy) return;
    if (rule == null || !x.canEdit) {
      shell.notice(c, 'ارجع إلى محرك التوزيع وحدّثه');
      return;
    }
    final v = [
      for (final e in _fields.entries)
        e.value == 0 ? int.tryParse(shell.text(e.key)) : scaledNumber(shell.field(e.key).text, e.value),
    ];
    if (v.contains(null)) {
      shell.notice(c, 'أدخل أرقامًا صحيحة في كل الحقول');
      return;
    }
    final total = v[0]! + v[1]! + v[2]! + v[3]!;
    if (total != 10000) {
      shell.notice(c, 'مجموع الأوزان ${plainNumber(total, 2)}%، ويجب أن يكون 100%');
      return;
    }
    if (v[4]! < 500 || v[4]! > 50000) {
      shell.notice(c, 'نطاق البحث من 0.5 إلى 50 كم');
      return;
    }
    if (v[5]! < 10 || v[5]! > 120) {
      shell.notice(c, 'مهلة القبول من 10 إلى 120 ثانية');
      return;
    }
    final input = DispatchRuleInput(
      radiusMeters: v[4]!,
      offerTimeoutSeconds: v[5]!,
      maxAttempts: rule.maxAttempts,
      etaWeightBasisPoints: v[0]!,
      distanceWeightBasisPoints: v[1]!,
      ratingWeightBasisPoints: v[2]!,
      fairnessWeightBasisPoints: v[3]!,
    );
    final lines = dispatchDifferences(dispatchInput(rule), input);
    if (lines.isEmpty) {
      shell.notice(c, 'لم تتغير أي قيمة');
      return;
    }
    final answer = await confirmChange(
      c,
      'مراجعة قواعد التوزيع',
      [...lines, 'تسري فورًا على العروض الجديدة في كل المدن'],
      const [('save', 'حفظ القواعد')],
    );
    if (answer == null || !shell.here(c) || !identical(x.rule, rule)) return;
    final done = await x.save(input);
    if (!shell.here(c)) return;
    if (!done) {
      // Someone else changed the rules: show their values before another try.
      if (!identical(x.rule, rule)) _fill();
      shell.notice(c, x.error ?? 'تعذر حفظ القواعد');
      return;
    }
    Navigator.of(c).popUntil((r) => r.isFirst || r.settings.name == '/screen/14');
    shell.go(c, 49);
    return;
  }
}
