import 'dart:convert';
import 'package:flutter/material.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_core/nuqla_core.dart';
import '../../shared/change_confirmation.dart';
import '../operating_values.dart';
import '../../shared/money_text.dart';
import '../../shared/choice_sheet.dart';
import '../../shell/screen_feature.dart';
import '../../shell/screen_shell.dart';
import '../setting_text.dart';
import '../settings_desk.dart';
import '../../shared/phone_number.dart';

const _asked = {
  'collection.transfer': ['name', 'beneficiary', 'account'],
  'collection.wallet': ['name', 'beneficiary', 'account'],
  'collection.office': ['address', 'hours'],
};

/// Control 25 «إعدادات الحجز»: the dispatch rules, and the values of the service.
final class ServiceSettingsScreens extends ScreenFeature {
  ServiceSettingsScreens(this.shell, this.desk);

  final ScreenShell shell;
  final SettingsDesk desk;

  @override
  Set<int>? get pressScreens => const {25};

  @override
  Future<bool?> activate(BuildContext c, int screen, ScreenAction a) async {
    if (screen != 25 || a.target != 14 || !desk.canSee) return null;
    if (await shell.occupied(c, desk, () => desk.busy)) return true;
    bool gone() => !c.mounted || !shell.here(c);
    final done = await desk.load();
    if (gone()) return true;
    // Staff of one city still reach the dispatch rules.
    if (!done) {
      shell.notice(c, desk.error ?? 'الإعدادات غير متاحة');
      return false;
    }
    final waiting = {
      for (final s in desk.rows!)
        if (s.pendingValue != null) s.key,
    };
    final group = await chooseFrom(c, 'إعدادات الحجز', [
      ('rules', 'قواعد توزيع الطلبات'),
      for (final g in settingGroups.entries)
        if (desk.rows!.any((s) => g.value.$2.contains(s.key)))
          (g.key, '${g.value.$1}${g.value.$2.any(waiting.contains) ? ' • تغيير ينتظر الاعتماد' : ''}'),
    ]);
    if (group == null || gone()) return true;
    if (group == 'rules') return false;
    final (title, keys) = settingGroups[group]!;
    final choice = await chooseFrom<Setting>(c, title, [
      for (final key in keys)
        for (final s in desk.rows!)
          if (s.key == key)
            (
              s,
              '${settingNames[key]} • ${settingText(key, s.value)}${s.pendingValue == null ? '' : ' • تغيير ينتظر الاعتماد'}',
            ),
    ]);
    if (choice == null || gone()) return true;
    if (!desk.canEdit) {
      shell.denied(c, 'تعديل الإعدادات خارج صلاحياتك');
      return true;
    }
    if (choice.pendingValue != null) return _pending(c, choice);
    return _change(c, choice);
  }

  Future<bool> _pending(BuildContext c, Setting s) async {
    final answer = await confirmChange(
      c,
      settingNames[s.key]!,
      [
        'الآن: ${settingText(s.key, s.value)}',
        'المقترح: ${settingText(s.key, s.pendingValue!)}',
        s.pendingMine == true ? 'أنت من اقترح هذا التغيير. يعتمده موظف آخر.' : 'اقترحه: ${s.pendingByName ?? 'موظف'}',
      ],
      [('drop', 'إلغاء الاقتراح'), if (s.pendingMine != true) ('approve', 'اعتماد')],
      cancel: 'رجوع',
    );
    if (answer == null || !c.mounted || !shell.here(c)) return true;
    final approve = answer == 'approve';
    final saved = await desk.save(s, approve ? s.pendingValue! : s.value, approve: approve);
    if (c.mounted && shell.here(c))
      shell.notice(
        c,
        saved == null
            ? desk.error ?? 'تعذر حفظ التغيير'
            : approve
            ? 'اعتُمد التغيير'
            : 'أُلغي الاقتراح',
      );
    return true;
  }

