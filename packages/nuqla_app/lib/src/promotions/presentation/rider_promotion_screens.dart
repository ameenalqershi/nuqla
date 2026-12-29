import 'package:flutter/material.dart';
import 'package:nuqla_core/nuqla_core.dart';
import '../../shared/copy_text.dart';
import '../../shared/choice_sheet.dart';
import '../../shell/fitted_text.dart';
import '../../shell/screen_feature.dart';
import '../../shell/screen_shell.dart';
import '../promotion_desk.dart';
import '../promotion_text.dart';

/// Offers, coupons and the invitation of a rider, on the original 19, 27, 28 and 40.
final class RiderPromotionScreens extends ScreenFeature {
  RiderPromotionScreens(this.shell, this.desk, {this.openLink});

  final ScreenShell shell;
  final PromotionDesk desk;
  final Future<bool> Function(Uri link)? openLink;
  String get _waiting => desk.busy ? 'جارٍ التحميل' : 'غير متاح';

  @override
  Future<void>? refresh(BuildContext context, int screen) => switch (screen) {
    27 || 40 => desk.loadOffers(),
    28 => desk.loadInvitation(),
    _ => null,
  };

  @override
  void enter(BuildContext c, int screen) {
    switch (screen) {
      case 27 || 40:
        _show(c, desk.loadOffers());
      case 28:
        _show(c, desk.loadInvitation());
      case 19:
        shell.field('promo-code').text = desk.code ?? '';
    }
  }

  Future<void> _show(BuildContext c, Future<bool> work) async {
    if (!await work && c.mounted && shell.here(c) && desk.error != null) shell.notice(c, desk.error!);
  }

  @override
  Widget? value(String key, Text original) => !key.startsWith('promo-')
      ? null
      : key == 'promo-code'
      ? shell.input(
          key,
          original,
          length: 24,
          keyboard: TextInputType.visiblePassword,
          hint: 'اكتب الرمز',
          enabled: !desk.busy,
        )
      : fittedLine(
          original,
          _text(key),
          alignment: original.textAlign == TextAlign.center ? null : Alignment.centerRight,
        );

  String _text(String key) => switch (key) {
    'promo-offers' =>
      !desk.loaded
          ? _waiting
          : desk.offers.isEmpty
          ? 'لا توجد خصومات حاليًا'
          : 'الخصومات المتاحة: ${desk.offers.length}',
    'promo-entry' => desk.code == null ? 'استخدم رمزًا ترويجيًا' : 'مُطبّق على رحلتك القادمة: ⁦${desk.code}⁩',
    // An offer may be published while the empty page is open.
    'promo-empty-title' =>
      !desk.loaded
          ? _waiting
          : desk.offers.isEmpty
          ? 'لا توجد قسائم حالياً'
          : 'وصل عرض جديد',
    'promo-empty-body' =>
      desk.offers.isEmpty ? 'ستظهر العروض المتاحة هنا' : 'ارجع إلى العروض واختر خصمك',
    'promo-invite' => desk.invitation == null ? _waiting : 'رمز دعوتك ⁦${desk.invitation!.code}⁩',
    _ => '—',
  };

  /// The settings draw an invitation to enter a code, so it opens the entry.
  @override
  List<ScreenAction> actions(ScreenSpec screen, List<ScreenAction> shown) => screen.number != 10
      ? shown
      : [...shown, const ScreenAction('promo-settings-entry', 'أدخل كود خصم', Rect.fromLTWH(20, 112, 350, 90), 19)];

  @override
  Set<int>? get pressScreens => const {8, 10, 19, 27, 28, 31, 40, 58};

  @override
  Future<bool?> activate(BuildContext c, int screen, ScreenAction action) async {
    switch ((screen, action.target)) {
      case (8 || 31 || 58, 27) || (8 || 27, 28) || (10 || 27 || 40, 19):
        return false;
      case (27, 40):
        return _offers(c);
      case (19, 27):
        await _apply(c);
        return true;
      case (28, _) when action.notice != null:
        await _invite(c);
        return true;
      default:
        return null;
    }
  }

  Future<bool> _offers(BuildContext c) async {
    if (await shell.occupied(c, desk, () => desk.busy)) return true;
    if (!desk.loaded && !await desk.loadOffers()) {
      if (c.mounted && shell.here(c)) shell.notice(c, desk.error ?? 'العروض غير متاحة');
      return true;
    }
    if (!c.mounted || !shell.here(c)) return true;
    if (desk.offers.isEmpty) return false;
    final picked = await chooseFrom(c, 'القسائم المتاحة', [
      for (final p in desk.offers)
        (
          p,
          [
            p.code,
            promotionOffer(p),
            if (p.maximumDiscount != null) 'بحد أقصى ${promotionMoney(p.maximumDiscount!)}',
            'حتى ${promotionLastDay(p.validTo)}',
          ].join(' • '),
        ),
    ]);
    if (picked == null || !c.mounted || !shell.here(c)) return true;
    final done = await desk.apply(picked.code);
    if (c.mounted && shell.here(c)) shell.notice(c, done ? _applied : desk.error ?? 'تعذر التحقق من الرمز');
    return true;
  }

  static const _applied = 'طُبّق الرمز. سترى السعر بعد الخصم عند اختيار رحلتك.';

  Future<void> _apply(BuildContext c) async {
    if (desk.busy) return;
    final typed = shell.field('promo-code').text.trim().toUpperCase();
    if (typed.isEmpty) {
      if (desk.code == null) {
        shell.notice(c, 'اكتب رمز الخصم');
        return;
      }
      desk.forget();
    } else if (!await desk.apply(typed)) {
      if (c.mounted && shell.here(c)) shell.notice(c, desk.error ?? 'تعذر التحقق من الرمز');
      return;
    }
    if (!c.mounted || !shell.here(c)) return;
    final navigator = Navigator.of(c);
    var landed = false;
    navigator.popUntil((r) => (landed = r.settings.name == '/screen/27') || r.isFirst);
    if (!landed) navigator.pushNamed('/screen/27');
    shell.notice(navigator.context, desk.code == null ? 'أُزيل رمز الخصم' : _applied);
  }

  Future<void> _invite(BuildContext c) async {
    if (desk.busy) return;
    if (desk.invitation == null && !await desk.loadInvitation()) {
      if (c.mounted && shell.here(c)) shell.notice(c, desk.error ?? 'رابط الدعوة غير متاح');
      return;
    }
    if (!c.mounted || !shell.here(c)) return;
    final link = desk.invitation!.shareUrl;
    final way = await chooseFrom(c, 'مشاركة الدعوة', [
      if (openLink != null) ('whatsapp', 'واتساب'),
      ('copy', 'نسخ الرابط'),
    ]);
    if (way == null || !c.mounted || !shell.here(c)) return;
    if (way == 'whatsapp' &&
        await openLink!(Uri.parse('https://wa.me/?text=${Uri.encodeComponent('جرّب نقلة في رحلتك القادمة: $link')}')))
      return;
    final copied = await copyText(link);
    if (c.mounted && shell.here(c))
      shell.notice(c, !copied ? 'تعذر نسخ رابط الدعوة' : way == 'copy' ? 'نُسخ رابط الدعوة' : 'تعذر فتح واتساب، فنسخنا الرابط لتلصقه بنفسك');
  }
}
