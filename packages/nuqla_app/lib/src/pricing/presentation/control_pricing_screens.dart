import 'package:nuqla_app/src/shared/app_clock.dart';
import 'dart:async';
import 'package:flutter/material.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_core/nuqla_core.dart';
import '../../fleet/application/scoped_categories.dart';
import '../../proposals/proposal_controller.dart';
import '../../shared/change_confirmation.dart';
import '../../shared/choice_sheet.dart';
import '../../shared/money_text.dart';
import '../../shell/screen_feature.dart';
import '../../shell/screen_fields.dart';
import '../../shell/screen_shell.dart';
import '../../shell/slot_text.dart';
import '../application/control_pricing_controller.dart';
import '../application/pricing_edit_controller.dart';

/// Prices on the original control 13, their change on 30, and the commission on 58.
final class ControlPricingScreens extends ScreenFeature {
  ControlPricingScreens(this.shell, this.pricing, this.editor, {required this.zoneName, required this.categories});

  final ScreenShell shell;
  final ControlPricingController pricing;
  final PricingEditController editor;

  /// The name of a service zone; null while it is not known.
  final String? Function(String? zoneId) zoneName;

  final ScopedCategories categories;
  DateTime? _start;
  // Exact value slots of original 30: label, unit decimals, reader.
  static const _fields = <String, (String, int, int)>{
    'control-pricing-detail-base': ('سعر البداية', 2, 0),
    'control-pricing-detail-km': ('سعر الكيلومتر', 2, 1),
    'control-pricing-detail-minute': ('سعر الدقيقة', 2, 2),
    'control-pricing-detail-minimum': ('الحد الأدنى', 2, 3),
    'control-pricing-detail-peak': ('معامل الذروة', 4, 4),
    'control-commission-rate': ('نسبة العمولة', 2, 5),
  };
  List<int> _numbers(PricingRuleInput v) => [
    v.baseFare.minorUnits,
    v.perKm.minorUnits,
    v.perMinute.minorUnits,
    v.minimumFare.minorUnits,
    v.peakMultiplierBasisPoints,
    v.commissionBasisPoints,
  ];

  void _fill() {
    final shown = editor.shown;
    for (final e in _fields.entries) {
      shell.field(e.key).text = shown == null ? '' : plainNumber(_numbers(shown)[e.value.$3], e.value.$2);
    }
    _start = null;
  }

  bool _begin(int index) {
    final rule = pricing.latestAt(index);
    if (rule == null) return false;
    _index = index;
    editor.begin(rule);
    _fill();
    return true;
  }

  int _index = 0;

  @override
  Widget? value(String key, Text original) {
    if (!key.startsWith('control-pricing-') && !key.startsWith('control-commission-')) return null;
    final spec = _fields[key];
    if (spec == null) return slotText(original, _text(key));
    final edit = editor, shown = edit.shown;
    if (shown == null) return slotText(original, '—');
    if (edit.mode == ProposalMode.edit) {
      return shell.input(
        key,
        original,
        length: 12,
        next: key == 'control-pricing-detail-peak' ? null : keyAfter(key, _fields.keys),
        enabled: !edit.busy,
        keyboard: const TextInputType.numberWithOptions(decimal: true),
      );
    }
    final value = _numbers(shown)[spec.$3];
    return slotText(
      original,
      spec.$2 == 4
          ? _multiplier(value)
          : spec.$3 == 5
          ? '${plainNumber(value, 2)}%'
          : moneyText(Money(minorUnits: value, currency: 'YER')),
    );
  }

  /// Opens the prices of one zone in place of those of its city.
  void openZone(BuildContext c, String zoneId) {
    pricing.showZone(zoneId);
    shell.go(c, 13);
  }

