import 'dart:async';
import 'package:flutter/material.dart';
import 'package:nuqla_core/nuqla_core.dart';
import '../../shared/change_confirmation.dart';
import '../../shared/choice_sheet.dart';
import '../../shared/money_text.dart';
import '../../shared/phone_number.dart';
import '../../shell/screen_feature.dart';
import '../../shell/screen_shell.dart';
import '../../shell/slot_text.dart';
import '../../wallets/wallet_read_controller.dart';
import '../account_privacy.dart';
import 'profile_screens.dart';

/// Leaving the service and changing the phone number on the original rider 13
/// and 52 and captain 20 and 45.
final class PrivacyScreens extends ScreenFeature {
  PrivacyScreens(this.shell, this.privacy, this.profiles, this.wallet);

  final ScreenShell shell;
  final AccountPrivacy privacy;
  final ProfileScreens profiles;
  final WalletReadController wallet;

  @override
  Widget? value(String key, Text original) {
    if (!key.startsWith('privacy-')) return null;
    final x = privacy;
    if (key == 'privacy-code' && x.codeSent) {
      return shell.input(
        key,
        original,
        digits: true,
        length: 6,
        keyboard: TextInputType.number,
        hint: 'أدخل الرمز المرسل',
        enabled: !x.busy,
      );
    }
    return slotText(original, switch (key) {
      'privacy-reason' => deletionReasons[x.reason] ?? 'اختياري',
      'privacy-wallet' => switch (wallet.wallet) {
        null => wallet.busy ? 'جارٍ التحميل' : 'غير متاح',
        final w when w.available.minorUnits + w.held.minorUnits == 0 => 'لا يوجد رصيد للتسوية',
        final w => 'رصيدك ${moneyText(w.available)} • أنفقه أو حوّله أولًا',
      },
      'privacy-code' => x.busy ? 'جارٍ الإرسال' : 'اضغط لإرسال الرمز إلى هاتفك',
      _ => '—',
    });
  }

  @override
  void enter(BuildContext context, int screen) {
    if (shell.role != 'rider' || screen != 52) return;
    shell.field('privacy-code').clear();
    privacy.begin();
  }

  @override
  List<ScreenAction> actions(ScreenSpec screen, List<ScreenAction> shown) => [...shown, ..._rows(screen.number)];

  List<ScreenAction> _rows(int screen) {
    ScreenAction at(String id, String label, double y, [double h = 75]) =>
        ScreenAction('privacy-$id', label, Rect.fromLTWH(20, y, 350, h), screen);
    return switch ((shell.role, screen)) {
      ('rider', 52) => [at('reason', 'سبب الحذف', 126), if (!privacy.codeSent) at('send', 'إرسال رمز التحقق', 308)],
      ('rider', 13) when profiles.loaded => [at('phone', 'تغيير رقم الهاتف', 216)],
      ('captain', 45) when profiles.loaded => [at('phone', 'تغيير رقم الهاتف', 217)],
      ('captain', 20) => [at('data', 'الخصوصية وإدارة البيانات', 267, 65)],
      _ => const [],
    };
  }

  @override
  Future<bool?> activate(BuildContext c, int screen, ScreenAction action) async {
    final x = privacy;
    if (shell.role == 'rider' && action.target == 52 && (screen == 10 || screen == 13)) return false;
    if (shell.role == 'rider' && screen == 52 && action.target != null) {
      if (await shell.occupied(c, x, () => x.busy)) return true;
      if (action.id == 'privacy-reason') {
        final value = await chooseFrom(c, 'سبب الحذف', [
          ('', 'أفضّل عدم الذكر'),
          for (final e in deletionReasons.entries) (e.key, e.value),
        ]);
        if (value != null) x.chooseReason(value.isEmpty ? null : value);
        return true;
      }
      if (!x.codeSent) {
        shell.field('privacy-code').clear();
        final sent = await x.sendDeletionCode();
        if (shell.here(c)) shell.notice(c, sent ? 'أرسلنا رمز التحقق إلى هاتفك' : x.error ?? 'تعذر إرسال الرمز');
        return true;
      }
      final code = shell.text('privacy-code');
      if (code.length != 6) {
        shell.notice(c, 'أدخل الرمز المكون من 6 أرقام');
        return true;
      }
      final answer = await confirmChange(
        c,
        'حذف الحساب',
        const [
          'سيُسجَّل خروجك الآن من كل الأجهزة.',
          'تُحذف بياناتك نهائيًا بعد 30 يومًا. إذا سجّلت الدخول قبل ذلك يُلغى الطلب.',
          'إذا أُعيد إليك مال بعد الطلب، تبقى بياناتك حتى تسجّل الدخول وتستلمه.',
          'تبقى سجلات الرحلات والإيصالات دون اسمك أو رقمك.',
        ],
        const [('delete', 'حذف الحساب')],
      );
      if (answer == null || !shell.here(c)) return true;
      if (!await x.delete(code)) {
        if (shell.here(c)) shell.notice(c, x.error ?? 'تعذر حذف الحساب');
        return true;
      }
      shell.field('privacy-code').clear();
      if (c.mounted)
        await confirmChange(
          c,
          'استلمنا طلب الحذف',
          const ['ستُحذف بياناتك بعد 30 يومًا. سجّل الدخول قبلها إن أردت الاحتفاظ بحسابك.'],
          const [],
          cancel: 'حسنًا',
        );
      await shell.auth.logout();
      return true;
    }
    if (action.id == 'privacy-phone') {
      await _changePhone(c, x);
      return true;
    }
    if (action.id == 'privacy-data') {
      await _leaveAsCaptain(c, x);
      return true;
    }
    return null;
  }

