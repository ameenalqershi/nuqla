import 'package:flutter/material.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_core/nuqla_core.dart';
import '../../shared/change_confirmation.dart';
import '../money_desk.dart';
import '../../shared/money_text.dart';
import '../../shared/choice_sheet.dart';
import '../../shell/fitted_text.dart';
import '../../shell/screen_feature.dart';
import '../../shell/screen_shell.dart';
import '../payment_text.dart';
import '../../shared/phone_number.dart';

/// Withdrawals on the original captain 26, 39, 40, 41 and 51.
final class CaptainPaymentScreens extends ScreenFeature {
  CaptainPaymentScreens(this.shell, this.desk);

  final ScreenShell shell;
  final CaptainMoney desk;
  int _offset = 0;
  static const _rows = ['captain-51-fig-32:2768', 'captain-51-fig-32:2770', 'captain-51-fig-32:2772'];
  Withdrawal? _row(int i) => _offset + i < desk.rows.length ? desk.rows[_offset + i] : null;

  @override
  Future<void>? refresh(BuildContext context, int screen) {
    if (screen == 26) return desk.load();
    if (screen == 51) return _offset == 0 && desk.rows.length <= 12 ? desk.list() : null;
    final open = desk.selected;
    return screen == 39 && open != null ? _decided(context, open) : null;
  }

  /// The request in front may have been answered: its original page replaces the waiting one.
  Future<void> _decided(BuildContext c, Withdrawal open) async {
    if (!await desk.open(open) || !c.mounted || !shell.here(c)) return;
    if (_page(desk.selected!) case final page when page != 39) shell.go(c, page, replace: true);
  }

  static int _page(Withdrawal w) => switch (w.status) {
    'succeeded' => 40,
    'rejected' || 'failed' => 41,
    _ => 39,
  };

  @override
  void enter(BuildContext c, int screen) {
    Future<void> show(Future<bool> work) async {
      if (!await work && c.mounted && shell.here(c) && desk.error != null) shell.notice(c, desk.error!);
    }

    if (screen == 26) {
      shell.field('epay-out-amount').clear();
      shell.field('epay-out-phone').clear();
      show(desk.load());
    }
    if (screen == 51) {
      _offset = 0;
      show(desk.list());
    }
  }

  @override
  Widget? value(String key, Text original) => !(key.startsWith('epay-'))
      ? null
      : switch (key) {
          'epay-out-amount' => shell.input(
            key,
            original,
            length: 9,
            keyboard: TextInputType.number,
            enabled: !desk.busy,
            next: desk.account == null ? 'epay-out-phone' : null,
            hint: desk.balance == null ? 'بالريال' : 'حتى ${moneyText(desk.balance!)}',
          ),
          'epay-out-phone' when desk.account == null => shell.input(
            key,
            original,
            length: 16,
            keyboard: TextInputType.phone,
            hint: '+9677XXXXXXXX',
            enabled: !desk.busy,
          ),
          _ => fittedText(original, text(key)),
        };

  String text(String key) {
    final w = desk.selected, slot = int.tryParse(key.split('-').last);
    if (key.startsWith('epay-out-title-') || key.startsWith('epay-out-state-')) {
      final row = _row(slot!), title = key.startsWith('epay-out-title-');
      if (row == null)
        return slot > 0
            ? ''
            : title
            ? desk.busy
                  ? 'جارٍ التحميل'
                  : desk.loaded
                  ? 'لا توجد طلبات سحب'
                  : 'الطلبات غير متاحة'
            : '';
      return title
          ? '\u2066#${row.referenceNumber}\u2069'
          : '${withdrawalState(row.status)} • ${moneyText(row.amount)}';
    }
    return switch (key) {
      'epay-out-wallet' => desk.account?.label ?? desk.provider?.name ?? (desk.busy ? 'جارٍ التحميل' : 'غير متاح'),
      'epay-out-phone' => desk.account?.maskedAccount ?? '—',
      'epay-out-sum' => w == null ? '—' : '${moneyText(w.amount)} • ${withdrawalState(w.status)}',
      'epay-out-reason' => withdrawalReason(w?.reasonCode),
      _ => '—',
    };
  }

  @override
  List<ScreenAction> actions(ScreenSpec screen, List<ScreenAction> original) => switch (screen.number) {
    26 => [...original, const ScreenAction('epay-out-wallet', 'المحفظة', Rect.fromLTWH(20, 216, 350, 75), 26)],
    51 => [
      for (final a in original)
        if (_rows.indexOf(a.id) case final i)
          if (i < 0)
            a
          else if (_row(i) case final row?)
            ScreenAction(
              a.id,
              '${row.referenceNumber} • ${withdrawalState(row.status)}',
              a.rect,
              a.target,
              visible: a.visible,
            ),
    ],
    _ => original,
  };