  Future<bool> _change(BuildContext c, Setting s) async {
    bool gone() => !c.mounted || !shell.here(c);
    bool say(String text) {
      if (!gone()) shell.notice(c, text);
      return true;
    }

    final name = settingNames[s.key]!, now = s.value.split(':');
    var value = '';
    if (operatingNames.containsKey(s.key)) {
      final next = await askOperatingValue(c, s, (text) {
        say(text);
      }, gone);
      return next == null || gone() ? true : _send(c, s, next);
    }
    if (s.value.isNotEmpty && !s.key.startsWith('demand.')) {
      final what = await chooseFrom(c, name, [
        ('edit', 'تعديل'),
        (
          'off',
          s.key == 'captain.weekly_goal'
              ? 'إيقاف الهدف'
              : s.key == 'invitation.reward'
              ? 'إيقاف المكافأة'
              : 'إخفاء من التطبيقات',
        ),
      ]);
      if (what == null || gone()) return true;
      if (what == 'off') return _send(c, s, '');
    }
    Future<String?> ask(String title, String initial) async {
      final t = await askForValue(c, title, initial, length: 16);
      return t == null || gone() ? null : t.trim();
    }

    switch (s.key) {
      case 'support.phone':
        final typed = await ask('رقم الدعم', s.value);
        if (typed == null) return true;
        final phone = yemenPhone(typed) ?? (RegExp(r'^\+[0-9]{7,15}$').hasMatch(typed) ? typed : null);
        if (phone == null) return say('اكتب رقمًا صحيحًا');
        value = phone;
      case 'demand.levels':
        final low = await ask(
          'الطلب منخفض عندما تقل الطلبات لكل كابتن متاح عن',
          '${(int.tryParse(now[0]) ?? 5000) / 10000}',
        );
        if (low == null) return true;
        final high = await ask(
          'الطلب مرتفع عندما تصل الطلبات لكل كابتن متاح إلى',
          '${(now.length > 1 ? int.tryParse(now[1]) ?? 10000 : 10000) / 10000}',
        );
        if (high == null) return true;
        final (a, b) = (_basis(low), _basis(high));
        if (a == null || b == null || a < 100 || b <= a || b > 100000)
          return say('يجب أن يكون الحد المرتفع أكبر من المنخفض، وحتى 10');
        value = '$a:$b';
      case 'demand.trips_per_captain':
        final typed = await ask('كم رحلة ينجزها الكابتن في الساعة؟ (1 إلى 10)', s.value);
        if (typed == null) return true;
        final trips = _whole(typed);
        if (trips == null || trips < 1 || trips > 10) return say('اكتب عددًا من 1 إلى 10');
        value = '$trips';
      case 'captain.weekly_goal':
        final count = await ask('عدد الرحلات النقدية في الأسبوع', s.value.isEmpty ? '' : now[0]);
        if (count == null) return true;
        final reward = await ask('المكافأة بالريال', s.value.isEmpty ? '' : '${(int.tryParse(now.last) ?? 0) ~/ 100}');
        if (reward == null) return true;
        final (trips, money) = (_whole(count), readRials(reward));
        if (trips == null || trips < 1 || trips > 1000 || money == null || money.minorUnits > 100000000)
          return say('اكتب عدد رحلات حتى 1000 ومكافأة حتى 1000000 ريال');
        value = '$trips:${money.minorUnits}';
      case 'invitation.reward':
        final typed = await ask(
          'خصم الرحلة القادمة لمن دعا صديقًا، بالريال',
          s.value.isEmpty ? '' : '${(int.tryParse(s.value) ?? 0) ~/ 100}',
        );
        if (typed == null) return true;
        final gift = readRials(typed);
        if (gift == null || gift.minorUnits < 100 || gift.minorUnits > 100000000)
          return say('اكتب مبلغًا بالريال دون كسور');
        value = '${gift.minorUnits}';
      default:
        final old = s.value.isEmpty ? const <String, dynamic>{} : jsonDecode(s.value) as Map<String, dynamic>,
            next = <String, String>{};
        for (final field in _asked[s.key] ?? const <String>[]) {
          final typed = await askForText(
            c,
            '$name: ${settingDetails[field]}',
            '',
            action: 'متابعة',
            length: 120,
            initial: old[field] as String? ?? '',
          );
          if (typed == null || gone()) return true;
          if (typed.trim().isNotEmpty) {
            next[field] = typed.trim();
          } else if (field != 'hours') {
            return say('${settingDetails[field]} مطلوب');
          }
        }
        if (next.isEmpty) return true;
        value = jsonEncode(next);
    }
    if (gone()) return true;
    return _send(c, s, value);
  }

  Future<bool> _send(BuildContext c, Setting s, String value) async {
    if (s.pendingValue == null && (value == s.value || settingText(s.key, value) == settingText(s.key, s.value))) {
      shell.notice(c, 'القيمة الجديدة مطابقة للحالية، فلا شيء يُحفظ');
      return true;
    }
    final second =
        s.key.startsWith('collection.') ||
        s.key == 'captain.weekly_goal' ||
        s.key == 'invitation.reward' ||
        needsSecondPerson(s.key);
    final answer = await confirmChange(
      c,
      settingNames[s.key]!,
      [
        'الآن: ${settingText(s.key, s.value)}',
        'الجديد: ${settingText(s.key, value)}',
        if (s.key == 'invitation.reward' && value.isNotEmpty)
          'يحصل عليها من دعا بعد أول رحلة مكتملة لصديقه، من لحظة الاعتماد.',
        ?operatingNote(s.key),
        if (s.key == 'captain.weekly_goal') 'يبدأ من الأسبوع القادم بعد الاعتماد.',
        second ? 'يمس هذا مال الشركة أو مراقبته، فيلزم اعتماد موظف آخر.' : 'يطبق فورًا على كل المدن.',
      ],
      [('save', second ? 'إرسال للاعتماد' : 'حفظ')],
    );
    if (answer == null || !c.mounted || !shell.here(c)) return true;
    final saved = await desk.save(s, value);
    if (c.mounted && shell.here(c))
      shell.notice(
        c,
        saved == null
            ? desk.error ?? 'تعذر حفظ التغيير'
            : saved.pendingValue != null
            ? 'أُرسل للاعتماد. يعتمده موظف آخر'
            : 'حُفظ التغيير',
      );
    return true;
  }

  static String _latin(String typed) =>
      typed.replaceAllMapped(RegExp('[٠-٩]'), (m) => '${m[0]!.codeUnitAt(0) - 0x660}').replaceAll('٫', '.').trim();
  static int? _whole(String typed) => RegExp(r'^[0-9]{1,6}$').hasMatch(_latin(typed)) ? int.parse(_latin(typed)) : null;
  static int? _basis(String typed) {
    final n = double.tryParse(_latin(typed));
    return n == null || !n.isFinite || n < 0 || n > 100 ? null : (n * 10000).round();
  }
}