  /// The captain design has no deletion form, so the same steps are asked one after another.
  Future<void> _leaveAsCaptain(BuildContext c, AccountPrivacy x) async {
    if (x.busy) return;
    final wanted = await confirmChange(
      c,
      'الخصوصية وإدارة البيانات',
      const [
        'يمكنك حذف حسابك بعد تسوية كل عمولاتك.',
        'يُسجَّل خروجك فورًا، وتُحذف بياناتك بعد 30 يومًا: الاسم والرقم والهوية وصور الوثائق ولوحة المركبة. إذا سجّلت الدخول قبل ذلك يُلغى الطلب.',
        'إذا وصلك مال بعد الطلب، تبقى بياناتك حتى تسجّل الدخول وتسحبه.',
        'تبقى سجلات الرحلات والتسويات، ويبقى اسمك ومركبتك في رحلات الركاب الذين أوصلتهم.',
      ],
      const [('request', 'حذف الحساب')],
    );
    if (wanted == null || !shell.here(c)) return;
    x.begin();
    final reason = await chooseFrom(c, 'سبب الحذف', [
      ('', 'أفضّل عدم الذكر'),
      for (final e in deletionReasons.entries) (e.key, e.value),
    ]);
    if (reason == null || !shell.here(c)) return;
    x.chooseReason(reason.isEmpty ? null : reason);
    if (!await x.sendDeletionCode()) {
      if (shell.here(c)) shell.notice(c, x.error ?? 'تعذر إرسال الرمز');
      return;
    }
    String? wrong;
    while (shell.here(c)) {
      final code = (await askForValue(c, 'الرمز المرسل إلى هاتفك لحذف الحساب', '', code: true, error: wrong))?.trim();
      if (code == null || !shell.here(c)) return;
      if (!RegExp(r'^[0-9]{6}$').hasMatch(code)) {
        wrong = 'أدخل الرمز المكون من 6 أرقام';
        continue;
      }
      if (!await x.delete(code)) {
        wrong = x.error ?? 'تعذر حذف الحساب';
        if (x.codeSent) continue;
        if (shell.here(c)) shell.notice(c, wrong);
        return;
      }
      if (c.mounted)
        await confirmChange(
          c,
          'استلمنا طلب الحذف',
          const ['ستُحذف بياناتك بعد 30 يومًا. سجّل الدخول قبلها إن أردت الاحتفاظ بحسابك.'],
          const [],
          cancel: 'حسنًا',
        );
      await shell.auth.logout();
      return;
    }
  }

  Future<void> _changePhone(BuildContext c, AccountPrivacy x) async {
    final typed = await askForText(c, 'رقم الهاتف الجديد', '+967 7XX XXX XXX', action: 'إرسال الرمز', length: 16, phone: true);
    if (typed == null || !shell.here(c)) return;
    final phone = yemenPhone(typed);
    if (phone == null) {
      shell.notice(c, 'أدخل رقمًا يمنيًا صحيحًا');
      return;
    }
    if (!await x.sendPhoneCode(phone)) {
      if (shell.here(c)) shell.notice(c, x.error ?? 'تعذر إرسال الرمز');
      return;
    }
    String? wrong;
    while (shell.here(c) && x.phoneCodeUsable) {
      final code = await askForValue(c, 'الرمز المرسل إلى \u2066$phone\u2069', '', code: true, error: wrong);
      if (code == null || !shell.here(c)) return;
      final version = profiles.profile.profile?.version;
      if (version == null) return;
      final changed = await x.confirmPhone(code.trim(), version);
      if (changed != null) profiles.profile.replace(changed);
      if (!shell.here(c)) return;
      if (changed != null) return shell.notice(c, 'تم تغيير رقمك. استخدمه في الدخول القادم');
      // Shown inside the next question, which would hide a message below it.
      wrong = x.error ?? 'تعذر تغيير الرقم';
    }
    if (wrong != null && shell.here(c)) {
      shell.notice(c, wrong);
    }
  }
}
