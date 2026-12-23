import 'package:nuqla_app/src/shared/app_clock.dart';
import 'package:flutter/material.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_core/nuqla_core.dart';
import '../../shared/change_confirmation.dart';
import '../../shared/choice_sheet.dart';
import '../../shared/numbers.dart';
import '../../shared/yemen_time.dart';
import '../../shell/fitted_text.dart';
import '../../shell/screen_feature.dart';
import '../../shell/screen_shell.dart';
import '../promotion_desk.dart';
import '../promotion_text.dart';

/// The offer that staff write or change, on the original control 32.
final class PromotionEditorScreens extends ScreenFeature {
  PromotionEditorScreens(this.shell, this.desk);

  final ScreenShell shell;
  final PromotionDesk desk;

  /// Null while a new offer is written.
  Promotion? _editing;
  (String, String) _kind = promotionKinds.first.$1;
  DateTime? _end;
  bool get _percentage => _kind.$1 == 'percentage';

  /// Puts [p], or an empty offer, into the form before it opens.
  void begin(Promotion? p) {
    _editing = p;
    _kind = p == null ? promotionKinds.first.$1 : (p.discountKind, p.eligibility);
    _end = p?.validTo;
    shell.field('promo-code').text = p?.code ?? '';
    shell.field('promo-value').text = p == null
        ? ''
        : plainNumber(p.discountBasisPoints ?? p.discountAmount!.minorUnits, 2);
    shell.field('promo-max').text = p?.maximumDiscount == null ? '' : plainNumber(p!.maximumDiscount!.minorUnits, 2);
  }

  @override
  Widget? value(String key, Text original) {
    if (!_owned.contains(key)) return null;
    Widget number(String hint, {String? next}) => shell.input(
      key,
      original,
      length: 9,
      keyboard: const TextInputType.numberWithOptions(decimal: true),
      hint: hint,
      next: next,
      enabled: !desk.busy,
    );
    return switch (key) {
      'promo-code' => shell.input(
        key,
        original,
        length: 24,
        keyboard: TextInputType.visiblePassword,
        hint: 'اكتب الرمز',
        next: 'promo-value',
        enabled: !desk.busy,
      ),
      'promo-value' => number(
        _percentage ? 'نسبة الخصم من 100' : 'المبلغ بالريال',
        next: _percentage ? 'promo-max' : null,
      ),
      'promo-max' when _percentage => number('بالريال، أو اتركه دون حد'),
      _ => fittedLine(
        original,
        _text(key),
        alignment: original.textAlign == TextAlign.center ? null : Alignment.centerRight,
      ),
    };
  }

  static const _owned = {'promo-code', 'promo-value', 'promo-max', 'promo-kind', 'promo-end', 'promo-submit'};

  String _text(String key) => switch (key) {
    'promo-kind' => promotionKinds.firstWhere((k) => k.$1 == _kind).$2,
    'promo-max' => 'للنسبة المئوية فقط',
    'promo-end' => _end == null ? 'اختر آخر يوم للعرض' : promotionLastDay(_end!),
    'promo-submit' =>
      desk.busy
          ? 'جارٍ الحفظ'
          : _editing == null
          ? 'نشر العرض'
          : 'حفظ العرض',
    _ => '—',
  };

  @override
  List<ScreenAction> actions(ScreenSpec screen, List<ScreenAction> original) => screen.number != 32
      ? original
      : [
          ...original,
          const ScreenAction('promo-kind', 'نوع الخصم', Rect.fromLTWH(20, 216, 350, 75), 32),
          const ScreenAction('promo-end', 'انتهاء العرض', Rect.fromLTWH(20, 489, 350, 75), 32),
        ];

  @override
  Set<int>? get pressScreens => const {32};

  @override
  Future<bool?> activate(BuildContext c, int screen, ScreenAction action) async {
    if (action.target == null) return null;
    if (await shell.occupied(c, desk, () => desk.busy)) return true;
    await switch (action.id) {
      'promo-kind' => _chooseKind(c),
      'promo-end' => _chooseEnd(c),
      _ => _send(c),
    };
    return true;
  }

  Future<void> _chooseKind(BuildContext c) async {
    final kind = await chooseFrom(c, 'نوع الخصم', promotionKinds);
    if (kind != null && kind != _kind) {
      _kind = kind;
      desk.notify();
    }
  }

