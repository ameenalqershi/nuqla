import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_core/nuqla_core.dart';
import '../reporting/report_screens.dart' show ReportChartDay;
import '../shared/change_confirmation.dart';
import '../staff/staff_sheets.dart' show chooseFrom;
import 'cash_earnings_controller.dart';
import 'settlement_desk.dart';

/// What the settlement screens need from the running app.
final class SettlementHost {
  const SettlementHost({required this.role, required this.captain, required this.notice, required this.go, required this.here, required this.money});
  final String role;
  /// The captain open on control 7.
  final Captain? Function() captain;
  final void Function(BuildContext, String) notice;
  final void Function(BuildContext, int) go;
  final bool Function(BuildContext) here;
  final String Function(Money) money;
}

const _months = ['يناير', 'فبراير', 'مارس', 'أبريل', 'مايو', 'يونيو', 'يوليو', 'أغسطس', 'سبتمبر', 'أكتوبر', 'نوفمبر', 'ديسمبر'];
const _methods = [('transfer', 'حوالة'), ('wallet', 'محفظة إلكترونية'), ('office', 'نقدًا في المكتب')];

/// Isolated, so the sign stays before the number inside Arabic text.
String settlementNumber(Settlement s) => '\u2066#${s.id.replaceAll('-', '').substring(0, 6).toUpperCase()}\u2069';
String _day(DateTime at) { final d = CashEarningsController.yemenTime(at); return '${d.day} ${_months[d.month - 1]}'; }
String settlementPeriod(Settlement s) {
  final from = CashEarningsController.yemenTime(s.periodFrom);
  final last = s.periodTo.subtract(const Duration(microseconds: 1)), to = CashEarningsController.yemenTime(last);
  return from.month == to.month && from.year == to.year ? '${from.day} – ${_day(last)}' : '${_day(s.periodFrom)} – ${_day(last)}';
}
/// What settles the week: positive when the captain pays it, negative when the company does.
Money settlementDue(Settlement s) => s.due == null ? s.commission
    : Money(minorUnits: s.dueTo == 'captain' ? -s.due!.minorUnits.abs() : s.due!.minorUnits, currency: s.due!.currency);
bool _toCaptain(Settlement s) => settlementDue(s).minorUnits < 0;
Money _size(Money m) => Money(minorUnits: m.minorUnits.abs(), currency: m.currency);
String settlementState(Settlement s) => switch (s.status) {
  'paid' => 'مدفوعة', 'approved' => 'بانتظار السداد', _ => 'قيد المراجعة',
};

/// Cash commission settlements on the original captain 14 and 32 and control 15, 28, 33, 48 and 70.
final class SettlementScreens {
  SettlementScreens(this.desk, this.host);
  final SettlementDesk desk;
  final SettlementHost host;
  int _offset = 0;
  /// What control 48 will do when confirmed.
  (String title, String reason, Future<bool> Function() run)? _review;

  static const _captainRows = {'captain-14-fig-19:2170': 0, 'captain-14-fig-19:2172': 1};
  Settlement? _row(int index) => _offset + index < desk.rows.length ? desk.rows[_offset + index] : null;
  Iterable<Settlement> get _unpaid => desk.rows.where((s) => s.status != 'paid');
  Money _sum(Iterable<Settlement> rows, Money Function(Settlement) of) =>
      Money(minorUnits: rows.fold(0, (total, s) => total + of(s).minorUnits), currency: 'YER');
  String get _waiting => desk.busy ? 'جارٍ التحميل' : 'غير متاح';

  String get _boardWaiting => desk.boardBusy ? 'جارٍ التحميل' : 'غير متاح';

  bool get reviewing => _review != null;

  void enter(BuildContext c, int screen) {
    if (screen != 48) _review = null;
    Future<void> show(Future<bool> work, [String? Function()? failure]) async {
      if (await work || !c.mounted || !host.here(c)) return;
      final error = failure == null ? desk.error : failure();
      if (error != null) host.notice(c, error);
    }
    if (host.role == 'captain') {
      if (screen == 14) { _offset = 0; show(desk.loadAll()); }
      return;
    }
    if (screen == 28 || screen == 15) show(desk.loadBoard(), () => desk.boardError);
    if (screen == 70) show(desk.loadAll(captainId: host.captain()?.id, status: 'unpaid'));
  }