  /// Three requests at a time, newest first.
  @override
  bool hasBelow(int screen) => screen == 51 && (_offset + 3 < desk.rows.length || desk.next != null);

  @override
  bool swipe(BuildContext c, int screen, double velocity) {
    if (screen != 51) return false;
    if (velocity.abs() < 100 || desk.busy) return true;
    final to = _offset + (velocity < 0 ? 3 : -3);
    if (to >= 0 && to < desk.rows.length) {
      _offset = to;
      desk.tell();
    } else if (velocity < 0 && desk.next != null) {
      desk.list(more: true).then((ok) {
        if (ok && to < desk.rows.length) {
          _offset = to;
          desk.tell();
        }
      });
    }
    return true;
  }

  @override
  Set<int>? get pressScreens => const {9, 26, 39, 40, 41, 51};

  @override
  Future<bool?> activate(BuildContext c, int screen, ScreenAction a) async {
    final t = a.target;
    if (screen == 9 && (t == 26 || t == 51)) return false;
    if (!const [26, 39, 40, 41, 51].contains(screen)) return null;
    if (t == null) return desk.busy && screen == 26;
    if (t == 9) {
      Navigator.of(c).popUntil((r) => r.isFirst || r.settings.name == '/screen/9');
      return true;
    }
    if (screen == 41 && t == 17) return null;
    if (await shell.occupied(c, desk, () => desk.busy)) return true;
    if (screen == 51 && _rows.contains(a.id)) {
      final row = _row(_rows.indexOf(a.id));
      if (row == null) return true;
      final done = await desk.open(row);
      if (!c.mounted || !shell.here(c)) return true;
      if (!done) {
        shell.notice(c, desk.error ?? 'تعذر فتح الطلب');
        return true;
      }
      shell.go(c, _page(desk.selected!));
      return true;
    }
    if (screen != 26) return false;
    if (a.id == 'epay-out-wallet') {
      final to = await chooseFrom<Object>(c, 'حوّل إلى', [
        for (final s in desk.accounts) (s, '${s.label} • \u2066${s.maskedAccount}\u2069'),
        for (final p in desk.providers) (p, desk.accounts.isEmpty ? p.name : 'رقم جديد • ${p.name}'),
        if (desk.account != null) ('edit', 'تعديل رقم ${desk.account!.label}'),
      ]);
      if (to == 'edit' && c.mounted) {
        final typed = await askForValue(c, 'رقم المحفظة الجديد', '', length: 13),
            phone = typed == null ? null : yemenPhone(typed);
        if (typed == null || !c.mounted || !shell.here(c)) return true;
        if (phone == null) {
          shell.notice(c, 'اكتب رقم محفظة صحيحًا');
          return true;
        }
        final done = await desk.rename(desk.account!, phone);
        if (c.mounted && shell.here(c)) shell.notice(c, done ? 'عُدّل رقم المحفظة' : desk.error ?? 'تعذر تعديل الرقم');
      }
      if (to is PayoutMethod) desk.choose(saved: to);
      if (to is RiderPaymentProvider) desk.choose(other: to);
      return true;
    }
    final amount = readRials(shell.field('epay-out-amount').text),
        phone = desk.account == null ? yemenPhone(shell.field('epay-out-phone').text) : null;
    if (amount == null) {
      shell.notice(c, rialsProblem(shell.field('epay-out-amount').text));
      return true;
    }
    if (desk.balance != null && amount.minorUnits > desk.balance!.minorUnits) {
      shell.notice(c, 'المتاح للسحب ${moneyText(desk.balance!)}');
      return true;
    }
    if (desk.account == null && phone == null) {
      shell.notice(c, 'اكتب رقم محفظتك الإلكترونية');
      return true;
    }
    final answer = await confirmChange(
      c,
      'طلب سحب',
      [
        'المبلغ ${moneyText(amount)}',
        'إلى ${text('epay-out-wallet')} • \u2066${desk.account?.maskedAccount ?? phone}\u2069',
        'يُحجز المبلغ حتى يُراجع فائد الطلب',
      ],
      const [('send', 'إرسال الطلب')],
    );
    if (answer == null || !c.mounted) return true;
    final done = await desk.request(amount, phone);
    if (!c.mounted || !shell.here(c)) return true;
    if (!done) {
      shell.notice(c, desk.error ?? 'تعذر إرسال الطلب');
      return true;
    }
    Navigator.of(c).pushReplacementNamed('/screen/39');
    return true;
  }
}
