import 'package:nuqla_app/src/shared/app_clock.dart';
import 'package:flutter/material.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_core/nuqla_core.dart';
import '../../shared/change_confirmation.dart';
import '../expense_desk.dart';
import '../../shared/numbers.dart';
import '../../shared/yemen_time.dart';
import '../../shared/choice_sheet.dart';
import '../../shell/screen_feature.dart';
import '../../shell/screen_shell.dart';
import '../../shared/money_text.dart';

const _categories = [
  ('fuel', 'الوقود'),
  ('maintenance', 'صيانة'),
  ('cleaning', 'غسيل وتنظيف'),
  ('fine', 'مخالفة'),
  ('other', 'أخرى'),
];
String _name(String category) => _categories.where((k) => k.$1 == category).firstOrNull?.$2 ?? 'أخرى';
String _riyals(Money m) => m.minorUnits < 0
    ? '\u2066-${moneyText(Money(minorUnits: -m.minorUnits, currency: m.currency)).replaceFirst(' ر.ي', '')}\u2069 ر.ي'
    : moneyText(m);
DateTime _today() {
  final now = yemenTime(appClock.now());
  return DateTime(now.year, now.month, now.day);
}

String _day(DateTime day) =>
    '${day.day} ${yemenMonths[day.month - 1]}${day.year == _today().year ? '' : ' ${day.year}'}';

/// The captain's costs on the original captain 33 and 49.
final class ExpenseScreens extends ScreenFeature {
  ExpenseScreens(this.shell, this.desk);

  final ScreenShell shell;
  final ExpenseDesk desk;
  int _offset = 0;
  String? _category;
  late DateTime _date = _today();

  Expense? _row(int index) => _offset + index < desk.rows.length ? desk.rows[_offset + index] : null;
  String get _waiting => desk.busy ? 'جارٍ التحميل' : 'غير متاح';

  @override
  void enter(BuildContext c, int screen) {
    if (screen != 49) return;
    _offset = 0;
    () async {
      if (!await desk.load() && c.mounted && shell.here(c) && desk.error != null) shell.notice(c, desk.error!);
    }();
  }

  @override
  Widget? value(String key, Text original) {
    if (!(key.startsWith('expense-'))) return null;
    switch (key) {
      case 'expense-amount':
        return shell.input(
          key,
          original,
          length: 11,
          keyboard: const TextInputType.numberWithOptions(decimal: true),
          hint: 'بالريال',
          next: 'expense-notes',
          enabled: !desk.busy,
        );
      case 'expense-notes':
        return shell.input(key, original, length: 200, hint: 'اختياري', enabled: !desk.busy);
    }
    final shown = text(key);
    return FittedBox(
      fit: BoxFit.scaleDown,
      alignment: original.textAlign == TextAlign.center ? Alignment.center : Alignment.centerRight,
      child: Text(
        shown,
        style: original.style,
        textDirection: TextDirection.rtl,
        textAlign: original.textAlign,
        textHeightBehavior: original.textHeightBehavior,
        maxLines: 1,
      ),
    );
  }

  String text(String key) {
    if (key.startsWith('expense-row-')) {
      final index = int.parse(key.split('-').last), title = key.startsWith('expense-row-title'), x = _row(index);
      if (x == null) {
        if (index > 0) return '';
        return title
            ? desk.loaded
                  ? 'لا توجد مصروفات بعد'
                  : _waiting
            : desk.loaded
            ? 'سجّل أول مصروف من الأسفل'
            : '';
      }
      return title ? _name(x.category) : [_riyals(x.amount), _day(yemenTime(x.incurredAt)), ?x.notes].join(' • ');
    }
    String month(Money Function(ExpenseSummary) read) =>
        desk.month == null ? _waiting : '${_riyals(read(desk.month!))} • هذا الشهر';
    return switch (key) {
      'expense-total' => month((m) => m.totalExpenses),
      'expense-net' => month((m) => m.netAfterExpenses),
      'expense-category' => _category == null ? 'اختر الفئة' : _name(_category!),
      'expense-date' => _day(_date),
      'expense-submit' => desk.busy ? 'جارٍ الحفظ' : 'حفظ المصروف',
      _ => '—',
    };
  }

  @override
  List<ScreenAction> actions(ScreenSpec screen, List<ScreenAction> shown) => [
    ...shown,
    if (screen.number == 49)
      for (var i = 0; i < 2; i++)
        if (_row(i) case final x?)
          ScreenAction('expense-row-$i', _name(x.category), Rect.fromLTWH(20, 120 + i * 76, 350, 65), 49),
    if (screen.number == 33) ...const [
      ScreenAction('expense-category', 'الفئة', Rect.fromLTWH(20, 126, 350, 75), 33),
      ScreenAction('expense-date', 'التاريخ', Rect.fromLTWH(20, 310, 350, 75), 33),
    ],
  ];