  Widget value(String key, Text original) {
    if (key.startsWith('settle-day-')) {
      final days = [for (final d in desk.board?.daily ?? const <DailyEarnings>[]) (DateTime.parse(d.day), d.amount.minorUnits)];
      return ReportChartDay(index: int.parse(key.split('-').last), days: days, label: original,
          describe: (amount) => host.money(Money(minorUnits: amount, currency: 'YER')));
    }
    // The original boxes are only as wide as their sample text.
    final shown = text(key);
    return FittedBox(fit: BoxFit.scaleDown, alignment: key == 'settle-submit' || original.textAlign == TextAlign.center ? Alignment.center
        : original.textAlign == TextAlign.left ? Alignment.centerLeft : Alignment.centerRight,
      child: Text(shown, style: original.style,
          // Sample amounts were Latin; a real one ends with the Arabic currency.
          textDirection: shown.contains(RegExp('[\u0600-\u06FF]')) ? TextDirection.rtl : original.textDirection, textAlign: original.textAlign,
          textHeightBehavior: original.textHeightBehavior, maxLines: 1));
  }

  String text(String key) {
    final s = desk.selected, b = desk.board;
    String one(String Function(Settlement) read) => s == null ? _waiting : read(s);
    String all(String Function(FinancialDashboard) read) => b == null ? _boardWaiting : read(b);
    String percent(int basisPoints) => '${(basisPoints / 100).round()}%';
    final slot = key.startsWith('settle-row-') ? int.parse(key.split('-').last) : -1;
    if (slot >= 0) {
      final row = _row(slot);
      if (row == null) {
        if (slot > 0) return '';
        return key.startsWith('settle-row-title') ? desk.busy ? 'جارٍ التحميل' : desk.loaded ? 'لا توجد تسويات بعد' : 'التسويات غير متاحة'
            : desk.loaded ? 'تصدر تسوية كل أسبوع فيه رحلات نقدية' : '';
      }
      return key.startsWith('settle-row-title') ? 'تسوية ${settlementNumber(row)}' : '${settlementState(row)} • ${_owed(row)}';
    }
    String statement(Money Function(Settlement) of) => desk.loaded ? host.money(_sum(desk.rows, of)) : _waiting;
    return switch (key) {
      'settle-due' => !desk.loaded ? _waiting : _unpaid.isEmpty ? 'لا عمولات مطلوبة' : _balance(_unpaid),
      'settle-title' => s == null ? 'التسوية' : 'التسوية ${settlementNumber(s)}',
      'settle-period' => one(settlementPeriod),
      'settle-gross' => one((x) => host.money(x.gross)),
      'settle-commission' => one((x) => settlementDue(x).minorUnits == x.commission.minorUnits ? host.money(x.commission) : '${host.money(x.commission)} • ${_toCaptain(x) ? 'لك' : 'عليك'} ${host.money(_size(settlementDue(x)))} بعد الخصومات'),
      'settle-cash' => one((x) => host.money(x.cashCollected)),
      'settle-net' => one((x) => host.money(x.net)),
      'settle-state' => one((x) => switch (x.status) {
        'paid' => '${_toCaptain(x) ? 'استلمت مستحقك' : 'سُددت العمولة'} ${x.paidAt == null ? '' : _day(x.paidAt!)}',
        'approved' => _toCaptain(x) ? 'لك مبلغ مستحق • اضغط للتفاصيل' : 'بانتظار السداد • اضغط لطرق السداد', _ => settlementState(x),
      }),
      'settle-board-revenue' => all((x) => host.money(x.revenue)),
      'settle-board-commission' => all((x) => 'صافي العمولة ${host.money(x.commission)}'),
      'settle-board-cash' => all((x) => host.money(x.cash)),
      'settle-board-cash-share' => b == null ? '' : percent(b.cashBasisPoints),
      'settle-board-electronic' => all((x) => host.money(x.electronic)),
      'settle-board-electronic-share' => b == null ? '' : percent(b.electronicBasisPoints),
      'settle-board-chart' => b == null ? 'الأداء — $_boardWaiting' : 'إيراد آخر 7 أيام',
      'settle-board-open' => all((x) => host.money(x.pendingSettlement)),
      'settle-board-paid' => all((x) => host.money(x.paidSettlement)),
      'settle-board-mismatch' => all((x) => x.reconciliationMismatchCount == 0 ? 'لا توجد فروقات' : '${x.reconciliationMismatchCount} فروقات للمراجعة'),
      'settle-withdrawals' => 'طلبات السحب',
      'settle-withdrawals-state' => 'تبدأ مع الدفع الإلكتروني',
      'settle-captain' => one((x) => x.captainName ?? 'كابتن دون اسم مسجل'),
      'settle-amount' => one(_owed),
      'settle-method' => one((x) => _methods.where((m) => m.$1 == x.collectionMethod).firstOrNull?.$2 ?? 'تُسجَّل عند السداد'),
      'settle-reference' => one((x) => x.externalReference ?? settlementNumber(x)),
      'settle-submit' => desk.busy ? 'جارٍ التنفيذ' : switch (desk.step) {
        SettlementStep.request => 'طلب الاعتماد', SettlementStep.waiting => 'بانتظار موظف آخر', SettlementStep.decide => 'مراجعة الاعتماد',
        SettlementStep.collect => s != null && _toCaptain(s) ? 'تسجيل الدفع للكابتن' : 'تسجيل السداد', SettlementStep.done => 'تم السداد', SettlementStep.none => 'لا إجراء متاح لك',
      },
      'settle-statement-gross' => statement((x) => x.gross),
      'settle-statement-commission' => statement((x) => x.commission),
      'settle-statement-cash' => statement((x) => x.cashCollected),
      'settle-statement-due' => desk.loaded ? _balance(desk.rows) : _waiting,
      'control-confirm-operation' => desk.busy ? 'جارٍ التنفيذ' : _review?.$1 ?? '—',
      'control-confirm-reference' => one((x) => '${settlementNumber(x)} • ${x.captainName ?? 'كابتن'}'),
      'control-confirm-amount-label' => 'المبلغ',
      'control-confirm-amount' => one(_owed),
      'control-confirm-reason' => _review?.$2 ?? '—',
      _ => '—',
    };
  }