  String _text(String key) {
    final pricing = this.pricing;
    if (key == 'control-pricing-title') {
      final name = zoneName(pricing.shownZone);
      return name == null ? 'قواعد التسعير' : 'أسعار $name';
    }
    if (key.startsWith('control-pricing-name-')) return categories.nameAt(int.parse(key.split('-').last));
    if (!pricing.canRead) return 'غير متاح';
    if (key == 'control-pricing-save' || key == 'control-commission-review') {
      final edit = editor;
      if (edit.busy) return 'جارٍ الإرسال';
      return switch (edit.mode) {
        ProposalMode.edit => key == 'control-pricing-save' ? 'حفظ قواعد التسعير' : 'مراجعة التعديل',
        ProposalMode.waiting => 'بانتظار اعتماد مدير آخر',
        ProposalMode.review => 'مراجعة الاقتراح',
        ProposalMode.unavailable => 'التعديل غير متاح',
      };
    }
    if (pricing.busy) return 'جارٍ التحميل';
    if (pricing.error != null) return 'تعذر التحميل';
    if (key.startsWith('control-pricing-base-')) {
      final index = int.parse(key.split('-').last);
      final rule = pricing.ruleAt(index) ?? pricing.latestAt(index);
      if (rule == null) return 'غير متاح';
      if (rule.pendingChange != null) return '${moneyText(rule.baseFare)} • تعديل بانتظار الاعتماد';
      if (!rule.enabled) return 'متوقف';
      return pricing.ruleAt(index) == null
          ? '${moneyText(rule.baseFare)} • يسري ${pricingDay(rule.effectiveFrom)}'
          : 'سعر البداية ${moneyText(rule.baseFare)}';
    }
    if (const ['control-pricing-waiting', 'control-pricing-peak', 'control-pricing-commission'].contains(key)) {
      // A category whose next rule starts later still shows the values it will use.
      final rows = [for (var i = 0; i < 3; i++) pricing.ruleAt(i) ?? pricing.latestAt(i)];
      if (rows.any((r) => r == null)) return key == 'control-pricing-commission' ? 'تعديل عمولة المنصة' : 'غير متاح';
      String one(Iterable<String> values) => values.toSet().length == 1 ? values.first : 'حسب الفئة';
      return one(
        rows.map(
          (r) => switch (key) {
            'control-pricing-waiting' => '${moneyText(r!.waitingPerMinute)} / دقيقة',
            'control-pricing-peak' => _multiplier(r!.peakMultiplierBasisPoints),
            _ => '${plainNumber(r!.commissionBasisPoints, 2)}% من أجرة الرحلة',
          },
        ),
      );
    }
    final rule = editor.item;
    if (rule == null) return '—';
    final start = editor.mode == ProposalMode.edit ? _start : editor.shown!.effectiveFrom;
    return switch (key) {
      'control-pricing-category' || 'control-commission-category' => categories.nameAt(_index),
      'control-commission-city' => rule.zoneName ?? 'نطاق الخدمة',
      'control-commission-start' => start == null ? 'اختر تاريخاً' : pricingDay(start),
      _ => '—',
    };
  }

  String _multiplier(int basisPoints) =>
      (basisPoints / 10000).toStringAsFixed(4).replaceFirst(RegExp(r'0+$'), '').replaceFirst(RegExp(r'\.$'), '');

  @override
  List<ScreenAction> actions(ScreenSpec screen, List<ScreenAction> shown) => screen.number != 58
      ? shown
      : [
          ...shown,
          const ScreenAction('control-58-category', 'الفئة', Rect.fromLTWH(20, 217, 350, 75), 58),
          const ScreenAction('control-58-start', 'تاريخ التفعيل', Rect.fromLTWH(20, 399, 350, 75), 58),
        ];

  @override
  Future<void>? refresh(BuildContext context, int screen) => screen == 13 ? Future.wait([pricing.load(), categories.load()]) : null;

  @override
  void enter(BuildContext context, int screen) {
    if (refresh(context, screen) == null && !const [30, 58, 49].contains(screen)) {
      pricing..showZone(null)..reset();
    }
  }

  @override
  void resume(BuildContext context, int screen) {
    if (screen == 13) enter(context, screen);
  }

  static const _rows = {'control-13-fig-19:2272': 0, 'control-13-fig-19:2274': 1, 'control-13-fig-19:2276': 2};

  @override
  Future<bool?> activate(BuildContext c, int screen, ScreenAction action) async {
    if (action.id == 'control-01-fig-19:2431' || action.id == 'control-26-fig-19:2374') return false;
    final t = action.target;
    if (screen == 49 && editor.item != null) {
      // Saved prices are reviewed on the refreshed list.
      Navigator.of(c).pop();
      return true;
    }
    if (t == null || !const [13, 30, 58].contains(screen)) return null;
    screen == 13 ? await _openFrom(c, action.id) : await _change(c, screen, action);
    return true;
  }