  /// Two costs at a time.
  @override
  bool hasBelow(int screen) => screen == 49 && (_offset + 2 < desk.rows.length || desk.hasMore);

  @override
  bool swipe(BuildContext c, int screen, double velocity) {
    if (screen != 49) return false;
    if (velocity.abs() < 100) return true;
    final to = _offset + (velocity < 0 ? 2 : -2);
    if (to < 0) return true;
    if (to < desk.rows.length) {
      _offset = to;
      desk.notify();
    } else if (desk.hasMore) {
      desk.more().then((done) {
        if (done && to < desk.rows.length) {
          _offset = to;
          desk.notify();
        }
      });
    }
    return true;
  }

  /// Null when the press belongs to another feature, false to open the original target.
  @override
  Set<int>? get pressScreens => const {8, 33, 49};

  @override
  Future<bool?> activate(BuildContext c, int screen, ScreenAction action) async {
    switch ((screen, action.target)) {
      case (8, 49):
        return false;
      case (49, 33):
        _category = null;
        _date = _today();
        shell.field('expense-amount').clear();
        shell.field('expense-notes').clear();
        return false;
      case (49, 49):
        await _open(c, action);
        return true;
      case (33, 33):
        await _choose(c, action);
        return true;
      case (33, 49):
        if (action.visible)
          _list(c);
        else
          await _save(c);
        return true;
      default:
        return null;
    }
  }

  /// Back to the list that opened the form, or a new one.
  BuildContext _list(BuildContext c) {
    final navigator = Navigator.of(c);
    var landed = false;
    navigator.popUntil((r) => (landed = r.settings.name == '/screen/49') || r.isFirst);
    if (!landed) navigator.pushNamed('/screen/49');
    return navigator.context;
  }

  Future<void> _open(BuildContext c, ScreenAction action) async {
    final x = _row(int.parse(action.id.split('-').last));
    if (x == null || desk.busy) return;
    final sure = await confirmChange(
      c,
      '${_name(x.category)} • ${_riyals(x.amount)}',
      [_day(yemenTime(x.incurredAt)), ?x.notes],
      const [('remove', 'حذف المصروف')],
      cancel: 'إغلاق',
    );
    if (sure == null || !c.mounted || !shell.here(c)) return;
    final done = await desk.remove(x);
    if (done && _offset >= desk.rows.length) {
      _offset = 0;
      desk.notify();
    }
    if (c.mounted && shell.here(c)) shell.notice(c, done ? 'حُذف المصروف' : desk.error ?? 'تعذر حذف المصروف');
  }

  Future<void> _choose(BuildContext c, ScreenAction action) async {
    if (desk.busy) return;
    if (action.id == 'expense-category') {
      final category = await chooseFrom(c, 'فئة المصروف', _categories);
      if (category != null) {
        _category = category;
        desk.notify();
      }
      return;
    }
    final today = _today();
    final day = await showDatePicker(
      context: c,
      firstDate: DateTime(today.year, today.month, today.day - 364),
      lastDate: today,
      initialDate: _date,
      helpText: 'تاريخ المصروف',
    );
    if (day != null) {
      _date = day;
      desk.notify();
    }
  }

  Future<void> _save(BuildContext c) async {
    if (desk.busy) return;
    final amount = scaledNumber(shell.field('expense-amount').text, 2),
        notes = shell.field('expense-notes').text.trim();
    final wrong = _category == null
        ? 'اختر فئة المصروف'
        : amount == null || amount < 1
        ? 'اكتب المبلغ بالريال'
        : amount > 1000000000
        ? 'المبلغ أكبر من المسموح'
        : null;
    if (wrong != null) {
      shell.notice(c, wrong);
      return;
    }
    // The start of the day in Yemen: a phone whose clock runs ahead never sends a future time.
    final done = await desk.add(
      ExpenseInput(
        amount: Money(minorUnits: amount!, currency: 'YER'),
        category: _category!,
        incurredAt: DateTime.utc(_date.year, _date.month, _date.day).subtract(const Duration(hours: 3)),
        notes: notes.isEmpty ? null : notes,
      ),
    );
    if (!c.mounted || !shell.here(c)) return;
    if (!done) {
      shell.notice(c, desk.error ?? 'تعذر حفظ المصروف');
      return;
    }
    _offset = 0;
    shell.notice(_list(c), 'حُفظ المصروف');
  }
}