  String _owed(Settlement s) => _toCaptain(s) ? '${host.money(_size(settlementDue(s)))} ${host.role == 'captain' ? 'لك' : 'للكابتن'}' : host.money(settlementDue(s));
  /// Each settlement is paid on its own, so the two directions are never netted.
  String _balance(Iterable<Settlement> rows) {
    final pays = _sum(rows.where((s) => !_toCaptain(s)), settlementDue), gets = _size(_sum(rows.where(_toCaptain), settlementDue));
    final own = host.role == 'captain';
    if (gets.minorUnits == 0) return own ? 'المطلوب سداده ${host.money(pays)}' : host.money(pays);
    return pays.minorUnits == 0 ? own ? 'لك عند نقلة ${host.money(gets)}' : '${host.money(gets)} للكابتن'
        : own ? 'عليك ${host.money(pays)} • لك ${host.money(gets)}' : 'عليه ${host.money(pays)} • له ${host.money(gets)}';
  }

  /// How the commission became the amount to settle.
  List<String> _steps(Settlement s) => [
    if ((s.discount?.minorUnits ?? 0) > 0 || (s.bonus?.minorUnits ?? 0) > 0) ...[
      'العمولة ${host.money(s.commission)}',
      if ((s.discount?.minorUnits ?? 0) > 0) 'ناقص خصومات الركاب ${host.money(s.discount!)}',
      if ((s.bonus?.minorUnits ?? 0) > 0) 'ناقص مكافأة الهدف ${host.money(s.bonus!)}',
    ],
  ];

  /// Each card is announced with the settlement it shows, and an empty one is not a button.
  List<ScreenAction> actions(int screen, List<ScreenAction> original) => host.role == 'captain' && screen == 32 && desk.selected?.status == 'approved'
      ? [...original, const ScreenAction('settle-pay', 'طرق سداد العمولة', Rect.fromLTWH(20, 500, 350, 65), 32)]
      : host.role != 'captain' || screen != 14 ? original : [
    for (final a in original)
      if (_captainRows[a.id] case final index?) ...[
        if (_row(index) case final row?) ScreenAction(a.id, 'تسوية ${settlementNumber(row)}', a.rect, a.target, visible: a.visible),
      ] else a,
  ];

  /// Two settlements at a time, newest first.
  bool swipe(int screen, double velocity) {
    if (host.role != 'captain' || screen != 14) return false;
    if (velocity.abs() < 100) return true;
    final to = _offset + (velocity < 0 ? 2 : -2);
    if (to >= 0 && to < desk.rows.length) { _offset = to; desk.notify(); }
    return true;
  }

  /// Null when the press belongs to another feature, false to open the original target.
  Future<bool?> activate(BuildContext c, int screen, ScreenAction action) async {
    final t = action.target;
    if (t == null) return null;
    return host.role == 'captain' ? _captain(c, screen, t, action) : _control(c, screen, t, action);
  }

  Future<bool> _openRow(BuildContext c, Settlement row) async {
    if (desk.busy) return true;
    final done = await desk.open(row);
    if (!c.mounted || !host.here(c)) return true;
    if (!done) { host.notice(c, desk.error ?? 'تعذر فتح التسوية'); return true; }
    return false;
  }