  Future<void> _openFrom(BuildContext c, String id) async {
    final index = _rows[id];
    if (index != null && _begin(index)) {
      shell.go(c, 30);
    } else if (id == 'control-13-fig-19:2278') {
      await _editWaitingPrice(c);
    } else if (index == null && id != 'control-13-fig-32:2830') {
      shell.notice(c, 'افتح الفئة لتعديل معامل الذروة');
    } else if (index == null && [0, 1, 2].any(_begin)) {
      shell.go(c, 58);
    } else {
      shell.notice(c, 'بيانات التسعير غير متاحة');
    }
  }

  Future<DateTime?> _chooseStart(BuildContext c) {
    final now = appClock.now(), earliest = editor.item!.effectiveFrom;
    return chooseFrom(c, 'بداية السريان', [
      for (final (days, label) in const [
        (1, 'غدًا'),
        (2, 'بعد يومين'),
        (3, 'بعد 3 أيام'),
        (7, 'بعد أسبوع'),
        (14, 'بعد أسبوعين'),
        (30, 'بعد 30 يومًا'),
      ])
        if (!pricingStart(now, days).isBefore(earliest))
          (pricingStart(now, days), '$label • ${pricingDay(pricingStart(now, days))}'),
    ]);
  }

  /// Screens 30 and 58: propose a change, or decide on a colleague's proposal.
  Future<void> _change(BuildContext c, int screen, ScreenAction action) async {
    final edit = editor, rule = edit.item;
    if (edit.busy) return;
    if (rule == null) return shell.notice(c, 'ارجع إلى قواعد التسعير وحدّثها');
    if (action.id == 'control-58-category') {
      final index = await chooseFrom(c, 'الفئة', [
        for (var i = 0; i < 3; i++)
          if (pricing.latestAt(i) != null) (i, categories.nameAt(i)),
      ]);
      if (index == null || !shell.here(c)) return;
      _begin(index);
      return shell.redraw();
    }
    if (action.id == 'control-58-start') {
      if (edit.mode != ProposalMode.edit) return;
      final start = await _chooseStart(c);
      if (start == null || !identical(edit.item, rule)) return;
      _start = start;
      return shell.redraw();
    }
    switch (edit.mode) {
      case ProposalMode.unavailable:
        shell.notice(c, 'ليست لديك صلاحية تعديل التسعير');
      case ProposalMode.waiting:
        shell.notice(c, 'أرسلتَ هذا التعديل، ويعتمده مدير آخر قبل ${pricingDay(rule.pendingChange!.expiresAt)}');
      case ProposalMode.review:
        await _decide(c, rule);
      case ProposalMode.edit:
        await _readFields(c, rule, commission: screen == 58);
    }
  }

  Future<void> _decide(BuildContext c, PricingRule rule) async {
    final edit = editor, change = rule.pendingChange!, current = pricingInput(rule);
    final answer = await confirmChange(
      c,
      'اعتماد تعديل ${categories.nameAt(_index)}',
      [
        if (change.requesterName case final name?) 'اقترحه: $name',
        ...pricingDifferences(current, change.input),
        'يسري من ${pricingDay(change.input.effectiveFrom)}',
      ],
      const [('approve', 'اعتماد التعديل'), ('counter', 'اقتراح قيم أخرى')],
    );
    if (answer == null || !shell.here(c) || !identical(edit.item, rule)) return;
    if (answer == 'counter') {
      edit.counter();
      _fill();
      shell.redraw();
      return;
    }
    final done = await edit.approve();
    if (!shell.here(c)) return;
    if (!done) {
      shell.notice(c, edit.error ?? 'تعذر اعتماد التعديل');
      return;
    }
    _back(c);
    shell.go(c, 49);
  }

