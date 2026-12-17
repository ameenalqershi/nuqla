import 'package:nuqla_api_client/nuqla_api_client.dart';
import '../shared/money_text.dart';
import '../shared/yemen_time.dart';

/// Isolated, so the sign stays before the number inside Arabic text.
String settlementNumber(Settlement s) => '\u2066#${s.id.replaceAll('-', '').substring(0, 6).toUpperCase()}\u2069';
String settlementDay(DateTime at) {
  final d = yemenTime(at);
  return '${d.day} ${yemenMonths[d.month - 1]}';
}

String settlementPeriod(Settlement s) {
  final from = yemenTime(s.periodFrom);
  final last = s.periodTo.subtract(const Duration(microseconds: 1)), to = yemenTime(last);
  return from.month == to.month && from.year == to.year
      ? '${from.day} – ${settlementDay(last)}'
      : '${settlementDay(s.periodFrom)} – ${settlementDay(last)}';
}

/// What settles the week: positive when the captain pays it, negative when the company does.
Money settlementDue(Settlement s) => s.due == null
    ? s.commission
    : Money(minorUnits: s.dueTo == 'captain' ? -s.due!.minorUnits.abs() : s.due!.minorUnits, currency: s.due!.currency);

/// The company pays this week instead of the captain.
bool owedToCaptain(Settlement s) => settlementDue(s).minorUnits < 0;
Money absoluteMoney(Money m) => Money(minorUnits: m.minorUnits.abs(), currency: m.currency);
String settlementState(Settlement s) => switch (s.status) {
  'paid' => 'مدفوعة',
  'approved' => 'بانتظار السداد',
  _ => 'قيد المراجعة',
};

const settlementMethods = [('transfer', 'حوالة'), ('wallet', 'محفظة إلكترونية'), ('office', 'نقدًا في المكتب')];

Money settlementSum(Iterable<Settlement> rows, Money Function(Settlement) of) =>
    Money(minorUnits: rows.fold(0, (total, s) => total + of(s).minorUnits), currency: 'YER');

/// What is owed and to whom. [own] speaks to the captain about their own money.
String settlementOwed(Settlement s, {required bool own}) => owedToCaptain(s)
    ? '${moneyText(absoluteMoney(settlementDue(s)))} ${own ? 'لك' : 'للكابتن'}'
    : moneyText(settlementDue(s));

/// Each settlement is paid on its own, so the two directions are never netted.
String settlementBalance(Iterable<Settlement> rows, {required bool own}) {
  final pays = settlementSum(rows.where((s) => !owedToCaptain(s)), settlementDue),
      gets = absoluteMoney(settlementSum(rows.where(owedToCaptain), settlementDue));
  if (gets.minorUnits == 0) return own ? 'المطلوب سداده ${moneyText(pays)}' : moneyText(pays);
  return pays.minorUnits == 0
      ? own
            ? 'لك عند نقلة ${moneyText(gets)}'
            : '${moneyText(gets)} للكابتن'
      : own
      ? 'عليك ${moneyText(pays)} • لك ${moneyText(gets)}'
      : 'عليه ${moneyText(pays)} • له ${moneyText(gets)}';
}

/// How the commission became the amount to settle.
List<String> settlementSteps(Settlement s) => [
  if ((s.discount?.minorUnits ?? 0) > 0 || (s.bonus?.minorUnits ?? 0) > 0) ...[
    'العمولة ${moneyText(s.commission)}',
    if ((s.discount?.minorUnits ?? 0) > 0) 'ناقص خصومات الركاب ${moneyText(s.discount!)}',
    if ((s.bonus?.minorUnits ?? 0) > 0) 'ناقص مكافأة الهدف ${moneyText(s.bonus!)}',
  ],
];
