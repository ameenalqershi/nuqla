import 'package:flutter/material.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_core/nuqla_core.dart';
import '../../shared/choice_sheet.dart';
import '../../shared/money_text.dart';
import '../../shell/fitted_text.dart';
import '../../shell/screen_feature.dart';
import '../../shell/screen_shell.dart';
import '../../trips/viewed_trip.dart';
import '../money_desk.dart';
import '../payment_text.dart';

/// The automatic tip on the original rider 25, and one tip for a finished trip on 56.
final class TipScreens extends ScreenFeature {
  TipScreens(this.shell, this.desk, this.trip);

  final ScreenShell shell;
  final RiderMoney desk;
  final ViewedTrip trip;

  /// The share chosen on screen 25 and not saved yet.
  int? _tip;

  static const _tips = [
    'rider-25-local-2-None-20-115',
    'rider-25-local-3-None-20-191',
    'rider-25-local-4-None-20-267',
    'rider-25-local-5-None-20-343',
    'rider-25-local-6-None-20-419',
  ];

  @override
  void enter(BuildContext c, int screen) {
    if (screen != 25) return;
    _tip = null;
    _load(c);
  }

  Future<void> _load(BuildContext c) async {
    if (!await desk.loadPreferences() && c.mounted && shell.here(c) && desk.error != null) shell.notice(c, desk.error!);
  }

  @override
  Widget? value(String key, Text original) =>
      key.startsWith('epay-tip-note-') ? fittedText(original, _note(int.parse(key.split('-').last))) : null;

  String _note(int slot) {
    final share = tipShares[slot],
        now = _tip ?? desk.preferences?.autoTipBasisPoints ?? (desk.preferences == null ? -1 : 0);
    return share == now
        ? 'محددة'
        : share == 0
        ? 'لا يُخصم شيء'
        : 'من قيمة الرحلة';
  }

  @override
  List<ScreenAction> actions(ScreenSpec screen, List<ScreenAction> original) => [
    ...original,
    if (screen.number == 56 && trip.tippable() != null)
      const ScreenAction('epay-tip', 'إضافة إكرامية', Rect.fromLTWH(20, 272, 350, 68), 56),
  ];

  @override
  Set<int>? get pressScreens => const {7, 25, 56};

  @override
  Future<bool?> activate(BuildContext c, int screen, ScreenAction a) async {
    if (screen == 7) return a.target == 25 ? false : null;
    if (screen == 56) return a.id == 'epay-tip' ? _tipNow(c) : null;
    if (a.target == null && !_tips.contains(a.id)) return desk.busy;
    if (await shell.occupied(c, desk, () => desk.busy)) return true;
    return _choose(c, a.id);
  }

  Future<bool> _choose(BuildContext c, String button) async {
    void say(String text) => shell.notice(c, text);
    bool gone() => !c.mounted || !shell.here(c);
    Future<bool> failed(String text) async {
      if (!gone()) say(desk.error ?? text);
      return true;
    }

    final row = _tips.indexOf(button);
    if (row >= 0) {
      if (desk.preferences == null) return failed('تعذر تحميل الإكرامية المحفوظة');
      _tip = tipShares[row];
      desk.tell();
      return false;
    }
    final saved = desk.preferences?.autoTipBasisPoints ?? 0, share = _tip ?? saved;
    if (desk.preferences == null) return failed('تعذر تحميل الإكرامية المحفوظة');
    if (share == saved) {
      say('لم تتغير أي قيمة');
      return true;
    }
    if (!await desk.saveTip(share)) return failed('تعذر حفظ الإكرامية');
    if (gone()) return true;
    say(share == 0 ? 'أُوقفت الإكرامية التلقائية' : 'تُضاف الإكرامية عند دفع الرحلة إلكترونيًا');
    Navigator.of(c).pop();
    return true;
  }

  Future<bool> _tipNow(BuildContext c) async {
    final finished = trip.tippable();
    if (finished == null || desk.busy) return true;
    final share = await chooseFrom(c, 'إكرامية للكابتن من محفظتك', [
      for (final s in tipShares.skip(1))
        if (_share(finished.due, s) case final m when m.minorUnits > 0) (m, '${s ~/ 100}% • ${moneyText(m)}'),
    ]);
    if (share == null || !c.mounted || !shell.here(c)) return true;
    if (!await desk.tip(finished.id, share)) {
      if (c.mounted && shell.here(c)) shell.notice(c, desk.error ?? 'تعذر إرسال الإكرامية');
      return true;
    }
    await trip.settled();
    if (c.mounted && shell.here(c)) shell.notice(c, 'وصلت إكراميتك إلى الكابتن. شكرًا لك');
    return true;
  }

  static Money _share(Money fare, int basisPoints) =>
      Money(minorUnits: fare.minorUnits * basisPoints ~/ 10000 ~/ 100 * 100, currency: 'YER');
}