  Future<bool?> _captain(BuildContext c, int screen, int t, ScreenAction action) async {
    if (screen == 9 && t == 14) return false;
    if (screen == 32 && t == 48) return false;
    if (action.id == 'settle-pay') { await _showChannels(c); return true; }
    if (!(screen == 9 || screen == 14) || t != 32) return null;
    if (_captainRows[action.id] case final index?) { final row = _row(index); return row == null ? true : _openRow(c, row); }
    // The commission statement is the oldest settlement still to pay, otherwise the latest one.
    if (screen == 9 && !desk.busy && !await desk.loadAll()) {
      if (c.mounted && host.here(c)) host.notice(c, desk.error ?? 'التسويات غير متاحة');
      return true;
    }
    if (!c.mounted || !host.here(c) || desk.busy) return true;
    if (desk.rows.isEmpty) { host.notice(c, 'لا توجد عمولات مستحقة بعد'); return true; }
    return _openRow(c, _unpaid.isEmpty ? desk.rows.first : _unpaid.last);
  }

  /// Where to pay, how much, and the number that lets staff recognise the payment.
  Future<void> _showChannels(BuildContext c) async {
    final s = desk.selected, channels = s?.collectionChannels ?? const <CollectionChannel>[];
    if (s == null || desk.busy) return;
    if (channels.isEmpty && !_toCaptain(s)) { host.notice(c, 'طرق السداد غير متاحة الآن. تواصل مع الدعم.'); return; }
    await showModalBottomSheet<void>(context: c, isScrollControlled: true, builder: (sheet) => Directionality(textDirection: TextDirection.rtl,
      child: SafeArea(child: ListView(shrinkWrap: true, children: [
        ListTile(title: Text(_toCaptain(s) ? 'لك ${host.money(_size(settlementDue(s)))}' : 'سداد ${host.money(settlementDue(s))}', style: const TextStyle(fontWeight: FontWeight.bold)),
          subtitle: Text([..._steps(s), _toCaptain(s) ? 'تدفع نقلة هذا المبلغ لك. اذكر رقم التسوية ${settlementNumber(s)} عند التواصل.'
              : 'اذكر رقم التسوية ${settlementNumber(s)} عند السداد، واحتفظ بالسند حتى تظهر التسوية مدفوعة.'].join('\n'))),
        if (!_toCaptain(s)) for (final x in channels) ListTile(
          leading: Icon(switch (x.method) { 'office' => Icons.storefront, 'wallet' => Icons.account_balance_wallet_outlined, _ => Icons.send_outlined }),
          title: Text(x.method == 'office' ? x.name : '${x.method == 'wallet' ? 'محفظة' : 'حوالة'} • ${x.name}'),
          subtitle: Text([x.address, x.hours, x.beneficiary, if (x.account != null) '\u2066${x.account}\u2069'].nonNulls.join('\n')),
          trailing: x.account == null ? null : IconButton(key: ValueKey('settle-copy-${x.method}'), tooltip: 'نسخ الرقم', icon: const Icon(Icons.copy),
            onPressed: () async {
              await Clipboard.setData(ClipboardData(text: x.account!));
              if (sheet.mounted) Navigator.pop(sheet);
              if (c.mounted) host.notice(c, 'نُسخ الرقم');
            })),
      ]))));
  }

  Future<bool?> _control(BuildContext c, int screen, int t, ScreenAction action) async {
    bool denied([String text = 'ليست لديك صلاحية عرض المالية']) { host.notice(c, text); return true; }
    switch ((screen, t)) {
      case (1 || 26, 28): return desk.canReadBoard ? false : denied();
      case (28, 15): return false;
      case (28, 16): return denied('لا يوجد مزود دفع إلكتروني متعاقد معه بعد. كل المدفوعات الحالية نقدية.');
      case (7, 70):
        if (host.captain() == null) return true;
        return desk.canList ? false : denied('ليست لديك صلاحية عرض التسويات');
      case (15, 33):
        if (action.id == 'control-15-fig-19:2292') return denied('يبدأ سحب الأرباح مع تفعيل الدفع الإلكتروني. الكابتن يحتفظ بالنقد الذي حصّله.');
        if (!desk.canList) return denied('ليست لديك صلاحية عرض التسويات');
        return _choose(c, action.id == 'control-15-fig-19:2288' ? 'paid' : 'unpaid');
      case (15, 43):
        final wrong = desk.board?.reconciliationMismatchCount;
        return denied(wrong == null ? _boardWaiting : wrong == 0 ? 'كل المبالغ المسجلة متطابقة' : 'رحلات مسجلة نقدًا ولها دفعة إلكترونية: $wrong. راجعها قبل اعتماد التسوية.');
      case (70, 33):
        if (desk.busy) return true;
        if (desk.rows.isEmpty) return denied('لا توجد تسوية مطلوبة من هذا الكابتن');
        final row = desk.rows.length == 1 ? desk.rows.single : await chooseFrom(c, 'اختر التسوية', [for (final s in desk.rows) (s, _line(s))]);
        return row == null || !c.mounted ? true : _openRow(c, row);
      case (33, 48): return _start(c);
      case (48, _) when _review != null: return _confirm(c);
      default: return null;
    }
  }

