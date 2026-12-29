import 'package:nuqla_app/src/shared/app_clock.dart';
import 'package:flutter/material.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_core/nuqla_core.dart';
import '../../shared/change_confirmation.dart';
import '../../shared/choice_sheet.dart';
import '../../shell/fitted_text.dart';
import '../../shell/screen_feature.dart';
import '../../shell/screen_shell.dart';
import '../promotion_desk.dart';
import '../promotion_text.dart';
import 'promotion_editor_screens.dart';

/// The offers staff manage, on the original control 18.
final class ControlPromotionScreens extends ScreenFeature {
  ControlPromotionScreens(this.shell, this.desk, this.editor);

  final ScreenShell shell;
  final PromotionDesk desk;
  final PromotionEditorScreens editor;
  static const _rows = {'control-18-fig-19:2310': 0, 'control-18-fig-19:2312': 1, 'control-18-fig-19:2314': 2};
  int _offset = 0;
  Promotion? _row(int index) => _offset + index < desk.offers.length ? desk.offers[_offset + index] : null;
  String get _waiting => desk.busy ? 'جارٍ التحميل' : 'غير متاح';

  @override
  Future<void>? refresh(BuildContext context, int screen) => screen == 18 ? desk.loadOffers() : null;

  @override
  void enter(BuildContext c, int screen) {
    if (screen != 18) return;
    _offset = 0;
    _load(c);
  }

  Future<void> _load(BuildContext c) async {
    if (!await desk.loadOffers() && c.mounted && shell.here(c) && desk.error != null) shell.notice(c, desk.error!);
  }

  @override
  Widget? value(String key, Text original) => key.startsWith('promo-row-')
      ? fittedLine(
          original,
          _text(key),
          alignment: original.textAlign == TextAlign.center ? null : Alignment.centerRight,
        )
      : null;

  String _text(String key) {
    final p = _row(int.parse(key.split('-').last)), first = key.endsWith('-0');
    if (p == null) {
      if (!first) return '';
      return key.startsWith('promo-row-code')
          ? desk.loaded
                ? 'لا توجد عروض بعد'
                : _waiting
          : desk.loaded
          ? 'أضف أول عرض من الأسفل'
          : '';
    }
    return key.startsWith('promo-row-code') ? p.code : '${promotionOffer(p)} • ${promotionState(p)}';
  }

  @override
  List<ScreenAction> actions(ScreenSpec screen, List<ScreenAction> original) => screen.number != 18
      ? original
      : [
          for (final a in original)
            if (_rows[a.id] case final index?) ...[
              if (_row(index) case final p?) ScreenAction(a.id, p.code, a.rect, a.target, visible: a.visible),
            ] else
              a,
        ];

  /// Three offers at a time.
  @override
  bool hasBelow(int screen) => screen == 18 && _offset + 3 < desk.offers.length;

  @override
  bool swipe(BuildContext c, int screen, double velocity) {
    if (screen != 18) return false;
    if (velocity.abs() < 100) return true;
    final to = _offset + (velocity < 0 ? 3 : -3);
    if (to >= 0 && to < desk.offers.length) {
      _offset = to;
      desk.notify();
    }
    return true;
  }

  @override
  Set<int>? get pressScreens => const {18, 26};

  @override
  Future<bool?> activate(BuildContext c, int screen, ScreenAction action) async {
    switch ((screen, action.target)) {
      case (26, 18):
        if (desk.canRead) return false;
        shell.notice(c, 'ليست لديك صلاحية عرض العروض');
        return true;
      case (18, 32):
        return _open(c, action);
      default:
        return null;
    }
  }

  Future<bool> _open(BuildContext c, ScreenAction action) async {
    if (await shell.occupied(c, desk, () => desk.busy)) return true;
    final index = _rows[action.id];
    if (index == null) {
      if (!desk.canCreate) {
        shell.notice(c, 'ليست لديك صلاحية إضافة عرض');
        return true;
      }
      editor.begin(null);
      return false;
    }
    final p = _row(index);
    if (p == null) return true;
    if (!desk.canUpdate) {
      shell.notice(c, 'ليست لديك صلاحية تعديل العروض');
      return true;
    }
    final ended = !p.validTo.isAfter(appClock.now().toUtc());
    final answer = await chooseFrom(c, '${p.code} • ${promotionOffer(p)}', [
      ('edit', ended ? 'تعديل العرض وتمديده' : 'تعديل العرض'),
      if (!ended) ('toggle', p.enabled ? 'إيقاف العرض' : 'تفعيل العرض'),
    ]);
    if (answer == null || !c.mounted || !shell.here(c)) return true;
    if (answer == 'edit') {
      editor.begin(p);
      return false;
    }
    final sure = await confirmChange(
      c,
      p.enabled ? 'إيقاف ${p.code}' : 'تفعيل ${p.code}',
      [
        p.enabled
            ? 'لن يقبل الرمز في أي حجز جديد. الرحلات المحجوزة به تحتفظ بخصمها.'
            : 'سيظهر العرض للركاب ويُقبل في الحجوزات الجديدة.',
      ],
      [('toggle', p.enabled ? 'إيقاف' : 'تفعيل')],
    );
    if (sure == null || !c.mounted || !shell.here(c)) return true;
    final input = _input(p, enabled: !p.enabled);
    if (input == null) {
      shell.notice(c, 'لا توجد مدينة يمكنك نشر العروض فيها');
      return true;
    }
    final done = await desk.save(input, editing: p);
    if (c.mounted && shell.here(c))
      shell.notice(
        c,
        done
            ? p.enabled
                  ? 'أُوقف العرض'
                  : 'فُعّل العرض'
            : desk.error ?? 'تعذر حفظ العرض',
      );
    return true;
  }

  /// Null when the offer's city is unknown.
  PromotionInput? _input(Promotion p, {required bool enabled}) => switch (p.cityId ?? desk.newOfferCity) {
    null => null,
    final city => PromotionInput(
      code: p.code,
      title: p.title,
      discountKind: p.discountKind,
      eligibility: p.eligibility,
      discountBasisPoints: p.discountBasisPoints,
      discountAmount: p.discountAmount,
      maximumDiscount: p.maximumDiscount,
      validFrom: p.validFrom,
      validTo: p.validTo,
      enabled: enabled,
      // Switching an offer on or off keeps it in its city.
      cityId: city,
    ),
  };
}