  Future<void> _readFields(BuildContext c, PricingRule rule, {required bool commission}) async {
    final current = pricingInput(rule);
    final values = _numbers(current);
    for (final e in _fields.entries) {
      if ((e.key == 'control-commission-rate') != (commission)) continue;
      final value = scaledNumber(shell.field(e.key).text, e.value.$2);
      if (value == null || commission && value > 10000 || e.value.$3 == 4 && (value < 10000 || value > 100000)) {
        shell.notice(
          c,
          '${e.value.$1}: ${commission
              ? 'أدخل نسبة من 0 إلى 100'
              : e.value.$3 == 4
              ? 'أدخل رقمًا من 1 إلى 10'
              : 'أدخل رقمًا صحيحًا'}',
        );
        return;
      }
      values[e.value.$3] = value;
    }
    Money money(int units) => Money(minorUnits: units, currency: 'YER');
    PricingRuleInput next(DateTime start) => PricingRuleInput(
      baseFare: money(values[0]),
      perKm: money(values[1]),
      perMinute: money(values[2]),
      minimumFare: money(values[3]),
      waitingPerMinute: current.waitingPerMinute,
      peakMultiplierBasisPoints: values[4],
      commissionBasisPoints: values[5],
      effectiveFrom: start,
      enabled: current.enabled,
    );
    if (pricingDifferences(current, next(current.effectiveFrom)).isEmpty) {
      shell.notice(c, 'لم تتغير أي قيمة');
      return;
    }
    if (commission && _start == null) {
      shell.notice(c, 'اختر تاريخ التفعيل');
      return;
    }
    await _propose(c, rule, next, commission ? _start : null);
  }

  Future<void> _propose(
    BuildContext c,
    PricingRule rule,
    PricingRuleInput Function(DateTime) next,
    DateTime? chosen,
  ) async {
    final edit = editor, start = chosen ?? await _chooseStart(c);
    if (start == null || !shell.here(c) || !identical(edit.item, rule)) return;
    final input = next(start);
    final answer = await confirmChange(
      c,
      'مراجعة تعديل ${categories.nameAt(_index)}',
      [...pricingDifferences(pricingInput(rule), input), 'يسري من ${pricingDay(start)} بعد اعتماد مدير آخر'],
      const [('send', 'إرسال للاعتماد')],
    );
    if (answer == null || !shell.here(c) || !identical(edit.item, rule)) return;
    final done = await edit.propose(input);
    if (!shell.here(c)) return;
    shell.notice(c, done ? 'أُرسل التعديل، ولن يسري قبل أن يعتمده مدير آخر' : edit.error ?? 'تعذر إرسال التعديل');
    if (done) _back(c);
  }

  /// Original 30 has no waiting price field, so the row on 13 asks for it directly.
  Future<void> _editWaitingPrice(BuildContext c) async {
    final index = await chooseFrom(c, 'سعر الانتظار لفئة', [
      for (var i = 0; i < 3; i++)
        if (pricing.latestAt(i) case final rule?) (i, '${categories.nameAt(i)} • ${moneyText(rule.waitingPerMinute)} / دقيقة'),
    ]);
    if (index == null || !shell.here(c) || !_begin(index)) return;
    final edit = editor, rule = edit.item;
    // A waiting proposal is decided on the full pricing screen.
    if (rule == null || edit.mode != ProposalMode.edit) {
      shell.go(c, 30);
      return;
    }
    final text = await askForValue(c, 'سعر دقيقة الانتظار (ر.ي)', plainNumber(rule.waitingPerMinute.minorUnits, 2));
    if (text == null || !shell.here(c) || !identical(edit.item, rule)) return;
    final value = scaledNumber(text, 2), v = pricingInput(rule);
    if (value == null || value == v.waitingPerMinute.minorUnits) {
      shell.notice(c, value == null ? 'أدخل رقمًا صحيحًا' : 'لم تتغير أي قيمة');
      return;
    }
    await _propose(
      c,
      rule,
      (start) => PricingRuleInput(
        baseFare: v.baseFare,
        perKm: v.perKm,
        perMinute: v.perMinute,
        minimumFare: v.minimumFare,
        waitingPerMinute: Money(minorUnits: value, currency: 'YER'),
        peakMultiplierBasisPoints: v.peakMultiplierBasisPoints,
        commissionBasisPoints: v.commissionBasisPoints,
        effectiveFrom: start,
        enabled: v.enabled,
      ),
      null,
    );
  }

  void _back(BuildContext c) {
    Navigator.of(c).popUntil((r) => r.isFirst || r.settings.name == '/screen/13');
    unawaited(pricing.load());
  }
}