  Future<void> _chooseEnd(BuildContext c) async {
    final now = yemenTime(appClock.now()), today = DateTime(now.year, now.month, now.day);
    final set = _end == null ? null : yemenTime(_end!.subtract(const Duration(microseconds: 1)));
    final shown = set == null ? today : DateTime(set.year, set.month, set.day);
    final day = await showDatePicker(
      context: c,
      firstDate: today,
      lastDate: DateTime(today.year + 2, today.month, today.day),
      initialDate: shown.isBefore(today) ? today : shown,
      helpText: 'آخر يوم للعرض',
    );
    // The offer works until that day ends in Yemen.
    if (day != null) {
      _end = DateTime.utc(day.year, day.month, day.day + 1).subtract(const Duration(hours: 3));
      desk.notify();
    }
  }

  Future<void> _send(BuildContext c) async {
    final code = shell.field('promo-code').text.trim().toUpperCase(),
        amount = scaledNumber(shell.field('promo-value').text, 2);
    final limitText = shell.field('promo-max').text.trim(), limit = scaledNumber(limitText, 2);
    final wrong = !RegExp(r'^[A-Z0-9]{3,24}$').hasMatch(code)
        ? 'اكتب رمزًا من 3 إلى 24 حرفًا إنجليزيًا أو رقمًا'
        : desk.offers.any((o) => o.id != _editing?.id && o.code.toUpperCase() == code)
        ? 'رمز العرض مستخدم بالفعل. اختر رمزًا آخر'
        : amount == null || amount < 1 || _percentage && amount > 10000
        ? _percentage
              ? 'اكتب نسبة خصم بين 0.01 و100'
              : 'اكتب مبلغ الخصم بالريال'
        : _percentage && limitText.isNotEmpty && (limit == null || limit < 1)
        ? 'اكتب الحد الأقصى بالريال أو اتركه فارغًا'
        : _end == null || !_end!.isAfter(appClock.now().toUtc())
        ? 'اختر آخر يوم للعرض'
        : null;
    if (wrong != null) {
      shell.notice(c, wrong);
      return;
    }
    final editing = _editing, basis = _percentage ? amount : null;
    // A changed offer stays in its city. A new one goes to the staff member's own city;
    // the owner, who may publish in several cities, chooses one.
    final places = desk.cities;
    if (editing?.cityId == null && places.isEmpty) {
      shell.notice(c, 'لا توجد مدينة يمكنك نشر العروض فيها');
      return;
    }
    final city = editing?.cityId ??
        (places.length == 1
            ? places.single
            : await chooseFrom(c, 'المدينة التي يسري فيها العرض', [for (final id in places) (id, desk.cityName(id))]));
    if (city == null || !c.mounted || !shell.here(c)) return;
    final fixed = _percentage ? null : Money(minorUnits: amount!, currency: 'YER');
    final most = _percentage && limitText.isNotEmpty ? Money(minorUnits: limit!, currency: 'YER') : null;
    final title = promotionDiscount(basis, fixed, _kind.$2);
    final input = PromotionInput(
      code: code,
      title: title,
      discountKind: _kind.$1,
      eligibility: _kind.$2,
      discountBasisPoints: basis,
      discountAmount: fixed,
      maximumDiscount: most,
      validFrom: editing?.validFrom ?? appClock.now().toUtc(),
      validTo: _end!,
      enabled: editing?.enabled ?? true,
      cityId: city,
    );
    final sure = await confirmChange(
      c,
      editing == null ? 'نشر العرض $code' : 'حفظ العرض $code',
      [
        title,
        if (_percentage) most == null ? 'دون حد أقصى للخصم' : 'الحد الأقصى للخصم ${promotionMoney(most)}',
        'آخر يوم ${promotionLastDay(_end!)}',
        'يسري في ${desk.cityName(city)} فقط',
        'تتحمل نقلة الخصم، ويحصل الكابتن على صافي الأجرة كاملًا.',
      ],
      [('publish', editing == null ? 'نشر' : 'حفظ')],
    );
    if (sure == null || !c.mounted || !shell.here(c)) return;
    final done = await desk.save(input, editing: editing);
    if (!c.mounted || !shell.here(c)) return;
    if (!done) {
      shell.notice(c, desk.error ?? 'تعذر حفظ العرض');
      return;
    }
    final navigator = Navigator.of(c)..pop();
    shell.notice(navigator.context, editing == null ? 'نُشر العرض $code' : 'حُفظ العرض $code');
  }
}