  String _line(Settlement s) => '${s.captainName ?? 'كابتن دون اسم'} • ${settlementPeriod(s)} • ${_owed(s)} • ${settlementState(s)}';

  Future<bool> _choose(BuildContext c, String status) async {
    if (desk.busy) return true;
    var done = await desk.load(status);
    while (c.mounted && host.here(c)) {
      if (!done) { host.notice(c, desk.error ?? 'التسويات غير متاحة'); return true; }
      if (desk.rows.isEmpty) { host.notice(c, status == 'paid' ? 'لم تُسدد أي تسوية بعد' : 'لا توجد تسويات معلقة'); return true; }
      final row = await chooseFrom<Object>(c, status == 'paid' ? 'تسويات منفذة' : 'تسويات معلقة',
          [for (final s in desk.rows) (s, _line(s)), if (desk.next != null) ('more', 'عرض المزيد')]);
      if (row == null || !c.mounted) return true;
      if (row is Settlement) return _openRow(c, row);
      done = await desk.load(status, more: true);
    }
    return true;
  }

  /// The button of 33 depends on where the settlement stands. Nothing is sent before 48 is confirmed.
  Future<bool> _start(BuildContext c) async {
    final s = desk.selected;
    if (desk.busy || s == null) return true;
    switch (desk.step) {
      case SettlementStep.request:
        _review = ('طلب اعتماد تسوية', _steps(s).isEmpty ? 'يعتمدها موظف آخر' : _steps(s).join(' • '), desk.request);
      case SettlementStep.decide:
        final answer = await chooseFrom(c, 'قرار الاعتماد', const [(true, 'اعتماد التسوية'), (false, 'رفض الطلب')]);
        if (answer == null) return true;
        _review = (answer ? 'اعتماد تسوية' : 'رفض طلب الاعتماد', [settlementPeriod(s), ..._steps(s)].join(' • '), () => desk.decide(approve: answer));
      case SettlementStep.collect:
        final method = await chooseFrom(c, _toCaptain(s) ? 'كيف سُلّم المبلغ للكابتن؟' : 'كيف سدد الكابتن العمولة؟', _methods);
        if (method == null || !c.mounted || !host.here(c)) return true;
        final reference = (await askForText(c, 'رقم المرجع', switch (method) { 'office' => 'رقم سند القبض', 'wallet' => 'رقم عملية المحفظة', _ => 'رقم الحوالة' }, action: 'متابعة', length: 60))?.trim();
        if (reference == null || !c.mounted || !host.here(c)) return true;
        if (reference.length < 3) { host.notice(c, 'اكتب رقم المرجع (3 أحرف على الأقل)'); return true; }
        _review = (_toCaptain(s) ? 'تسجيل الدفع للكابتن' : 'تسجيل سداد العمولة', '${_methods.firstWhere((m) => m.$1 == method).$2} • $reference', () => desk.collect(method, reference));
      case SettlementStep.waiting:
        host.notice(c, 'أنت من طلب الاعتماد أو لا تملك صلاحيته. يلزم قرار موظف آخر.'); return true;
      case SettlementStep.done:
        host.notice(c, 'سُجّل سداد هذه التسوية'); return true;
      case SettlementStep.none:
        host.notice(c, 'لا تملك صلاحية الإجراء التالي على هذه التسوية'); return true;
    }
    if (!c.mounted || !host.here(c) || !identical(desk.selected, s)) { _review = null; return true; }
    return false;
  }

  Future<bool> _confirm(BuildContext c) async {
    if (desk.busy) return true;
    final done = await _review!.$3();
    if (!c.mounted || !host.here(c)) return true;
    if (!done) { host.notice(c, desk.error ?? 'تعذر تنفيذ الإجراء'); return true; }
    final navigator = Navigator.of(c);
    navigator.popUntil((r) => r.isFirst || r.settings.name == '/screen/15' || r.settings.name == '/screen/70');
    navigator.pushNamed('/screen/55');
    return true;
  }
}
